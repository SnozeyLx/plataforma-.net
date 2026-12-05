"use client";

import Image from "next/image";
import Link from "next/link";
import { useCallback, useEffect, useMemo, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { summaryTone } from "@/components/game-community";
import { apiFetch } from "@/lib/platform-api";
import type {
  GamePriceChangeItem,
  PublishGameUpdateResult,
  StudioDashboard,
  StudioDashboardGame,
  StudioDashboardStudio,
  StudioMemberItem,
} from "@/lib/platform-types";
import { getEffectivePriceCents } from "@/lib/store-catalog";
import { formatBrl, parseBrlToCents } from "@/lib/wallet";

type GameTab = "pricing" | "updates" | "history";

const MAX_DISCOUNT = 95;
const QUICK_DISCOUNTS = [10, 20, 25, 33, 50, 75];
const STATUS_LABELS: Record<StudioDashboardGame["status"], { label: string; css: string }> = {
  Published: { label: "Publicado", css: "bg-emerald-500/15 text-emerald-300" },
  Draft: { label: "Rascunho", css: "bg-slate-700/60 text-slate-300" },
  Archived: { label: "Arquivado", css: "bg-slate-800 text-slate-500" },
};

/** ISO (UTC) → value for <input type="datetime-local"> in the browser's timezone. */
function toLocalInput(iso: string | null): string {
  if (!iso) return "";
  const date = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

function fromLocalInput(value: string): string | null {
  if (!value) return null;
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? null : date.toISOString();
}

function formatDateTime(iso: string | null): string {
  if (!iso) return "—";
  return new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" });
}

function promoState(game: StudioDashboardGame, now: number): { label: string; css: string } | null {
  if (game.discountPercent <= 0) return null;
  if (game.activeDiscountPercent > 0) {
    return { label: `-${game.activeDiscountPercent}% ativo`, css: "bg-emerald-500/15 text-emerald-300" };
  }
  if (game.discountStartsAtUtc && new Date(game.discountStartsAtUtc).getTime() > now) {
    return { label: `-${game.discountPercent}% agendado`, css: "bg-sky-500/15 text-sky-300" };
  }
  return { label: "Promoção encerrada", css: "bg-slate-700/60 text-slate-400" };
}

function Kpi({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <div className="rounded-2xl border border-slate-800 bg-[#111827] p-4">
      <span className="text-[11px] font-bold uppercase tracking-wider text-slate-400">{label}</span>
      <b className="mt-1 block font-mono-num text-2xl text-white">{value}</b>
      {hint && <span className="text-[11px] text-slate-500">{hint}</span>}
    </div>
  );
}

export default function StudioDashboardPage() {
  const { user } = usePlatform();
  const [dashboard, setDashboard] = useState<StudioDashboard | null>(null);
  const [loadError, setLoadError] = useState("");
  const [studioSlug, setStudioSlug] = useState<string | null>(null);
  const [gameSlug, setGameSlug] = useState<string | null>(null);
  // Reference time for "scheduled vs. ended" labels; captured once so rendering stays pure.
  const [now] = useState(() => Date.now());

  const reload = useCallback(async () => {
    const next = await apiFetch<StudioDashboard>("/api/platform/studio-dashboard");
    setDashboard(next);
    setLoadError("");
  }, []);

  useEffect(() => {
    let active = true;
    void apiFetch<StudioDashboard>("/api/platform/studio-dashboard")
      .then((next) => {
        if (active) setDashboard(next);
      })
      .catch((err) => {
        if (active) setLoadError(err instanceof Error ? err.message : "Não foi possível carregar o painel.");
      });
    return () => {
      active = false;
    };
  }, [user?.userId]);

  const studio: StudioDashboardStudio | null = useMemo(() => {
    if (!dashboard || dashboard.studios.length === 0) return null;
    return dashboard.studios.find((s) => s.slug === studioSlug) ?? dashboard.studios[0];
  }, [dashboard, studioSlug]);

  const game = useMemo(() => {
    if (!studio || studio.games.length === 0) return null;
    return studio.games.find((g) => g.slug === gameSlug) ?? studio.games[0];
  }, [gameSlug, studio]);

  const totals = useMemo(() => {
    const games = studio?.games ?? [];
    return games.reduce(
      (acc, g) => ({
        sales30: acc.sales30 + g.stats.sales30Days,
        sales: acc.sales + g.stats.salesTotal,
        owners: acc.owners + g.stats.owners,
        wishlists: acc.wishlists + g.stats.wishlists,
      }),
      { sales30: 0, sales: 0, owners: 0, wishlists: 0 },
    );
  }, [studio]);

  function replaceGame(updated: StudioDashboardGame) {
    setDashboard((cur) =>
      cur
        ? {
            ...cur,
            studios: cur.studios.map((s) => ({
              ...s,
              games: s.games.map((g) => (g.slug === updated.slug ? updated : g)),
            })),
          }
        : cur,
    );
  }

  if (loadError) {
    return (
      <div className="rounded-2xl border border-rose-500/40 bg-[#111827] p-8 text-center text-sm text-rose-300">
        {loadError}
      </div>
    );
  }

  if (!dashboard) {
    return <div className="py-12 text-sm text-slate-400">Carregando painel da produtora…</div>;
  }

  if (!studio) {
    return (
      <div className="mx-auto max-w-lg rounded-3xl border border-slate-800 bg-[#111827] p-10 text-center">
        <h1 className="font-display text-2xl font-extrabold text-white">Painel da Produtora</h1>
        <p className="mt-3 text-sm text-slate-400">
          Sua conta ainda não está vinculada a nenhuma produtora. Peça a um responsável da produtora (ou ao suporte
          da ONFIRE) para adicionar seu nome de jogador à equipe.
        </p>
        <Link
          href="/suporte"
          className="mt-6 inline-block rounded-xl bg-orange-500 px-5 py-2.5 text-xs font-extrabold text-slate-950"
        >
          Falar com o suporte
        </Link>
      </div>
    );
  }

  return (
    <div className="space-y-8">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <span className="text-[11px] font-bold uppercase tracking-wider text-orange-400">
            Painel da Produtora{dashboard.isAdmin ? " · modo admin" : ""}
          </span>
          <h1 className="font-display text-3xl font-extrabold text-white">{studio.name}</h1>
          <p className="text-xs text-slate-400">
            Seu papel: {studio.role === "Owner" ? "Responsável" : studio.role === "Editor" ? "Editor" : "Admin da plataforma"}
            {" · "}
            <Link href={`/produtoras/${encodeURIComponent(studio.slug)}`} className="text-sky-400 hover:underline">
              Ver página pública
            </Link>
          </p>
        </div>
        {dashboard.studios.length > 1 && (
          <select
            value={studio.slug}
            onChange={(e) => {
              setStudioSlug(e.target.value);
              setGameSlug(null);
            }}
            aria-label="Produtora"
            className="rounded-xl border border-slate-700 bg-[#111827] px-3 py-2 text-sm text-white focus:border-sky-400 focus:outline-none"
          >
            {dashboard.studios.map((s) => (
              <option key={s.slug} value={s.slug}>
                {s.name}
              </option>
            ))}
          </select>
        )}
      </div>

      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Kpi label="Vendas (30 dias)" value={String(totals.sales30)} hint="Compras pagas" />
        <Kpi label="Vendas no total" value={String(totals.sales)} />
        <Kpi label="Jogadores" value={String(totals.owners)} hint="Inclui resgates grátis" />
        <Kpi label="Listas de desejos" value={String(totals.wishlists)} />
      </div>

      {studio.games.length === 0 ? (
        <p className="rounded-2xl border border-dashed border-slate-700 p-8 text-center text-sm text-slate-400">
          Esta produtora ainda não tem jogos cadastrados.
        </p>
      ) : (
        <div className="grid gap-6 lg:grid-cols-[320px_1fr]">
          <ul className="space-y-2">
            {studio.games.map((g) => {
              const promo = promoState(g, now);
              const status = STATUS_LABELS[g.status];
              const active = g.slug === game?.slug;
              return (
                <li key={g.slug}>
                  <button
                    type="button"
                    onClick={() => setGameSlug(g.slug)}
                    className={`flex w-full items-center gap-3 rounded-2xl border p-3 text-left transition ${
                      active ? "border-orange-500/70 bg-[#162033]" : "border-slate-800 bg-[#111827] hover:border-slate-600"
                    }`}
                  >
                    <div className="relative h-12 w-12 shrink-0 overflow-hidden rounded-xl bg-[#0D1321]">
                      {g.iconUrl && <Image src={g.iconUrl} alt="" fill unoptimized className="object-cover" />}
                    </div>
                    <div className="min-w-0 flex-1">
                      <b className="block truncate text-sm text-white">{g.title}</b>
                      <span className="font-mono-num text-xs text-slate-300">
                        {g.priceCents === 0 ? "Grátis" : formatBrl(g.effectivePriceCents)}
                      </span>
                      <div className="mt-1 flex flex-wrap gap-1">
                        <span className={`rounded px-1.5 py-0.5 text-[10px] font-bold ${status.css}`}>{status.label}</span>
                        {promo && (
                          <span className={`rounded px-1.5 py-0.5 text-[10px] font-bold ${promo.css}`}>{promo.label}</span>
                        )}
                      </div>
                    </div>
                  </button>
                </li>
              );
            })}
          </ul>

          {game && <GamePanel key={game.slug} game={game} onUpdated={replaceGame} onReload={reload} />}
        </div>
      )}

      {studio.canManageMembers && <TeamPanel studio={studio} onChanged={reload} />}
    </div>
  );
}

function GamePanel({
  game,
  onUpdated,
  onReload,
}: {
  game: StudioDashboardGame;
  onUpdated: (game: StudioDashboardGame) => void;
  onReload: () => Promise<void>;
}) {
  const [tab, setTab] = useState<GameTab>("pricing");
  return (
    <section className="space-y-5 rounded-2xl border border-slate-800 bg-[#111827] p-6">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 className="font-display text-xl font-extrabold text-white">{game.title}</h2>
          <p className="text-xs text-slate-400">
            Versão atual: <b className="text-slate-200">{game.latestVersion ?? "—"}</b>
            {" · "}Avaliações:{" "}
            <b className={summaryTone(game.reviews)}>{game.reviews.label}</b>
            {game.reviews.totalReviews > 0 && ` (${game.reviews.positivePercent}% de ${game.reviews.totalReviews})`}
          </p>
        </div>
        <Link
          href={`/jogos/${encodeURIComponent(game.slug)}`}
          className="rounded-lg border border-slate-700 px-3 py-1.5 text-xs font-bold text-slate-200 hover:border-sky-400"
        >
          Ver na loja ↗
        </Link>
      </div>

      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {[
          ["Vendas 30d", game.stats.sales30Days],
          ["Vendas total", game.stats.salesTotal],
          ["Jogadores", game.stats.owners],
          ["Desejos", game.stats.wishlists],
        ].map(([label, value]) => (
          <div key={label} className="rounded-xl border border-slate-800 bg-[#162033] px-3 py-2">
            <span className="text-[10px] font-bold uppercase text-slate-400">{label}</span>
            <b className="block font-mono-num text-lg text-white">{value}</b>
          </div>
        ))}
      </div>

      <div role="tablist" aria-label="Gerenciar jogo" className="flex gap-1 border-b border-slate-800">
        {(
          [
            ["pricing", "Preço e promoção"],
            ["updates", "Atualizações"],
            ["history", "Histórico de preços"],
          ] as const
        ).map(([value, label]) => (
          <button
            key={value}
            type="button"
            role="tab"
            aria-selected={tab === value}
            onClick={() => setTab(value)}
            className={`-mb-px border-b-2 px-4 py-2.5 text-xs font-bold transition ${
              tab === value ? "border-orange-500 text-white" : "border-transparent text-slate-400 hover:text-slate-200"
            }`}
          >
            {label}
          </button>
        ))}
      </div>

      {tab === "pricing" && <PricingForm game={game} onUpdated={onUpdated} />}
      {tab === "updates" && <UpdatesForm game={game} onPublished={onReload} />}
      {tab === "history" && <PriceHistory slug={game.slug} />}
    </section>
  );
}

function PricingForm({ game, onUpdated }: { game: StudioDashboardGame; onUpdated: (game: StudioDashboardGame) => void }) {
  const { pushToast } = usePlatform();
  const [priceInput, setPriceInput] = useState((game.priceCents / 100).toFixed(2).replace(".", ","));
  const [discount, setDiscount] = useState(game.discountPercent);
  const [startsAt, setStartsAt] = useState(toLocalInput(game.discountStartsAtUtc));
  const [endsAt, setEndsAt] = useState(toLocalInput(game.discountEndsAtUtc));
  const [saving, setSaving] = useState(false);
  const [openedAt] = useState(() => Date.now());

  const priceCents = parseBrlToCents(priceInput);
  const previewCents = priceCents === null ? null : getEffectivePriceCents(priceCents, discount);
  const isFree = priceCents === 0;
  const startsInFuture = !!startsAt && new Date(startsAt).getTime() > openedAt;

  async function save() {
    if (priceCents === null) return;
    setSaving(true);
    try {
      const updated = await apiFetch<StudioDashboardGame>(
        `/api/platform/studio-dashboard/games/${encodeURIComponent(game.slug)}/pricing`,
        {
          method: "PUT",
          body: JSON.stringify({
            priceCents,
            discountPercent: isFree ? 0 : discount,
            discountStartsAtUtc: discount > 0 ? fromLocalInput(startsAt) : null,
            discountEndsAtUtc: discount > 0 ? fromLocalInput(endsAt) : null,
          }),
        },
      );
      onUpdated(updated);
      pushToast({
        title: "Preço atualizado",
        body:
          updated.activeDiscountPercent > 0
            ? `Promoção de ${updated.activeDiscountPercent}% já está valendo na loja.`
            : updated.discountPercent > 0
              ? "A promoção foi agendada."
              : "O novo preço já está valendo na loja.",
        tone: "success",
      });
    } catch (err) {
      pushToast({
        title: "Não foi possível salvar",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setSaving(false);
    }
  }

  return (
    <div className="grid gap-6 xl:grid-cols-[1fr_260px]">
      <div className="space-y-5">
        <label className="block space-y-1.5">
          <span className="text-xs font-bold text-slate-300">Preço base (R$)</span>
          <input
            value={priceInput}
            onChange={(e) => setPriceInput(e.target.value)}
            inputMode="decimal"
            className="w-48 rounded-lg border border-slate-700 bg-[#0D1321] px-3 py-2 font-mono-num text-sm text-white focus:border-sky-400 focus:outline-none"
          />
          {priceCents === null && <span className="block text-[11px] text-rose-300">Digite um valor como 29,90.</span>}
          <span className="block text-[11px] text-slate-500">Use 0 para um jogo gratuito.</span>
        </label>

        <fieldset disabled={isFree} className="space-y-4 disabled:opacity-50">
          <div className="space-y-1.5">
            <span className="text-xs font-bold text-slate-300">Desconto da promoção</span>
            <div className="flex flex-wrap items-center gap-2">
              <button
                type="button"
                onClick={() => setDiscount(0)}
                className={`rounded-lg border px-3 py-1.5 text-xs font-bold ${
                  discount === 0 ? "border-sky-400 bg-sky-400/15 text-sky-200" : "border-slate-700 text-slate-300"
                }`}
              >
                Sem promoção
              </button>
              {QUICK_DISCOUNTS.map((value) => (
                <button
                  key={value}
                  type="button"
                  onClick={() => setDiscount(value)}
                  className={`rounded-lg border px-3 py-1.5 text-xs font-bold ${
                    discount === value ? "border-orange-400 bg-orange-500/15 text-orange-200" : "border-slate-700 text-slate-300"
                  }`}
                >
                  -{value}%
                </button>
              ))}
              <label className="flex items-center gap-1.5 text-xs text-slate-400">
                ou
                <input
                  type="number"
                  min={0}
                  max={MAX_DISCOUNT}
                  value={discount}
                  onChange={(e) => setDiscount(Math.max(0, Math.min(MAX_DISCOUNT, Math.trunc(Number(e.target.value) || 0))))}
                  aria-label="Desconto em porcentagem"
                  className="w-16 rounded-lg border border-slate-700 bg-[#0D1321] px-2 py-1.5 font-mono-num text-sm text-white focus:border-sky-400 focus:outline-none"
                />
                %
              </label>
            </div>
          </div>

          {discount > 0 && (
            <div className="grid gap-4 sm:grid-cols-2">
              <label className="space-y-1.5">
                <span className="text-xs font-bold text-slate-300">Começa em</span>
                <input
                  type="datetime-local"
                  value={startsAt}
                  onChange={(e) => setStartsAt(e.target.value)}
                  className="w-full rounded-lg border border-slate-700 bg-[#0D1321] px-3 py-2 text-sm text-white focus:border-sky-400 focus:outline-none"
                />
                <span className="block text-[11px] text-slate-500">Vazio = começa ao salvar.</span>
              </label>
              <label className="space-y-1.5">
                <span className="text-xs font-bold text-slate-300">Termina em</span>
                <input
                  type="datetime-local"
                  value={endsAt}
                  onChange={(e) => setEndsAt(e.target.value)}
                  className="w-full rounded-lg border border-slate-700 bg-[#0D1321] px-3 py-2 text-sm text-white focus:border-sky-400 focus:outline-none"
                />
                <span className="block text-[11px] text-slate-500">Até 120 dias. Vazio = sem data de fim.</span>
              </label>
            </div>
          )}
        </fieldset>

        <div className="flex flex-wrap items-center gap-3">
          <button
            type="button"
            disabled={saving || priceCents === null}
            onClick={() => void save()}
            className="rounded-xl bg-orange-500 px-5 py-2.5 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-50"
          >
            {saving ? "Salvando…" : "Salvar preço"}
          </button>
          {discount > 0 && !endsAt && (
            <span className="text-[11px] text-amber-300">Sem data de fim, a promoção fica ativa até você removê-la.</span>
          )}
        </div>
      </div>

      {/* Prévia de como aparece na loja */}
      <aside className="space-y-2 self-start rounded-2xl border border-slate-800 bg-[#0D1321] p-4">
        <span className="text-[10px] font-bold uppercase tracking-wider text-slate-400">Prévia na loja</span>
        <div className="flex items-baseline gap-2">
          {discount > 0 && !isFree && priceCents !== null && (
            <>
              <span className="rounded bg-emerald-500/15 px-1.5 py-0.5 text-[11px] font-extrabold text-emerald-300">
                -{discount}%
              </span>
              <span className="font-mono-num text-xs text-slate-500 line-through">{formatBrl(priceCents)}</span>
            </>
          )}
          <b className="font-mono-num text-xl text-white">
            {previewCents === null ? "—" : isFree ? "Grátis" : formatBrl(previewCents)}
          </b>
        </div>
        {discount > 0 && !isFree && (
          <p className="text-[11px] text-slate-400">
            {startsInFuture ? `Começa ${formatDateTime(fromLocalInput(startsAt))}` : "Vale assim que salvar"}
            {endsAt ? ` · termina ${formatDateTime(fromLocalInput(endsAt))}` : ""}
          </p>
        )}
        <p className="border-t border-slate-800 pt-2 text-[11px] text-slate-500">
          Quem tem o jogo na lista de desejos recebe um aviso quando a promoção começa a valer.
        </p>
      </aside>
    </div>
  );
}

function UpdatesForm({ game, onPublished }: { game: StudioDashboardGame; onPublished: () => Promise<void> }) {
  const { pushToast } = usePlatform();
  const [version, setVersion] = useState("");
  const [notes, setNotes] = useState("");
  const [notifyOwners, setNotifyOwners] = useState(true);
  const [publishing, setPublishing] = useState(false);

  const history = useMemo(() => {
    try {
      return game.changelogJson
        ? (JSON.parse(game.changelogJson) as { version?: string; date?: string; highlights?: string[] }[])
        : [];
    } catch {
      return [];
    }
  }, [game.changelogJson]);

  const highlights = notes
    .split("\n")
    .map((line) => line.replace(/^[-•*]\s*/, "").trim())
    .filter(Boolean);

  async function publish() {
    setPublishing(true);
    try {
      const result = await apiFetch<PublishGameUpdateResult>(
        `/api/platform/studio-dashboard/games/${encodeURIComponent(game.slug)}/updates`,
        { method: "POST", body: JSON.stringify({ version: version.trim(), highlights, notifyOwners }) },
      );
      setVersion("");
      setNotes("");
      await onPublished();
      pushToast({
        title: `${result.version} publicada`,
        body:
          result.notifiedPlayers > 0
            ? `${result.notifiedPlayers} jogador(es) foram avisados.`
            : "As notas já aparecem na página do jogo.",
        tone: "success",
      });
    } catch (err) {
      pushToast({
        title: "Não foi possível publicar",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setPublishing(false);
    }
  }

  return (
    <div className="grid gap-6 xl:grid-cols-2">
      <div className="space-y-4">
        <label className="block space-y-1.5">
          <span className="text-xs font-bold text-slate-300">Nova versão</span>
          <input
            value={version}
            onChange={(e) => setVersion(e.target.value.slice(0, 24))}
            placeholder={game.latestVersion ? `depois de ${game.latestVersion}` : "v1.0"}
            className="w-48 rounded-lg border border-slate-700 bg-[#0D1321] px-3 py-2 font-mono-num text-sm text-white placeholder:text-slate-600 focus:border-sky-400 focus:outline-none"
          />
        </label>
        <label className="block space-y-1.5">
          <span className="text-xs font-bold text-slate-300">Novidades (uma por linha)</span>
          <textarea
            value={notes}
            onChange={(e) => setNotes(e.target.value)}
            rows={6}
            placeholder={"Novo modo ranqueado\nCorreção de travamento ao reconectar\nMelhor desempenho no navegador"}
            className="w-full resize-y rounded-lg border border-slate-700 bg-[#0D1321] p-3 text-sm text-white placeholder:text-slate-600 focus:border-sky-400 focus:outline-none"
          />
          <span className="block text-[11px] text-slate-500">{highlights.length}/20 itens · até 200 caracteres cada</span>
        </label>
        <label className="flex items-center gap-2 text-xs text-slate-300">
          <input type="checkbox" checked={notifyOwners} onChange={(e) => setNotifyOwners(e.target.checked)} className="accent-orange-500" />
          Avisar quem tem o jogo ({game.stats.owners})
        </label>
        <button
          type="button"
          disabled={publishing || !version.trim() || highlights.length === 0}
          onClick={() => void publish()}
          className="rounded-xl bg-orange-500 px-5 py-2.5 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-50"
        >
          {publishing ? "Publicando…" : "Publicar atualização"}
        </button>
        <p className="rounded-xl border border-dashed border-slate-700 p-3 text-[11px] text-slate-400">
          Isto publica as notas e a versão na loja. O envio dos arquivos do jogo (build WebGL/Windows) pelo painel
          ainda não está disponível. Por enquanto, os arquivos continuam sendo enviados pela equipe da ONFIRE.
        </p>
      </div>

      <div className="space-y-3">
        <span className="text-xs font-bold text-slate-300">Publicadas</span>
        {history.length === 0 ? (
          <p className="text-sm text-slate-500">Nenhuma atualização publicada ainda.</p>
        ) : (
          <ul className="max-h-96 space-y-3 overflow-y-auto pr-1">
            {history.map((entry, idx) => (
              <li key={`${entry.version}-${idx}`} className="rounded-xl border border-slate-800 bg-[#162033] p-3">
                <b className="text-sm text-sky-300">{entry.version}</b>
                <span className="ml-2 text-[11px] text-slate-500">{entry.date}</span>
                <ul className="mt-1.5 list-disc space-y-0.5 pl-4 text-xs text-slate-300">
                  {(entry.highlights ?? []).map((h, i) => (
                    <li key={i}>{h}</li>
                  ))}
                </ul>
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}

function PriceHistory({ slug }: { slug: string }) {
  const [rows, setRows] = useState<GamePriceChangeItem[] | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let active = true;
    void apiFetch<GamePriceChangeItem[]>(`/api/platform/studio-dashboard/games/${encodeURIComponent(slug)}/price-history`)
      .then((next) => {
        if (active) setRows(next);
      })
      .catch((err) => {
        if (active) setError(err instanceof Error ? err.message : "Não foi possível carregar o histórico.");
      });
    return () => {
      active = false;
    };
  }, [slug]);

  if (error) return <p className="text-sm text-rose-300">{error}</p>;
  if (!rows) return <p className="text-sm text-slate-400">Carregando…</p>;
  if (rows.length === 0) return <p className="text-sm text-slate-500">Nenhuma alteração feita pelo painel ainda.</p>;

  return (
    <div className="overflow-x-auto">
      <table className="w-full text-left text-xs">
        <thead className="text-[10px] uppercase tracking-wider text-slate-400">
          <tr>
            <th className="py-2 pr-4">Quando</th>
            <th className="py-2 pr-4">Quem</th>
            <th className="py-2 pr-4">Preço</th>
            <th className="py-2 pr-4">Desconto</th>
            <th className="py-2">Período</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-800 text-slate-300">
          {rows.map((row, idx) => (
            <tr key={idx}>
              <td className="py-2 pr-4">{formatDateTime(row.changedAtUtc)}</td>
              <td className="py-2 pr-4">{row.changedBy}</td>
              <td className="py-2 pr-4 font-mono-num">{formatBrl(row.priceCents)}</td>
              <td className="py-2 pr-4 font-mono-num">{row.discountPercent > 0 ? `-${row.discountPercent}%` : "—"}</td>
              <td className="py-2">
                {row.discountPercent > 0
                  ? `${row.discountStartsAtUtc ? formatDateTime(row.discountStartsAtUtc) : "ao salvar"} → ${
                      row.discountEndsAtUtc ? formatDateTime(row.discountEndsAtUtc) : "sem fim"
                    }`
                  : "—"}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function TeamPanel({ studio, onChanged }: { studio: StudioDashboardStudio; onChanged: () => Promise<void> }) {
  const { pushToast, user } = usePlatform();
  const [playerName, setPlayerName] = useState("");
  const [role, setRole] = useState<StudioMemberItem["role"]>("Editor");
  const [busy, setBusy] = useState(false);

  async function addMember() {
    setBusy(true);
    try {
      await apiFetch(`/api/platform/studio-dashboard/studios/${encodeURIComponent(studio.slug)}/members`, {
        method: "POST",
        body: JSON.stringify({ playerName: playerName.trim(), role }),
      });
      setPlayerName("");
      await onChanged();
      pushToast({ title: "Equipe atualizada", tone: "success" });
    } catch (err) {
      pushToast({ title: "Não foi possível adicionar", body: err instanceof Error ? err.message : undefined, tone: "error" });
    } finally {
      setBusy(false);
    }
  }

  async function removeMember(member: StudioMemberItem) {
    if (!window.confirm(`Remover ${member.playerName} da equipe?`)) return;
    setBusy(true);
    try {
      await apiFetch(`/api/platform/studio-dashboard/studios/${encodeURIComponent(studio.slug)}/members/${member.userId}`, {
        method: "DELETE",
      });
      await onChanged();
    } catch (err) {
      pushToast({ title: "Não foi possível remover", body: err instanceof Error ? err.message : undefined, tone: "error" });
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-6">
      <div>
        <h2 className="font-display text-xl font-extrabold text-white">Equipe</h2>
        <p className="text-xs text-slate-400">
          Editores mudam preços, promoções e atualizações. Responsáveis também gerenciam a equipe.
        </p>
      </div>
      <ul className="divide-y divide-slate-800">
        {studio.members.map((member) => (
          <li key={member.userId} className="flex items-center justify-between gap-3 py-2.5 text-sm">
            <span className="text-white">
              {member.playerName}
              {member.userId === user?.userId && <span className="ml-1.5 text-[11px] text-slate-500">(você)</span>}
            </span>
            <span className="flex items-center gap-3">
              <span
                className={`rounded px-2 py-0.5 text-[10px] font-bold ${
                  member.role === "Owner" ? "bg-orange-500/15 text-orange-300" : "bg-slate-700/60 text-slate-300"
                }`}
              >
                {member.role === "Owner" ? "Responsável" : "Editor"}
              </span>
              <button
                type="button"
                disabled={busy}
                onClick={() => void removeMember(member)}
                className="text-[11px] font-semibold text-slate-500 hover:text-rose-400"
              >
                Remover
              </button>
            </span>
          </li>
        ))}
        {studio.members.length === 0 && <li className="py-2.5 text-sm text-slate-500">Nenhum membro ainda.</li>}
      </ul>
      <div className="flex flex-wrap items-end gap-2">
        <label className="space-y-1">
          <span className="text-[11px] font-bold text-slate-400">Nome de jogador</span>
          <input
            value={playerName}
            onChange={(e) => setPlayerName(e.target.value)}
            placeholder="ex.: RichardMag"
            className="block w-52 rounded-lg border border-slate-700 bg-[#0D1321] px-3 py-2 text-sm text-white placeholder:text-slate-600 focus:border-sky-400 focus:outline-none"
          />
        </label>
        <select
          value={role}
          onChange={(e) => setRole(e.target.value as StudioMemberItem["role"])}
          aria-label="Papel"
          className="rounded-lg border border-slate-700 bg-[#0D1321] px-2.5 py-2 text-sm text-slate-200 focus:border-sky-400 focus:outline-none"
        >
          <option value="Editor">Editor</option>
          <option value="Owner">Responsável</option>
        </select>
        <button
          type="button"
          disabled={busy || playerName.trim().length < 3}
          onClick={() => void addMember()}
          className="rounded-lg bg-sky-400 px-4 py-2 text-xs font-extrabold text-slate-950 hover:bg-sky-300 disabled:opacity-50"
        >
          Adicionar
        </button>
      </div>
    </section>
  );
}
