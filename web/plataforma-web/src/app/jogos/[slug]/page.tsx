"use client";

import Image from "next/image";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { GameCommentsSection, GameReviewsSection, summaryTone } from "@/components/game-community";
import { usePlatform } from "@/components/platform-provider";
import { tryOpenGameInLauncher } from "@/lib/launcher-protocol";
import { apiFetch, resolveAvatarPath } from "@/lib/platform-api";
import type {
  GameAchievementGroup,
  GameReviewSummary,
  StoreGameCard,
  StoreGameDetail,
  StorePageContent,
} from "@/lib/platform-types";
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

/** Teatro: o canvas 16:9 usa a altura da janela menos header fixo (~80px), controles e dicas (~110px). */
const THEATER_MAX_WIDTH = "calc((100dvh - 190px) * 16 / 9)";

const SECTION_TABS = [
  ["sobre", "Sobre o jogo"],
  ["avaliacoes", "Avaliações"],
  ["comunidade", "Comunidade"],
  ["conquistas", "Conquistas"],
  ["requisitos", "Requisitos"],
] as const;

type SectionId = (typeof SECTION_TABS)[number][0];

function parseStorePage(json: string | null | undefined): StorePageContent {
  if (!json) return {};
  try {
    const parsed = JSON.parse(json) as StorePageContent | null;
    return parsed && typeof parsed === "object" ? parsed : {};
  } catch {
    return {};
  }
}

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

// Os jogos WebGL são feitos para paisagem; em tela cheia no celular travamos a orientação
// (Android/Chrome aceita; o iOS ignora e o próprio jogo mostra o aviso "gire o celular").
type LockableOrientation = ScreenOrientation & { lock?: (o: string) => Promise<void> };

async function lockLandscape() {
  if (typeof window === "undefined" || !window.matchMedia("(pointer: coarse)").matches) return;
  const orientation = screen.orientation as LockableOrientation | undefined;
  try {
    await orientation?.lock?.("landscape");
  } catch {
    // Navegador sem suporte: o aviso dentro do jogo cobre esse caso.
  }
}

