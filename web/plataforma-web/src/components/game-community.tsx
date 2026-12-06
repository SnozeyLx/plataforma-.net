"use client";

import Image from "next/image";
import { useCallback, useEffect, useState, type ReactNode } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch, resolveAvatarPath } from "@/lib/platform-api";
import type {
  GameComment,
  GameCommentPage,
  GameReview,
  GameReviewPage,
  GameReviewPlatform,
  GameReviewSort,
  GameReviewSummary,
} from "@/lib/platform-types";

type ReviewFilter = "all" | "positive" | "negative";

const REVIEW_MIN = 10;
const REVIEW_MAX = 4000;
const COMMENT_MAX = 1000;
const PAGE_SIZE = 10;

export function formatRelativeTime(value: string): string {
  const diffSeconds = Math.round((new Date(value).getTime() - Date.now()) / 1000);
  const rtf = new Intl.RelativeTimeFormat("pt-BR", { numeric: "auto" });
  const steps: [Intl.RelativeTimeFormatUnit, number][] = [
    ["year", 31_536_000],
    ["month", 2_592_000],
    ["week", 604_800],
    ["day", 86_400],
    ["hour", 3_600],
    ["minute", 60],
  ];
  for (const [unit, seconds] of steps) {
    if (Math.abs(diffSeconds) >= seconds) {
      return rtf.format(Math.round(diffSeconds / seconds), unit);
    }
  }
  return "agora";
}

export function formatPlaytime(seconds: number): string {
  if (seconds < 3600) return seconds < 60 ? "menos de 1 min" : `${Math.round(seconds / 60)} min`;
  const hours = seconds / 3600;
  return `${hours < 10 ? hours.toFixed(1).replace(".", ",") : Math.round(hours)} h`;
}

function formatShortDate(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? ""
    : date.toLocaleDateString("pt-BR", { day: "numeric", month: "short" }).replace(".", "");
}

/** Color of the Steam-like label: green for positive, amber for mixed, red for negative. */
export function summaryTone(summary: GameReviewSummary | null | undefined): string {
  if (!summary || summary.totalReviews === 0) return "text-slate-400";
  if (summary.positivePercent >= 70) return "text-emerald-400";
  if (summary.positivePercent >= 40) return "text-amber-300";
  return "text-rose-300";
}

function summaryBar(summary: GameReviewSummary | null | undefined): string {
  if (!summary || summary.totalReviews === 0) return "bg-slate-600";
  if (summary.positivePercent >= 70) return "bg-emerald-400";
  if (summary.positivePercent >= 40) return "bg-amber-300";
  return "bg-rose-400";
}

function Avatar({ iconId, size = 36 }: { iconId: number; size?: number }) {
  return (
    <Image
      src={resolveAvatarPath(iconId)}
      alt=""
      width={size}
      height={size}
      style={{ width: size, height: size }}
      className="shrink-0 rounded-full"
    />
  );
}

function platformLabel(playedOn: string | null | undefined): string | null {
  if (playedOn === "webgl") return "Jogou no navegador";
  if (playedOn === "windows") return "Jogou no PC";
  return null;
}

function SummaryBlock({
  eyebrow,
  summary,
}: {
  eyebrow: string;
  summary: GameReviewSummary | null | undefined;
}) {
  const total = summary?.totalReviews ?? 0;
  return (
    <div className="min-w-0 space-y-2">
      <span className="text-[10px] font-bold uppercase tracking-wider text-slate-500">{eyebrow}</span>
      <div className="flex items-baseline gap-2">
        <b className={`font-heading text-lg font-bold ${summaryTone(summary)}`}>
          {summary?.label ?? "Sem avaliações"}
        </b>
        {total > 0 && <span className="font-mono-num text-[11px] text-slate-500">({total})</span>}
      </div>
      <div className="h-1.5 overflow-hidden rounded-full bg-slate-800" aria-hidden>
        <div className={`h-full ${summaryBar(summary)}`} style={{ width: `${total > 0 ? summary!.positivePercent : 0}%` }} />
      </div>
      <p className="text-[11px] text-slate-500">
        {total > 0
          ? `${summary!.positivePercent}% de ${total} ${total === 1 ? "avaliação é positiva" : "avaliações são positivas"}`
          : "Ainda não há avaliações neste período."}
      </p>
    </div>
  );
}

