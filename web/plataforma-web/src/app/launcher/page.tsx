"use client";

import { useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";

const LAUNCHER_PLATFORMS = [
  { id: "windows", title: "Windows x64", badge: "Recomendado · Instalador .exe" },
  { id: "macos-x64", title: "macOS Intel", badge: "x86_64" },
  { id: "macos-arm64", title: "macOS Apple Silicon", badge: "M1 / M2 / M3 / M4" },
  { id: "linux-x64", title: "Linux x64", badge: "Pacote Desktop" },
] as const;

export default function LauncherDownloadPage() {
  const { pushToast } = usePlatform();
  const [downloadingId, setDownloadingId] = useState<string | null>(null);

  async function handleDownload(platformId: string) {
    setDownloadingId(platformId);
    try {
      const access = await apiFetch<{ url: string }>(
        `/api/platform/launcher/${encodeURIComponent(platformId)}/access`,
      );
      window.open(access.url, "_blank", "noopener,noreferrer");
    } catch (err) {
      pushToast({
        title: "Instalador do Launcher",
        body:
          err instanceof Error
            ? err.message
            : "O pacote desta plataforma ainda não foi publicado no servidor.",
        tone: "warning",
      });
    } finally {
      setDownloadingId(null);
    }
  }

  return (
    <div className="mx-auto max-w-4xl space-y-8">
      <section className="rounded-3xl border border-slate-800 bg-gradient-to-br from-[#0F172A] via-[#162033] to-[#431407] p-8">
        <span className="rounded-full bg-orange-500/20 px-3 py-1 text-[11px] font-extrabold text-orange-300 border border-orange-500/40">
          APP DESKTOP ON FIRE
        </span>
        <h1 className="font-display mt-3 text-3xl font-extrabold text-white md:text-4xl">
          Baixar Launcher ON FIRE
        </h1>
        <p className="mt-2 max-w-2xl text-sm text-slate-300">
          Gerencie sua Biblioteca com aba exclusiva de Downloads (% concluído, espaço restante e
          pausa/retomada), atualizações automáticas, jogos locais e chat 1:1 sincronizado com o site.
        </p>
      </section>

      <section className="grid gap-4 sm:grid-cols-2">
        {LAUNCHER_PLATFORMS.map((plat) => (
          <div
            key={plat.id}
            className="flex items-center justify-between gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5"
          >
            <div>
              <b className="font-display text-lg text-white">{plat.title}</b>
              <p className="text-xs text-slate-400">{plat.badge}</p>
            </div>
            <button
              type="button"
              disabled={downloadingId === plat.id}
              onClick={() => void handleDownload(plat.id)}
              className="rounded-xl bg-sky-400 px-4 py-2.5 text-xs font-extrabold text-slate-950 hover:bg-sky-300"
            >
              {downloadingId === plat.id ? "Gerando link…" : "Baixar"}
            </button>
          </div>
        ))}
      </section>
    </div>
  );
}
