"use client";

import Image from "next/image";
import Link from "next/link";
import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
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

type BrowseCollection = "all" | "featured" | "top" | "deals" | "free";
type BrowsePrice = "all" | "free" | "under20" | "deals";
type BrowsePlatform = "webgl" | "windows" | "mobile";
type ContinueFilter = "all" | "webgl" | "pc";
type BrowseSort = "relevance" | "price-asc" | "price-desc" | "title";

const BROWSE_COLLECTIONS: { id: BrowseCollection; label: string }[] = [
  { id: "all", label: "Tudo" },
  { id: "featured", label: "Em alta" },
  { id: "top", label: "Mais vendidos" },
  { id: "deals", label: "Em oferta" },
  { id: "free", label: "Grátis" },
];

const BROWSE_PRICES: { id: BrowsePrice; label: string }[] = [
  { id: "all", label: "Todos" },
  { id: "free", label: "Grátis para jogar" },
  { id: "under20", label: "Até R$ 20" },
  { id: "deals", label: "Em oferta" },
];

const BROWSE_PLATFORMS: { id: BrowsePlatform; label: string }[] = [
  { id: "webgl", label: "🌐 Navegador" },
  { id: "windows", label: "🖥️ PC" },
  { id: "mobile", label: "📱 Mobile" },
];

const GENRE_ACCENTS = ["bg-sky-400", "bg-orange-500", "bg-emerald-400", "bg-indigo-400", "bg-amber-400", "bg-rose-400"];
const PAGE_SIZE = 8;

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

function PriceTag({ game, compact = false }: { game: StoreGameCard; compact?: boolean }) {
  if (game.isOwned) {
    return <span className="shrink-0 text-xs font-bold text-emerald-400">✓ Na biblioteca</span>;
  }
  const free = getEffectivePriceCents(game.priceCents, game.discountPercent) <= 0;
  if (compact) {
    return (
      <b className={`shrink-0 font-mono-num text-xs ${free ? "text-emerald-400" : "text-sky-300"}`}>
        {free ? "Grátis" : formatPriceCents(game.priceCents, game.discountPercent)}
      </b>
    );
  }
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
  tone = "text-orange-400",
}: {
  kicker: string;
  title: string;
  href?: string;
  linkLabel?: string;
  tone?: string;
}) {
  return (
    <div className="flex items-end justify-between gap-4">
      <div>
        <span className={`text-[11px] font-bold uppercase tracking-wider ${tone}`}>{kicker}</span>
        <h2 className="font-heading text-2xl font-bold text-white">{title}</h2>
      </div>
      {href && linkLabel && (
        <Link href={href} className="text-xs font-semibold text-sky-400 hover:underline">
          {linkLabel}
        </Link>
      )}
    </div>
  );
}