function ReviewCard({
  review,
  onVote,
  canVote,
}: {
  review: GameReview;
  onVote?: (review: GameReview, helpful: boolean | null, funny: boolean) => void;
  canVote: boolean;
}) {
  const [expanded, setExpanded] = useState(false);
  const long = review.body.length > 420;
  const played = platformLabel(review.playedOn);
  const helpful = review.helpfulCount ?? 0;
  const funny = review.funnyCount ?? 0;
  const voteDisabled = !canVote || review.isOwn || !onVote;
  const pill = (active: boolean) =>
    `rounded-md border px-2.5 py-1 text-[11px] font-semibold transition disabled:cursor-not-allowed disabled:opacity-50 ${
      active ? "border-sky-400/60 bg-sky-400/15 text-sky-200" : "border-slate-700 bg-[#162033] text-slate-300 hover:border-slate-500"
    }`;

  return (
    <article className="overflow-hidden rounded-xl border border-slate-800 bg-[#111827]">
      <header
        className={`flex items-center gap-3 px-4 py-3 ${
          review.isRecommended ? "bg-emerald-500/[0.06]" : "bg-rose-500/[0.07]"
        }`}
      >
        <Avatar iconId={review.profileIconId} />
        <div className="min-w-0 flex-1">
          <b className="block truncate text-sm text-white">{review.playerName}</b>
          <span className="text-[11px] text-slate-500">
            {formatPlaytime(review.playtimeSeconds)} registradas
            {review.authorReviewCount ? ` · ${review.authorReviewCount} ${review.authorReviewCount === 1 ? "avaliação" : "avaliações"}` : ""}
          </span>
        </div>
        <span
          className={`shrink-0 rounded-md px-2.5 py-1 text-xs font-bold ${
            review.isRecommended ? "bg-emerald-500/15 text-emerald-300" : "bg-rose-500/15 text-rose-300"
          }`}
        >
          {review.isRecommended ? "👍 Recomendado" : "👎 Não recomendado"}
        </span>
      </header>

      <div className="space-y-2 px-4 py-3">
        <div className="flex flex-wrap items-center gap-2 text-[11px] text-slate-500">
          <span>
            Publicada em {formatShortDate(review.createdAtUtc)}
            {review.updatedAtUtc !== review.createdAtUtc ? " · editada" : ""}
          </span>
          {played && (
            <span className="rounded-full border border-sky-400/40 px-2 py-0.5 font-semibold text-sky-300">{played}</span>
          )}
        </div>
        <p
          className={`whitespace-pre-line break-words text-sm leading-relaxed text-slate-300 ${
            long && !expanded ? "line-clamp-6" : ""
          }`}
        >
          {review.body}
        </p>
        {long && (
          <button
            type="button"
            onClick={() => setExpanded((v) => !v)}
            className="text-xs font-bold text-sky-400 hover:underline"
          >
            {expanded ? "Mostrar menos" : "Ler mais"}
          </button>
        )}
      </div>

      <footer className="flex flex-wrap items-center justify-between gap-2 border-t border-slate-800 px-4 py-2.5">
        <div className="flex items-center gap-1.5">
          <span className="mr-1 text-[11px] text-slate-500">Útil?</span>
          <button
            type="button"
            disabled={voteDisabled}
            aria-pressed={review.viewerHelpful === true}
            onClick={() => onVote?.(review, review.viewerHelpful === true ? null : true, review.viewerFunny ?? false)}
            className={pill(review.viewerHelpful === true)}
          >
            👍 Sim
          </button>
          <button
            type="button"
            disabled={voteDisabled}
            aria-pressed={review.viewerHelpful === false}
            onClick={() => onVote?.(review, review.viewerHelpful === false ? null : false, review.viewerFunny ?? false)}
            className={pill(review.viewerHelpful === false)}
          >
            👎 Não
          </button>
          <button
            type="button"
            disabled={voteDisabled}
            aria-pressed={review.viewerFunny === true}
            onClick={() => onVote?.(review, review.viewerHelpful ?? null, !(review.viewerFunny ?? false))}
            className={pill(review.viewerFunny === true)}
          >
            😄 Engraçada
          </button>
        </div>
        <span className="text-[11px] text-slate-500">
          {helpful > 0 ? `${helpful} ${helpful === 1 ? "pessoa achou" : "pessoas acharam"} útil` : "Ninguém votou ainda"}
          {funny > 0 ? ` · ${funny} engraçada` : ""}
        </span>
      </footer>
    </article>
  );
}

