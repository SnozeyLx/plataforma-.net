"use client";

import Image from "next/image";
import Link from "next/link";
import { useCallback, useEffect, useMemo, useState } from "react";
import { GameCard } from "@/components/game-card";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import type { StoreGameCard } from "@/lib/platform-types";
import {
  formatPriceCents,
  games as fallbackGames,
  toStoreGameCard,
} from "@/lib/store-catalog";

const HERO_THEMES: Record<string, string> = {
  "dash-and-crash": "from-[#0F172A] via-[#162033] to-[#431407]",
  "poker-party": "from-[#0F172A] via-[#1E1630] to-[#3B210B]",
};

export default function HomePage() {
  const { user, wishlist, pushToast } = usePlatform();
  const [liveGames, setLiveGames] = useState<StoreGameCard[]>([]);
  const [activeSlideIndex, setActiveSlideIndex] = useState(0);
  const [isCarouselPaused, setIsCarouselPaused] = useState(false);
  const [isAdminPanelOpen, setIsAdminPanelOpen] = useState(false);
  const [updatingSlug, setUpdatingSlug] = useState<string | null>(null);

  const loadCatalog = useCallback(() => {
    void apiFetch<StoreGameCard[]>("/api/platform/store/games")
      .then(setLiveGames)
      .catch(() => setLiveGames([]));
  }, []);

  useEffect(() => {
    loadCatalog();
  }, [loadCatalog, user?.userId]);

  const catalog = useMemo(() => {
    // Only games that exist in the published catalog (API). Local data only fills in missing artwork.
    const artwork = new Map(fallbackGames.map((game) => [game.slug, toStoreGameCard(game)]));
    const bySlug = new Map<string, StoreGameCard>();
    for (const item of liveGames) {
      const existing = artwork.get(item.slug);
      bySlug.set(item.slug, {
        ...existing,
        ...item,
        iconUrl: item.iconUrl ?? existing?.iconUrl ?? null,
        bannerUrl: item.bannerUrl ?? existing?.bannerUrl ?? null,
      });
    }
    return Array.from(bySlug.values());
  }, [liveGames]);

  const heroGames = useMemo(() => {
    const featured = catalog.filter((game) => game.isFeatured);
    return featured.length > 0 ? featured : catalog.slice(0, 1);
  }, [catalog]);

  const safeSlideIndex = heroGames.length > 0 ? activeSlideIndex % heroGames.length : 0;
  const heroGame = heroGames[safeSlideIndex] ?? catalog[0];

  useEffect(() => {
    if (heroGames.length <= 1 || isCarouselPaused || isAdminPanelOpen) {
      return;
    }
    const timer = window.setInterval(() => {
      setActiveSlideIndex((cur) => (cur + 1) % heroGames.length);
    }, 6000);
    return () => window.clearInterval(timer);
  }, [heroGames.length, isAdminPanelOpen, isCarouselPaused]);

  const webglGames = useMemo(
    () => catalog.filter((game) => game.supportsWebGl),
    [catalog],
  );

  // Showcase varied catalog templates cleanly in a single balanced 4-card row.
  const showcaseGames = useMemo(() => {
    const nonHeroTemplates = catalog.filter(
      (game) => !heroGames.some((featured) => featured.slug === game.slug),
    );
    const pool = [
      ...nonHeroTemplates,
      ...catalog.filter((game) =>
        heroGames.some((featured) => featured.slug === game.slug),
      ),
    ];
    return pool.slice(0, 4);
  }, [catalog, heroGames]);

  async function handleToggleFeatured(game: StoreGameCard) {
    if (!user?.isAdmin) return;
    setUpdatingSlug(game.slug);
    try {
      const nextValue = !game.isFeatured;
      await apiFetch<{ slug: string; isFeatured: boolean }>(
        `/api/platform/store/games/${encodeURIComponent(game.slug)}/featured`,
        {
          method: "PUT",
          body: JSON.stringify({ isFeatured: nextValue }),
        },
      );
      setLiveGames((prev) =>
        prev.map((item) =>
          item.slug === game.slug ? { ...item, isFeatured: nextValue } : item,
        ),
      );
      loadCatalog();
      pushToast({
        title: nextValue
          ? `${game.title} adicionado ao carrossel de destaques`
          : `${game.title} removido dos destaques`,
        tone: "success",
      });
    } catch (err) {
      pushToast({
        title: "Não foi possível atualizar o destaque",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setUpdatingSlug(null);
    }
  }

  const heroTheme =
    (heroGame && HERO_THEMES[heroGame.slug]) ||
    "from-[#0F172A] via-[#162033] to-[#431407]";

  return (
    <div className="space-y-10">
      {/* CARROSSEL ÚNICO DE DESTAQUES (DASH & CRASH, POKER PARTY E JOGOS MARCADOS PELO ADMIN) */}
      {heroGame && (
        <section
          onMouseEnter={() => setIsCarouselPaused(true)}
          onMouseLeave={() => setIsCarouselPaused(false)}
          className={`relative overflow-hidden rounded-3xl border border-slate-800 bg-gradient-to-br ${heroTheme} p-6 transition-colors duration-500 md:p-10`}
        >
          <div className="grid items-center gap-8 lg:grid-cols-[1.25fr_1fr]">
            <div className="space-y-4">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="rounded-full border border-orange-500/40 bg-orange-500/20 px-3 py-1 text-[11px] font-extrabold tracking-wider text-orange-300">
                    EM DESTAQUE · {heroGame.category.toUpperCase()}
                  </span>
                  <span className="rounded-full bg-sky-500/15 px-3 py-1 text-[11px] font-bold text-sky-300">
                    {[
                      heroGame.supportsWebGl ? "WebGL" : null,
                      heroGame.supportsWindows ? "Launcher Windows" : null,
                      heroGame.supportsMobile ? "Mobile" : null,
                    ]
                      .filter(Boolean)
                      .join(" + ") || "Catálogo"}
                  </span>
                </div>

                <div className="flex items-center gap-2">
                  {user?.isAdmin && (
                    <button
                      type="button"
                      onClick={() => setIsAdminPanelOpen((open) => !open)}
                      className={`rounded-lg border px-2.5 py-1 text-[11px] font-bold transition ${
                        isAdminPanelOpen
                          ? "border-amber-400 bg-amber-400/20 text-amber-200"
                          : "border-slate-600/80 bg-[#0A0E17]/70 text-slate-300 hover:border-amber-400"
                      }`}
                    >
                      ★ Gerenciar Destaques
                    </button>
                  )}
                  {heroGames.length > 1 && (
                    <div className="flex items-center gap-1 rounded-lg border border-slate-700/80 bg-[#0A0E17]/70 px-1.5 py-1 text-xs">
                      <button
                        type="button"
                        aria-label="Destaque anterior"
                        onClick={() =>
                          setActiveSlideIndex(
                            (safeSlideIndex - 1 + heroGames.length) %
                              heroGames.length,
                          )
                        }
                        className="rounded px-2 py-0.5 font-bold text-slate-200 hover:bg-slate-800"
                      >
                        ‹
                      </button>
                      <span className="px-1 font-mono-num text-[11px] text-slate-300">
                        {safeSlideIndex + 1}/{heroGames.length}
                      </span>
                      <button
                        type="button"
                        aria-label="Próximo destaque"
                        onClick={() =>
                          setActiveSlideIndex(
                            (safeSlideIndex + 1) % heroGames.length,
                          )
                        }
                        className="rounded px-2 py-0.5 font-bold text-slate-200 hover:bg-slate-800"
                      >
                        ›
                      </button>
                    </div>
                  )}
                </div>
              </div>

              <h1 className="font-display text-3xl font-extrabold tracking-tight text-white md:text-5xl">
                {heroGame.title}
              </h1>
              <p className="max-w-xl text-sm leading-relaxed text-slate-300 md:text-base">
                {heroGame.tagline ??
                  "Jogue direto no navegador sem instalação ou baixe pelo Launcher Windows com conquistas e chat 1:1 integrados."}
              </p>

              <div className="flex flex-wrap items-center gap-3 pt-1">
                <Link
                  href={`/jogos/${encodeURIComponent(heroGame.slug)}`}
                  className="rounded-xl bg-orange-500 px-6 py-3 text-sm font-extrabold text-slate-950 transition hover:bg-orange-400"
                >
                  {heroGame.isOwned
                    ? "Abrir Página & Jogar ▶"
                    : heroGame.priceCents === 0
                      ? "Resgatar Grátis & Jogar ▶"
                      : "Ver Jogo na Loja"}
                </Link>
                <Link
                  href="/loja"
                  className="rounded-xl border border-slate-600 bg-[#0A0E17]/70 px-5 py-3 text-sm font-bold text-slate-200 hover:border-sky-400"
                >
                  Explorar Catálogo
                </Link>
                {user && wishlist.length > 0 && (
                  <Link
                    href="/loja?wishlist=1"
                    className="rounded-xl border border-slate-700 bg-[#111827] px-4 py-3 text-xs font-bold text-sky-300"
                  >
                    Lista de Desejos ({wishlist.length})
                  </Link>
                )}
              </div>

              {heroGames.length > 1 && (
                <div className="flex flex-wrap items-center gap-2 pt-2">
                  {heroGames.map((item, idx) => {
                    const active = idx === safeSlideIndex;
                    return (
                      <button
                        key={item.slug}
                        type="button"
                        onClick={() => setActiveSlideIndex(idx)}
                        className={`rounded-full border px-3 py-1 text-[11px] font-bold transition ${
                          active
                            ? "border-orange-400 bg-orange-500/25 text-white"
                            : "border-slate-700/80 bg-[#0A0E17]/60 text-slate-400 hover:border-slate-500 hover:text-slate-200"
                        }`}
                      >
                        {item.title}
                      </button>
                    );
                  })}
                </div>
              )}
            </div>

            <Link
              href={`/jogos/${encodeURIComponent(heroGame.slug)}`}
              className="relative block h-64 overflow-hidden rounded-2xl border border-slate-700/80 bg-[#0A0E17]"
            >
              <Image
                src={
                  heroGame.bannerUrl ||
                  heroGame.iconUrl ||
                  "/store/dash-and-crash.svg"
                }
                alt={heroGame.title}
                fill
                unoptimized
                className="object-cover"
              />
              <div className="absolute bottom-3 right-3 rounded-xl border border-slate-700 bg-[#0A0E17]/90 px-3.5 py-2 text-xs font-extrabold text-emerald-400">
                {heroGame.isOwned
                  ? "✓ Liberado na Biblioteca"
                  : formatPriceCents(heroGame.priceCents, heroGame.discountPercent)}
              </div>
            </Link>
          </div>

          {user?.isAdmin && isAdminPanelOpen && (
            <div className="mt-6 rounded-2xl border border-amber-500/40 bg-[#0A0E17]/85 p-4">
              <div className="mb-3 flex items-center justify-between gap-2">
                <span className="text-xs font-extrabold uppercase tracking-wider text-amber-300">
                  Admin · Selecionar jogos no carrossel de destaque
                </span>
                <button
                  type="button"
                  onClick={() => setIsAdminPanelOpen(false)}
                  className="text-xs font-bold text-slate-400 hover:text-white"
                >
                  Fechar
                </button>
              </div>
              <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-3">
                {catalog.map((item) => (
                  <button
                    key={item.slug}
                    type="button"
                    disabled={updatingSlug === item.slug}
                    onClick={() => void handleToggleFeatured(item)}
                    className={`flex items-center justify-between rounded-xl border px-3 py-2 text-left text-xs font-bold transition ${
                      item.isFeatured
                        ? "border-amber-400/70 bg-amber-500/15 text-amber-200"
                        : "border-slate-700 bg-[#111827] text-slate-300 hover:border-slate-500"
                    }`}
                  >
                    <span className="truncate">{item.title}</span>
                    <span className="ml-2 shrink-0 text-[11px]">
                      {updatingSlug === item.slug
                        ? "Salvando…"
                        : item.isFeatured
                          ? "★ Em destaque"
                          : "☆ Normal"}
                    </span>
                  </button>
                ))}
              </div>
            </div>
          )}
        </section>
      )}

      {/* SEÇÃO: JOGUE NO NAVEGADOR (WEBGL) */}
      <section className="space-y-4">
        <div className="flex items-end justify-between gap-4">
          <div>
            <span className="text-[11px] font-bold uppercase tracking-wider text-orange-400">
              ACESSO INSTANTÂNEO
            </span>
            <h2 className="font-display text-2xl font-extrabold text-white">
              Jogos no Navegador (WebGL)
            </h2>
          </div>
          <Link
            href="/loja?platform=webgl"
            className="text-xs font-bold text-sky-400 hover:underline"
          >
            Ver todos WebGL →
          </Link>
        </div>
        <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
          {webglGames.slice(0, 4).map((game) => (
            <GameCard key={game.slug} game={game} />
          ))}
        </div>
      </section>

      {/* SEÇÃO: EXPLORAR GÊNEROS, TEMPLATES & OFERTAS */}
      <section className="space-y-4">
        <div className="flex items-end justify-between gap-4">
          <div>
            <span className="text-[11px] font-bold uppercase tracking-wider text-sky-400">
              VITRINE DA LOJA
            </span>
            <h2 className="font-display text-2xl font-extrabold text-white">
              Explorar Gêneros &amp; Ofertas
            </h2>
          </div>
          <Link
            href="/loja"
            className="text-xs font-bold text-sky-400 hover:underline"
          >
            Abrir catálogo completo →
          </Link>
        </div>
        <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
          {showcaseGames.map((game) => (
            <GameCard key={game.slug} game={game} />
          ))}
        </div>
      </section>
    </div>
  );
}
