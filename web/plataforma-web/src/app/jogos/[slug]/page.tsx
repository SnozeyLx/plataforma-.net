"use client";

import Image from "next/image";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { tryOpenGameInLauncher } from "@/lib/launcher-protocol";
import { apiFetch } from "@/lib/platform-api";
import type { StoreGameDetail } from "@/lib/platform-types";
import { formatPriceCents, toFallbackGameDetail } from "@/lib/store-catalog";

interface RequirementsBlock {
  os?: string;
  cpu?: string;
  ram?: string;
  gpu?: string;
  storage?: string;
}

export default function GameDetailPage() {
  const params = useParams<{ slug: string }>();
  const slug = decodeURIComponent(params.slug);
  return <GameDetailClient key={slug} slug={slug} />;
}

function GameDetailClient({ slug }: { slug: string }) {
  const {
    user,
    wishlist,
    addToCart,
    toggleWishlist,
    openModal,
    pushToast,
    refreshNotifications,
    refreshWishlist,
  } = usePlatform();

  const [detail, setDetail] = useState<StoreGameDetail | null>(() => toFallbackGameDetail(slug));
  const [loading, setLoading] = useState(true);
  const [activeSlide, setActiveSlide] = useState(0);
  const [isFavorite, setIsFavorite] = useState(false);

  // Estado 1 (Carrossel) <-> Estado 2 (WebGL ocupando o lugar do carrossel)
  const [isWebGlActive, setIsWebGlActive] = useState(false);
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
    if (!isWebGlActive || !webGlUrl) return;
    syncWebGlAudio(webGlMuted, webGlVolume);
  }, [isWebGlActive, syncWebGlAudio, webGlMuted, webGlUrl, webGlVolume]);

  useEffect(() => {
    if (!isWebGlActive || !webGlUrl) return;
    void syncWebGlAuth();
  }, [isWebGlActive, syncWebGlAuth, webGlUrl]);

  useEffect(() => {
    if (!isWebGlActive || !webGlUrl) return;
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
  }, [isWebGlActive, syncWebGlAudio, syncWebGlAuth, webGlMuted, webGlUrl, webGlVolume]);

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
        const fb = toFallbackGameDetail(slug);
        setDetail(fb);
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [slug, user?.userId]);

  const screenshots = useMemo(() => {
    if (!detail) return [];
    try {
      const parsed = detail.screenshotsJson ? (JSON.parse(detail.screenshotsJson) as string[]) : [];
      if (parsed.length > 0) return parsed;
    } catch {
      // Fallback cleanly below.
    }
    return [detail.bannerUrl || detail.iconUrl || "/store/dash-and-crash.svg"];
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
  const effectivePriceCents =
    detail.discountPercent > 0
      ? Math.round(detail.priceCents * (1 - detail.discountPercent / 100))
      : detail.priceCents;
  const isFreeGame = effectivePriceCents <= 0;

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
    try {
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

  return (
    <div className="space-y-6">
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

      {/* GRID PRINCIPAL 65% / 35% ESTILO STEAM */}
      <div className="grid gap-6 lg:grid-cols-[1.75fr_1fr]">
        {/* COLUNA ESQUERDA: CARROSSEL ↔ WEBGL NO MESMO LUGAR */}
        <div className="space-y-6">
          <div
            ref={playerContainerRef}
            className={
              isFullscreen
                ? "flex h-screen w-screen flex-col overflow-hidden bg-black"
                : "overflow-hidden rounded-2xl border border-slate-800 bg-[#111827]"
            }
          >
            {isWebGlActive ? (
              /* ESTADO 2: PLAYER WEBGL NO LUGAR DO CARROSSEL */
              <div className={isFullscreen ? "flex h-full w-full flex-col" : "flex flex-col"}>
                <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-800 bg-[#0D1321] px-4 py-2.5 text-xs">
                  <span className="font-bold text-emerald-400">
                    ● WebGL Ativo · {detail.title}
                  </span>
                  <div className="flex flex-wrap items-center gap-2">
                    <div className="flex items-center gap-2 rounded-lg border border-slate-700/80 bg-[#111827] px-2.5 py-1">
                      <button
                        type="button"
                        onClick={() => setWebGlMuted((prev) => !prev)}
                        title={webGlMuted || webGlVolume === 0 ? "Ativar som" : "Mutar jogo"}
                        className="font-semibold text-slate-200 hover:text-sky-400"
                      >
                        {webGlMuted || webGlVolume === 0 ? "🔇 Mutado" : "🔊 Som"}
                      </button>
                      <input
                        type="range"
                        min={0}
                        max={100}
                        value={webGlMuted ? 0 : Math.round(webGlVolume * 100)}
                        onChange={(e) => {
                          const nextVol = Number(e.target.value) / 100;
                          setWebGlVolume(nextVol);
                          if (nextVol > 0 && webGlMuted) {
                            setWebGlMuted(false);
                          } else if (nextVol === 0) {
                            setWebGlMuted(true);
                          }
                        }}
                        aria-label="Volume do jogo WebGL"
                        className="h-1.5 w-20 cursor-pointer accent-orange-500"
                      />
                    </div>
                    <button
                      type="button"
                      onClick={() => void handleFullscreen()}
                      className="rounded-lg border border-slate-700 px-3 py-1 font-semibold text-slate-200 hover:border-sky-400"
                    >
                      {isFullscreen ? "✕ Sair da Tela Cheia" : "⛶ Tela Cheia"}
                    </button>
                    <button
                      type="button"
                      onClick={() => {
                        if (document.fullscreenElement === playerContainerRef.current) {
                          void document.exitFullscreen().catch(() => {});
                        }
                        setIsWebGlActive(false);
                        setWebGlUrl("");
                        setWebGlError("");
                      }}
                      className="rounded-lg bg-rose-600/90 px-3 py-1 font-bold text-white hover:bg-rose-500"
                    >
                      ✕ Fechar e Voltar para Fotos
                    </button>
                  </div>
                </div>

                {webGlUrl ? (
                  <div
                    className={
                      isFullscreen
                        ? "w-full flex-1 overflow-hidden bg-black"
                        : "aspect-video w-full overflow-hidden bg-black"
                    }
                  >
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
                ) : (
                  /* ESTADO DE ERRO WEBGL LIMPO + FALLBACK LAUNCHER */
                  <div className="flex h-[380px] flex-col items-center justify-center gap-3 p-6 text-center">
                    <span className="rounded-full bg-rose-950/70 px-3 py-1 text-xs font-bold text-rose-300">
                      Não foi possível carregar o jogo no navegador
                    </span>
                    <p className="max-w-md text-xs text-slate-300">
                      {webGlError ||
                        "Ative a aceleração gráfica do navegador ou jogue com desempenho máximo pelo Launcher Windows."}
                    </p>
                    <div className="flex flex-wrap gap-2.5 pt-2">
                      <Link
                        href="/launcher"
                        className="rounded-xl bg-orange-500 px-4 py-2 text-xs font-extrabold text-slate-950"
                      >
                        Baixar Launcher Windows
                      </Link>
                      <button
                        type="button"
                        onClick={() => setIsWebGlActive(false)}
                        className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-bold text-slate-300"
                      >
                        Voltar para o Carrossel
                      </button>
                    </div>
                  </div>
                )}
              </div>
            ) : (
              /* ESTADO 1: CARROSSEL PADRÃO */
              <div>
                <div className="relative h-[320px] bg-[#070A11] md:h-[420px]">
                  <Image
                    src={screenshots[activeSlide] || "/store/dash-and-crash.svg"}
                    alt={detail.title}
                    fill
                    unoptimized
                    className="object-cover"
                  />
                  <div className="absolute bottom-3 left-3 rounded-lg bg-[#0A0E17]/85 px-3 py-1 text-[11px] font-semibold text-slate-200">
                    Captura {activeSlide + 1} de {screenshots.length}
                  </div>
                </div>
                {screenshots.length > 1 && (
                  <div className="flex gap-2 overflow-x-auto border-t border-slate-800 bg-[#0D1321] p-3">
                    {screenshots.map((src, idx) => (
                      <button
                        key={idx}
                        type="button"
                        onClick={() => setActiveSlide(idx)}
                        className={`relative h-14 w-24 shrink-0 overflow-hidden rounded-lg border-2 ${
                          activeSlide === idx ? "border-sky-400" : "border-slate-700"
                        }`}
                      >
                        <Image src={src} alt="" fill unoptimized className="object-cover" />
                      </button>
                    ))}
                  </div>
                )}
              </div>
            )}
          </div>

          {/* SOBRE O JOGO */}
          <section className="space-y-3 rounded-2xl border border-slate-800 bg-[#111827] p-6">
            <h2 className="font-display text-xl font-extrabold text-white">Sobre este jogo</h2>
            <p className="text-sm leading-relaxed text-slate-300">
              {detail.description ?? detail.tagline}
            </p>
          </section>

          {/* REQUISITOS DO SISTEMA */}
          <section className="space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-6">
            <h2 className="font-display text-xl font-extrabold text-white">
              Requisitos do Sistema
            </h2>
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
        </div>

        {/* COLUNA DIREITA: AÇÕES, BOTÃO WEBGL TRAVADO/LIBERADO & LINK PRODUTORA */}
        <aside className="space-y-5">
          <div className="space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
            <h1 className="font-display text-2xl font-extrabold text-white">{detail.title}</h1>
            <p className="text-xs leading-relaxed text-slate-400">{detail.tagline}</p>

            {/* BLOCO DE COMPRA / BIBLIOTECA */}
            <div className="rounded-xl border border-slate-800 bg-[#162033] p-4">
              {detail.isOwned ? (
                <div className="space-y-3">
                  <span className="inline-block rounded-full bg-emerald-950 px-3 py-1 text-xs font-extrabold text-emerald-300">
                    ✓ Jogo liberado na sua Biblioteca
                  </span>
                  {detail.supportsWindows && (
                    <div className="space-y-2.5">
                      <button
                        type="button"
                        onClick={handlePlayInLauncher}
                        className="w-full rounded-xl bg-sky-400 py-2.5 text-xs font-extrabold text-slate-950 hover:bg-sky-300"
                      >
                        ▶ Jogar no PC (Abrir Launcher)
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
                  <div className="flex items-baseline justify-between">
                    <span className="text-xs text-slate-400">Preço digital</span>
                    <b className="font-mono-num text-xl text-white">
                      {formatPriceCents(detail.priceCents, detail.discountPercent)}
                    </b>
                  </div>
                  {isFreeGame && (
                    <button
                      type="button"
                      disabled={acquiringFree}
                      onClick={() => void handleAcquireFreeGame()}
                      className="w-full rounded-xl bg-orange-500 py-3 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-60"
                    >
                      {acquiringFree
                        ? "Liberando jogo…"
                        : "Adquirir Gratuitamente (R$ 0,00)"}
                    </button>
                  )}
                  <button
                    type="button"
                    onClick={() =>
                      addToCart({
                        id: detail.slug,
                        slug: detail.slug,
                        title: detail.title,
                        priceCents: detail.priceCents,
                        discountPercent: detail.discountPercent,
                        subtitle: detail.supportsWebGl ? "Inclui WebGL + PC" : "Build Digital",
                      })
                    }
                    className={
                      isFreeGame
                        ? "w-full rounded-xl border border-slate-700 bg-[#111827] py-2.5 text-xs font-bold text-slate-200 hover:border-sky-400"
                        : "w-full rounded-xl bg-sky-400 py-3 text-xs font-extrabold text-slate-950 hover:bg-sky-300"
                    }
                  >
                    + Adicionar ao Carrinho
                  </button>
                </div>
              )}
            </div>

            {/* BLOCO DEDICADO: BOTÃO WEBGL TRAVADO (CINZA) OU LIBERADO (LARANJA) */}
            <div className="space-y-2 rounded-xl border border-slate-800 bg-[#0D1321] p-4">
              <span className="text-[10px] font-extrabold uppercase tracking-wider text-slate-400">
                MODO NAVEGADOR (WEBGL)
              </span>
              {!detail.supportsWebGl ? (
                <button
                  type="button"
                  disabled
                  className="w-full cursor-not-allowed rounded-xl border border-slate-700 bg-slate-800/80 py-3 text-xs font-bold text-slate-400"
                >
                  Indisponível no Navegador (Somente PC/Mobile)
                </button>
              ) : canLaunchWebGl ? (
                <button
                  type="button"
                  disabled={launchingWebGl}
                  onClick={() => void handleOpenWebGl()}
                  className="w-full rounded-xl bg-orange-500 py-3 text-sm font-extrabold text-slate-950 shadow-lg shadow-orange-500/20 hover:bg-orange-400"
                >
                  {launchingWebGl
                    ? "Carregando WebGL…"
                    : isWebGlActive
                      ? "● WebGL Aberto Acima"
                      : "▶ Jogar no Navegador (Liberado)"}
                </button>
              ) : (
                <button
                  type="button"
                  disabled
                  className="w-full cursor-not-allowed rounded-xl border border-slate-700 bg-slate-800/80 py-3 text-xs font-bold text-slate-400"
                >
                  🔒 Jogar no Navegador (Compre ou entre para liberar)
                </button>
              )}
              <p className="text-[11px] text-slate-400">
                O jogo abre no lugar do carrossel acima; ao fechar, suas fotos e vídeo retornam.
              </p>
            </div>
          </div>

          {/* CARD DA PRODUTORA (LINK DIRETO PARA /produtoras/[slug]) */}
          {detail.studio && (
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
                  <p className="text-xs text-slate-400">
                    Ver página da produtora e catálogo do estúdio
                  </p>
                </div>
                <span className="text-sky-400">→</span>
              </div>
            </Link>
          )}
        </aside>
      </div>
    </div>
  );
}
