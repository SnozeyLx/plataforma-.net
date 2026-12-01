"use client";

import Image from "next/image";
import Link from "next/link";
import { useEffect, useMemo, useState } from "react";
import { GameCard } from "@/components/game-card";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import type { StoreGameCard } from "@/lib/platform-types";
import { formatPriceCents, games as fallbackGames, toStoreGameCard } from "@/lib/store-catalog";

export default function HomePage() {
  const { user, wishlist } = usePlatform();
  const [liveGames, setLiveGames] = useState<StoreGameCard[]>([]);

  useEffect(() => {
    void apiFetch<StoreGameCard[]>("/api/platform/store/games")
      .then(setLiveGames)
      .catch(() => setLiveGames([]));
  }, [user?.userId]);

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

  const heroGame = catalog.find((g) => g.slug === "dash-and-crash") ?? catalog[0];
  const pokerSpotlight = catalog.find((g) => g.slug === "poker-party");
  const webglGames = catalog.filter((g) => g.supportsWebGl);
  const offers = catalog.filter((g) => g.discountPercent > 0 || g.priceCents === 0);

  return (
    <div className="space-y-10">
      {/* HERO DESTAQUE LIMPO (SEM ECONOMIA / SEM PRODUTORAS NA HOME) */}
      {heroGame && (
        <section className="relative overflow-hidden rounded-3xl border border-slate-800 bg-gradient-to-br from-[#0F172A] via-[#162033] to-[#431407] p-6 md:p-10">
          <div className="grid items-center gap-8 lg:grid-cols-[1.25fr_1fr]">
            <div className="space-y-4">
              <div className="flex flex-wrap items-center gap-2">
                <span className="rounded-full bg-orange-500/20 px-3 py-1 text-[11px] font-extrabold tracking-wider text-orange-300 border border-orange-500/40">
                  EM DESTAQUE · JOGUE NO NAVEGADOR
                </span>
                <span className="rounded-full bg-sky-500/15 px-3 py-1 text-[11px] font-bold text-sky-300">
                  WebGL + Launcher Windows
                </span>
              </div>
              <h1 className="font-display text-3xl font-extrabold tracking-tight text-white md:text-5xl">
                {heroGame.title}
              </h1>
              <p className="max-w-xl text-sm leading-relaxed text-slate-300 md:text-base">
                {heroGame.tagline ??
                  "Acelere direto no navegador sem instalação ou baixe pelo Launcher Windows com conquistas e chat 1:1 integrados."}
              </p>
              <div className="flex flex-wrap items-center gap-3 pt-2">
                <Link
                  href={`/jogos/${encodeURIComponent(heroGame.slug)}`}
                  className="rounded-xl bg-orange-500 px-6 py-3 text-sm font-extrabold text-slate-950 transition hover:bg-orange-400"
                >
                  {heroGame.isOwned ? "Abrir Página & Jogar ▶" : "Ver Jogo na Loja"}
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
            </div>

            <Link
              href={`/jogos/${encodeURIComponent(heroGame.slug)}`}
              className="relative block h-64 overflow-hidden rounded-2xl border border-slate-700/80 bg-[#0A0E17]"
            >
              <Image
                src={heroGame.bannerUrl || "/store/dash-and-crash.svg"}
                alt={heroGame.title}
                fill
                unoptimized
                className="object-cover"
              />
              <div className="absolute bottom-3 right-3 rounded-xl bg-[#0A0E17]/90 px-3.5 py-2 text-xs font-extrabold text-emerald-400 border border-slate-700">
                {heroGame.isOwned ? "✓ Liberado na Biblioteca" : formatPriceCents(heroGame.priceCents)}
              </div>
            </Link>
          </div>
        </section>
      )}

      {/* LANÇAMENTO EM DESTAQUE: POKER PARTY */}
      {pokerSpotlight && (
        <section className="relative overflow-hidden rounded-3xl border border-amber-500/35 bg-gradient-to-r from-[#111827] via-[#1B1726] to-[#2B1D12] p-6 md:p-8">
          <div className="grid items-center gap-6 lg:grid-cols-[1.35fr_1fr]">
            <div className="space-y-3">
              <div className="flex flex-wrap items-center gap-2">
                <span className="rounded-full border border-amber-400/50 bg-amber-500/20 px-3 py-1 text-[11px] font-extrabold tracking-wider text-amber-300">
                  NOVO LANÇAMENTO · GRATUITO
                </span>
                <span className="rounded-full bg-emerald-500/15 px-3 py-1 text-[11px] font-bold text-emerald-300">
                  Mesas Online Coop + WebGL + Windows
                </span>
              </div>
              <h2 className="font-display text-2xl font-extrabold tracking-tight text-white md:text-4xl">
                {pokerSpotlight.title}
              </h2>
              <p className="max-w-2xl text-sm leading-relaxed text-slate-300">
                {pokerSpotlight.tagline ??
                  "Texas Hold'em multiplayer no bar do porão. Crie salas online, personalize seu avatar e jogue direto no navegador."}
              </p>
              <div className="flex flex-wrap items-center gap-3 pt-1">
                <Link
                  href={`/jogos/${encodeURIComponent(pokerSpotlight.slug)}`}
                  className="rounded-xl bg-amber-400 px-5 py-2.5 text-sm font-extrabold text-slate-950 transition hover:bg-amber-300"
                >
                  {pokerSpotlight.isOwned ? "Abrir Poker Party & Jogar ▶" : "Resgatar Grátis (R$ 0,00)"}
                </Link>
                <span className="text-xs font-semibold text-slate-400">
                  Vertex Lab Studio · Cartas
                </span>
              </div>
            </div>

            <Link
              href={`/jogos/${encodeURIComponent(pokerSpotlight.slug)}`}
              className="relative block h-52 overflow-hidden rounded-2xl border border-amber-500/30 bg-[#0A0E17]"
            >
              <Image
                src={pokerSpotlight.bannerUrl || pokerSpotlight.iconUrl || "/store/poker-party.svg"}
                alt={pokerSpotlight.title}
                fill
                unoptimized
                className="object-cover"
              />
              <div className="absolute bottom-3 right-3 rounded-xl border border-slate-700 bg-[#0A0E17]/90 px-3.5 py-2 text-xs font-extrabold text-emerald-400">
                {pokerSpotlight.isOwned
                  ? "✓ Liberado na Biblioteca"
                  : formatPriceCents(pokerSpotlight.priceCents)}
              </div>
            </Link>
          </div>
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
          <Link href="/loja?platform=webgl" className="text-xs font-bold text-sky-400 hover:underline">
            Ver todos WebGL →
          </Link>
        </div>
        <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
          {webglGames.slice(0, 4).map((game) => (
            <GameCard key={game.slug} game={game} />
          ))}
        </div>
      </section>

      {/* SEÇÃO: DESTAQUES & OFERTAS */}
      <section className="space-y-4">
        <div className="flex items-end justify-between gap-4">
          <div>
            <span className="text-[11px] font-bold uppercase tracking-wider text-sky-400">
              VITRINE DA LOJA
            </span>
            <h2 className="font-display text-2xl font-extrabold text-white">
              Destaques, Gratuitos &amp; Ofertas
            </h2>
          </div>
          <Link href="/loja" className="text-xs font-bold text-sky-400 hover:underline">
            Abrir busca e filtros →
          </Link>
        </div>
        <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
          {offers.map((game) => (
            <GameCard key={game.slug} game={game} />
          ))}
        </div>
      </section>
    </div>
  );
}
