"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import { GameCard } from "@/components/game-card";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import type { StudioDetail } from "@/lib/platform-types";

export default function StudioPage() {
  const params = useParams<{ slug: string }>();
  const slug = decodeURIComponent(params.slug);
  const { user, pushToast } = usePlatform();

  const [studio, setStudio] = useState<StudioDetail | null>(null);
  const [loading, setLoading] = useState(true);
  const [query, setQuery] = useState("");
  const [togglingFollow, setTogglingFollow] = useState(false);

  useEffect(() => {
    void apiFetch<StudioDetail>(`/api/platform/studios/${encodeURIComponent(slug)}`)
      .then(setStudio)
      // Only studios that exist in the catalog; no demo data.
      .catch(() => setStudio(null))
      .finally(() => setLoading(false));
  }, [slug, user?.userId]);

  const filteredGames = useMemo(() => {
    if (!studio) return [];
    const q = query.trim().toLowerCase();
    if (!q) return studio.games;
    return studio.games.filter((g) =>
      `${g.title} ${g.tagline ?? ""} ${g.category}`.toLowerCase().includes(q),
    );
  }, [query, studio]);

  async function handleFollowToggle() {
    if (!studio) return;
    if (!user) {
      pushToast({
        title: "Entre na sua conta",
        body: "Faça login para seguir produtoras e estúdios.",
        tone: "warning",
        actionHref: "/entrar",
        actionLabel: "Entrar",
      });
      return;
    }

    setTogglingFollow(true);
    try {
      await apiFetch(`/api/platform/studios/${encodeURIComponent(studio.slug)}/follow`, {
        method: studio.isFollowing ? "DELETE" : "POST",
      });
      setStudio((cur) =>
        cur
          ? {
              ...cur,
              isFollowing: !cur.isFollowing,
              followerCount: cur.followerCount + (cur.isFollowing ? -1 : 1),
            }
          : cur,
      );
    } catch (err) {
      pushToast({
        title: "Não foi possível atualizar",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setTogglingFollow(false);
    }
  }

  if (!studio && loading) {
    return <div className="text-sm text-slate-400">Carregando produtora…</div>;
  }

  if (!studio) {
    return (
      <div className="rounded-2xl border border-dashed border-slate-700 bg-[#111827] p-12 text-center">
        <h1 className="font-display text-2xl font-extrabold text-white">Produtora não encontrada</h1>
        <Link href="/loja" className="mt-4 inline-block text-sm font-bold text-sky-400">
          ← Voltar para a Loja
        </Link>
      </div>
    );
  }

  return (
    <div className="mx-auto max-w-5xl space-y-8">
      <div className="text-xs text-slate-400">
        <Link href="/loja" className="hover:text-white">
          ← Voltar para a Loja
        </Link>
      </div>

      {/* BANNER CENTRALIZADO DA PRODUTORA */}
      <section className="overflow-hidden rounded-3xl border border-slate-800 bg-gradient-to-br from-[#0F172A] via-[#1E3A8A]/60 to-[#431407]/60 p-8 text-center">
        <div className="mx-auto flex h-20 w-20 items-center justify-center rounded-2xl border-2 border-sky-400 bg-[#111827] font-display text-2xl font-extrabold text-orange-400 shadow-lg">
          {studio.name.slice(0, 2).toUpperCase()}
        </div>
        <div className="mt-4 flex items-center justify-center gap-2">
          <h1 className="font-display text-3xl font-extrabold text-white">{studio.name}</h1>
          {studio.isVerified && (
            <span className="rounded-full bg-sky-400/20 px-2.5 py-0.5 text-[10px] font-extrabold text-sky-300 border border-sky-400/40">
              ESTÚDIO VERIFICADO ✓
            </span>
          )}
        </div>
        <p className="mx-auto mt-2 max-w-2xl text-sm text-slate-300">
          {studio.description}
        </p>
        <div className="mt-5 flex flex-wrap items-center justify-center gap-4 text-xs">
          <span className="font-mono-num font-bold text-slate-200">
            {studio.followerCount.toLocaleString("pt-BR")} seguidores · {studio.games.length} jogos publicados
          </span>
          <button
            type="button"
            disabled={togglingFollow}
            onClick={() => void handleFollowToggle()}
            className={`rounded-xl px-5 py-2 font-extrabold transition ${
              studio.isFollowing
                ? "border border-slate-600 bg-[#111827] text-sky-300"
                : "bg-orange-500 text-slate-950 hover:bg-orange-400"
            }`}
          >
            {studio.isFollowing ? "✓ Seguindo Estúdio" : "+ Seguir Estúdio"}
          </button>
        </div>
      </section>

      {/* BUSCA INTERNA & VITRINE CENTRALIZADA DE JOGOS DA PRODUTORA */}
      <section className="space-y-5">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <h2 className="font-display text-2xl font-extrabold text-white">
            Jogos de {studio.name}
          </h2>
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="Filtrar títulos deste estúdio…"
            className="w-full max-w-xs rounded-xl border border-slate-700 bg-[#111827] px-3.5 py-2 text-xs text-white outline-none focus:border-sky-400"
          />
        </div>

        <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
          {filteredGames.map((game) => (
            <GameCard key={game.slug} game={game} />
          ))}
        </div>
      </section>
    </div>
  );
}
