"use client";

import { useRouter, useSearchParams } from "next/navigation";
import { Suspense, useEffect, useMemo, useState } from "react";
import { GameCard } from "@/components/game-card";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import type { StoreGameCard } from "@/lib/platform-types";
import {
  gameCategories,
  games as fallbackGames,
  toStoreGameCard,
} from "@/lib/store-catalog";

function StoreCatalogContent() {
  const params = useSearchParams();
  return <StoreCatalogInner key={params.toString()} />;
}

function StoreCatalogInner() {
  const router = useRouter();
  const params = useSearchParams();
  const { user, wishlist } = usePlatform();

  const [query, setQuery] = useState(params.get("q") ?? "");
  const [category, setCategory] = useState("Todos");
  const [platform, setPlatform] = useState(params.get("platform") ?? "all");
  const [wishlistOnly, setWishlistOnly] = useState(params.get("wishlist") === "1");
  const [liveGames, setLiveGames] = useState<StoreGameCard[]>([]);

  useEffect(() => {
    const qs = new URLSearchParams();
    if (query.trim()) qs.set("q", query.trim());
    if (category !== "Todos") qs.set("category", category);
    if (platform !== "all") qs.set("platform", platform);

    void apiFetch<StoreGameCard[]>(`/api/platform/store/games?${qs.toString()}`)
      .then(setLiveGames)
      .catch(() => setLiveGames([]));
  }, [category, platform, query, user?.userId]);

  const mergedGames = useMemo(() => {
    // Only games that exist in the published catalog (API). Local data only fills in missing artwork.
    const artwork = new Map(fallbackGames.map((game) => [game.slug, toStoreGameCard(game)]));
    const bySlug = new Map<string, StoreGameCard>();
    for (const live of liveGames) {
      const base = artwork.get(live.slug);
      bySlug.set(live.slug, {
        ...base,
        ...live,
        iconUrl: live.iconUrl ?? base?.iconUrl ?? null,
        bannerUrl: live.bannerUrl ?? base?.bannerUrl ?? null,
      });
    }

    const q = query.trim().toLowerCase();
    return Array.from(bySlug.values()).filter((game) => {
      if (category !== "Todos" && game.category !== category) return false;
      if (platform === "webgl" && !game.supportsWebGl) return false;
      if (platform === "pc" && !game.supportsWindows) return false;
      if (platform === "mobile" && !game.supportsMobile) return false;
      if (wishlistOnly && !wishlist.some((w) => w.slug === game.slug) && !game.isWishlisted) {
        return false;
      }
      if (q) {
        const text = `${game.title} ${game.tagline ?? ""} ${game.category}`.toLowerCase();
        if (!text.includes(q)) return false;
      }
      return true;
    });
  }, [category, liveGames, platform, query, wishlist, wishlistOnly]);

  function clearFilters() {
    setQuery("");
    setCategory("Todos");
    setPlatform("all");
    setWishlistOnly(false);
    router.replace("/loja");
  }

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-end justify-between gap-4 border-b border-slate-800 pb-5">
        <div>
          <span className="text-[11px] font-bold uppercase tracking-wider text-sky-400">
            CATÁLOGO DA LOJA ON FIRE
          </span>
          <h1 className="font-display text-3xl font-extrabold text-white">
            {wishlistOnly ? "Sua Lista de Desejos" : "Explorar Jogos"}
          </h1>
        </div>
        <button
          type="button"
          onClick={() => setWishlistOnly((cur) => !cur)}
          className={`rounded-xl border px-4 py-2 text-xs font-bold ${
            wishlistOnly
              ? "border-orange-500 bg-orange-500/20 text-orange-300"
              : "border-slate-700 bg-[#111827] text-slate-300"
          }`}
        >
          ♡ Lista de Desejos ({wishlist.length})
        </button>
      </div>

      {/* BARRA DE BUSCA & FILTROS */}
      <div className="grid gap-3 rounded-2xl border border-slate-800 bg-[#111827] p-4 md:grid-cols-[1.4fr_auto_auto]">
        <input
          type="search"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Buscar por nome do jogo, gênero ou palavra-chave…"
          className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2.5 text-sm text-white outline-none focus:border-sky-400"
        />

        <div className="flex flex-wrap gap-1.5">
          {gameCategories.map((cat) => (
            <button
              key={cat}
              type="button"
              onClick={() => setCategory(cat)}
              className={`rounded-xl px-3 py-2 text-xs font-bold ${
                category === cat
                  ? "bg-sky-400 text-slate-950"
                  : "border border-slate-700 bg-[#162033] text-slate-300"
              }`}
            >
              {cat}
            </button>
          ))}
        </div>

        <select
          value={platform}
          onChange={(e) => setPlatform(e.target.value)}
          className="rounded-xl border border-slate-700 bg-[#162033] px-3 py-2 text-xs font-bold text-slate-200 outline-none"
        >
          <option value="all">Todas as plataformas</option>
          <option value="webgl">Jogar no Navegador (WebGL)</option>
          <option value="pc">PC Windows (Launcher)</option>
          <option value="mobile">Mobile</option>
        </select>
      </div>

      {/* RESULTADOS OU EMPTY STATE */}
      {mergedGames.length === 0 ? (
        <div className="rounded-2xl border border-dashed border-slate-700 bg-[#111827] p-10 text-center">
          <h2 className="font-display text-xl font-extrabold text-white">
            Nenhum jogo encontrado
          </h2>
          <p className="mt-2 text-sm text-slate-400">
            {wishlistOnly
              ? "Você ainda não salvou jogos na sua Lista de Desejos."
              : "Não encontramos resultados para os filtros atuais."}
          </p>
          <button
            type="button"
            onClick={clearFilters}
            className="mt-4 rounded-xl bg-sky-400 px-5 py-2.5 text-xs font-extrabold text-slate-950"
          >
            Limpar Filtros
          </button>
        </div>
      ) : (
        <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
          {mergedGames.map((game) => (
            <GameCard key={game.slug} game={game} />
          ))}
        </div>
      )}
    </div>
  );
}

export default function StorePage() {
  return (
    <Suspense fallback={<div className="text-sm text-slate-400">Carregando loja…</div>}>
      <StoreCatalogContent />
    </Suspense>
  );
}
