"use client";

import Link from "next/link";
import { useEffect, useMemo, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { tryOpenGameInLauncher } from "@/lib/launcher-protocol";
import { apiFetch } from "@/lib/platform-api";
import type { GameLibraryItem } from "@/lib/platform-types";

type LibraryTab = "all" | "installed" | "downloads" | "favorites";

export default function LibraryPage() {
  const { user, loadingAuth, pushToast } = usePlatform();
  const [tab, setTab] = useState<LibraryTab>("all");
  const [items, setItems] = useState<GameLibraryItem[]>([]);
  const [loadedForUserId, setLoadedForUserId] = useState<string | null>(null);
  const [isDownloadingPaused, setIsDownloadingPaused] = useState(false);
  const [launcherNeededSlug, setLauncherNeededSlug] = useState<string | null>(null);

  const loading = Boolean(user && loadedForUserId !== user.userId);

  useEffect(() => {
    if (!user) return;
    let active = true;
    void apiFetch<GameLibraryItem[]>("/api/platform/library")
      .then((res) => {
        if (active) setItems(res);
      })
      .catch(() => {
        if (active) setItems([]);
      })
      .finally(() => {
        if (active) setLoadedForUserId(user.userId);
      });
    return () => {
      active = false;
    };
  }, [user]);

  const filtered = useMemo(() => {
    if (tab === "favorites") return items.filter((i) => i.isFavorite);
    if (tab === "installed") return items.filter((i) => i.windowsBuildAvailable || i.webGlBuildAvailable);
    return items;
  }, [items, tab]);

  async function toggleFavorite(slug: string, current: boolean) {
    const next = !current;
    setItems((cur) => cur.map((i) => (i.slug === slug ? { ...i, isFavorite: next } : i)));
    try {
      await apiFetch(`/api/platform/library/${encodeURIComponent(slug)}/favorite`, {
        method: "PUT",
        body: JSON.stringify({ isFavorite: next }),
      });
    } catch (err) {
      setItems((cur) => cur.map((i) => (i.slug === slug ? { ...i, isFavorite: current } : i)));
      pushToast({
        title: "Erro ao atualizar favorito",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    }
  }

  function handleOpenInLauncher(slug: string, title: string) {
    setLauncherNeededSlug(null);
    pushToast({
      title: "Abrindo ON FIRE Launcher…",
      body: `Tentando iniciar ${title} pelo Launcher Desktop.`,
      tone: "info",
    });
    tryOpenGameInLauncher(slug, () => {
      setLauncherNeededSlug(slug);
    });
  }

  async function handleDownloadWindows(slug: string) {
    try {
      const res = await apiFetch<{ url: string }>(
        `/api/platform/games/${encodeURIComponent(slug)}/access?platform=windows`,
      );
      window.open(res.url, "_blank", "noopener,noreferrer");
    } catch (err) {
      pushToast({
        title: "Build PC indisponível",
        body: err instanceof Error ? err.message : undefined,
        tone: "warning",
      });
    }
  }

  if (loadingAuth) {
    return <div className="py-12 text-sm text-slate-400">Carregando biblioteca…</div>;
  }

  if (!user) {
    return (
      <div className="mx-auto max-w-xl rounded-3xl border border-slate-800 bg-[#111827] p-8 text-center">
        <h1 className="font-display text-2xl font-extrabold text-white">Sua Biblioteca de Jogos</h1>
        <p className="mt-2 text-sm text-slate-400">
          Faça login para acessar seus jogos adquiridos, favoritos, downloads e jogar via WebGL.
        </p>
        <Link
          href="/entrar"
          className="mt-5 inline-block rounded-xl bg-orange-500 px-6 py-2.5 text-sm font-extrabold text-slate-950"
        >
          Entrar na ON FIRE
        </Link>
      </div>
    );
  }

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <span className="text-[11px] font-bold uppercase tracking-wider text-sky-400">
            COLEÇÃO UNIFICADA · WEB &amp; LAUNCHER
          </span>
          <h1 className="font-display text-3xl font-extrabold text-white">Minha Biblioteca</h1>
        </div>
        <Link
          href="/launcher"
          className="rounded-xl border border-slate-700 bg-[#111827] px-4 py-2 text-xs font-bold text-slate-200 hover:border-orange-500"
        >
          Baixar Launcher Windows
        </Link>
      </div>

      {/* ABAS: TODOS | INSTALADOS | DOWNLOADS | FAVORITOS */}
      <div className="flex flex-wrap gap-2 text-xs font-bold">
        {(
          [
            { id: "all", label: `Todos (${items.length})` },
            { id: "installed", label: "Instalados / Web" },
            { id: "downloads", label: "Downloads" },
            { id: "favorites", label: `Favoritos (★ ${items.filter((i) => i.isFavorite).length})` },
          ] as const
        ).map((t) => (
          <button
            key={t.id}
            type="button"
            onClick={() => setTab(t.id)}
            className={`rounded-xl px-4 py-2 ${
              tab === t.id
                ? "border border-sky-400/50 bg-[#162033] text-sky-400"
                : "border border-slate-800 bg-[#111827] text-slate-400 hover:text-white"
            }`}
          >
            {t.label}
          </button>
        ))}
      </div>

      {tab === "downloads" ? (
        /* ABA DOWNLOADS LIMPA: SÓ %, QUANTO FALTA EM GB E TEMPO RESTANTE */
        <div className="space-y-4">
          <div className="rounded-2xl border border-sky-500/40 bg-[#111827] p-5">
            <div className="flex flex-wrap items-center justify-between gap-4">
              <div>
                <b className="font-display text-lg text-white">
                  Launcher Windows · Gerenciador de Downloads
                </b>
                <p className="text-xs text-slate-400">
                  No navegador os jogos abrem via WebGL sem download. Para instalar no PC, acompanhe
                  aqui ou pelo Launcher Desktop.
                </p>
              </div>
              <button
                type="button"
                onClick={() => setIsDownloadingPaused((cur) => !cur)}
                className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-xs font-bold text-slate-200"
              >
                {isDownloadingPaused ? "Retomar Fila" : "Pausar Fila"}
              </button>
            </div>

            {items.length > 0 && (
              <div className="mt-4 rounded-xl border border-slate-800 bg-[#162033] p-4">
                <div className="flex items-center justify-between text-xs">
                  <b className="text-white">{items[0].title}</b>
                  <span className="font-mono-num font-bold text-emerald-400">100% · Pronto</span>
                </div>
                <div className="mt-2 h-2 overflow-hidden rounded-full bg-slate-800">
                  <div className="h-full w-full bg-emerald-400" />
                </div>
                <p className="mt-2 text-[11px] text-slate-400">
                  Faltam 0 GB · Pronto para jogar via WebGL ou Windows.
                </p>
              </div>
            )}
          </div>
        </div>
      ) : loading ? (
        <div className="text-sm text-slate-400">Carregando jogos da biblioteca…</div>
      ) : filtered.length === 0 ? (
        <div className="rounded-2xl border border-dashed border-slate-700 bg-[#111827] p-10 text-center">
          <p className="text-sm font-semibold text-slate-300">
            Nenhum jogo encontrado nesta aba.
          </p>
          <Link
            href="/loja"
            className="mt-4 inline-block rounded-xl bg-sky-400 px-5 py-2 text-xs font-extrabold text-slate-950"
          >
            Ir para a Loja
          </Link>
        </div>
      ) : (
        <div className="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
          {filtered.map((item) => (
            <div
              key={item.slug}
              className="flex flex-col justify-between gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5"
            >
              <div>
                <div className="flex items-start justify-between gap-2">
                  <div>
                    <b className="font-display text-lg text-white">{item.title}</b>
                    {item.studioName && item.studioSlug && (
                      <Link
                        href={`/produtoras/${encodeURIComponent(item.studioSlug)}`}
                        className="block text-xs text-sky-400 hover:underline"
                      >
                        {item.studioName}
                      </Link>
                    )}
                  </div>
                  <button
                    type="button"
                    onClick={() => void toggleFavorite(item.slug, item.isFavorite)}
                    className={`rounded-lg border px-2.5 py-1 text-xs font-bold ${
                      item.isFavorite
                        ? "border-amber-400 bg-amber-400/15 text-amber-300"
                        : "border-slate-700 text-slate-400"
                    }`}
                  >
                    {item.isFavorite ? "★" : "☆"}
                  </button>
                </div>
                <p className="mt-2 line-clamp-2 text-xs text-slate-400">{item.description}</p>
              </div>

              <div className="flex flex-wrap gap-2 pt-2">
                <Link
                  href={`/jogos/${encodeURIComponent(item.slug)}`}
                  className="flex-1 rounded-xl bg-orange-500 py-2 text-center text-xs font-extrabold text-slate-950 hover:bg-orange-400"
                >
                  Jogar no Navegador ▶
                </Link>
                {item.windowsBuildAvailable && (
                  <button
                    type="button"
                    onClick={() => handleOpenInLauncher(item.slug, item.title)}
                    className="rounded-xl border border-slate-700 bg-[#162033] px-3 py-2 text-xs font-bold text-sky-300 hover:border-sky-400"
                  >
                    Abrir no Launcher
                  </button>
                )}
              </div>
              {launcherNeededSlug === item.slug && (
                <div className="mt-2 flex flex-wrap items-center justify-between gap-2 rounded-xl border border-amber-500/40 bg-[#0D1321] p-2.5 text-[11px] text-slate-300">
                  <span>Não abriu? Instale o Launcher ou baixe direto:</span>
                  <div className="flex gap-2">
                    <Link
                      href="/launcher"
                      className="rounded-lg bg-orange-500 px-2.5 py-1 font-extrabold text-slate-950"
                    >
                      Baixar Launcher
                    </Link>
                    <button
                      type="button"
                      onClick={() => void handleDownloadWindows(item.slug)}
                      className="rounded-lg border border-slate-700 px-2.5 py-1 font-bold text-slate-200"
                    >
                      .zip direto
                    </button>
                  </div>
                </div>
              )}
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
