"use client";

import Image from "next/image";
import Link from "next/link";
import { useCallback, useEffect, useMemo, useState } from "react";
import { GameCard } from "@/components/game-card";
import { formatPlaytime, formatRelativeTime } from "@/components/game-community";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import type { GameLibraryItem, StoreGameCard } from "@/lib/platform-types";
import {
  formatPriceCents,
  games as fallbackGames,
  getEffectivePriceCents,
  toStoreGameCard,
} from "@/lib/store-catalog";

type BrowseTab = "all" | "webgl" | "free" | "deals";
type BrowseSort = "relevance" | "price-asc" | "price-desc" | "title";

const BROWSE_TABS: { id: BrowseTab; label: string }[] = [
  { id: "all", label: "Todos" },
  { id: "webgl", label: "No navegador" },
  { id: "free", label: "Grátis" },
  { id: "deals", label: "Em oferta" },
];

const BROWSE_SORTS: { id: BrowseSort; label: string }[] = [
  { id: "relevance", label: "Relevância" },
  { id: "price-asc", label: "Menor preço" },
  { id: "price-desc", label: "Maior preço" },
  { id: "title", label: "A–Z" },
];

function gameImage(game: { bannerUrl?: string | null; iconUrl: string | null }) {
  return game.bannerUrl || game.iconUrl || "/store/dash-and-crash.svg";
}

function platformLabel(platform: string | null) {
  if (!platform) return null;
  const p = platform.toLowerCase();
  if (p.includes("web")) return "Navegador";
  if (p.includes("win") || p.includes("pc")) return "PC";
  return platform;
}

function PriceTag({ game }: { game: StoreGameCard }) {
  if (game.isOwned) {
    return <span className="text-xs font-extrabold text-emerald-400">✓ Na biblioteca</span>;
  }
  const free = getEffectivePriceCents(game.priceCents, game.discountPercent) <= 0;
  return (
    <span className="flex items-baseline gap-1.5">
      {game.discountPercent > 0 && !free && (
        <>
          <span className="rounded bg-emerald-500/15 px-1.5 py-0.5 text-[10px] font-extrabold text-emerald-300">
            -{game.discountPercent}%
          </span>
          <span className="font-mono-num text-[11px] text-slate-500 line-through">
            {formatPriceCents(game.priceCents)}
          </span>
        </>
      )}
      <b className="font-mono-num text-sm text-white">
        {free ? "Grátis" : formatPriceCents(game.priceCents, game.discountPercent)}
      </b>
    </span>
  );
}

function SectionHeader({
  kicker,
  title,
  href,
  linkLabel,
}: {
  kicker: string;
  title: string;
  href?: string;
  linkLabel?: string;
}) {
  return (
    <div className="flex items-end justify-between gap-4">
      <div>
        <span className="text-[11px] font-bold uppercase tracking-wider text-orange-400">{kicker}</span>
        <h2 className="font-display text-2xl font-extrabold text-white">{title}</h2>
      </div>
      {href && linkLabel && (
        <Link href={href} className="text-xs font-bold text-sky-400 hover:underline">
          {linkLabel}
        </Link>
      )}
    </div>
  );
}