export default function HomePage() {
  const { user, pushToast, friends, wishlist, toggleWishlist } = usePlatform();
  const [liveGames, setLiveGames] = useState<StoreGameCard[]>([]);
  const [library, setLibrary] = useState<GameLibraryItem[]>([]);
  const [topSellers, setTopSellers] = useState<StoreGameCard[]>([]);
  const [activeSlideIndex, setActiveSlideIndex] = useState(0);
  const [isCarouselPaused, setIsCarouselPaused] = useState(false);
  const [isAdminPanelOpen, setIsAdminPanelOpen] = useState(false);
  const [updatingSlug, setUpdatingSlug] = useState<string | null>(null);

  const [continueFilter, setContinueFilter] = useState<ContinueFilter>("all");
  const [browseCollection, setBrowseCollection] = useState<BrowseCollection>("all");
  const [browseSort, setBrowseSort] = useState<BrowseSort>("relevance");
  const [browseGenres, setBrowseGenres] = useState<string[]>([]);
  const [browsePlatforms, setBrowsePlatforms] = useState<BrowsePlatform[]>([]);
  const [browsePrice, setBrowsePrice] = useState<BrowsePrice>("all");
  const [hideOwned, setHideOwned] = useState(false);
  const [browseQuery, setBrowseQuery] = useState("");
  const [browseLayout, setBrowseLayout] = useState<"list" | "grid">("list");
  const [visibleCount, setVisibleCount] = useState(PAGE_SIZE);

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
    const owned = library.filter((item) => {
      if (!item.isOwned) return false;
      const platform = (item.lastLaunchedPlatform ?? "").toLowerCase();
      if (continueFilter === "webgl") return platform.includes("web");
      if (continueFilter === "pc") return platform.includes("win") || platform.includes("pc");
      return true;
    });
    return [...owned]
      .sort((a, b) => {
        if (!!a.lastPlayedAtUtc !== !!b.lastPlayedAtUtc) return a.lastPlayedAtUtc ? -1 : 1;
        if (a.lastPlayedAtUtc && b.lastPlayedAtUtc) return b.lastPlayedAtUtc.localeCompare(a.lastPlayedAtUtc);
        return (b.grantedAtUtc ?? "").localeCompare(a.grantedAtUtc ?? "");
      })
      .slice(0, 3);
  }, [continueFilter, library]);

  // Sem data de lançamento nos cards: usa a ordem do catálogo (mais novos por último) sem repetir os mais vendidos.
  const newReleases = useMemo(() => {
    const top = new Set(topSellers.map((g) => g.slug));
    const rest = catalog.filter((g) => !top.has(g.slug));
    return [...(rest.length >= 4 ? rest : catalog)].reverse().slice(0, 4);
  }, [catalog, topSellers]);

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
    const price = (g: StoreGameCard) => getEffectivePriceCents(g.priceCents, g.discountPercent);
    const topRank = new Map(topSellers.map((g, idx) => [g.slug, idx]));
    const filtered = catalog.filter((g) => {
      if (browseCollection === "featured" && !g.isFeatured) return false;
      if (browseCollection === "top" && !topRank.has(g.slug)) return false;
      if ((browseCollection === "deals" || browsePrice === "deals") && !(g.discountPercent > 0 && g.priceCents > 0)) return false;
      if ((browseCollection === "free" || browsePrice === "free") && price(g) > 0) return false;
      if (browsePrice === "under20" && price(g) > 2000) return false;
      if (browseGenres.length > 0 && !browseGenres.includes(g.category)) return false;
      if (browsePlatforms.includes("webgl") && !g.supportsWebGl) return false;
      if (browsePlatforms.includes("windows") && !g.supportsWindows) return false;
      if (browsePlatforms.includes("mobile") && !g.supportsMobile) return false;
      if (hideOwned && g.isOwned) return false;
      if (q && !`${g.title} ${g.tagline ?? ""} ${g.category} ${g.studio?.name ?? ""}`.toLowerCase().includes(q)) return false;
      return true;
    });
    switch (browseSort) {
      case "price-asc":
        return [...filtered].sort((a, b) => price(a) - price(b));
      case "price-desc":
        return [...filtered].sort((a, b) => price(b) - price(a));
      case "title":
        return [...filtered].sort((a, b) => a.title.localeCompare(b.title, "pt-BR"));
      default:
        return [...filtered].sort(
          (a, b) =>
            Number(b.isFeatured) - Number(a.isFeatured) ||
            (topRank.get(a.slug) ?? 99) - (topRank.get(b.slug) ?? 99),
        );
    }
  }, [browseCollection, browseGenres, browsePlatforms, browsePrice, browseQuery, browseSort, catalog, hideOwned, topSellers]);

  const activeChips: { key: string; label: string; clear: () => void }[] = [
    ...browsePlatforms.map((p) => ({
      key: `p-${p}`,
      label: BROWSE_PLATFORMS.find((x) => x.id === p)?.label ?? p,
      clear: () => setBrowsePlatforms((cur) => cur.filter((x) => x !== p)),
    })),
    ...browseGenres.map((g) => ({
      key: `g-${g}`,
      label: g,
      clear: () => setBrowseGenres((cur) => cur.filter((x) => x !== g)),
    })),
    ...(browsePrice !== "all"
      ? [{ key: "price", label: BROWSE_PRICES.find((x) => x.id === browsePrice)?.label ?? "", clear: () => setBrowsePrice("all") }]
      : []),
    ...(hideOwned ? [{ key: "owned", label: "Sem os que já tenho", clear: () => setHideOwned(false) }] : []),
    ...(browseQuery.trim() ? [{ key: "q", label: `“${browseQuery.trim()}”`, clear: () => setBrowseQuery("") }] : []),
  ];

  function clearBrowseFilters() {
    setBrowseCollection("all");
    setBrowseGenres([]);
    setBrowsePlatforms([]);
    setBrowsePrice("all");
    setHideOwned(false);
    setBrowseQuery("");
    setVisibleCount(PAGE_SIZE);
  }

  function toggleInList<T>(setter: (fn: (cur: T[]) => T[]) => void, value: T) {
    setter((cur) => (cur.includes(value) ? cur.filter((x) => x !== value) : [...cur, value]));
    setVisibleCount(PAGE_SIZE);
  }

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
    setBrowseGenres([genre]);
    setBrowseCollection("all");
    setVisibleCount(PAGE_SIZE);
    document.getElementById("explorar")?.scrollIntoView({ behavior: "smooth", block: "start" });
  }


  const heroWishlisted = heroGame
    ? heroGame.isWishlisted || wishlist.some((w) => w.slug === heroGame.slug)
    : false;
  const multiplayerGames = catalog.filter((g) => /coop|cartas|pvp|multi|party|online/i.test(`${g.category} ${g.tagline ?? ""}`));
  const onlineFriends = friends.filter((f) => f.isOnline);
  const visibleResults = browseResults.slice(0, visibleCount);
  const genreCounts = new Map(genres);

  return (
    <div className="space-y-12">
      {/* DESTAQUES: carrossel com trilho lateral */}
      {heroGame && (
        <section
          onMouseEnter={() => setIsCarouselPaused(true)}
          onMouseLeave={() => setIsCarouselPaused(false)}
          className="space-y-4"
        >
          <div className="grid gap-4 lg:grid-cols-[1fr_300px]">
            <div className="relative min-h-[340px] overflow-hidden rounded-3xl border border-slate-800 bg-gradient-to-br from-sky-600 to-indigo-600 md:min-h-[420px]">
              <Image
                key={heroGame.slug}
                src={gameImage(heroGame)}
                alt=""
                fill
                unoptimized
                priority
                className="object-cover"
              />
              <div className="absolute inset-0 bg-gradient-to-r from-[#0A0E17]/90 via-[#0A0E17]/50 to-transparent" />
              <div className="absolute inset-0 bg-gradient-to-t from-[#0A0E17] via-transparent to-transparent" />

              <div className="relative flex h-full min-h-[340px] flex-col justify-end gap-4 p-6 md:min-h-[420px] md:p-10">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="rounded-full border border-orange-500/50 bg-orange-500/15 px-2.5 py-0.5 text-[10px] font-extrabold tracking-wider text-orange-300">
                    EM DESTAQUE
                  </span>
                  {heroGame.supportsWebGl && (
                    <span className="rounded-full border border-sky-400/50 bg-sky-500/10 px-2.5 py-0.5 text-[10px] font-bold text-sky-300">
                      Jogue no navegador
                    </span>
                  )}
                  <span className="rounded-full border border-slate-600 bg-[#0A0E17]/60 px-2.5 py-0.5 text-[10px] font-bold text-slate-300">
                    {heroGame.category}
                  </span>
                </div>
                <h1 className="max-w-xl font-display text-4xl font-extrabold tracking-tight text-white md:text-5xl">
                  {heroGame.title}
                </h1>
                {heroGame.tagline && (
                  <p className="max-w-lg text-sm leading-relaxed text-slate-300 md:text-base">{heroGame.tagline}</p>
                )}
                <div className="flex flex-wrap items-center gap-3">
                  <Link
                    href={`/jogos/${encodeURIComponent(heroGame.slug)}`}
                    className="rounded-lg bg-orange-500 px-5 py-2.5 text-sm font-bold text-slate-950 transition hover:bg-orange-400"
                  >
                    {heroGame.isOwned && heroGame.supportsWebGl
                      ? "▶ Jogar no navegador"
                      : heroGame.isOwned
                        ? "▶ Jogar agora"
                        : "Ver jogo"}
                  </Link>
                  {!heroGame.isOwned && (
                    <button
                      type="button"
                      onClick={() => void toggleWishlist({ slug: heroGame.slug, title: heroGame.title }, heroWishlisted)}
                      className="rounded-lg border border-slate-700 bg-[#0A0E17]/80 px-4 py-2.5 text-sm font-semibold text-slate-200 hover:border-slate-500"
                    >
                      {heroWishlisted ? "♥ Na lista de desejos" : "♡ Lista de desejos"}
                    </button>
                  )}
                  <span className="text-xs">
                    {heroGame.isOwned ? (
                      <span className="text-emerald-400">Já na sua Biblioteca</span>
                    ) : (
                      <PriceTag game={heroGame} />
                    )}
                  </span>
                </div>
                {heroGames.length > 1 && (
                  <div className="flex gap-1.5">
                    {heroGames.map((item, idx) => (
                      <button
                        key={item.slug}
                        type="button"
                        aria-label={`Destaque ${idx + 1}: ${item.title}`}
                        onClick={() => setActiveSlideIndex(idx)}
                        className={`h-1.5 rounded-full transition-all ${
                          idx === safeSlideIndex ? "w-6 bg-orange-500" : "w-1.5 bg-slate-500"
                        }`}
                      />
                    ))}
                  </div>
                )}
              </div>

              {user?.isAdmin && (
                <button
                  type="button"
                  onClick={() => setIsAdminPanelOpen((open) => !open)}
                  className={`absolute right-4 top-4 rounded-lg border px-2.5 py-1 text-[11px] font-bold transition ${
                    isAdminPanelOpen
                      ? "border-amber-400 bg-amber-400/20 text-amber-200"
                      : "border-slate-600/80 bg-[#0A0E17]/70 text-slate-300 hover:border-amber-400"
                  }`}
                >
                  ★ Gerenciar destaques
                </button>
              )}
            </div>

            {/* Trilho lateral dos destaques */}
            <div className="hidden flex-col gap-2.5 lg:flex">
              {heroGames.slice(0, 5).map((item, idx) => {
                const active = idx === safeSlideIndex;
                return (
                  <button
                    key={item.slug}
                    type="button"
                    onClick={() => setActiveSlideIndex(idx)}
                    className={`flex flex-1 items-center gap-3 rounded-xl border p-2.5 text-left transition ${
                      active ? "border-orange-500 bg-[#162033]" : "border-slate-800 bg-[#111827] hover:border-slate-600"
                    }`}
                  >
                    <div className="relative h-14 w-20 shrink-0 overflow-hidden rounded-lg bg-[#0D1321]">
                      <Image src={gameImage(item)} alt="" fill unoptimized className="object-cover" />
                    </div>
                    <div className="min-w-0">
                      <b className={`block truncate text-sm ${active ? "text-white" : "text-slate-300"}`}>{item.title}</b>
                      <span className="text-[11px] text-slate-500">
                        {item.category}
                        {item.supportsWebGl ? " · WebGL" : ""}
                      </span>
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
                      {updatingSlug === item.slug ? "Salvando…" : item.isFeatured ? "★ Em destaque" : "☆ Normal"}
                    </span>
                  </button>
                ))}
              </div>
            </div>
          )}
        </section>
      )}

      {/* OFERTAS DA SEMANA: logo abaixo dos destaques */}
      {deals.length > 0 && (
        <section className="space-y-4">
          <SectionHeader kicker="Ofertas" title="Ofertas da semana" href="/loja" linkLabel="Ver todas as ofertas →" />
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
            {deals.slice(0, 4).map((game) => (
              <div key={game.slug} className="space-y-1.5">
                <ArtCard game={game} badge={`-${game.discountPercent}%`} />
                <p className="px-1 text-[11px]">
                  <span className="text-slate-500 line-through">de {formatPriceCents(game.priceCents)}</span>{" "}
                  <span className="text-emerald-400">economize {game.discountPercent}%</span>
                </p>
              </div>
            ))}
          </div>
        </section>
      )}

      {/* CONTINUAR JOGANDO (navegador + PC, com filtro) */}
      {user && library.some((item) => item.isOwned) && (
        <section className="space-y-4">
          <div className="flex flex-wrap items-end justify-between gap-4">
            <div>
              <span className="text-[11px] font-bold uppercase tracking-wider text-emerald-400">
                Histórico · Navegador + PC
              </span>
              <h2 className="font-heading text-2xl font-bold text-white">Continuar jogando</h2>
            </div>
            <div className="flex items-center gap-3">
              <div role="group" aria-label="Filtrar por plataforma" className="flex rounded-lg border border-slate-800 bg-[#0D1321] p-0.5">
                {(
                  [
                    ["all", "Tudo"],
                    ["webgl", "🌐 Navegador"],
                    ["pc", "🖥️ PC"],
                  ] as const
                ).map(([id, label]) => (
                  <button
                    key={id}
                    type="button"
                    aria-pressed={continueFilter === id}
                    onClick={() => setContinueFilter(id)}
                    className={`rounded-md px-2.5 py-1 text-[11px] font-semibold ${
                      continueFilter === id ? "bg-[#1f2937] text-white" : "text-slate-400 hover:text-slate-200"
                    }`}
                  >
                    {label}
                  </button>
                ))}
              </div>
              <Link href="/biblioteca" className="text-xs font-semibold text-sky-400 hover:underline">
                Ver biblioteca →
              </Link>
            </div>
          </div>
          {continuePlaying.length === 0 ? (
            <p className="rounded-xl border border-dashed border-slate-800 p-5 text-center text-sm text-slate-500">
              Nenhum jogo jogado nesta plataforma ainda.
            </p>
          ) : (
            <div className="grid gap-4 md:grid-cols-3">
              {continuePlaying.map((item) => {
                const card = catalog.find((g) => g.slug === item.slug);
                const lastPlatform = platformLabel(item.lastLaunchedPlatform);
                return (
                  <Link
                    key={item.slug}
                    href={`/jogos/${encodeURIComponent(item.slug)}`}
                    className="group flex items-center gap-3 rounded-xl border border-slate-800 bg-[#111827] p-3 transition hover:border-sky-400/60"
                  >
                    <div className="relative h-16 w-28 shrink-0 overflow-hidden rounded-lg bg-gradient-to-br from-indigo-500 to-orange-500">
                      <Image
                        src={card ? gameImage(card) : item.iconUrl || "/store/dash-and-crash.svg"}
                        alt=""
                        fill
                        unoptimized
                        className="object-cover"
                      />
                    </div>
                    <div className="min-w-0 flex-1">
                      <b className="block truncate text-sm text-white">
                        {item.title}
                        {item.isFavorite && <span className="ml-1.5 text-[11px] text-amber-300">★</span>}
                      </b>
                      <span className="block truncate text-[11px] text-slate-400">
                        {item.lastPlayedAtUtc ? `Jogou ${formatRelativeTime(item.lastPlayedAtUtc)}` : "Ainda não jogado"}
                        {item.totalPlaytimeSeconds > 0 ? ` · ${formatPlaytime(item.totalPlaytimeSeconds)} no total` : ""}
                      </span>
                      {lastPlatform && (
                        <span className={`text-[11px] ${lastPlatform === "PC" ? "text-sky-400" : "text-slate-500"}`}>
                          {lastPlatform === "PC" ? "🖥️ PC · abre o Launcher" : "🌐 Navegador · retoma na hora"}
                        </span>
                      )}
                    </div>
                    <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-orange-500 text-sm text-slate-950 transition group-hover:bg-orange-400">
                      ▶
                    </span>
                  </Link>
                );
              })}
            </div>
          )}
        </section>
      )}

      {/* MAIS VENDIDOS (compras pagas dos últimos 30 dias) */}
      {bestSellers.length > 0 && (
        <section className="space-y-4">
          <SectionHeader kicker="Mais vendidos" title="Os mais jogados da semana" href="#explorar" linkLabel="Ver ranking →" />
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
            {bestSellers.slice(0, 4).map((game) => (
              <ArtCard key={game.slug} game={game} />
            ))}
          </div>
        </section>
      )}

      {/* LANÇAMENTOS */}
      {newReleases.length > 0 && (
        <section className="space-y-4">
          <SectionHeader kicker="Novidades" title="Lançamentos" href="#explorar" linkLabel="Ver todos →" tone="text-violet-400" />
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
            {newReleases.map((game) => (
              <ArtCard key={game.slug} game={game} />
            ))}
          </div>
        </section>
      )}

      {/* GÊNEROS */}
      {genres.length > 0 && (
        <section className="space-y-4">
          <SectionHeader kicker="Categorias" title="Explore por gênero" tone="text-sky-400" />
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-6">
            {genres.map(([genre], idx) => (
              <button
                key={genre}
                type="button"
                onClick={() => pickGenre(genre)}
                className="flex items-center gap-3 rounded-xl border border-slate-800 bg-[#111827] px-4 py-3 text-left text-sm font-semibold text-slate-200 transition hover:border-sky-400/60 hover:text-white"
              >
                <span className={`h-5 w-1.5 rounded-full ${GENRE_ACCENTS[idx % GENRE_ACCENTS.length]}`} aria-hidden />
                {genre}
              </button>
            ))}
          </div>
        </section>
      )}

      {/* EXPLORAR TODOS OS JOGOS */}
      <section id="explorar" className="scroll-mt-24 space-y-4">
        <SectionHeader kicker="Catálogo completo" title="Explorar todos os jogos" tone="text-sky-400" />
        <div className="grid overflow-hidden rounded-2xl border border-slate-800 bg-[#0D1321] lg:grid-cols-[230px_1fr]">
          {/* FILTROS */}
          <aside className="space-y-5 border-b border-slate-800 p-4 lg:border-b-0 lg:border-r">
            <input
              type="search"
              value={browseQuery}
              onChange={(e) => {
                setBrowseQuery(e.target.value);
                setVisibleCount(PAGE_SIZE);
              }}
              placeholder="🔍 Buscar por nome, tag, produtora…"
              aria-label="Buscar no catálogo"
              className="w-full rounded-lg border border-slate-800 bg-[#111827] px-3 py-2 text-xs text-white placeholder:text-slate-500 focus:border-sky-400 focus:outline-none"
            />
            <FilterGroup title="Onde jogar">
              <div className="flex flex-wrap gap-1.5">
                {BROWSE_PLATFORMS.map((p) => (
                  <button
                    key={p.id}
                    type="button"
                    aria-pressed={browsePlatforms.includes(p.id)}
                    onClick={() => toggleInList(setBrowsePlatforms, p.id)}
                    className={chipClass(browsePlatforms.includes(p.id))}
                  >
                    {p.label}
                  </button>
                ))}
              </div>
            </FilterGroup>
            <FilterGroup title="Preço">
              {BROWSE_PRICES.map((p) => (
                <label key={p.id} className="flex cursor-pointer items-center gap-2 text-xs text-slate-300">
                  <input
                    type="radio"
                    name="browse-price"
                    checked={browsePrice === p.id}
                    onChange={() => {
                      setBrowsePrice(p.id);
                      setVisibleCount(PAGE_SIZE);
                    }}
                    className="accent-sky-400"
                  />
                  {p.label}
                </label>
              ))}
            </FilterGroup>
            {genres.length > 0 && (
              <FilterGroup title="Gêneros">
                {genres.map(([genre]) => (
                  <label key={genre} className="flex cursor-pointer items-center gap-2 text-xs text-slate-300">
                    <input
                      type="checkbox"
                      checked={browseGenres.includes(genre)}
                      onChange={() => toggleInList(setBrowseGenres, genre)}
                      className="accent-sky-400"
                    />
                    <span className="flex-1">{genre}</span>
                    <span className="font-mono-num text-[10px] text-slate-500">{genreCounts.get(genre)}</span>
                  </label>
                ))}
              </FilterGroup>
            )}
            {user && (
              <label className="flex cursor-pointer items-center gap-2.5 text-xs text-slate-300">
                <button
                  type="button"
                  role="switch"
                  aria-checked={hideOwned}
                  onClick={() => {
                    setHideOwned((v) => !v);
                    setVisibleCount(PAGE_SIZE);
                  }}
                  className={`relative h-5 w-9 shrink-0 rounded-full transition ${hideOwned ? "bg-sky-400" : "bg-slate-700"}`}
                >
                  <span
                    className={`absolute top-0.5 h-4 w-4 rounded-full bg-white transition-all ${hideOwned ? "left-[18px]" : "left-0.5"}`}
                  />
                </button>
                Ocultar jogos que já tenho
              </label>
            )}
          </aside>

          {/* RESULTADOS */}
          <div className="min-w-0 space-y-4 p-4">
            <div className="flex flex-wrap items-center gap-3 border-b border-slate-800">
              <div role="tablist" aria-label="Coleções" className="flex gap-4 overflow-x-auto">
                {BROWSE_COLLECTIONS.map((tab) => (
                  <button
                    key={tab.id}
                    type="button"
                    role="tab"
                    aria-selected={browseCollection === tab.id}
                    onClick={() => {
                      setBrowseCollection(tab.id);
                      setVisibleCount(PAGE_SIZE);
                    }}
                    className={`-mb-px shrink-0 border-b-2 pb-2.5 text-sm transition ${
                      browseCollection === tab.id
                        ? "border-orange-500 font-semibold text-white"
                        : "border-transparent text-slate-400 hover:text-slate-200"
                    }`}
                  >
                    {tab.label}
                  </button>
                ))}
              </div>
              <div className="mb-2 ml-auto flex items-center gap-2">
                <select
                  value={browseSort}
                  onChange={(e) => setBrowseSort(e.target.value as BrowseSort)}
                  aria-label="Ordenar por"
                  className="rounded-lg border border-slate-800 bg-[#111827] px-2.5 py-1.5 text-xs text-slate-200 focus:border-sky-400 focus:outline-none"
                >
                  {BROWSE_SORTS.map((s) => (
                    <option key={s.id} value={s.id}>
                      Ordenar: {s.label}
                    </option>
                  ))}
                </select>
                <div className="flex rounded-lg border border-slate-800 bg-[#111827] p-0.5" role="group" aria-label="Exibição">
                  {(["list", "grid"] as const).map((layout) => (
                    <button
                      key={layout}
                      type="button"
                      aria-pressed={browseLayout === layout}
                      title={layout === "list" ? "Lista" : "Grade"}
                      onClick={() => setBrowseLayout(layout)}
                      className={`rounded-md px-2 py-1 text-xs ${
                        browseLayout === layout ? "bg-[#1f2937] text-white" : "text-slate-500 hover:text-slate-200"
                      }`}
                    >
                      {layout === "list" ? "☰" : "▦"}
                    </button>
                  ))}
                </div>
              </div>
            </div>

            <div className="flex flex-wrap items-center gap-2 text-[11px]">
              <span className="font-mono-num text-slate-300">
                {browseResults.length} {browseResults.length === 1 ? "jogo" : "jogos"}
              </span>
              {activeChips.map((chip) => (
                <button
                  key={chip.key}
                  type="button"
                  onClick={chip.clear}
                  className="rounded-full border border-sky-400/50 bg-sky-400/10 px-2.5 py-0.5 text-sky-300 hover:border-sky-300"
                >
                  {chip.label} ✕
                </button>
              ))}
              {(activeChips.length > 0 || browseCollection !== "all") && (
                <button type="button" onClick={clearBrowseFilters} className="text-sky-400 hover:underline">
                  Limpar tudo
                </button>
              )}
            </div>

            {browseResults.length === 0 ? (
              <div className="rounded-xl border border-dashed border-slate-800 p-10 text-center">
                <p className="text-sm text-slate-300">Nenhum jogo encontrado com esses filtros.</p>
                <button type="button" onClick={clearBrowseFilters} className="mt-3 text-xs font-bold text-sky-400 hover:underline">
                  Limpar filtros
                </button>
              </div>
            ) : browseLayout === "list" ? (
              <ul className="space-y-3">
                {visibleResults.map((game) => (
                  <li key={game.slug}>
                    <BrowseRow game={game} />
                  </li>
                ))}
              </ul>
            ) : (
              <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
                {visibleResults.map((game) => (
                  <GameCard key={game.slug} game={game} />
                ))}
              </div>
            )}

            {browseResults.length > 0 && (
              <div className="flex items-center justify-center gap-3 pt-1">
                <span className="text-[11px] text-slate-500">
                  Mostrando {visibleResults.length} de {browseResults.length}
                </span>
                {visibleResults.length < browseResults.length && (
                  <button
                    type="button"
                    onClick={() => setVisibleCount((n) => n + PAGE_SIZE)}
                    className="rounded-lg bg-[#162033] px-4 py-2 text-xs font-semibold text-slate-200 hover:bg-[#1f2937]"
                  >
                    Carregar mais jogos
                  </button>
                )}
              </div>
            )}
          </div>
        </div>
      </section>

      {/* SALAS AO VIVO: faixa compacta no fim */}
      {multiplayerGames.length > 0 && (
        <section className="flex flex-wrap items-center gap-4 rounded-2xl border border-slate-800 bg-[#111827] px-5 py-4">
          <div className="mr-2">
            <b className="flex items-center gap-2 text-sm text-emerald-400">
              <span className="h-2 w-2 animate-pulse rounded-full bg-emerald-400" aria-hidden />
              Salas ao vivo
            </b>
            <span className="text-[11px] text-slate-500">
              {user && onlineFriends.length > 0
                ? `${onlineFriends.length} ${onlineFriends.length === 1 ? "amigo online" : "amigos online"} agora`
                : "Entre numa mesa em andamento"}
            </span>
          </div>
          <div className="flex flex-1 flex-wrap gap-2">
            {multiplayerGames.slice(0, 4).map((game) => (
              <Link
                key={game.slug}
                href={`/jogos/${encodeURIComponent(game.slug)}`}
                className="rounded-lg border border-slate-700 px-3 py-1.5 text-xs text-slate-200 hover:border-emerald-400/60"
              >
                {game.title} <span className="text-slate-500">· {game.category}</span>
              </Link>
            ))}
          </div>
          <Link href="/comunidade" className="rounded-lg bg-[#162033] px-3 py-1.5 text-xs text-slate-300 hover:text-white">
            Ver salas ›
          </Link>
        </section>
      )}
    </div>
  );
}

