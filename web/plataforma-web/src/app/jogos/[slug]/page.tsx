"use client";

import Image from "next/image";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { GameCard } from "@/components/game-card";
import { GameCommentsSection, GameReviewsSection, summaryTone } from "@/components/game-community";
import { usePlatform } from "@/components/platform-provider";
import { tryOpenGameInLauncher } from "@/lib/launcher-protocol";
import { apiFetch } from "@/lib/platform-api";
import type { GameReviewSummary, StoreGameCard, StoreGameDetail } from "@/lib/platform-types";
import {
  formatPriceCents,
  getEffectivePriceCents,
  toFallbackGameDetail,
} from "@/lib/store-catalog";

interface RequirementsBlock {
  os?: string;
  cpu?: string;
  ram?: string;
  gpu?: string;
  storage?: string;
}

type GalleryItem =
  | { kind: "video"; src: string; embedUrl: string | null; poster: string }
  | { kind: "image"; src: string };

type ViewMode = "normal" | "theater";

/** Turns YouTube/Vimeo page links into embeddable player URLs; other links play in a <video> tag. */
function toVideoEmbedUrl(url: string): string | null {
  try {
    const parsed = new URL(url);
    const host = parsed.hostname.replace(/^www\./, "");
    if (host === "youtu.be") {
      return `https://www.youtube-nocookie.com/embed/${parsed.pathname.slice(1)}`;
    }
    if (host.endsWith("youtube.com")) {
      const id = parsed.searchParams.get("v") ?? parsed.pathname.split("/embed/")[1];
      return id ? `https://www.youtube-nocookie.com/embed/${id}` : null;
    }
    if (host.endsWith("vimeo.com")) {
      const id = parsed.pathname.split("/").filter(Boolean).pop();
      return id ? `https://player.vimeo.com/video/${id}` : null;
    }
  } catch {
    // Not a URL: treat as a direct video file below.
  }
  return null;
}

function formatReleaseDate(value: string | null): string {
  if (!value) return "A definir";
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? "A definir"
    : date.toLocaleDateString("pt-BR", { day: "2-digit", month: "short", year: "numeric" });
}

export default function GameDetailPage() {
  const params = useParams<{ slug: string }>();
  const slug = decodeURIComponent(params.slug);
  return <GameDetailClient key={slug} slug={slug} />;
}