function CompactReview({ review }: { review: GameReview }) {
  return (
    <li className="flex gap-3 rounded-xl border border-slate-800 bg-[#111827] p-3">
      <span aria-hidden className="text-base">{review.isRecommended ? "👍" : "👎"}</span>
      <div className="min-w-0">
        <b className="block truncate text-sm text-white">{review.playerName}</b>
        <p className="line-clamp-2 text-[11px] text-slate-400">{review.body}</p>
      </div>
    </li>
  );
}

export function GameReviewsSection({
  slug,
  onSummary,
}: {
  slug: string;
  onSummary?: (summary: GameReviewSummary) => void;
}) {
  const { user, pushToast } = usePlatform();
  const [filter, setFilter] = useState<ReviewFilter>("all");
  const [sort, setSort] = useState<GameReviewSort>("helpful");
  const [platform, setPlatform] = useState<GameReviewPlatform>("all");
  const [page, setPage] = useState<GameReviewPage | null>(null);
  const [items, setItems] = useState<GameReview[]>([]);
  const [recent, setRecent] = useState<GameReview[]>([]);
  const [loadingMore, setLoadingMore] = useState(false);
  const [loadError, setLoadError] = useState("");
  const [editing, setEditing] = useState(false);
  const [draftRecommended, setDraftRecommended] = useState<boolean | null>(null);
  const [draftBody, setDraftBody] = useState("");
  const [saving, setSaving] = useState(false);

  const query = useCallback(
    (cursor?: string) =>
      `/api/platform/store/games/${encodeURIComponent(slug)}/reviews?filter=${filter}&sort=${sort}&platform=${platform}&limit=${PAGE_SIZE}` +
      (cursor ? `&cursor=${encodeURIComponent(cursor)}` : ""),
    [filter, platform, slug, sort],
  );

  const applyPage = useCallback(
    (next: GameReviewPage) => {
      setPage(next);
      setItems(next.items);
      setLoadError("");
      onSummary?.(next.summary);
    },
    [onSummary],
  );

  useEffect(() => {
    let active = true;
    void apiFetch<GameReviewPage>(query())
      .then((next) => {
        if (active) applyPage(next);
      })
      .catch((err) => {
        if (active) setLoadError(err instanceof Error ? err.message : "Não foi possível carregar as avaliações.");
      });
    return () => {
      active = false;
    };
  }, [applyPage, query, user?.userId]);

  // Coluna "Recentes": sempre as 4 últimas, independente dos filtros.
  useEffect(() => {
    let active = true;
    void apiFetch<GameReviewPage>(
      `/api/platform/store/games/${encodeURIComponent(slug)}/reviews?sort=recent&limit=4`,
    )
      .then((next) => {
        if (active) setRecent(next.items);
      })
      .catch(() => {
        // A coluna fica vazia sem os dados.
      });
    return () => {
      active = false;
    };
  }, [slug, page?.summary.totalReviews]);

  async function reload() {
    applyPage(await apiFetch<GameReviewPage>(query()));
  }

  async function loadMore() {
    if (!page?.nextCursor) return;
    setLoadingMore(true);
    try {
      const next = await apiFetch<GameReviewPage>(query(page.nextCursor));
      setPage(next);
      setItems((cur) => {
        const seen = new Set(cur.map((r) => r.reviewId));
        return [...cur, ...next.items.filter((r) => !seen.has(r.reviewId))];
      });
    } catch (err) {
      pushToast({
        title: "Não foi possível carregar mais avaliações",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setLoadingMore(false);
    }
  }

  async function vote(review: GameReview, helpful: boolean | null, funny: boolean) {
    try {
      const updated = await apiFetch<GameReview>(
        `/api/platform/store/games/${encodeURIComponent(slug)}/reviews/${review.reviewId}/vote`,
        { method: "PUT", body: JSON.stringify({ helpful, funny }) },
      );
      setItems((cur) => cur.map((r) => (r.reviewId === updated.reviewId ? updated : r)));
    } catch (err) {
      pushToast({
        title: "Não foi possível registrar seu voto",
        body: err instanceof Error ? err.message : undefined,
        tone: "warning",
      });
    }
  }

  function startEditing() {
    if (!user) {
      pushToast({ title: "Entre na sua conta para avaliar", tone: "info" });
      return;
    }
    if (!page?.canReview) {
      pushToast({ title: "Só quem tem o jogo na biblioteca pode avaliar", tone: "info" });
      return;
    }
    setDraftRecommended(page?.viewerReview?.isRecommended ?? null);
    setDraftBody(page?.viewerReview?.body ?? "");
    setEditing(true);
  }

  async function saveReview() {
    if (draftRecommended === null) return;
    setSaving(true);
    try {
      await apiFetch<GameReview>(`/api/platform/store/games/${encodeURIComponent(slug)}/reviews`, {
        method: "PUT",
        body: JSON.stringify({ isRecommended: draftRecommended, body: draftBody }),
      });
      setEditing(false);
      await reload();
      pushToast({ title: "Avaliação publicada", body: "Obrigado por ajudar outros jogadores.", tone: "success" });
    } catch (err) {
      pushToast({
        title: "Não foi possível publicar a avaliação",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setSaving(false);
    }
  }

  async function deleteReview() {
    if (!window.confirm("Excluir sua avaliação?")) return;
    setSaving(true);
    try {
      await apiFetch(`/api/platform/store/games/${encodeURIComponent(slug)}/reviews`, { method: "DELETE" });
      setEditing(false);
      await reload();
      pushToast({ title: "Avaliação excluída", tone: "info" });
    } catch (err) {
      pushToast({
        title: "Não foi possível excluir",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setSaving(false);
    }
  }

  const summary = page?.summary ?? null;
  const trimmedLength = draftBody.trim().length;
  const own = page?.viewerReview ?? null;
  const tab = (active: boolean) =>
    `rounded-md px-2.5 py-1.5 text-[11px] font-semibold transition ${
      active ? "bg-[#1f2937] text-white" : "text-slate-400 hover:text-slate-200"
    }`;

  return (
    <section id="avaliacoes" className="scroll-mt-32 space-y-5">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <span className="text-[11px] font-bold uppercase tracking-wider text-sky-400">Avaliações dos jogadores</span>
          <h2 className="font-heading text-2xl font-bold text-white">O que a comunidade acha</h2>
        </div>
        {!editing && (
          <button
            type="button"
            onClick={startEditing}
            className="rounded-lg bg-orange-500 px-4 py-2.5 text-sm font-bold text-slate-950 shadow-lg shadow-orange-500/20 hover:bg-orange-400"
          >
            ✍️ {own ? "Editar sua avaliação" : "Escrever avaliação"}
          </button>
        )}
      </div>

      {/* RESUMO: geral · últimos 30 dias · por plataforma */}
      <div className="grid gap-6 rounded-xl border border-slate-800 bg-[#111827] p-5 md:grid-cols-[1fr_1fr_0.8fr]">
        <SummaryBlock eyebrow="Geral" summary={summary} />
        <SummaryBlock eyebrow="Recentes · 30 dias" summary={page?.recentSummary} />
        <div className="space-y-2">
          <span className="text-[10px] font-bold uppercase tracking-wider text-slate-500">Por plataforma</span>
          {(
            [
              ["🌐 Navegador", page?.webGlSummary],
              ["🖥️ PC (Launcher)", page?.windowsSummary],
            ] as const
          ).map(([label, s]) => (
            <div key={label} className="flex items-center justify-between text-xs">
              <span className="text-slate-300">{label}</span>
              <span className="font-mono-num text-slate-400">
                {s && s.totalReviews > 0 ? `${s.positivePercent}% · ${s.totalReviews}` : "—"}
              </span>
            </div>
          ))}
        </div>
      </div>

      {/* EDITOR DA PRÓPRIA AVALIAÇÃO */}
      {editing && (
        <div className="space-y-3 rounded-xl border border-sky-500/30 bg-[#0D1321] p-4">
          <b className="text-sm text-white">{own ? "Editar sua avaliação" : "Você recomenda este jogo?"}</b>
          <div className="flex gap-2">
            {[
              { value: true, label: "👍 Sim, recomendo", active: "border-emerald-400 bg-emerald-400/15 text-emerald-200" },
              { value: false, label: "👎 Não recomendo", active: "border-rose-400 bg-rose-400/15 text-rose-200" },
            ].map((opt) => (
              <button
                key={String(opt.value)}
                type="button"
                aria-pressed={draftRecommended === opt.value}
                onClick={() => setDraftRecommended(opt.value)}
                className={`rounded-lg border px-3.5 py-2 text-xs font-bold transition ${
                  draftRecommended === opt.value ? opt.active : "border-slate-700 text-slate-300 hover:border-slate-500"
                }`}
              >
                {opt.label}
              </button>
            ))}
          </div>
          <textarea
            value={draftBody}
            onChange={(e) => setDraftBody(e.target.value.slice(0, REVIEW_MAX))}
            rows={5}
            placeholder="Conte o que achou: jogabilidade, desempenho, diversão com amigos…"
            aria-label="Texto da avaliação"
            className="w-full resize-y rounded-lg border border-slate-700 bg-[#111827] p-3 text-sm text-white placeholder:text-slate-500 focus:border-sky-400 focus:outline-none"
          />
          <div className="flex flex-wrap items-center justify-between gap-2">
            <span className="text-[11px] text-slate-500">
              {trimmedLength < REVIEW_MIN ? `Mínimo de ${REVIEW_MIN} caracteres` : `${trimmedLength}/${REVIEW_MAX}`}
            </span>
            <div className="flex gap-2">
              {own && (
                <button
                  type="button"
                  disabled={saving}
                  onClick={() => void deleteReview()}
                  className="rounded-lg px-3.5 py-2 text-xs font-bold text-rose-400 hover:underline"
                >
                  Excluir
                </button>
              )}
              <button
                type="button"
                onClick={() => setEditing(false)}
                className="rounded-lg border border-slate-700 px-3.5 py-2 text-xs font-bold text-slate-300"
              >
                Cancelar
              </button>
              <button
                type="button"
                disabled={saving || draftRecommended === null || trimmedLength < REVIEW_MIN}
                onClick={() => void saveReview()}
                className="rounded-lg bg-orange-500 px-4 py-2 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-50"
              >
                {saving ? "Publicando…" : own ? "Salvar alterações" : "Publicar avaliação"}
              </button>
            </div>
          </div>
        </div>
      )}

      {/* FILTROS */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap gap-2">
          <div role="group" aria-label="Ordenar e filtrar" className="flex rounded-lg border border-slate-800 bg-[#0D1321] p-1">
            <button type="button" className={tab(sort === "helpful" && filter === "all")} onClick={() => { setSort("helpful"); setFilter("all"); }}>
              Mais úteis
            </button>
            <button type="button" className={tab(sort === "recent" && filter === "all")} onClick={() => { setSort("recent"); setFilter("all"); }}>
              Recentes
            </button>
            <button type="button" className={tab(filter === "positive")} onClick={() => setFilter("positive")}>
              👍 Positivas
            </button>
            <button type="button" className={tab(filter === "negative")} onClick={() => setFilter("negative")}>
              👎 Negativas
            </button>
          </div>
          <div role="group" aria-label="Plataforma" className="flex rounded-lg border border-slate-800 bg-[#0D1321] p-1">
            {(
              [
                ["all", "Todas"],
                ["webgl", "🌐 Navegador"],
                ["windows", "🖥️ PC"],
              ] as const
            ).map(([value, label]) => (
              <button key={value} type="button" className={tab(platform === value)} onClick={() => setPlatform(value)}>
                {label}
              </button>
            ))}
          </div>
        </div>
        {summary && summary.totalReviews > 0 && (
          <span className="text-[11px] text-slate-500">
            Mostrando {items.length} de {summary.totalReviews}
          </span>
        )}
      </div>

      <div className="grid gap-5 lg:grid-cols-[1fr_280px]">
        <div className="space-y-3">
          {own && !editing && filter === "all" && platform === "all" && (
            <div className="space-y-1.5">
              <span className="text-[11px] font-bold uppercase tracking-wider text-slate-500">Sua avaliação</span>
              <ReviewCard review={own} canVote={false} />
            </div>
          )}
          {loadError ? (
            <p className="text-sm text-rose-300">{loadError}</p>
          ) : !page ? (
            <p className="text-sm text-slate-400">Carregando avaliações…</p>
          ) : items.length === 0 ? (
            <p className="rounded-xl border border-dashed border-slate-800 p-6 text-center text-sm text-slate-400">
              {summary?.totalReviews ? "Nenhuma avaliação neste filtro." : "Ainda não há avaliações. Seja o primeiro!"}
            </p>
          ) : (
            items
              .filter((r) => !r.isOwn)
              .map((review) => (
                <ReviewCard key={review.reviewId} review={review} canVote={!!user} onVote={(r, h, f) => void vote(r, h, f)} />
              ))
          )}
          {page?.nextCursor && (
            <button
              type="button"
              disabled={loadingMore}
              onClick={() => void loadMore()}
              className="w-full rounded-xl border border-slate-700 py-2.5 text-xs font-bold text-slate-200 hover:border-sky-400 disabled:opacity-60"
            >
              {loadingMore ? "Carregando…" : "Ver mais avaliações"}
            </button>
          )}
        </div>

        <aside className="space-y-2.5">
          <b className="font-heading text-sm text-white">Recentes</b>
          {recent.length === 0 ? (
            <p className="text-[11px] text-slate-500">Nenhuma avaliação recente.</p>
          ) : (
            <ul className="space-y-2">
              {recent.map((r) => (
                <CompactReview key={r.reviewId} review={r} />
              ))}
            </ul>
          )}
          {page?.nextCursor && summary && (
            <button
              type="button"
              disabled={loadingMore}
              onClick={() => void loadMore()}
              className="rounded-lg border border-slate-700 px-3.5 py-2 text-xs font-semibold text-slate-200 hover:border-sky-400"
            >
              Ver todas as {summary.totalReviews} avaliações ›
            </button>
          )}
        </aside>
      </div>
    </section>
  );
}

export function GameCommentsSection({ slug, aside }: { slug: string; aside?: ReactNode }) {
  const { user, profile, pushToast } = usePlatform();
  const [page, setPage] = useState<GameCommentPage | null>(null);
  const [items, setItems] = useState<GameComment[]>([]);
  const [loadError, setLoadError] = useState("");
  const [draft, setDraft] = useState("");
  const [posting, setPosting] = useState(false);
  const [loadingMore, setLoadingMore] = useState(false);

  useEffect(() => {
    let active = true;
    void apiFetch<GameCommentPage>(`/api/platform/store/games/${encodeURIComponent(slug)}/comments?limit=20`)
      .then((next) => {
        if (!active) return;
        setPage(next);
        setItems(next.items);
        setLoadError("");
      })
      .catch((err) => {
        if (active) setLoadError(err instanceof Error ? err.message : "Não foi possível carregar os comentários.");
      });
    return () => {
      active = false;
    };
  }, [slug, user?.userId]);

  async function postComment() {
    const body = draft.trim();
    if (!body) return;
    setPosting(true);
    try {
      const created = await apiFetch<GameComment>(
        `/api/platform/store/games/${encodeURIComponent(slug)}/comments`,
        { method: "POST", body: JSON.stringify({ body }) },
      );
      setItems((cur) => [created, ...cur]);
      setPage((cur) => (cur ? { ...cur, totalComments: cur.totalComments + 1 } : cur));
      setDraft("");
    } catch (err) {
      pushToast({
        title: "Não foi possível comentar",
        body: err instanceof Error ? err.message : undefined,
        tone: "warning",
      });
    } finally {
      setPosting(false);
    }
  }

  async function deleteComment(commentId: string) {
    if (!window.confirm("Apagar este comentário?")) return;
    try {
      await apiFetch(`/api/platform/store/games/${encodeURIComponent(slug)}/comments/${commentId}`, {
        method: "DELETE",
      });
      setItems((cur) => cur.filter((c) => c.commentId !== commentId));
      setPage((cur) => (cur ? { ...cur, totalComments: Math.max(0, cur.totalComments - 1) } : cur));
    } catch (err) {
      pushToast({
        title: "Não foi possível apagar",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    }
  }

  async function loadMore() {
    if (!page?.nextCursor) return;
    setLoadingMore(true);
    try {
      const next = await apiFetch<GameCommentPage>(
        `/api/platform/store/games/${encodeURIComponent(slug)}/comments?limit=20&cursor=${encodeURIComponent(page.nextCursor)}`,
      );
      setPage(next);
      setItems((cur) => {
        const seen = new Set(cur.map((c) => c.commentId));
        return [...cur, ...next.items.filter((c) => !seen.has(c.commentId))];
      });
    } catch (err) {
      pushToast({
        title: "Não foi possível carregar mais comentários",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setLoadingMore(false);
    }
  }

  return (
    <section id="comunidade" className="scroll-mt-32 space-y-5">
      <div>
        <span className="text-[11px] font-bold uppercase tracking-wider text-violet-400">Comunidade</span>
        <h2 className="font-heading text-2xl font-bold text-white">
          Comentários e discussões{" "}
          {page && page.totalComments > 0 && (
            <span className="font-mono-num text-base text-slate-500">({page.totalComments})</span>
          )}
        </h2>
      </div>

      <div className="grid gap-5 lg:grid-cols-[1fr_280px]">
        <div className="space-y-3">
          {user && (
            <div className="flex items-start gap-3 rounded-xl border border-slate-800 bg-[#111827] p-3">
              <Avatar iconId={profile?.profileIconId ?? 1} size={32} />
              <div className="flex-1 space-y-2">
                <textarea
                  value={draft}
                  onChange={(e) => setDraft(e.target.value.slice(0, COMMENT_MAX))}
                  rows={draft ? 3 : 1}
                  placeholder="Escreva um comentário para a comunidade…"
                  aria-label="Novo comentário"
                  className="w-full resize-y bg-transparent py-1.5 text-sm text-white placeholder:text-slate-500 focus:outline-none"
                />
                {draft && (
                  <span className="text-[11px] text-slate-500">
                    {draft.length}/{COMMENT_MAX}
                  </span>
                )}
              </div>
              <button
                type="button"
                disabled={posting || draft.trim().length === 0}
                onClick={() => void postComment()}
                className="rounded-lg bg-orange-500 px-3.5 py-1.5 text-xs font-bold text-slate-950 hover:bg-orange-400 disabled:opacity-50"
              >
                {posting ? "Enviando…" : "Publicar"}
              </button>
            </div>
          )}

          {loadError ? (
            <p className="text-sm text-rose-300">{loadError}</p>
          ) : !page ? (
            <p className="text-sm text-slate-400">Carregando comentários…</p>
          ) : items.length === 0 ? (
            <p className="rounded-xl border border-dashed border-slate-800 p-6 text-center text-sm text-slate-400">
              Nenhum comentário ainda. Comece a conversa!
            </p>
          ) : (
            <ul className="space-y-3">
              {items.map((comment) => (
                <li
                  key={comment.commentId}
                  className={`flex gap-3 rounded-xl border p-3.5 ${
                    comment.isStudioPost ? "border-orange-500/60 bg-orange-500/[0.04]" : "border-slate-800 bg-[#111827]"
                  }`}
                >
                  <Avatar iconId={comment.profileIconId} size={32} />
                  <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <b className="text-sm text-white">{comment.playerName}</b>
                      {comment.isStudioPost ? (
                        <span className="rounded-full border border-orange-500/60 bg-orange-500/15 px-2 py-0.5 text-[10px] font-extrabold tracking-wider text-orange-300">
                          PRODUTORA
                        </span>
                      ) : (
                        comment.authorOwnsGame && (
                          <span className="rounded bg-emerald-500/15 px-1.5 py-0.5 text-[10px] font-bold text-emerald-300">
                            Tem o jogo
                          </span>
                        )
                      )}
                      <span className="text-[11px] text-slate-500">{formatRelativeTime(comment.createdAtUtc)}</span>
                      {comment.canDelete && (
                        <button
                          type="button"
                          onClick={() => void deleteComment(comment.commentId)}
                          className="ml-auto text-[11px] font-semibold text-slate-500 hover:text-rose-400"
                        >
                          Apagar
                        </button>
                      )}
                    </div>
                    <p className="mt-1 whitespace-pre-line break-words text-sm text-slate-300">{comment.body}</p>
                  </div>
                </li>
              ))}
            </ul>
          )}

          {page?.nextCursor && (
            <button
              type="button"
              disabled={loadingMore}
              onClick={() => void loadMore()}
              className="w-full rounded-xl border border-slate-700 py-2.5 text-xs font-bold text-slate-200 hover:border-sky-400 disabled:opacity-60"
            >
              {loadingMore ? "Carregando…" : "Ver comentários anteriores"}
            </button>
          )}
        </div>

        {aside && <aside className="space-y-3">{aside}</aside>}
      </div>
    </section>
  );
}