function chipClass(active: boolean) {
  return `rounded-full border px-2.5 py-1 text-[11px] font-semibold transition ${
    active ? "border-sky-400 bg-sky-400/15 text-sky-200" : "border-slate-700 text-slate-400 hover:border-slate-500"
  }`;
}

function FilterGroup({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="space-y-2">
      <span className="text-[10px] font-bold uppercase tracking-wider text-slate-500">{title}</span>
      <div className="space-y-1.5">{children}</div>
    </div>
  );
}

/** Card de arte grande (ofertas, mais vendidos, lançamentos). */
function ArtCard({ game, badge }: { game: StoreGameCard; badge?: string }) {
  return (
    <Link
      href={`/jogos/${encodeURIComponent(game.slug)}`}
      className="group block overflow-hidden rounded-xl border border-slate-800 bg-[#111827] transition hover:border-sky-400/60"
    >
      <div className="relative aspect-[16/8.5] bg-gradient-to-br from-indigo-500 to-slate-900">
        <Image
          src={gameImage(game)}
          alt=""
          fill
          unoptimized
          className="object-cover transition duration-300 group-hover:scale-[1.03]"
        />
        {badge && (
          <span className="absolute left-3 top-3 rounded-md bg-emerald-400 px-1.5 py-0.5 font-mono-num text-[11px] font-bold text-slate-950">
            {badge}
          </span>
        )}
      </div>
      <div className="flex items-start justify-between gap-3 px-4 py-3">
        <div className="min-w-0">
          <b className="block truncate text-sm text-white">{game.title}</b>
          <span className="text-[11px] text-slate-500">
            {game.category}
            {game.supportsWindows && !game.supportsWebGl ? " · Launcher" : game.supportsWebGl ? " · Navegador" : ""}
          </span>
        </div>
        <PriceTag game={game} compact />
      </div>
    </Link>
  );
}