function unlockOrientation() {
  try {
    screen.orientation?.unlock?.();
  } catch {
    // ignore
  }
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
    openChatWithFriend,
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
  const [achievementGroup, setAchievementGroup] = useState<GameAchievementGroup | null>(null);
  const [activeSection, setActiveSection] = useState<SectionId>("sobre");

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
      const active = document.fullscreenElement === playerContainerRef.current;
      setIsFullscreen(active);
      if (!active) unlockOrientation();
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

  useEffect(() => {
    if (!user) return;
    let active = true;
    void apiFetch<GameAchievementGroup[]>("/api/platform/game-achievements")
      .then((groups) => {
        if (active) setAchievementGroup(groups.find((g) => g.slug === slug) ?? null);
      })
      .catch(() => {
        // O card de conquistas mostra o estado vazio.
      });
    return () => {
      active = false;
    };
  }, [slug, user]);

  // Aba ativa acompanha a rolagem (a barra de abas é sticky).
  useEffect(() => {
    function onScroll() {
      let current: SectionId = "sobre";
      for (const [id] of SECTION_TABS) {
        const el = document.getElementById(id);
        if (el && el.getBoundingClientRect().top < 180) current = id;
      }
      setActiveSection((prev) => (prev === current ? prev : current));
    }
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => window.removeEventListener("scroll", onScroll);
  }, []);

  // Teatro: rola a página até o player (logo abaixo do header fixo) para o jogo caber inteiro na tela.
  useEffect(() => {
    if (!isWebGlActive || viewMode !== "theater" || isFullscreen) return;
    const frame = requestAnimationFrame(() =>
      playerContainerRef.current?.scrollIntoView({ behavior: "smooth", block: "start" }),
    );
    return () => cancelAnimationFrame(frame);
  }, [isWebGlActive, viewMode, isFullscreen]);

  // Atalhos do player: T = teatro, F = tela cheia (fora de campos de texto).
  useEffect(() => {
    if (!isWebGlActive) return;
    function onKey(event: KeyboardEvent) {
      const target = event.target as HTMLElement | null;
      if (target && (target.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName))) return;
      if (event.ctrlKey || event.metaKey || event.altKey) return;
      const key = event.key.toLowerCase();
      if (key === "t") {
        setViewMode((v) => (v === "theater" ? "normal" : "theater"));
      } else if (key === "f") {
        const el = playerContainerRef.current;
        if (!el) return;
        if (document.fullscreenElement === el) void document.exitFullscreen().catch(() => {});
        else void el.requestFullscreen().catch(() => {});
      }
    }
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [isWebGlActive]);

  const storePage = useMemo(() => parseStorePage(detail?.storePageJson), [detail?.storePageJson]);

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
    return [...sameCategory, ...rest].slice(0, 5);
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
    .slice(1, 4);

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
      await lockLandscape();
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


  async function handleShare() {
    if (!detail) return;
    const url = window.location.href;
    try {
      if (navigator.share) {
        await navigator.share({ title: detail.title, url });
        return;
      }
      await navigator.clipboard.writeText(url);
      pushToast({ title: "Link copiado", body: "Cole para compartilhar a página do jogo.", tone: "success" });
    } catch {
      // Compartilhamento cancelado.
    }
  }

  const activeMode: ViewMode | "fullscreen" = isFullscreen ? "fullscreen" : viewMode;
  const tags = storePage.tags?.length ? storePage.tags : [detail.category];
  const headline = storePage.headline || detail.tagline || detail.title;
  const capsuleImage = detail.bannerUrl || detail.iconUrl || gallery.find((g) => g.kind === "image")?.src || null;
  const mediaBanner = storePage.mediaUrl || bioImages[0]?.src || capsuleImage;
  const bottomImages = bioImages.slice(storePage.mediaUrl ? 0 : 1, (storePage.mediaUrl ? 0 : 1) + 2);
  const achievementsDone = achievementGroup?.unlockedCount ?? 0;
  const achievementsTotal = achievementGroup?.totalCount ?? 0;
  const badgeLabel = detail.isOwned
    ? "✓ Na sua Biblioteca"
    : detail.discountPercent > 0 && !isFreeGame
      ? `-${detail.discountPercent}% Promoção`
      : storePage.badge || null;
  const platformsLine = [
    detail.supportsWebGl && "Navegador",
    detail.supportsWindows && "Windows",
    detail.supportsMobile && "Mobile",
  ]
    .filter(Boolean)
    .join(" · ");

  const tabLabel = (id: SectionId, label: string) => {
    if (id === "avaliacoes" && reviewSummary?.totalReviews) return `${label} (${reviewSummary.totalReviews})`;
    if (id === "conquistas" && achievementsTotal > 0) return `${label} ${achievementsDone}/${achievementsTotal}`;
    return label;
  };

  const statusText = launchingWebGl
    ? "Carregando…"
    : webGlPaused
      ? "❚❚ Pausado"
      : webGlUrl
        ? "● Jogando"
        : "Erro ao carregar";

  const playerControls = (
    <div
      className={`flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-xs ${
        isFullscreen ? "border-t border-slate-800 bg-[#0D1321]" : "rounded-xl border border-slate-800 bg-[#111827]"
      }`}
    >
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
        <span
          className={`font-semibold ${
            webGlPaused ? "text-amber-300" : webGlUrl ? "text-emerald-400" : "text-slate-400"
          }`}
        >
          {statusText}
          <span className="ml-1.5 hidden font-normal text-slate-500 sm:inline">· {detail.title}</span>
        </span>
      </div>

      <div className="flex flex-wrap items-center gap-2">
        <div
          role="group"
          aria-label="Modo de exibição"
          className="flex overflow-hidden rounded-lg border border-slate-800 bg-[#0D1321] p-0.5"
        >
          {(
            [
              ["normal", "▭ Normal", ""],
              ["theater", "⬚ Teatro", "T"],
              ["fullscreen", "⛶ Tela cheia", "F"],
            ] as const
          ).map(([mode, label, key]) => (
            <button
              key={mode}
              type="button"
              onClick={() => void handleViewMode(mode)}
              aria-pressed={activeMode === mode}
              title={key ? `${label.slice(2)} (${key})` : undefined}
              className={`rounded-md px-3 py-1.5 font-semibold transition ${
                mode === "theater" ? "hidden lg:block" : ""
              } ${activeMode === mode ? "bg-[#1f2937] text-white" : "text-slate-400 hover:text-slate-200"}`}
            >
              {label}
              {key && <span className="ml-1.5 font-mono-num text-[10px] text-slate-500">{key}</span>}
            </button>
          ))}
        </div>

        <div className="flex items-center gap-2 rounded-lg border border-slate-800 bg-[#0D1321] px-2.5 py-1">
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
            className="h-1.5 w-16 cursor-pointer accent-orange-500"
          />
        </div>

        <button
          type="button"
          onClick={handleCloseWebGl}
          title="Fechar o jogo e voltar para a galeria"
          className="rounded-lg bg-[#1f2937] px-3 py-1.5 font-semibold text-slate-200 hover:bg-rose-500/20 hover:text-rose-300"
        >
          ✕ Fechar
        </button>
      </div>
    </div>
  );

  const mediaFrame = isFullscreen
    ? "w-full flex-1 overflow-hidden bg-black"
    : "aspect-video w-full overflow-hidden rounded-xl border border-sky-400/70 bg-black";

  const playerBody = webGlPaused ? (
    <div
      className={`flex flex-col items-center justify-center gap-3 bg-gradient-to-r from-[#04131b] via-[#0a0e17] to-[#05070c] text-center ${
        isFullscreen ? "flex-1" : "aspect-video w-full rounded-xl border border-slate-800"
      }`}
    >
      <b className="font-display text-4xl font-extrabold text-white md:text-5xl">{detail.title}</b>
      <span className="text-sm text-slate-400">❚❚ Jogo pausado</span>
      <button
        type="button"
        onClick={handleTogglePause}
        disabled={launchingWebGl}
        aria-label="Continuar jogo"
        className="my-2 flex h-20 w-20 items-center justify-center rounded-full bg-orange-500 text-3xl text-slate-950 shadow-lg shadow-orange-500/30 transition hover:scale-105 hover:bg-orange-400 disabled:opacity-60"
      >
        {"▶︎"}
      </button>
      <p className="max-w-md px-4 text-xs text-slate-500">
        Continuar recarrega o jogo do cache (~2 s). Em partidas online, você volta para a sala se ela ainda existir.
      </p>
    </div>
  ) : webGlUrl ? (
    <div className={mediaFrame}>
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
    <div className={`flex items-center justify-center text-sm text-slate-400 ${mediaFrame}`}>
      Carregando {detail.title}…
    </div>
  ) : (
    <div className={`flex flex-col items-center justify-center gap-3 p-6 text-center ${mediaFrame}`}>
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

  const stepSlide = (delta: number) =>
    setActiveSlide((i) => (i + delta + gallery.length) % gallery.length);

  const galleryView = (
    <div className="space-y-3">
      <div className="relative aspect-video overflow-hidden rounded-xl border border-slate-800 bg-[#070A11]">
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
        {currentSlide?.kind === "image" && (
          <div className="pointer-events-none absolute bottom-3 left-3 rounded-md bg-[#0A0E17]/85 px-2.5 py-1 font-mono-num text-[11px] text-slate-300">
            {activeSlide + 1} / {gallery.length}
          </div>
        )}
      </div>

      {gallery.length > 1 && (
        <div className="flex items-center gap-2">
          <button
            type="button"
            aria-label="Mídia anterior"
            onClick={() => stepSlide(-1)}
            className="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg border border-slate-800 bg-[#111827] text-slate-300 hover:border-sky-400"
          >
            ‹
          </button>
          <div className="flex flex-1 gap-2 overflow-x-auto">
            {gallery.map((item, idx) => (
              <button
                key={`${item.kind}-${idx}`}
                type="button"
                onClick={() => setActiveSlide(idx)}
                aria-label={item.kind === "video" ? "Ver trailer" : `Ver captura ${idx + 1}`}
                className={`relative aspect-video w-28 shrink-0 overflow-hidden rounded-lg border-2 ${
                  activeSlide === idx ? "border-sky-400" : "border-transparent opacity-80 hover:opacity-100"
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
                  <span className="absolute inset-0 flex items-center justify-center bg-black/40">
                    <span className="flex h-7 w-7 items-center justify-center rounded-full bg-black/80 text-xs text-white">
                      {"▶︎"}
                    </span>
                  </span>
                )}
              </button>
            ))}
          </div>
          <button
            type="button"
            aria-label="Próxima mídia"
            onClick={() => stepSlide(1)}
            className="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg border border-slate-800 bg-[#111827] text-slate-300 hover:border-sky-400"
          >
            ›
          </button>
        </div>
      )}

      {detail.supportsWebGl && (
        <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-orange-500/50 bg-orange-500/[0.06] px-4 py-2.5">
          <span className="text-xs text-slate-200">
            <span className="mr-2 text-orange-400">⚡</span>
            {canLaunchWebGl
              ? "Jogue agora mesmo aqui: o jogo abre no lugar da galeria em ~3 s, sem instalar."
              : isFreeGame
                ? "Grátis e direto no navegador: adquira e jogue aqui mesmo, sem instalar."
                : "Roda direto no navegador: depois de adquirir, o jogo abre aqui mesmo, sem instalar."}
          </span>
          {canLaunchWebGl ? (
            <button
              type="button"
              disabled={launchingWebGl}
              onClick={() => void handleOpenWebGl()}
              className="rounded-lg bg-orange-500 px-3.5 py-1.5 text-xs font-bold text-slate-950 hover:bg-orange-400 disabled:opacity-60"
            >
              {launchingWebGl ? "Carregando…" : "▶ Jogar no navegador"}
            </button>
          ) : isFreeGame ? (
            <button
              type="button"
              disabled={acquiringFree || !user}
              onClick={() => void handleAcquireFreeGame()}
              className="rounded-lg bg-orange-500 px-3.5 py-1.5 text-xs font-bold text-slate-950 hover:bg-orange-400 disabled:opacity-60"
            >
              {!user ? "Entre para jogar" : acquiringFree ? "Liberando…" : "Adquirir grátis"}
            </button>
          ) : (
            <button
              type="button"
              onClick={handleAddToCart}
              className="rounded-lg bg-orange-500 px-3.5 py-1.5 text-xs font-bold text-slate-950 hover:bg-orange-400"
            >
              Comprar · {formatPriceCents(detail.priceCents, detail.discountPercent)}
            </button>
          )}
        </div>
      )}
    </div>
  );

  const purchaseBox = (
    <div className="space-y-3 rounded-xl border border-slate-800 bg-[#111827] p-4">
      <div className="flex items-center justify-between gap-3">
        {badgeLabel ? (
          <span
            className={`rounded-full border px-2.5 py-0.5 text-[11px] font-bold ${
              detail.isOwned
                ? "border-emerald-500/50 bg-emerald-500/10 text-emerald-300"
                : detail.discountPercent > 0 && !isFreeGame
                  ? "border-emerald-500/50 bg-emerald-500/10 text-emerald-300"
                  : "border-orange-500/50 bg-orange-500/10 text-orange-300"
            }`}
          >
            {badgeLabel}
          </span>
        ) : (
          <span />
        )}
        <div className="flex items-baseline gap-2">
          {detail.discountPercent > 0 && !isFreeGame && !detail.isOwned && (
            <span className="font-mono-num text-xs text-slate-500 line-through">
              {formatPriceCents(detail.priceCents)}
            </span>
          )}
          <b className="font-mono-num text-sm text-white">
            {isFreeGame ? "Grátis" : formatPriceCents(detail.priceCents, detail.discountPercent)}
          </b>
        </div>
      </div>

      {detail.isOwned ? (
        <>
          {detail.supportsWebGl &&
            (isWebGlActive ? (
              <p className={`text-sm font-semibold ${webGlPaused ? "text-amber-300" : "text-emerald-400"}`}>
                {webGlPaused ? "❚❚ Pausado no navegador" : "● Jogando agora no navegador"}
              </p>
            ) : (
              <button
                type="button"
                disabled={launchingWebGl}
                onClick={() => void handleOpenWebGl()}
                className="w-full rounded-lg bg-orange-500 py-2.5 text-sm font-bold text-slate-950 shadow-lg shadow-orange-500/20 hover:bg-orange-400 disabled:opacity-60"
              >
                {launchingWebGl ? "Carregando…" : "▶ Jogar no navegador"}
              </button>
            ))}
          {detail.supportsWindows && (
            <button
              type="button"
              onClick={handlePlayInLauncher}
              className="w-full rounded-lg bg-sky-400 py-2.5 text-sm font-bold text-slate-950 hover:bg-sky-300"
            >
              ⬇ Instalar no PC (Launcher)
            </button>
          )}
          {launcherFallbackVisible && (
            <div className="space-y-2 rounded-lg border border-amber-500/40 bg-[#0D1321] p-3 text-[11px] text-slate-300">
              <p className="font-semibold text-amber-300">O Launcher não respondeu automaticamente?</p>
              <p>Se você ainda não tem o ON FIRE Launcher instalado, baixe agora ou use o download direto:</p>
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
        </>
      ) : isFreeGame ? (
        <button
          type="button"
          disabled={acquiringFree || !user}
          onClick={() => void handleAcquireFreeGame()}
          className="w-full rounded-lg bg-orange-500 py-2.5 text-sm font-bold text-slate-950 hover:bg-orange-400 disabled:opacity-60"
        >
          {!user ? "Entre para adquirir" : acquiringFree ? "Liberando jogo…" : "Adquirir grátis"}
        </button>
      ) : (
        <>
          <button
            type="button"
            onClick={handleAddToCart}
            className="w-full rounded-lg bg-orange-500 py-2.5 text-sm font-bold text-slate-950 shadow-lg shadow-orange-500/20 hover:bg-orange-400"
          >
            Comprar
          </button>
          <p className="text-center text-[11px] text-slate-500">
            Pix ou saldo da carteira{detail.supportsWebGl ? " · jogue no navegador logo após a compra" : ""}
          </p>
        </>
      )}
    </div>
  );

  const infoRows: [string, string][] = [
    ["Classificação", storePage.ageRating || "A definir"],
    ["Idiomas", storePage.languages || "Português"],
    ["Jogadores", storePage.players || "—"],
    ["Atualizado", detail.latestVersion ? `${detail.latestVersion}` : "—"],
  ];

  return (
    <div className="space-y-8">
      {/* CABEÇALHO: BREADCRUMB + TÍTULO + AÇÕES */}
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <div className="text-[11px] text-slate-500">
            <Link href="/loja" className="hover:text-white">
              Loja
            </Link>{" "}
            › {detail.category} › <span className="text-slate-400">{detail.title}</span>
          </div>
          <h1 className="mt-1 font-display text-4xl font-extrabold text-white">{detail.title}</h1>
        </div>
        <div className="flex flex-wrap gap-2 text-xs font-semibold">
          <button
            type="button"
            onClick={() => void toggleWishlist({ slug: detail.slug, title: detail.title }, isWishlisted)}
            className={`rounded-lg border px-3 py-2 ${
              isWishlisted
                ? "border-orange-500 bg-orange-500/15 text-orange-300"
                : "border-slate-700 bg-[#111827] text-slate-300 hover:border-slate-500"
            }`}
          >
            {isWishlisted ? "♥ Na lista de desejos" : "♡ Lista de desejos"}
          </button>
          {detail.isOwned && user && (
            <button
              type="button"
              onClick={() => void handleToggleFavorite()}
              className={`rounded-lg border px-3 py-2 ${
                isFavorite
                  ? "border-amber-400 bg-amber-400/15 text-amber-300"
                  : "border-slate-700 bg-[#111827] text-slate-300 hover:border-slate-500"
              }`}
            >
              {isFavorite ? "★ Favorito" : "☆ Favoritar"}
            </button>
          )}
          <button
            type="button"
            onClick={() => void handleShare()}
            className="rounded-lg border border-slate-700 bg-[#111827] px-3 py-2 text-slate-300 hover:border-slate-500"
          >
            ↗ Compartilhar
          </button>
        </div>
      </div>

      {/* TOPO: GALERIA/PLAYER + COLUNA DO JOGO. No modo teatro o player ocupa a largura toda. */}
      <div className={isTheater ? "space-y-6" : "grid gap-6 lg:grid-cols-[minmax(0,1fr)_390px]"}>
        <div
          className={`min-w-0 space-y-2 ${isTheater ? "mx-auto w-full" : ""}`}
          style={isTheater ? { maxWidth: THEATER_MAX_WIDTH } : undefined}
        >
          <div
            ref={playerContainerRef}
            className={
              isFullscreen ? "flex h-screen w-screen flex-col overflow-hidden bg-black" : "scroll-mt-20 space-y-2"
            }
          >
            {isWebGlActive ? (
              <>
                {playerBody}
                {playerControls}
              </>
            ) : (
              galleryView
            )}
          </div>
          {isWebGlActive && !isFullscreen && (
            <p className="flex flex-wrap gap-x-4 gap-y-1 px-1 text-[11px] text-slate-500">
              <span>🖱️ Clique no jogo para capturar o teclado · Esc solta o cursor</span>
              <span>☁️ Seu progresso e conquistas ficam salvos na sua conta</span>
              {detail.supportsWindows && <span>🖥️ Mais desempenho? Jogue pelo Launcher</span>}
            </p>
          )}
        </div>

        <aside className={isTheater ? "grid gap-5 lg:grid-cols-2" : "space-y-4"}>
          <div className="space-y-3">
            <div className="relative aspect-[390/180] overflow-hidden rounded-xl border border-slate-800 bg-gradient-to-br from-sky-600 to-indigo-600">
              {capsuleImage && <Image src={capsuleImage} alt="" fill unoptimized className="object-cover" />}
              <div className="absolute inset-0 bg-gradient-to-t from-[#0a0e17]/90 via-transparent to-transparent" />
              {storePage.badge && !detail.isOwned && (
                <span className="absolute right-3 top-3 rounded-full bg-orange-500 px-2.5 py-0.5 text-[10px] font-extrabold uppercase tracking-wider text-slate-950">
                  {storePage.badge}
                </span>
              )}
              <b className="absolute bottom-3 left-4 font-display text-2xl font-extrabold text-white drop-shadow">
                {detail.title}
              </b>
            </div>
            {detail.tagline && <p className="text-xs leading-relaxed text-slate-400">{detail.tagline}</p>}
            <dl className="grid grid-cols-[96px_1fr] gap-x-3 gap-y-1.5 text-[11px]">
              <dt className="font-semibold uppercase tracking-wider text-slate-500">Avaliações</dt>
              <dd>
                <a href="#avaliacoes" className={`hover:underline ${summaryTone(reviewSummary)}`}>
                  {reviewSummary
                    ? `${reviewSummary.label}${reviewSummary.totalReviews > 0 ? ` (${reviewSummary.totalReviews})` : ""}`
                    : "—"}
                </a>
              </dd>
              <dt className="font-semibold uppercase tracking-wider text-slate-500">Lançamento</dt>
              <dd className="text-slate-200">{formatReleaseDate(detail.releaseDateUtc)}</dd>
              <dt className="font-semibold uppercase tracking-wider text-slate-500">Produtora</dt>
              <dd>
                {detail.studio ? (
                  <Link
                    href={`/produtoras/${encodeURIComponent(detail.studio.slug)}`}
                    className="text-sky-400 hover:underline"
                  >
                    {detail.studio.name}
                    {detail.studio.isVerified ? " ✓" : ""}
                  </Link>
                ) : (
                  <span className="text-slate-400">—</span>
                )}
              </dd>
            </dl>
            <div className="flex flex-wrap gap-1.5">
              {tags.map((tag) => (
                <span
                  key={tag}
                  className="rounded-md border border-slate-800 bg-[#162033] px-2 py-0.5 text-[11px] text-slate-300"
                >
                  {tag}
                </span>
              ))}
            </div>
          </div>

          {purchaseBox}

          {isWebGlActive && user && (
            <div className="space-y-2.5 rounded-xl border border-slate-800 bg-[#111827] p-4">
              <div className="flex items-center justify-between">
                <b className="font-heading text-sm text-white">Amigos online</b>
                <button
                  type="button"
                  onClick={() => setActiveDrawer("friends")}
                  className="text-[11px] font-semibold text-sky-400 hover:text-sky-300"
                >
                  Ver todos
                </button>
              </div>
              {onlineFriends.length === 0 ? (
                <p className="text-[11px] text-slate-500">Nenhum amigo online agora.</p>
              ) : (
                <ul className="space-y-2">
                  {onlineFriends.slice(0, 4).map((f) => (
                    <li key={f.userId} className="flex items-center gap-2.5 text-xs text-slate-200">
                      <Image
                        src={resolveAvatarPath(f.profileIconId)}
                        alt=""
                        width={24}
                        height={24}
                        className="h-6 w-6 rounded-full"
                      />
                      <span className="flex-1 truncate">{f.playerName}</span>
                      <button
                        type="button"
                        onClick={() => openChatWithFriend(f.userId)}
                        className="rounded-md bg-[#1f2937] px-2.5 py-1 text-[11px] font-semibold text-slate-300 hover:text-white"
                      >
                        Convidar
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          )}
        </aside>
      </div>

      {/* ABAS STICKY */}
      <nav
        aria-label="Seções do jogo"
        className="sticky top-[72px] z-20 -mx-2 flex gap-6 overflow-x-auto border-b border-slate-800 bg-[#0a0e17]/95 px-2 text-sm backdrop-blur"
      >
        {SECTION_TABS.map(([id, label]) => (
          <a
            key={id}
            href={`#${id}`}
            onClick={() => setActiveSection(id)}
            className={`shrink-0 border-b-2 py-3 transition ${
              activeSection === id
                ? "border-orange-500 font-semibold text-white"
                : "border-transparent text-slate-400 hover:text-slate-200"
            }`}
          >
            {tabLabel(id, label)}
          </a>
        ))}
      </nav>

      {/* SOBRE + SIDEBAR */}
      <div className="grid gap-8 lg:grid-cols-[minmax(0,1fr)_360px]">
        <div className="min-w-0 space-y-6">
          <section id="sobre" className="scroll-mt-36 space-y-4">
            <span className="text-[11px] font-bold uppercase tracking-wider text-orange-400">Sobre o jogo</span>
            <h2 className="font-display text-4xl font-extrabold leading-tight text-white">{headline}</h2>
            {aboutParagraphs.length === 0 ? (
              <p className="text-sm text-slate-400">A produtora ainda não publicou a descrição.</p>
            ) : (
              aboutParagraphs.map((paragraph, idx) => (
                <p key={idx} className="whitespace-pre-line text-sm leading-relaxed text-slate-300">
                  {paragraph}
                </p>
              ))
            )}

            {mediaBanner && (
              <div className="relative aspect-[16/7] overflow-hidden rounded-xl border border-slate-800 bg-gradient-to-br from-sky-600 to-indigo-600">
                <Image src={mediaBanner} alt="" fill unoptimized className="object-cover" />
                {storePage.mediaLabel && (
                  <span className="absolute bottom-3 left-3 rounded-full border border-sky-400/50 bg-[#0a0e17]/80 px-2.5 py-1 text-[11px] font-semibold text-sky-300">
                    {storePage.mediaLabel}
                  </span>
                )}
              </div>
            )}

            {storePage.modes && storePage.modes.length > 0 && (
              <div className="space-y-3 pt-2">
                <h3 className="font-heading text-lg font-semibold text-white">Modos de jogo</h3>
                <div className="grid gap-3 sm:grid-cols-3">
                  {storePage.modes.map((mode, idx) => (
                    <div key={idx} className="rounded-xl border border-slate-800 bg-[#111827] p-4">
                      <b className="text-sm text-white">
                        {mode.icon ? `${mode.icon} ` : ""}
                        {mode.title}
                      </b>
                      {mode.text && <p className="mt-1 text-[11px] text-slate-400">{mode.text}</p>}
                    </div>
                  ))}
                </div>
              </div>
            )}

            {bottomImages.length > 0 && (
              <div className={`grid gap-3 ${bottomImages.length > 1 ? "sm:grid-cols-2" : ""}`}>
                {bottomImages.map((img) => (
                  <div key={img.src} className="relative aspect-[16/7] overflow-hidden rounded-xl border border-slate-800">
                    <Image src={img.src} alt="" fill unoptimized className="object-cover" />
                  </div>
                ))}
              </div>
            )}

            {storePage.highlights && storePage.highlights.length > 0 && (
              <div className="space-y-3 pt-2">
                <h3 className="font-heading text-lg font-semibold text-white">Destaques</h3>
                <ul className="space-y-2">
                  {storePage.highlights.map((line, idx) => (
                    <li key={idx} className="flex gap-2.5 text-sm text-slate-300">
                      <span className="text-orange-500" aria-hidden>
                        ◆
                      </span>
                      {line}
                    </li>
                  ))}
                </ul>
              </div>
            )}
          </section>

          <section id="requisitos" className="scroll-mt-36 space-y-3 pt-2">
            <h3 className="font-heading text-lg font-semibold text-white">Requisitos do sistema</h3>
            <div className="grid gap-3 md:grid-cols-2">
              {(
                [
                  ["Mínimos", "text-sky-400", minReq, ["Windows 10 / WebGL2", "Dual Core 2.4 GHz", "4 GB RAM", "WebGL2 / DX11", "2 GB"]],
                  ["Recomendados", "text-orange-400", recReq, ["Windows 11 / Chrome atual", "Quad Core 3.2 GHz", "8 GB RAM", "GTX 1060 ou superior", "4 GB SSD"]],
                ] as const
              ).map(([title, tone, req, fallback]) => (
                <dl key={title} className="space-y-1.5 rounded-xl border border-slate-800 bg-[#111827] p-4 text-xs">
                  <b className={`text-[11px] uppercase tracking-wider ${tone}`}>{title}</b>
                  {(
                    [
                      ["Sistema", req.os ?? fallback[0]],
                      ["Processador", req.cpu ?? fallback[1]],
                      ["Memória", req.ram ?? fallback[2]],
                      ["Vídeo", req.gpu ?? fallback[3]],
                      ["Armazenamento", req.storage ?? fallback[4]],
                    ] as const
                  ).map(([label, value]) => (
                    <div key={label} className="flex justify-between gap-3">
                      <dt className="text-slate-500">{label}</dt>
                      <dd className="text-right text-slate-200">{value}</dd>
                    </div>
                  ))}
                </dl>
              ))}
            </div>
          </section>
        </div>

        <aside className="space-y-4 self-start lg:sticky lg:top-36">
          <div id="conquistas" className="scroll-mt-36 space-y-3 rounded-xl border border-slate-800 bg-[#111827] p-4">
            <div className="flex items-center justify-between">
              <b className="font-heading text-sm text-white">Conquistas</b>
              {achievementsTotal > 0 && (
                <span className="font-mono-num text-[11px] text-slate-400">
                  {achievementsDone}/{achievementsTotal}
                </span>
              )}
            </div>
            {achievementGroup && achievementsTotal > 0 ? (
              <>
                <div className="h-1.5 overflow-hidden rounded-full bg-slate-800" aria-hidden>
                  <div
                    className="h-full bg-gradient-to-r from-orange-500 to-amber-300"
                    style={{ width: `${Math.round((achievementsDone / achievementsTotal) * 100)}%` }}
                  />
                </div>
                <div className="flex flex-wrap gap-2">
                  {[...achievementGroup.achievements]
                    .sort((a, b) => Number(!!b.completedAtUtc) - Number(!!a.completedAtUtc))
                    .slice(0, 6)
                    .map((a) => (
                      <span
                        key={a.code}
                        title={`${a.name}${a.completedAtUtc ? " · desbloqueada" : ""}`}
                        className={`flex h-10 w-10 items-center justify-center rounded-lg border text-lg ${
                          a.completedAtUtc
                            ? "border-orange-500/50 bg-gradient-to-br from-orange-500/30 to-sky-500/20"
                            : "border-slate-800 bg-[#162033] opacity-50 grayscale"
                        }`}
                      >
                        {a.completedAtUtc ? "🏆" : "🔒"}
                      </span>
                    ))}
                </div>
                <Link href="/perfil" className="block text-[11px] font-semibold text-sky-400 hover:underline">
                  Ver todas as conquistas ›
                </Link>
              </>
            ) : (
              <p className="text-[11px] text-slate-500">
                {!user
                  ? "Entre para acompanhar suas conquistas neste jogo."
                  : detail.isOwned
                    ? "Jogue para desbloquear as primeiras conquistas."
                    : "Adquira o jogo para começar a desbloquear conquistas."}
              </p>
            )}
          </div>

          <div className="space-y-3 rounded-xl border border-slate-800 bg-[#111827] p-4">
            <b className="font-heading text-sm text-white">Onde jogar</b>
            {[
              {
                icon: "🌐",
                label: "Navegador",
                hint: `Chrome, Edge, Firefox · WebGL 2${storePage.downloadSizeWeb ? ` · ${storePage.downloadSizeWeb}` : ""}`,
                available: detail.supportsWebGl,
              },
              {
                icon: "🖥️",
                label: "Windows",
                hint: `Launcher${storePage.downloadSizePc ? ` · ${storePage.downloadSizePc}` : ""} · DirectX 11`,
                available: detail.supportsWindows,
              },
              { icon: "📱", label: "Mobile", hint: "Android e iOS", available: detail.supportsMobile },
            ].map((p) => (
              <div key={p.label} className={p.available ? "" : "opacity-60"}>
                <b className="text-sm text-white">
                  {p.icon} {p.label}
                </b>
                <p className="text-[11px] text-slate-500">{p.available ? p.hint : "Em breve"}</p>
              </div>
            ))}
          </div>

          <dl className="space-y-2 rounded-xl border border-slate-800 bg-[#111827] p-4 text-[11px]">
            {infoRows.map(([label, value]) => (
              <div key={label} className="flex justify-between gap-3">
                <dt className="text-slate-500">{label}</dt>
                <dd className="text-right text-slate-200">{value}</dd>
              </div>
            ))}
            {platformsLine && (
              <div className="flex justify-between gap-3">
                <dt className="text-slate-500">Plataformas</dt>
                <dd className="text-right text-slate-200">{platformsLine}</dd>
              </div>
            )}
          </dl>
        </aside>
      </div>

      <GameReviewsSection slug={detail.slug} onSummary={setReviewSummary} />

      <GameCommentsSection
        slug={detail.slug}
        aside={
          <>
            <div className="space-y-3 rounded-xl border border-slate-800 bg-[#111827] p-4">
              <b className="font-heading text-sm text-white">Novidades do jogo</b>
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
                className="block w-full text-left"
              >
                <span className="block text-xs text-slate-200 hover:text-white">
                  Notas da atualização {detail.latestVersion ?? ""}
                </span>
                <span className="text-[11px] text-slate-500">O que mudou na última versão ›</span>
              </button>
              {detail.studio && (
                <Link href={`/produtoras/${encodeURIComponent(detail.studio.slug)}`} className="block">
                  <span className="block text-xs text-slate-200 hover:text-white">
                    {detail.studio.name}
                    {detail.studio.isVerified ? " ✓" : ""}
                  </span>
                  <span className="text-[11px] text-slate-500">Página e outros jogos da produtora ›</span>
                </Link>
              )}
            </div>
          </>
        }
      />

      {similarGames.length > 0 && (
        <section id="mais-como-este" className="scroll-mt-32 space-y-4">
          <h2 className="font-heading text-xl font-bold text-white">Mais como este</h2>
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-5">
            {similarGames.map((game) => {
              const art = game.bannerUrl || game.iconUrl;
              return (
                <Link
                  key={game.slug}
                  href={`/jogos/${encodeURIComponent(game.slug)}`}
                  className="group relative aspect-[16/10] overflow-hidden rounded-xl border border-slate-800 bg-gradient-to-br from-indigo-500 to-slate-900"
                >
                  {art && (
                    <Image
                      src={art}
                      alt=""
                      fill
                      unoptimized
                      className="object-cover transition duration-300 group-hover:scale-105"
                    />
                  )}
                  <div className="absolute inset-0 bg-gradient-to-t from-[#0a0e17]/90 via-transparent to-transparent" />
                  <b className="absolute bottom-2.5 left-3 right-3 truncate text-sm text-white">{game.title}</b>
                </Link>
              );
            })}
          </div>
        </section>
      )}
    </div>
  );
}