function GameDetailClient({ slug }: { slug: string }) {
  const {
    user,
    friends,
    wishlist,
    addToCart,
    toggleWishlist,
    openModal,
    setActiveDrawer,
    pushToast,
    refreshNotifications,
    refreshWishlist,
  } = usePlatform();

  const [detail, setDetail] = useState<StoreGameDetail | null>(() => toFallbackGameDetail(slug));
  const [loading, setLoading] = useState(true);
  const [catalog, setCatalog] = useState<StoreGameCard[]>([]);
  const [activeSlide, setActiveSlide] = useState(0);
  const [isFavorite, setIsFavorite] = useState(false);
  const [reviewSummary, setReviewSummary] = useState<GameReviewSummary | null>(null);

  // Gallery <-> WebGL player share the same slot on the page.
  const [isWebGlActive, setIsWebGlActive] = useState(false);
  const [webGlPaused, setWebGlPaused] = useState(false);
  const [viewMode, setViewMode] = useState<ViewMode>("normal");
  const [webGlUrl, setWebGlUrl] = useState("");
  const [webGlError, setWebGlError] = useState("");
  const [launchingWebGl, setLaunchingWebGl] = useState(false);
  const [downloadingPc, setDownloadingPc] = useState(false);
  const [acquiringFree, setAcquiringFree] = useState(false);
  const [launcherFallbackVisible, setLauncherFallbackVisible] = useState(false);
  const [isFullscreen, setIsFullscreen] = useState(false);
  const [webGlMuted, setWebGlMuted] = useState(false);
  const [webGlVolume, setWebGlVolume] = useState(1);
  const playerContainerRef = useRef<HTMLDivElement | null>(null);
  const webGlIframeRef = useRef<HTMLIFrameElement | null>(null);

  const isPlaying = isWebGlActive && !!webGlUrl && !webGlPaused;

  const syncWebGlAudio = useCallback((muted: boolean, volume: number) => {
    const targetWindow = webGlIframeRef.current?.contentWindow;
    if (!targetWindow) return;
    targetWindow.postMessage({ type: "onfire:audio", muted, volume }, "*");
  }, []);

  const syncWebGlAuth = useCallback(async () => {
    const targetWindow = webGlIframeRef.current?.contentWindow;
    if (!targetWindow || !webGlUrl || !user) return;
    let targetOrigin: string;
    try {
      targetOrigin = new URL(webGlUrl).origin;
    } catch {
      return;
    }

    try {
      const response = await fetch("/api/auth/game-token", { cache: "no-store" });
      if (!response.ok) return;
      const body = (await response.json().catch(() => null)) as { accessToken?: string | null } | null;
      if (body?.accessToken) {
        targetWindow.postMessage(
          { type: "onfire:auth", accessToken: body.accessToken },
          targetOrigin,
        );
      }
    } catch {
      // Fall back to in-game login when token retrieval fails.
    }
  }, [user, webGlUrl]);

  useEffect(() => {
    function onFullscreenChange() {
      setIsFullscreen(document.fullscreenElement === playerContainerRef.current);
    }
    document.addEventListener("fullscreenchange", onFullscreenChange);
    return () => document.removeEventListener("fullscreenchange", onFullscreenChange);
  }, []);

  useEffect(() => {
    if (!isPlaying) return;
    syncWebGlAudio(webGlMuted, webGlVolume);
  }, [isPlaying, syncWebGlAudio, webGlMuted, webGlVolume]);

  useEffect(() => {
    if (!isPlaying) return;
    void syncWebGlAuth();
  }, [isPlaying, syncWebGlAuth]);

  useEffect(() => {
    if (!isPlaying) return;
    function onMessage(event: MessageEvent) {
      if (event.source !== webGlIframeRef.current?.contentWindow) return;
      const data = event.data as { type?: string } | null;
      if (data?.type === "onfire:ready") {
        syncWebGlAudio(webGlMuted, webGlVolume);
        void syncWebGlAuth();
      } else if (data?.type === "onfire:request-auth") {
        void syncWebGlAuth();
      }
    }
    window.addEventListener("message", onMessage);
    return () => window.removeEventListener("message", onMessage);
  }, [isPlaying, syncWebGlAudio, syncWebGlAuth, webGlMuted, webGlVolume]);

  useEffect(() => {
    let active = true;
    void apiFetch<StoreGameDetail>(`/api/platform/store/games/${encodeURIComponent(slug)}`)
      .then((loaded) => {
        if (!active) return;
        setDetail(loaded);
        setIsFavorite(loaded.isFavorite);
      })
      .catch(() => {
        if (!active) return;
        setDetail(toFallbackGameDetail(slug));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [slug, user?.userId]);

  useEffect(() => {
    let active = true;
    void apiFetch<StoreGameCard[]>("/api/platform/store/games")
      .then((games) => {
        if (active) setCatalog(games);
      })
      .catch(() => {
        // "Mais como este" simply stays hidden without the catalog.
      });
    return () => {
      active = false;
    };
  }, []);

  const gallery = useMemo<GalleryItem[]>(() => {
    if (!detail) return [];
    const fallbackImage = detail.bannerUrl || detail.iconUrl || "/store/dash-and-crash.svg";
    let images: string[] = [];
    try {
      images = detail.screenshotsJson ? (JSON.parse(detail.screenshotsJson) as string[]) : [];
    } catch {
      images = [];
    }
    if (images.length === 0) images = [fallbackImage];
    const items: GalleryItem[] = images.map((src) => ({ kind: "image", src }));
    if (detail.trailerUrl) {
      items.unshift({
        kind: "video",
        src: detail.trailerUrl,
        embedUrl: toVideoEmbedUrl(detail.trailerUrl),
        poster: images[0] ?? fallbackImage,
      });
    }
    return items;
  }, [detail]);

  const minReq = useMemo<RequirementsBlock>(() => {
    try {
      return detail?.minRequirementsJson ? (JSON.parse(detail.minRequirementsJson) as RequirementsBlock) : {};
    } catch {
      return {};
    }
  }, [detail]);

  const recReq = useMemo<RequirementsBlock>(() => {
    try {
      return detail?.recRequirementsJson ? (JSON.parse(detail.recRequirementsJson) as RequirementsBlock) : {};
    } catch {
      return {};
    }
  }, [detail]);

  const similarGames = useMemo(() => {
    if (!detail) return [];
    const others = catalog.filter((g) => g.slug !== detail.slug);
    const sameCategory = others.filter((g) => g.category === detail.category);
    const rest = others.filter((g) => g.category !== detail.category);
    return [...sameCategory, ...rest].slice(0, 4);
  }, [catalog, detail]);

  if (!detail && !loading) {
    return (
      <div className="rounded-2xl border border-dashed border-slate-700 bg-[#111827] p-12 text-center">
        <h1 className="font-display text-2xl font-extrabold text-white">Jogo não encontrado</h1>
        <p className="mt-2 text-sm text-slate-400">
          O título solicitado não está publicado no catálogo no momento.
        </p>
        <Link
          href="/loja"
          className="mt-5 inline-block rounded-xl bg-sky-400 px-5 py-2.5 text-xs font-extrabold text-slate-950"
        >
          Voltar para a Loja
        </Link>
      </div>
    );
  }

  if (!detail) {
    return <div className="py-12 text-sm text-slate-400">Carregando página do jogo…</div>;
  }

  const isWishlisted = detail.isWishlisted || wishlist.some((w) => w.slug === detail.slug);
  const canLaunchWebGl = detail.isOwned && detail.supportsWebGl;
  const effectivePriceCents = getEffectivePriceCents(detail.priceCents, detail.discountPercent);
  const isFreeGame = effectivePriceCents <= 0;
  const isTheater = isWebGlActive && viewMode === "theater" && !isFullscreen;
  const onlineFriends = friends.filter((f) => f.isOnline);
  const currentSlide = gallery[Math.min(activeSlide, gallery.length - 1)];
  const aboutParagraphs = (detail.description ?? detail.tagline ?? "")
    .split(/\n{2,}/)
    .map((p) => p.trim())
    .filter(Boolean);
  const bioImages = gallery
    .filter((item): item is Extract<GalleryItem, { kind: "image" }> => item.kind === "image")
    .slice(1, 3);

  async function handleAcquireFreeGame() {
    if (!detail || !user) return;
    setAcquiringFree(true);
    try {
      const result = await apiFetch<{ succeeded: boolean; message: string }>(
        "/api/platform/store/checkout",
        {
          method: "POST",
          body: JSON.stringify({
            gameSlugs: [detail.slug],
            paymentMethod: "free",
          }),
        },
      );
      setDetail((cur) => (cur ? { ...cur, isOwned: true, isWishlisted: false } : cur));
      void refreshNotifications();
      void refreshWishlist();
      pushToast({
        title: "Jogo liberado na Biblioteca!",
        body: result.message || `${detail.title} (R$ 0,00) está pronto para jogar.`,
        tone: "success",
      });
    } catch (err) {
      pushToast({
        title: "Não foi possível adquirir o jogo",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setAcquiringFree(false);
    }
  }

  async function handleOpenWebGl() {
    if (!detail || !canLaunchWebGl) return;
    setLaunchingWebGl(true);
    setWebGlError("");
    setWebGlPaused(false);
    try {
      // A fresh access URL on every start/resume; the build files come from the browser cache.
      const access = await apiFetch<{ url: string }>(
        `/api/platform/games/${encodeURIComponent(detail.slug)}/access?platform=webgl`,
      );
      setWebGlUrl(access.url);
      setIsWebGlActive(true);
    } catch (err) {
      setIsWebGlActive(true);
      setWebGlUrl("");
      setWebGlError(
        err instanceof Error
          ? err.message
          : "Não foi possível iniciar o jogo no navegador. Tente pelo Launcher Windows.",
      );
    } finally {
      setLaunchingWebGl(false);
    }
  }

  /** Pause unloads the game (frees CPU/RAM); continue starts it again. */
  function handleTogglePause() {
    if (webGlPaused) {
      void handleOpenWebGl();
      return;
    }
    setWebGlPaused(true);
  }

  function handleCloseWebGl() {
    if (document.fullscreenElement === playerContainerRef.current) {
      void document.exitFullscreen().catch(() => {});
    }
    setIsWebGlActive(false);
    setWebGlPaused(false);
    setWebGlUrl("");
    setWebGlError("");
    setViewMode("normal");
  }

  function handlePlayInLauncher() {
    if (!detail) return;
    setLauncherFallbackVisible(false);
    pushToast({
      title: "Abrindo ON FIRE Launcher…",
      body: `Solicitando abertura de ${detail.title} no aplicativo Desktop.`,
      tone: "info",
    });
    tryOpenGameInLauncher(detail.slug, () => {
      setLauncherFallbackVisible(true);
    });
  }

  async function handleDownloadWindows() {
    if (!detail) return;
    setDownloadingPc(true);
    try {
      const access = await apiFetch<{ url: string }>(
        `/api/platform/games/${encodeURIComponent(detail.slug)}/access?platform=windows`,
      );
      window.open(access.url, "_blank", "noopener,noreferrer");
    } catch (err) {
      pushToast({
        title: "Download para PC",
        body:
          err instanceof Error
            ? err.message
            : "Build para Windows ainda não publicada ou indisponível.",
        tone: "warning",
      });
    } finally {
      setDownloadingPc(false);
    }
  }

  async function handleToggleFavorite() {
    if (!detail || !user) return;
    const next = !isFavorite;
    setIsFavorite(next);
    try {
      await apiFetch(`/api/platform/library/${encodeURIComponent(detail.slug)}/favorite`, {
        method: "PUT",
        body: JSON.stringify({ isFavorite: next }),
      });
      pushToast({
        title: next ? "Adicionado aos Favoritos" : "Removido dos Favoritos",
        tone: "success",
      });
    } catch (err) {
      setIsFavorite(!next);
      pushToast({
        title: "Não foi possível favoritar",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    }
  }

  async function handleFullscreen() {
    if (!playerContainerRef.current) return;
    try {
      if (document.fullscreenElement === playerContainerRef.current) {
        await document.exitFullscreen();
        return;
      }
      await playerContainerRef.current.requestFullscreen();
    } catch {
      // Ignore fullscreen denial cleanly.
    }
  }

  async function handleViewMode(next: ViewMode | "fullscreen") {
    if (next === "fullscreen") {
      await handleFullscreen();
      return;
    }
    if (document.fullscreenElement === playerContainerRef.current) {
      await document.exitFullscreen().catch(() => {});
    }
    setViewMode(next);
  }

  function handleAddToCart() {
    if (!detail) return;
    addToCart({
      id: detail.slug,
      slug: detail.slug,
      title: detail.title,
      priceCents: detail.priceCents,
      discountPercent: detail.discountPercent,
      subtitle: detail.supportsWebGl ? "Inclui WebGL + PC" : "Build Digital",
    });
  }

  const activeMode: ViewMode | "fullscreen" = isFullscreen ? "fullscreen" : viewMode;

  const playerControls = (
    <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-800 bg-[#0D1321] px-3 py-2 text-xs">
      <div className="flex items-center gap-3">
        <button
          type="button"
          onClick={handleTogglePause}
          disabled={launchingWebGl || (!webGlUrl && !webGlPaused)}
          title={webGlPaused ? "Continuar (recarrega o jogo)" : "Pausar (descarrega o jogo)"}
          aria-label={webGlPaused ? "Continuar jogo" : "Pausar jogo"}
          className={`flex h-8 w-8 items-center justify-center rounded-lg font-bold transition disabled:opacity-50 ${
            webGlPaused
              ? "bg-orange-500 text-slate-950 hover:bg-orange-400"
              : "border border-slate-700 text-slate-100 hover:border-sky-400"
          }`}
        >
          {webGlPaused ? "▶︎" : "❚❚"}
        </button>
        <span className={`font-bold ${webGlPaused ? "text-slate-400" : "text-emerald-400"}`}>
          {launchingWebGl
            ? "Carregando…"
            : webGlPaused
              ? "Pausado"
              : webGlUrl
                ? "● Jogando agora"
                : "Erro ao carregar"}
          <span className="ml-1.5 hidden font-semibold text-slate-400 sm:inline">· {detail.title}</span>
        </span>
      </div>

      <div className="flex flex-wrap items-center gap-2">
        <div
          role="group"
          aria-label="Modo de exibição"
          className="flex overflow-hidden rounded-lg border border-slate-700"
        >
          {(
            [
              ["normal", "Normal"],
              ["theater", "Teatro"],
              ["fullscreen", "Tela cheia"],
            ] as const
          ).map(([mode, label]) => (
            <button
              key={mode}
              type="button"
              onClick={() => void handleViewMode(mode)}
              aria-pressed={activeMode === mode}
              className={`px-3 py-1.5 font-semibold transition ${
                mode === "theater" ? "hidden lg:block" : ""
              } ${
                activeMode === mode
                  ? "bg-sky-400/15 text-sky-300"
                  : "text-slate-300 hover:bg-slate-800"
              }`}
            >
              {label}
            </button>
          ))}
        </div>

        <div className="flex items-center gap-2 rounded-lg border border-slate-700 px-2.5 py-1">
          <button
            type="button"
            onClick={() => setWebGlMuted((prev) => !prev)}
            title={webGlMuted || webGlVolume === 0 ? "Ativar som" : "Mutar jogo"}
            className="font-semibold text-slate-200 hover:text-sky-400"
          >
            {webGlMuted || webGlVolume === 0 ? "🔇" : "🔊"}
          </button>
          <input
            type="range"
            min={0}
            max={100}
            value={webGlMuted ? 0 : Math.round(webGlVolume * 100)}
            onChange={(e) => {
              const nextVol = Number(e.target.value) / 100;
              setWebGlVolume(nextVol);
              setWebGlMuted(nextVol === 0);
            }}
            aria-label="Volume do jogo"
            className="h-1.5 w-20 cursor-pointer accent-orange-500"
          />
        </div>

        <button
          type="button"
          onClick={handleCloseWebGl}
          title="Fechar o jogo e voltar para a galeria"
          className="rounded-lg border border-slate-700 px-3 py-1.5 font-semibold text-slate-200 hover:border-rose-500 hover:text-rose-300"
        >
          ✕ Fechar
        </button>
      </div>
    </div>
  );

  const playerBody = webGlPaused ? (
    <div
      className={`flex flex-col items-center justify-center gap-4 bg-black text-center ${
        isFullscreen ? "flex-1" : "aspect-video w-full"
      }`}
    >
      {detail.iconUrl && (
        <div className="relative h-16 w-16 overflow-hidden rounded-2xl border border-slate-800">
          <Image src={detail.iconUrl} alt="" fill unoptimized className="object-cover" />
        </div>
      )}
      <b className="font-display text-2xl font-extrabold text-white md:text-3xl">{detail.title}</b>
      <button
        type="button"
        onClick={handleTogglePause}
        disabled={launchingWebGl}
        aria-label="Continuar jogo"
        className="flex h-16 w-16 items-center justify-center rounded-full bg-orange-500 text-2xl text-slate-950 shadow-lg shadow-orange-500/30 transition hover:scale-105 hover:bg-orange-400 disabled:opacity-60"
      >
        {"▶︎"}
      </button>
      <p className="max-w-sm px-4 text-xs text-slate-400">
        O jogo foi descarregado para liberar memória. Continuar recarrega a partir do cache.
      </p>
    </div>
  ) : webGlUrl ? (
    <div className={isFullscreen ? "w-full flex-1 overflow-hidden bg-black" : "aspect-video w-full overflow-hidden bg-black"}>
      <iframe
        ref={webGlIframeRef}
        src={webGlUrl}
        title={`WebGL ${detail.title}`}
        onLoad={() => {
          syncWebGlAudio(webGlMuted, webGlVolume);
          void syncWebGlAuth();
        }}
        scrolling="no"
        className="block h-full w-full border-0 bg-black"
        allow="autoplay; fullscreen; gamepad"
      />
    </div>
  ) : launchingWebGl ? (
    <div className="flex aspect-video w-full items-center justify-center bg-black text-sm text-slate-400">
      Carregando {detail.title}…
    </div>
  ) : (
    <div className="flex aspect-video w-full flex-col items-center justify-center gap-3 p-6 text-center">
      <span className="rounded-full bg-rose-950/70 px-3 py-1 text-xs font-bold text-rose-300">
        Não foi possível carregar o jogo no navegador
      </span>
      <p className="max-w-md text-xs text-slate-300">
        {webGlError ||
          "Ative a aceleração gráfica do navegador ou jogue com desempenho máximo pelo Launcher Windows."}
      </p>
      <div className="flex flex-wrap justify-center gap-2.5 pt-2">
        <button
          type="button"
          onClick={() => void handleOpenWebGl()}
          className="rounded-xl bg-orange-500 px-4 py-2 text-xs font-extrabold text-slate-950"
        >
          Tentar de novo
        </button>
        <button
          type="button"
          onClick={handleCloseWebGl}
          className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-bold text-slate-300"
        >
          Voltar para a galeria
        </button>
      </div>
    </div>
  );

  const galleryView = (
    <div>
      <div className="relative aspect-video bg-[#070A11]">
        {currentSlide?.kind === "video" ? (
          currentSlide.embedUrl ? (
            <iframe
              key={currentSlide.embedUrl}
              src={currentSlide.embedUrl}
              title={`Trailer ${detail.title}`}
              className="absolute inset-0 h-full w-full border-0"
              allow="autoplay; encrypted-media; picture-in-picture; fullscreen"
            />
          ) : (
            <video
              key={currentSlide.src}
              src={currentSlide.src}
              poster={currentSlide.poster}
              controls
              playsInline
              className="absolute inset-0 h-full w-full bg-black object-contain"
            />
          )
        ) : (
          <Image
            src={currentSlide?.src || "/store/dash-and-crash.svg"}
            alt={detail.title}
            fill
            unoptimized
            className="object-cover"
          />
        )}
        {gallery.length > 1 && currentSlide?.kind === "image" && (
          <>
            <button
              type="button"
              aria-label="Imagem anterior"
              onClick={() => setActiveSlide((i) => (i - 1 + gallery.length) % gallery.length)}
              className="absolute left-3 top-1/2 flex h-9 w-9 -translate-y-1/2 items-center justify-center rounded-full bg-[#0A0E17]/75 text-white hover:bg-[#0A0E17]"
            >
              ‹
            </button>
            <button
              type="button"
              aria-label="Próxima imagem"
              onClick={() => setActiveSlide((i) => (i + 1) % gallery.length)}
              className="absolute right-3 top-1/2 flex h-9 w-9 -translate-y-1/2 items-center justify-center rounded-full bg-[#0A0E17]/75 text-white hover:bg-[#0A0E17]"
            >
              ›
            </button>
          </>
        )}
        <div className="pointer-events-none absolute bottom-3 left-3 rounded-lg bg-[#0A0E17]/85 px-3 py-1 text-[11px] font-semibold text-slate-200">
          {currentSlide?.kind === "video" ? "Trailer" : "Captura"} {activeSlide + 1} de {gallery.length}
        </div>
      </div>
      {gallery.length > 1 && (
        <div className="flex gap-2 overflow-x-auto border-t border-slate-800 bg-[#0D1321] p-3">
          {gallery.map((item, idx) => (
            <button
              key={`${item.kind}-${idx}`}
              type="button"
              onClick={() => setActiveSlide(idx)}
              aria-label={item.kind === "video" ? "Ver trailer" : `Ver captura ${idx + 1}`}
              className={`relative h-14 w-24 shrink-0 overflow-hidden rounded-lg border-2 ${
                activeSlide === idx ? "border-sky-400" : "border-slate-700 hover:border-slate-500"
              }`}
            >
              <Image
                src={item.kind === "video" ? item.poster : item.src}
                alt=""
                fill
                unoptimized
                className="object-cover"
              />
              {item.kind === "video" && (
                <span className="absolute inset-0 flex items-center justify-center bg-black/45 text-sm text-white">
                  {"▶︎"}
                </span>
              )}
            </button>
          ))}
        </div>
      )}
    </div>
  );

  return (
    <div className="space-y-8">
      {/* BREADCRUMB + AÇÕES SUPERIORES */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="text-xs text-slate-400">
          <Link href="/loja" className="hover:text-white">
            Loja
          </Link>{" "}
          &gt; <span>{detail.category}</span> &gt;{" "}
          <b className="text-slate-100">{detail.title}</b>
        </div>
        <div className="flex flex-wrap gap-2 text-xs font-bold">
          <button
            type="button"
            onClick={() => void toggleWishlist({ slug: detail.slug, title: detail.title }, isWishlisted)}
            className={`rounded-xl border px-3.5 py-2 ${
              isWishlisted
                ? "border-orange-500 bg-orange-500/20 text-orange-300"
                : "border-slate-700 bg-[#111827] text-slate-300"
            }`}
          >
            {isWishlisted ? "♥ Na Lista de Desejos" : "♡ Lista de Desejos"}
          </button>
          {detail.isOwned && user && (
            <button
              type="button"
              onClick={() => void handleToggleFavorite()}
              className={`rounded-xl border px-3.5 py-2 ${
                isFavorite
                  ? "border-amber-400 bg-amber-400/15 text-amber-300"
                  : "border-slate-700 bg-[#111827] text-slate-300"
              }`}
            >
              {isFavorite ? "★ Favorito" : "☆ Favoritar"}
            </button>
          )}
          <button
            type="button"
            onClick={() =>
              openModal({
                kind: "patch-notes",
                title: detail.title,
                version: detail.latestVersion ?? "v0.14",
                changelogJson: detail.changelogJson,
              })
            }
            className="rounded-xl border border-slate-700 bg-[#111827] px-3.5 py-2 text-slate-300 hover:border-sky-400"
          >
            Notas do Patch ({detail.latestVersion ?? "v0.14"})
          </button>
        </div>
      </div>

      {/* TOPO: GALERIA/PLAYER + COLUNA DE COMPRA. No modo teatro o player ocupa a largura toda. */}
      <div className={isTheater ? "space-y-6" : "grid gap-6 lg:grid-cols-[1.75fr_1fr]"}>
        <div
          ref={playerContainerRef}
          className={
            isFullscreen
              ? "flex h-screen w-screen flex-col overflow-hidden bg-black"
              : "self-start overflow-hidden rounded-2xl border border-slate-800 bg-[#111827]"
          }
        >
          {isWebGlActive ? (
            <div className={isFullscreen ? "flex h-full w-full flex-col" : "flex flex-col"}>
              {playerControls}
              {playerBody}
            </div>
          ) : (
            galleryView
          )}
        </div>

        <aside className={isTheater ? "grid gap-5 lg:grid-cols-2" : "space-y-5"}>
          <div className="space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
            <div>
              <span className="text-[10px] font-extrabold uppercase tracking-wider text-sky-400">
                {detail.category}
              </span>
              <h1 className="mt-1 font-display text-2xl font-extrabold text-white">{detail.title}</h1>
              {detail.tagline && (
                <p className="mt-1.5 text-xs leading-relaxed text-slate-400">{detail.tagline}</p>
              )}
              {reviewSummary && (
                <a href="#avaliacoes" className="mt-2 inline-flex items-center gap-1.5 text-xs hover:underline">
                  <span className="text-slate-500">Avaliações:</span>
                  <b className={summaryTone(reviewSummary)}>{reviewSummary.label}</b>
                  {reviewSummary.totalReviews > 0 && (
                    <span className="text-slate-500">({reviewSummary.totalReviews})</span>
                  )}
                </a>
              )}
            </div>

            {/* BLOCO DE COMPRA / BIBLIOTECA */}
            <div className="rounded-xl border border-slate-800 bg-[#162033] p-4">
              {detail.isOwned ? (
                <div className="space-y-3">
                  <span className="inline-block rounded-full bg-emerald-950 px-3 py-1 text-xs font-extrabold text-emerald-300">
                    ✓ Na sua Biblioteca
                  </span>
                  {detail.supportsWebGl && !isWebGlActive && (
                    <button
                      type="button"
                      disabled={launchingWebGl}
                      onClick={() => void handleOpenWebGl()}
                      className="w-full rounded-xl bg-orange-500 py-3 text-sm font-extrabold text-slate-950 shadow-lg shadow-orange-500/20 hover:bg-orange-400 disabled:opacity-60"
                    >
                      {launchingWebGl ? "Carregando…" : "▶︎ Jogar no navegador"}
                    </button>
                  )}
                  {detail.supportsWindows && (
                    <div className="space-y-2.5">
                      <button
                        type="button"
                        onClick={handlePlayInLauncher}
                        className="w-full rounded-xl border border-slate-700 bg-[#111827] py-2.5 text-xs font-bold text-slate-100 hover:border-sky-400"
                      >
                        Jogar no PC (abrir Launcher)
                      </button>
                      {launcherFallbackVisible && (
                        <div className="space-y-2 rounded-xl border border-amber-500/40 bg-[#0D1321] p-3 text-[11px] text-slate-300">
                          <p className="font-semibold text-amber-300">
                            O Launcher não respondeu automaticamente?
                          </p>
                          <p>
                            Se você ainda não tem o ON FIRE Launcher instalado, baixe agora ou use o
                            download direto:
                          </p>
                          <div className="flex flex-wrap gap-2 pt-1">
                            <Link
                              href="/launcher"
                              className="rounded-lg bg-orange-500 px-3 py-1.5 font-extrabold text-slate-950 hover:bg-orange-400"
                            >
                              Baixar ON FIRE Launcher
                            </Link>
                            <button
                              type="button"
                              disabled={downloadingPc}
                              onClick={() => void handleDownloadWindows()}
                              className="rounded-lg border border-slate-700 px-3 py-1.5 font-bold text-slate-200 hover:border-sky-400"
                            >
                              {downloadingPc ? "Gerando link…" : "Download direto (.zip)"}
                            </button>
                          </div>
                        </div>
                      )}
                    </div>
                  )}
                </div>
              ) : (
                <div className="space-y-3">
                  <div className="flex items-baseline justify-between gap-3">
                    <span className="text-xs text-slate-400">Preço</span>
                    <div className="flex items-baseline gap-2">
                      {detail.discountPercent > 0 && !isFreeGame && (
                        <>
                          <span className="rounded bg-emerald-500/15 px-1.5 py-0.5 text-[11px] font-extrabold text-emerald-300">
                            -{detail.discountPercent}%
                          </span>
                          <span className="font-mono-num text-xs text-slate-500 line-through">
                            {formatPriceCents(detail.priceCents)}
                          </span>
                        </>
                      )}
                      <b className="font-mono-num text-xl text-white">
                        {isFreeGame ? "Grátis" : formatPriceCents(detail.priceCents, detail.discountPercent)}
                      </b>
                    </div>
                  </div>
                  {isFreeGame ? (
                    <button
                      type="button"
                      disabled={acquiringFree || !user}
                      onClick={() => void handleAcquireFreeGame()}
                      className="w-full rounded-xl bg-orange-500 py-3 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-60"
                    >
                      {!user ? "Entre para adquirir" : acquiringFree ? "Liberando jogo…" : "Adquirir grátis"}
                    </button>
                  ) : (
                    <>
                      <button
                        type="button"
                        onClick={handleAddToCart}
                        className="w-full rounded-xl bg-orange-500 py-3 text-sm font-extrabold text-slate-950 shadow-lg shadow-orange-500/20 hover:bg-orange-400"
                      >
                        Comprar
                      </button>
                      <p className="text-center text-[11px] text-slate-400">
                        Pix, saldo em moedas{detail.supportsWebGl ? " · Jogue no navegador logo após a compra" : ""}
                      </p>
                    </>
                  )}
                  {detail.supportsWebGl && (
                    <p className="flex items-center gap-1.5 text-[11px] text-slate-500">
                      <span aria-hidden>🔒</span> Jogar no navegador libera após adquirir.
                    </p>
                  )}
                </div>
              )}
            </div>
          </div>

          {/* JOGANDO AGORA (aparece com o player aberto) */}
          {isWebGlActive && (
            <div className="space-y-3 rounded-2xl border border-emerald-500/30 bg-[#111827] p-5">
              <span className="text-[10px] font-extrabold uppercase tracking-wider text-emerald-400">
                {webGlPaused ? "Sessão pausada" : "● Jogando agora no navegador"}
              </span>
              <p className="text-xs text-slate-300">
                {webGlPaused
                  ? "O jogo foi descarregado. Use ▶ para continuar de onde o servidor guardou seu progresso."
                  : "Use Teatro para ampliar ou Tela cheia para imersão. Pausar descarrega o jogo e libera memória."}
              </p>
              {user && (
                <div className="border-t border-slate-800 pt-3">
                  <div className="flex items-center justify-between">
                    <b className="text-xs text-slate-200">Amigos online</b>
                    <button
                      type="button"
                      onClick={() => setActiveDrawer("friends")}
                      className="text-[11px] font-semibold text-sky-400 hover:text-sky-300"
                    >
                      Ver todos
                    </button>
                  </div>
                  {onlineFriends.length === 0 ? (
                    <p className="mt-2 text-[11px] text-slate-500">Nenhum amigo online agora.</p>
                  ) : (
                    <ul className="mt-2 space-y-1.5">
                      {onlineFriends.slice(0, 4).map((f) => (
                        <li key={f.userId} className="flex items-center gap-2 text-xs text-slate-300">
                          <span className="h-2 w-2 rounded-full bg-emerald-400" aria-hidden />
                          {f.playerName}
                        </li>
                      ))}
                    </ul>
                  )}
                </div>
              )}
            </div>
          )}

          {/* CARD DA PRODUTORA */}
          {detail.studio && !isWebGlActive && (
            <Link
              href={`/produtoras/${encodeURIComponent(detail.studio.slug)}`}
              className="block rounded-2xl border border-slate-800 bg-[#111827] p-5 transition hover:border-sky-400/60"
            >
              <span className="text-[10px] font-bold uppercase tracking-wider text-sky-400">
                DESENVOLVIDO POR
              </span>
              <div className="mt-2 flex items-center justify-between gap-3">
                <div>
                  <b className="font-display text-lg text-white">
                    {detail.studio.name} {detail.studio.isVerified ? "✓" : ""}
                  </b>
                  <p className="text-xs text-slate-400">Ver página e catálogo do estúdio</p>
                </div>
                <span className="text-sky-400">→</span>
              </div>
            </Link>
          )}
        </aside>
      </div>

      {/* NAVEGAÇÃO POR ÂNCORAS */}
      <nav
        aria-label="Seções do jogo"
        className="sticky top-[72px] z-20 -mx-1 flex gap-1 overflow-x-auto rounded-xl border border-slate-800 bg-[#0D1321]/95 p-1 text-xs font-semibold backdrop-blur"
      >
        {[
          ["#sobre", "Sobre"],
          ["#onde-jogar", "Onde jogar"],
          ["#requisitos", "Requisitos"],
          ["#avaliacoes", "Avaliações"],
          ["#comentarios", "Comentários"],
          ...(similarGames.length > 0 ? [["#mais-como-este", "Mais como este"]] : []),
        ].map(([href, label]) => (
          <a
            key={href}
            href={href}
            className="shrink-0 rounded-lg px-3.5 py-2 text-slate-300 transition hover:bg-slate-800 hover:text-white"
          >
            {label}
          </a>
        ))}
      </nav>

      {/* PARTE DE BAIXO: BIO + INFO */}
      <div className="grid gap-6 lg:grid-cols-[1.75fr_1fr]">
        <div className="space-y-6">
          <section id="sobre" className="scroll-mt-32 space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-6">
            <h2 className="font-display text-xl font-extrabold text-white">Sobre este jogo</h2>
            {aboutParagraphs.length === 0 ? (
              <p className="text-sm text-slate-400">A produtora ainda não publicou a descrição.</p>
            ) : (
              aboutParagraphs.map((paragraph, idx) => (
                <div key={idx} className="space-y-4">
                  <p className="whitespace-pre-line text-sm leading-relaxed text-slate-300">{paragraph}</p>
                  {bioImages[idx] && (
                    <div className="relative aspect-[16/7] overflow-hidden rounded-xl border border-slate-800">
                      <Image src={bioImages[idx].src} alt="" fill unoptimized className="object-cover" />
                    </div>
                  )}
                </div>
              ))
            )}
          </section>

          <section id="onde-jogar" className="scroll-mt-32 space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-6">
            <h2 className="font-display text-xl font-extrabold text-white">Onde jogar</h2>
            <div className="grid gap-3 sm:grid-cols-3">
              {[
                {
                  label: "Navegador",
                  hint: "Sem instalar, direto nesta página",
                  available: detail.supportsWebGl,
                },
                {
                  label: "Windows",
                  hint: "Pelo ON FIRE Launcher, desempenho máximo",
                  available: detail.supportsWindows,
                },
                {
                  label: "Mobile",
                  hint: "Android e iOS",
                  available: detail.supportsMobile,
                },
              ].map((p) => (
                <div
                  key={p.label}
                  className={`rounded-xl border p-4 ${
                    p.available ? "border-slate-700 bg-[#162033]" : "border-slate-800 bg-[#0D1321] opacity-60"
                  }`}
                >
                  <div className="flex items-center justify-between">
                    <b className="text-sm text-white">{p.label}</b>
                    <span
                      className={`text-[10px] font-extrabold uppercase ${
                        p.available ? "text-emerald-400" : "text-slate-500"
                      }`}
                    >
                      {p.available ? "Disponível" : "Em breve"}
                    </span>
                  </div>
                  <p className="mt-1.5 text-[11px] text-slate-400">{p.hint}</p>
                </div>
              ))}
            </div>
          </section>

          <section id="requisitos" className="scroll-mt-32 space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-6">
            <h2 className="font-display text-xl font-extrabold text-white">Requisitos do Sistema</h2>
            <div className="grid gap-4 md:grid-cols-2">
              <div className="space-y-1.5 rounded-xl border border-slate-800 bg-[#162033] p-4 text-xs">
                <b className="text-sky-400">MÍNIMOS</b>
                <p className="text-slate-300">Sistema: {minReq.os ?? "Windows 10 / WebGL2"}</p>
                <p className="text-slate-300">Processador: {minReq.cpu ?? "Dual Core 2.4 GHz"}</p>
                <p className="text-slate-300">Memória: {minReq.ram ?? "4 GB RAM"}</p>
                <p className="text-slate-300">Vídeo: {minReq.gpu ?? "WebGL2 / DX11"}</p>
                <p className="text-slate-300">Armazenamento: {minReq.storage ?? "2 GB"}</p>
              </div>
              <div className="space-y-1.5 rounded-xl border border-slate-800 bg-[#162033] p-4 text-xs">
                <b className="text-orange-400">RECOMENDADOS</b>
                <p className="text-slate-300">Sistema: {recReq.os ?? "Windows 11 / Chrome atual"}</p>
                <p className="text-slate-300">Processador: {recReq.cpu ?? "Quad Core 3.2 GHz"}</p>
                <p className="text-slate-300">Memória: {recReq.ram ?? "8 GB RAM"}</p>
                <p className="text-slate-300">Vídeo: {recReq.gpu ?? "GTX 1060 ou superior"}</p>
                <p className="text-slate-300">Armazenamento: {recReq.storage ?? "4 GB SSD"}</p>
              </div>
            </div>
          </section>

          <GameReviewsSection slug={detail.slug} onSummary={setReviewSummary} />
          <GameCommentsSection slug={detail.slug} />
        </div>

        <aside className="space-y-5 self-start lg:sticky lg:top-32">
          <div className="space-y-3 rounded-2xl border border-slate-800 bg-[#111827] p-5 text-xs">
            <b className="font-display text-sm text-white">Informações</b>
            <dl className="space-y-2">
              {[
                ["Produtora", detail.studio?.name ?? "—"],
                ["Gênero", detail.category],
                ["Lançamento", formatReleaseDate(detail.releaseDateUtc)],
                ["Versão", detail.latestVersion ?? "—"],
                [
                  "Plataformas",
                  [
                    detail.supportsWebGl && "Navegador",
                    detail.supportsWindows && "Windows",
                    detail.supportsMobile && "Mobile",
                  ]
                    .filter(Boolean)
                    .join(" · ") || "—",
                ],
              ].map(([label, value]) => (
                <div key={label} className="flex justify-between gap-3 border-b border-slate-800/70 pb-2 last:border-0">
                  <dt className="text-slate-400">{label}</dt>
                  <dd className="text-right font-semibold text-slate-200">{value}</dd>
                </div>
              ))}
            </dl>
          </div>
          {detail.studio && isWebGlActive && (
            <Link
              href={`/produtoras/${encodeURIComponent(detail.studio.slug)}`}
              className="block rounded-2xl border border-slate-800 bg-[#111827] p-5 text-xs transition hover:border-sky-400/60"
            >
              <span className="font-bold uppercase tracking-wider text-sky-400">Desenvolvido por</span>
              <b className="mt-1 block font-display text-base text-white">
                {detail.studio.name} {detail.studio.isVerified ? "✓" : ""}
              </b>
            </Link>
          )}
        </aside>
      </div>

      {similarGames.length > 0 && (
        <section id="mais-como-este" className="scroll-mt-32 space-y-4">
          <h2 className="font-display text-xl font-extrabold text-white">Mais como este</h2>
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            {similarGames.map((game) => (
              <GameCard key={game.slug} game={game} />
            ))}
          </div>
        </section>
      )}
    </div>
  );
}
