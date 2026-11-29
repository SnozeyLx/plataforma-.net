"use client";

import Link from "next/link";
import { usePlatform } from "@/components/platform-provider";

export default function CommunityPage() {
  const { setActiveDrawer, friends } = usePlatform();

  return (
    <div className="space-y-8">
      <section className="rounded-3xl border border-slate-800 bg-gradient-to-r from-[#0F172A] via-[#1E3A8A]/70 to-[#0F766E]/40 p-8">
        <span className="text-[11px] font-extrabold uppercase tracking-wider text-sky-300">
          COMUNIDADE ON FIRE
        </span>
        <h1 className="font-display mt-2 text-3xl font-extrabold text-white">
          Campeonatos, Placares &amp; Jogadores
        </h1>
        <p className="mt-2 max-w-2xl text-sm text-slate-300">
          Acompanhe eventos da temporada, encontre novos amigos pela gamertag e converse no chat 1:1.
          Convites para partidas acontecem diretamente dentro de cada jogo.
        </p>
        <div className="mt-5 flex flex-wrap gap-3">
          <button
            type="button"
            onClick={() => setActiveDrawer("friends")}
            className="rounded-xl bg-orange-500 px-5 py-2.5 text-xs font-extrabold text-slate-950"
          >
            Buscar Jogadores &amp; Amigos ({friends.length})
          </button>
          <Link
            href="/chat"
            className="rounded-xl border border-slate-600 bg-[#0A0E17]/70 px-5 py-2.5 text-xs font-bold text-sky-300"
          >
            Abrir Chat Completo
          </Link>
        </div>
      </section>

      <div className="grid gap-5 md:grid-cols-2">
        <div className="rounded-2xl border border-slate-800 bg-[#111827] p-6">
          <span className="text-[10px] font-extrabold text-orange-400">TEMPORADA ATIVA</span>
          <h2 className="font-display mt-1 text-xl font-extrabold text-white">
            Copa Dash &amp; Crash · Temporada 01
          </h2>
          <p className="mt-2 text-xs text-slate-300">
            Suba no placar global jogando direto no navegador (WebGL) ou pelo Launcher Windows.
          </p>
          <Link
            href="/jogos/dash-and-crash"
            className="mt-4 inline-block rounded-xl bg-sky-400 px-4 py-2 text-xs font-extrabold text-slate-950"
          >
            Ir para Dash &amp; Crash →
          </Link>
        </div>

        <div className="rounded-2xl border border-slate-800 bg-[#111827] p-6">
          <span className="text-[10px] font-extrabold text-sky-400">ESTÚDIOS EM DESTAQUE</span>
          <h2 className="font-display mt-1 text-xl font-extrabold text-white">
            Vertex Lab Studio
          </h2>
          <p className="mt-2 text-xs text-slate-300">
            Conheça a página oficial do estúdio com todos os jogos publicados e novidades.
          </p>
          <Link
            href="/produtoras/vertex-lab"
            className="mt-4 inline-block rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-xs font-bold text-white"
          >
            Visitar Produtora →
          </Link>
        </div>
      </div>
    </div>
  );
}