export default function HomePage() {
  const { user, pushToast } = usePlatform();
  const [liveGames, setLiveGames] = useState<StoreGameCard[]>([]);
  const [library, setLibrary] = useState<GameLibraryItem[]>([]);
  const [topSellers, setTopSellers] = useState<StoreGameCard[]>([]);
  const [activeSlideIndex, setActiveSlideIndex] = useState(0);
  const [isCarouselPaused, setIsCarouselPaused] = useState(false);
  const [isAdminPanelOpen, setIsAdminPanelOpen] = useState(false);
  const [updatingSlug, setUpdatingSlug] = useState<string | null>(null);

  const [browseTab, setBrowseTab] = useState<BrowseTab>("all");
  const [browseSort, setBrowseSort] = useState<BrowseSort>("relevance");
  const [browseGenre, setBrowseGenre] = useState("Todos");
  const [browseQuery, setBrowseQuery] = useState("");
  const [browseLayout, setBrowseLayout] = useState<"list" | "grid">("list");

  const loadCatalog = useCallback(() => {
    void apiFetch<StoreGameCard[]>("/api/platform/store/games")
      .then(setLiveGames)
      .catch(() => setLiveGames([]));
  }, []);

  useEffect(() => {
    loadCatalog();
  }, [loadCatalog, user?.userId]);

  useEffect(() => {
    let active = true;
    void apiFetch<StoreGameCard[]>("/api/platform/store/top-sellers?days=30&limit=8")
      .then((games) => {
        if (active) setTopSellers(games);
      })
      .catch(() => {
        // The row stays hidden without ranking data.
      });
    return () => {
      active = false;
    };
  }, [user?.userId]);

  useEffect(() => {
    if (!user) return;
    let active = true;
    void apiFetch<GameLibraryItem[]>("/api/platform/library")
      .then((items) => {
        if (active) setLibrary(items);
      })
      .catch(() => {
        if (active) setLibrary([]);
      });
    return () => {
      active = false;
    };
  }, [user]);

  const catalog = useMemo(() => {
    const bySlug = new Map<string, StoreGameCard>();
    for (const fallback of fallbackGames) {
      bySlug.set(fallback.slug, toStoreGameCard(fallback));
    }
    for (const item of liveGames) {
      const existing = bySlug.get(item.slug);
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

  const deals = useMemo(
    () => catalog.filter((g) => g.discountPercent > 0 && g.priceCents > 0 && !g.isOwned),
    [catalog],
  );

  // Most recently played first (browser or PC); never-played games fall back to the newest grants.
  const continuePlaying = useMemo(() => {
    const owned = library.filter((item) => item.isOwned);
    return [...owned]
      .sort((a, b) => {
        if (!!a.lastPlayedAtUtc !== !!b.lastPlayedAtUtc) return a.lastPlayedAtUtc ? -1 : 1;
        if (a.lastPlayedAtUtc && b.lastPlayedAtUtc) return b.lastPlayedAtUtc.localeCompare(a.lastPlayedAtUtc);
        return (b.grantedAtUtc ?? "").localeCompare(a.grantedAtUtc ?? "");
      })
      .slice(0, 4);
  }, [library]);

  // Merge ranking cards with the local fallback art the catalog uses.
  const bestSellers = useMemo(
    () =>
      topSellers.map((game) => {
        const fromCatalog = catalog.find((g) => g.slug === game.slug);
        return fromCatalog ? { ...fromCatalog, ...game, bannerUrl: game.bannerUrl ?? fromCatalog.bannerUrl } : game;
      }),
    [catalog, topSellers],
  );

  const genres = useMemo(() => {
    const counts = new Map<string, number>();
    for (const g of catalog) counts.set(g.category, (counts.get(g.category) ?? 0) + 1);
    return Array.from(counts.entries()).sort((a, b) => b[1] - a[1]);
  }, [catalog]);

  const browseResults = useMemo(() => {
    const q = browseQuery.trim().toLowerCase();
    const filtered = catalog.filter((g) => {
      if (browseGenre !== "Todos" && g.category !== browseGenre) return false;
      if (browseTab === "webgl" && !g.supportsWebGl) return false;
      if (browseTab === "free" && getEffectivePriceCents(g.priceCents, g.discountPercent) > 0) return false;
      if (browseTab === "deals" && !(g.discountPercent > 0 && g.priceCents > 0)) return false;
      if (q && !`${g.title} ${g.tagline ?? ""} ${g.studio?.name ?? ""}`.toLowerCase().includes(q)) return false;
      return true;
    });
    const price = (g: StoreGameCard) => getEffectivePriceCents(g.priceCents, g.discountPercent);
    switch (browseSort) {
      case "price-asc":
        return [...filtered].sort((a, b) => price(a) - price(b));
      case "price-desc":
        return [...filtered].sort((a, b) => price(b) - price(a));
      case "title":
        return [...filtered].sort((a, b) => a.title.localeCompare(b.title, "pt-BR"));
      default:
        return [...filtered].sort((a, b) => Number(b.isFeatured) - Number(a.isFeatured));
    }
  }, [browseGenre, browseQuery, browseSort, browseTab, catalog]);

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
        prev.map((item) => (item.slug === game.slug ? { ...item, isFeatured: nextValue } : item)),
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

  function pickGenre(genre: string) {
    setBrowseGenre(genre);
    document.getElementById("explorar")?.scrollIntoView({ behavior: "smooth", block: "start" });
  }

  return (
    <div className="space-y-12">
      {/* DESTAQUES: carrossel com trilho lateral */}
      {heroGame && (
        <section
          onMouseEnter={() => setIsCarouselPaused(true)}
          onMouseLeave={() => setIsCarouselPaused(false)}
          className="space-y-4"
        >
          <div className="grid gap-4 lg:grid-cols-[1fr_280px]">
            <div className="relative min-h-[340px] overflow-hidden rounded-3xl border border-slate-800 bg-[#0A0E17] md:min-h-[420px]">
              <Image
                key={heroGame.slug}
                src={gameImage(heroGame)}
                alt=""
                fill
                unoptimized
                priority
                className="object-cover"
              />
              <div className="absolute inset-0 bg-gradient-to-r from-[#0A0E17] via-[#0A0E17]/80 to-transparent" />
              <div className="absolute inset-0 bg-gradient-to-t from-[#0A0E17] via-transparent to-transparent" />

              <div className="relative flex h-full min-h-[340px] flex-col justify-end gap-4 p-6 md:min-h-[420px] md:p-10">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="rounded-full border border-orange-500/40 bg-orange-500/20 px-3 py-1 text-[11px] font-extrabold tracking-wider text-orange-300">
                    EM DESTAQUE · {heroGame.category.toUpperCase()}
                  </span>
                  {heroGame.supportsWebGl && (
                    <span className="rounded-full bg-sky-500/15 px-3 py-1 text-[11px] font-bold text-sky-300">
                      Joga no navegador
                    </span>
                  )}
                </div>
                <h1 className="max-w-xl font-display text-3xl font-extrabold tracking-tight text-white md:text-5xl">
                  {heroGame.title}
                </h1>
                {heroGame.tagline && (
                  <p className="max-w-lg text-sm leading-relaxed text-slate-300 md:text-base">
                    {heroGame.tagline}
                  </p>
                )}
                <div className="flex flex-wrap items-center gap-3">
                  <Link
                    href={`/jogos/${encodeURIComponent(heroGame.slug)}`}
                    className="rounded-xl bg-orange-500 px-6 py-3 text-sm font-extrabold text-slate-950 transition hover:bg-orange-400"
                  >
                    {heroGame.isOwned ? "▶︎ Jogar agora" : "Ver jogo"}
                  </Link>
                  <div className="rounded-xl border border-slate-700 bg-[#0A0E17]/80 px-4 py-2.5">
                    <PriceTag game={heroGame} />
                  </div>
                </div>
              </div>

              <div className="absolute right-4 top-4 flex items-center gap-2">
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
                    ★ Gerenciar destaques
                  </button>
                )}
              </div>

              {heroGames.length > 1 && (
                <div className="absolute bottom-4 right-4 flex gap-1.5 lg:hidden">
                  {heroGames.map((item, idx) => (
                    <button
                      key={item.slug}
                      type="button"
                      aria-label={`Destaque ${idx + 1}: ${item.title}`}
                      onClick={() => setActiveSlideIndex(idx)}
                      className={`h-1.5 rounded-full transition-all ${
                        idx === safeSlideIndex ? "w-6 bg-orange-400" : "w-2.5 bg-slate-600"
                      }`}
                    />
                  ))}
                </div>
              )}
            </div>

            {/* Trilho lateral dos destaques */}
            <div className="hidden flex-col gap-2 lg:flex">
              {heroGames.slice(0, 5).map((item, idx) => {
                const active = idx === safeSlideIndex;
                return (
                  <button
                    key={item.slug}
                    type="button"
                    onClick={() => setActiveSlideIndex(idx)}
                    className={`group relative flex flex-1 items-center gap-3 overflow-hidden rounded-2xl border p-2.5 text-left transition ${
                      active
                        ? "border-orange-500/70 bg-[#162033]"
                        : "border-slate-800 bg-[#111827] hover:border-slate-600"
                    }`}
                  >
                    {active && <span className="absolute inset-y-2 left-0 w-1 rounded-r bg-orange-500" aria-hidden />}
                    <div className="relative h-14 w-24 shrink-0 overflow-hidden rounded-lg">
                      <Image src={gameImage(item)} alt="" fill unoptimized className="object-cover" />
                    </div>
                    <div className="min-w-0">
                      <b className={`block truncate text-sm ${active ? "text-white" : "text-slate-300"}`}>
                        {item.title}
                      </b>
                      <span className="text-[11px] text-slate-400">{item.category}</span>
                    </div>
                  </button>
                );
              })}
            </div>
          </div>

          {user?.isAdmin && isAdminPanelOpen && (
            <div className="rounded-2xl border border-amber-500/40 bg-[#0A0E17]/85 p-4">
              <div className="mb-3 flex items-center justify-between gap-2">
                <span className="text-xs font-extrabold uppercase tracking-wider text-amber-300">
                  Admin · Jogos no carrossel de destaque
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

      {/* OFERTAS: logo abaixo dos destaques */}
      {deals.length > 0 && (
        <section className="space-y-4">
          <SectionHeader kicker="Por tempo limitado" title="Ofertas" href="/loja" linkLabel="Ver todas →" />
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
            {deals.slice(0, 4).map((game) => (
              <GameCard key={game.slug} game={game} />
            ))}
          </div>
        </section>
      )}

      {/* MAIS VENDIDOS (compras pagas dos últimos 30 dias) */}
      {bestSellers.length > 0 && (
        <section className="space-y-4">
          <SectionHeader kicker="Últimos 30 dias" title="Mais vendidos" />
          <ol className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
            {bestSellers.slice(0, 8).map((game, idx) => (
              <li key={game.slug}>
                <Link
                  href={`/jogos/${encodeURIComponent(game.slug)}`}
                  className="flex items-center gap-3 rounded-2xl border border-slate-800 bg-[#111827] p-2.5 transition hover:border-sky-400/60"
                >
                  <span className="w-6 shrink-0 text-center font-display text-xl font-extrabold text-orange-400">
                    {idx + 1}
                  </span>
                  <div className="relative h-12 w-20 shrink-0 overflow-hidden rounded-lg bg-[#0D1321]">
                    <Image src={gameImage(game)} alt="" fill unoptimized className="object-cover" />
                  </div>
                  <div className="min-w-0">
                    <b className="block truncate text-sm text-white">{game.title}</b>
                    <PriceTag game={game} />
                  </div>
                </Link>
              </li>
            ))}
          </ol>
        </section>
      )}

      {/* CONTINUAR JOGANDO (navegador + PC) */}
      {user && continuePlaying.length > 0 && (
        <section className="space-y-4">
          <SectionHeader
            kicker="Sua biblioteca"
            title="Continuar jogando"
            href="/biblioteca"
            linkLabel="Abrir biblioteca →"
          />
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            {continuePlaying.map((item) => {
              const card = catalog.find((g) => g.slug === item.slug);
              const lastPlatform = platformLabel(item.lastLaunchedPlatform);
              return (
                <Link
                  key={item.slug}
                  href={`/jogos/${encodeURIComponent(item.slug)}`}
                  className="group flex items-center gap-3 rounded-2xl border border-slate-800 bg-[#111827] p-3 transition hover:border-sky-400/60"
                >
                  <div className="relative h-16 w-16 shrink-0 overflow-hidden rounded-xl bg-[#0D1321]">
                    <Image
                      src={item.iconUrl || (card ? gameImage(card) : "/store/dash-and-crash.svg")}
                      alt=""
                      fill
                      unoptimized
                      className="object-cover"
                    />
                    <span className="absolute inset-0 flex items-center justify-center bg-black/50 text-lg text-white opacity-0 transition group-hover:opacity-100">
                      {"▶︎"}
                    </span>
                  </div>
                  <div className="min-w-0">
                    <b className="block truncate text-sm text-white">{item.title}</b>
                    <span className="block text-[11px] text-slate-400">
                      {item.lastPlayedAtUtc
                        ? `Jogado ${formatRelativeTime(item.lastPlayedAtUtc)}${lastPlatform ? ` · ${lastPlatform}` : ""}`
                        : "Ainda não jogado"}
                    </span>
                    {item.totalPlaytimeSeconds > 0 && (
                      <span className="text-[11px] text-slate-500">
                        {formatPlaytime(item.totalPlaytimeSeconds)} no total
                      </span>
                    )}
                    {item.isFavorite && <span className="ml-1.5 text-[11px] text-amber-300">★</span>}
                  </div>
                </Link>
              );
            })}
          </div>
        </section>
      )}

      {/* GÊNEROS */}
      {genres.length > 1 && (
        <section className="space-y-4">
          <SectionHeader kicker="Navegue por estilo" title="Gêneros" />
          <div className="flex flex-wrap gap-2.5">
            {genres.map(([genre, count]) => (
              <button
                key={genre}
                type="button"
                onClick={() => pickGenre(genre)}
                className="rounded-xl border border-slate-800 bg-[#111827] px-4 py-2.5 text-sm font-semibold text-slate-200 transition hover:border-sky-400/60 hover:text-white"
              >
                {genre} <span className="ml-1 font-mono-num text-[11px] text-slate-500">{count}</span>
              </button>
            ))}
          </div>
        </section>
      )}

      {/* EXPLORAR TODOS OS JOGOS */}
      <section id="explorar" className="scroll-mt-24 space-y-4">
        <SectionHeader kicker="Catálogo completo" title="Explorar todos os jogos" />
        <div className="overflow-hidden rounded-2xl border border-slate-800 bg-[#111827]">
          <div className="flex flex-wrap items-center gap-3 border-b border-slate-800 p-3">
            <div role="tablist" aria-label="Filtro rápido" className="flex gap-1 overflow-x-auto">
              {BROWSE_TABS.map((tab) => (
                <button
                  key={tab.id}
                  type="button"
                  role="tab"
                  aria-selected={browseTab === tab.id}
                  onClick={() => setBrowseTab(tab.id)}
                  className={`shrink-0 rounded-lg px-3.5 py-2 text-xs font-bold transition ${
                    browseTab === tab.id
                      ? "bg-orange-500/15 text-orange-300"
                      : "text-slate-300 hover:bg-slate-800"
                  }`}
                >
                  {tab.label}
                </button>
              ))}
            </div>
            <div className="ml-auto flex flex-wrap items-center gap-2">
              <input
                type="search"
                value={browseQuery}
                onChange={(e) => setBrowseQuery(e.target.value)}
                placeholder="Buscar no catálogo"
                aria-label="Buscar no catálogo"
                className="w-44 rounded-lg border border-slate-700 bg-[#0D1321] px-3 py-2 text-xs text-white placeholder:text-slate-500 focus:border-sky-400 focus:outline-none"
              />
              <select
                value={browseGenre}
                onChange={(e) => setBrowseGenre(e.target.value)}
                aria-label="Gênero"
                className="rounded-lg border border-slate-700 bg-[#0D1321] px-2.5 py-2 text-xs text-slate-200 focus:border-sky-400 focus:outline-none"
              >
                <option value="Todos">Todos os gêneros</option>
                {genres.map(([genre]) => (
                  <option key={genre} value={genre}>
                    {genre}
                  </option>
                ))}
              </select>
              <select
                value={browseSort}
                onChange={(e) => setBrowseSort(e.target.value as BrowseSort)}
                aria-label="Ordenar por"
                className="rounded-lg border border-slate-700 bg-[#0D1321] px-2.5 py-2 text-xs text-slate-200 focus:border-sky-400 focus:outline-none"
              >
                {BROWSE_SORTS.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.label}
                  </option>
                ))}
              </select>
              <div className="flex overflow-hidden rounded-lg border border-slate-700" role="group" aria-label="Exibição">
                {(["list", "grid"] as const).map((layout) => (
                  <button
                    key={layout}
                    type="button"
                    aria-pressed={browseLayout === layout}
                    onClick={() => setBrowseLayout(layout)}
                    className={`px-2.5 py-2 text-xs font-bold ${
                      browseLayout === layout ? "bg-sky-400/15 text-sky-300" : "text-slate-400 hover:bg-slate-800"
                    }`}
                  >
                    {layout === "list" ? "Lista" : "Grade"}
                  </button>
                ))}
              </div>
            </div>
          </div>

          {browseResults.length === 0 ? (
            <div className="p-10 text-center">
              <p className="text-sm text-slate-300">Nenhum jogo encontrado com esses filtros.</p>
              <button
                type="button"
                onClick={() => {
                  setBrowseTab("all");
                  setBrowseGenre("Todos");
                  setBrowseQuery("");
                }}
                className="mt-3 text-xs font-bold text-sky-400 hover:underline"
              >
                Limpar filtros
              </button>
            </div>
          ) : browseLayout === "list" ? (
            <ul className="divide-y divide-slate-800">
              {browseResults.map((game) => (
                <li key={game.slug}>
                  <Link
                    href={`/jogos/${encodeURIComponent(game.slug)}`}
                    className="flex items-center gap-4 px-3 py-2.5 transition hover:bg-[#162033]"
                  >
                    <div className="relative h-12 w-24 shrink-0 overflow-hidden rounded-lg bg-[#0D1321]">
                      <Image src={gameImage(game)} alt="" fill unoptimized className="object-cover" />
                    </div>
                    <div className="min-w-0 flex-1">
                      <b className="block truncate text-sm text-white">{game.title}</b>
                      <span className="text-[11px] text-slate-400">
                        {game.category}
                        {game.studio ? ` · ${game.studio.name}` : ""}
                      </span>
                    </div>
                    <div className="hidden gap-1.5 sm:flex">
                      {game.supportsWebGl && (
                        <span className="rounded bg-sky-500/10 px-1.5 py-0.5 text-[10px] font-bold text-sky-300">
                          Navegador
                        </span>
                      )}
                      {game.supportsWindows && (
                        <span className="rounded bg-slate-700/40 px-1.5 py-0.5 text-[10px] font-bold text-slate-300">
                          PC
                        </span>
                      )}
                    </div>
                    <div className="flex w-36 shrink-0 justify-end">
                      <PriceTag game={game} />
                    </div>
                  </Link>
                </li>
              ))}
            </ul>
          ) : (
            <div className="grid gap-5 p-4 sm:grid-cols-2 lg:grid-cols-4">
              {browseResults.map((game) => (
                <GameCard key={game.slug} game={game} />
              ))}
            </div>
          )}
        </div>
      </section>
    </div>
  );
}
