"use client";

import Image from "next/image";
import Link from "next/link";
import { usePlatform } from "@/components/platform-provider";
import type { StoreGameCard } from "@/lib/platform-types";
import { formatPriceCents } from "@/lib/store-catalog";

export function GameCard({
  game,
  wishlistedOverride,
  onToggleWishlist,
}: {
  game: StoreGameCard;
  wishlistedOverride?: boolean;
  onToggleWishlist?: (slug: string, nextValue: boolean) => void;
}) {
  const { wishlist, toggleWishlist, addToCart } = usePlatform();
  const isWishlisted =
    wishlistedOverride ??
    (game.isWishlisted || wishlist.some((w) => w.slug === game.slug));

  async function handleHeartClick() {
    const next = await toggleWishlist(
      { slug: game.slug, title: game.title },
      isWishlisted,
    );
    onToggleWishlist?.(game.slug, next);
  }

  return (
    <article className="group flex flex-col overflow-hidden rounded-2xl border border-slate-800 bg-[#111827] transition hover:border-sky-400/60">
      <Link href={`/jogos/${encodeURIComponent(game.slug)}`} className="relative block h-44 bg-[#0D1321]">
        <Image
          src={game.bannerUrl || game.iconUrl || "/store/dash-and-crash.svg"}
          alt={game.title}
          fill
          unoptimized
          className="object-cover transition duration-300 group-hover:scale-[1.03]"
        />
        <div className="absolute inset-x-0 top-0 flex items-center justify-between p-3">
          <div className="flex flex-wrap gap-1.5">
            {game.supportsWebGl && (
              <span className="rounded-full bg-orange-500 px-2.5 py-0.5 text-[10px] font-extrabold text-slate-950">
                WebGL
              </span>
            )}
            {game.supportsWindows && (
              <span className="rounded-full bg-[#0A0E17]/85 px-2.5 py-0.5 text-[10px] font-bold text-slate-200 border border-slate-700">
                PC
              </span>
            )}
            {game.supportsMobile && (
              <span className="rounded-full bg-[#0A0E17]/85 px-2.5 py-0.5 text-[10px] font-bold text-slate-200 border border-slate-700">
                Mobile
              </span>
            )}
          </div>
          {game.discountPercent > 0 && (
            <span className="rounded-lg bg-emerald-400 px-2 py-0.5 font-mono-num text-[11px] font-extrabold text-slate-950">
              -{game.discountPercent}%
            </span>
          )}
        </div>
      </Link>

      <div className="flex flex-1 flex-col gap-2 p-4">
        <div className="flex items-start justify-between gap-2">
          <div>
            <span className="text-[10px] font-bold uppercase tracking-wider text-sky-400">
              {game.category}
            </span>
            <Link
              href={`/jogos/${encodeURIComponent(game.slug)}`}
              className="font-display block text-lg font-extrabold text-white hover:text-sky-300"
            >
              {game.title}
            </Link>
          </div>
          <button
            type="button"
            onClick={() => void handleHeartClick()}
            title={isWishlisted ? "Remover da Lista de Desejos" : "Salvar na Lista de Desejos"}
            className={`rounded-lg border px-2 py-1 text-xs font-bold transition ${
              isWishlisted
                ? "border-orange-500 bg-orange-500/20 text-orange-400"
                : "border-slate-700 bg-[#162033] text-slate-400 hover:text-white"
            }`}
          >
            {isWishlisted ? "♥" : "♡"}
          </button>
        </div>

        <p className="line-clamp-2 text-xs text-slate-400">
          {game.tagline ?? "Aventure-se na plataforma ON FIRE."}
        </p>

        <div className="mt-auto flex items-center justify-between gap-2 border-t border-slate-800/80 pt-3">
          <div>
            {game.isOwned ? (
              <span className="text-xs font-bold text-emerald-400">✓ Na sua Biblioteca</span>
            ) : (
              <div className="flex items-baseline gap-1.5">
                {game.discountPercent > 0 && game.priceCents > 0 && (
                  <span className="font-mono-num text-[11px] text-slate-500 line-through">
                    {formatPriceCents(game.priceCents)}
                  </span>
                )}
                <span className="font-mono-num text-sm font-extrabold text-white">
                  {formatPriceCents(game.priceCents, game.discountPercent)}
                </span>
              </div>
            )}
          </div>

          {game.isOwned ? (
            <Link
              href={`/jogos/${encodeURIComponent(game.slug)}`}
              className="rounded-xl bg-orange-500 px-3.5 py-1.5 text-xs font-extrabold text-slate-950 hover:bg-orange-400"
            >
              {game.supportsWebGl ? "Jogar ▶" : "Abrir"}
            </Link>
          ) : (
            <button
              type="button"
              onClick={() =>
                addToCart({
                  id: game.slug,
                  slug: game.slug,
                  title: game.title,
                  priceCents: game.priceCents,
                  discountPercent: game.discountPercent,
                  subtitle: game.supportsWebGl ? "Inclui WebGL + PC" : "Download Digital",
                })
              }
              className="rounded-xl border border-sky-400/50 bg-[#162033] px-3 py-1.5 text-xs font-bold text-sky-300 hover:bg-sky-400 hover:text-slate-950"
            >
              + Carrinho
            </button>
          )}
        </div>
      </div>
    </article>
  );
}