/** Linha da lista do "Explorar": arte, descrição, tags, plataformas e ação. */
function BrowseRow({ game }: { game: StoreGameCard }) {
  const free = getEffectivePriceCents(game.priceCents, game.discountPercent) <= 0;
  return (
    <Link
      href={`/jogos/${encodeURIComponent(game.slug)}`}
      className={`group flex flex-col gap-4 rounded-xl border p-3 transition sm:flex-row ${
        game.isOwned ? "border-sky-400/40 bg-sky-400/[0.03]" : "border-slate-800 bg-[#111827]"
      } hover:border-sky-400`}
    >
      <div className="relative aspect-[16/9] w-full shrink-0 overflow-hidden rounded-lg bg-gradient-to-br from-sky-600 to-indigo-600 sm:w-60">
        <Image
          src={gameImage(game)}
          alt=""
          fill
          unoptimized
          className="object-cover transition duration-500 group-hover:scale-105"
        />
        {game.isOwned && (
          <span className="absolute left-2 top-2 rounded-full border border-sky-400/60 bg-[#0A0E17]/85 px-2 py-0.5 text-[10px] font-bold text-sky-300">
            ✓ Na Biblioteca
          </span>
        )}
      </div>
      <div className="min-w-0 flex-1 space-y-1.5">
        <b className="block text-base text-white">{game.title}</b>
        {game.tagline && <p className="line-clamp-2 text-xs text-slate-400">{game.tagline}</p>}
        <div className="flex flex-wrap items-center gap-1.5">
          <span className="rounded bg-[#162033] px-2 py-0.5 text-[11px] text-slate-300">{game.category}</span>
          {game.studio && <span className="text-[11px] text-slate-500">{game.studio.name}</span>}
        </div>
        <div className="flex gap-2 text-xs text-slate-400" aria-label="Plataformas">
          {game.supportsWebGl && <span title="Navegador">🌐</span>}
          {game.supportsWindows && <span title="PC">🖥️</span>}
          {game.supportsMobile && <span title="Mobile">📱</span>}
        </div>
      </div>
      <div className="flex shrink-0 flex-row items-center justify-between gap-2 sm:flex-col sm:items-end sm:justify-center">
        {!game.isOwned && <PriceTag game={game} />}
        <span
          className={`rounded-lg px-3.5 py-1.5 text-xs font-bold text-slate-950 ${
            game.isOwned || free ? "bg-orange-500 group-hover:bg-orange-400" : "bg-sky-400 group-hover:bg-sky-300"
          }`}
        >
          {game.isOwned ? "▶ Jogar" : free ? "▶ Jogar grátis" : "🛒 Comprar"}
        </span>
      </div>
    </Link>
  );
}
