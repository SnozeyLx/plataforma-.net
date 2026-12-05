"use client";

import Image from "next/image";
import { useCallback, useEffect, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch, resolveAvatarPath } from "@/lib/platform-api";
import type {
  GameComment,
  GameCommentPage,
  GameReview,
  GameReviewPage,
  GameReviewSummary,
} from "@/lib/platform-types";

type ReviewFilter = "all" | "positive" | "negative";

const REVIEW_MIN = 10;
const REVIEW_MAX = 4000;
const COMMENT_MAX = 1000;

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

/** Color of the Steam-like label: blue/green for positive, amber for mixed, red for negative. */
export function summaryTone(summary: GameReviewSummary | null): string {
  if (!summary || summary.totalReviews === 0) return "text-slate-400";
  if (summary.positivePercent >= 70) return "text-sky-300";
  if (summary.positivePercent >= 40) return "text-amber-300";
  return "text-rose-300";
}

function Avatar({ iconId }: { iconId: number }) {
  return (
    <Image
      src={resolveAvatarPath(iconId)}
      alt=""
      width={36}
      height={36}
      className="h-9 w-9 shrink-0 rounded-lg"
    />
  );
}

function ReviewCard({ review }: { review: GameReview }) {
  const [expanded, setExpanded] = useState(false);
  const long = review.body.length > 420;
  return (
    <article className="rounded-xl border border-slate-800 bg-[#162033] p-4">
      <div className="flex items-start gap-3">
        <Avatar iconId={review.profileIconId} />
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <b className="truncate text-sm text-white">{review.playerName}</b>
            <span className="text-[11px] text-slate-500">
              {formatRelativeTime(review.updatedAtUtc)}
              {review.updatedAtUtc !== review.createdAtUtc ? " · editada" : ""}
            </span>
          </div>
          <div className="mt-1 flex flex-wrap items-center gap-2 text-[11px]">
            <span
              className={`rounded-md px-2 py-0.5 font-extrabold ${
                review.isRecommended ? "bg-sky-400/15 text-sky-300" : "bg-rose-400/15 text-rose-300"
              }`}
            >
              {review.isRecommended ? "👍 Recomenda" : "👎 Não recomenda"}
            </span>
            <span className="text-slate-400">{formatPlaytime(review.playtimeSeconds)} registradas</span>
          </div>
        </div>
      </div>
      <p
        className={`mt-3 whitespace-pre-line text-sm leading-relaxed text-slate-300 ${
          long && !expanded ? "line-clamp-6" : ""
        }`}
      >
        {review.body}
      </p>
      {long && (
        <button
          type="button"
          onClick={() => setExpanded((v) => !v)}
          className="mt-1.5 text-xs font-bold text-sky-400 hover:underline"
        >
          {expanded ? "Mostrar menos" : "Ler mais"}
        </button>
      )}
    </article>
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
  const [page, setPage] = useState<GameReviewPage | null>(null);
  const [items, setItems] = useState<GameReview[]>([]);
  const [loadingMore, setLoadingMore] = useState(false);
  const [loadError, setLoadError] = useState("");
  const [editing, setEditing] = useState(false);
  const [draftRecommended, setDraftRecommended] = useState<boolean | null>(null);
  const [draftBody, setDraftBody] = useState("");
  const [saving, setSaving] = useState(false);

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
    void apiFetch<GameReviewPage>(
      `/api/platform/store/games/${encodeURIComponent(slug)}/reviews?filter=${filter}&limit=10`,
    )
      .then((next) => {
        if (active) applyPage(next);
      })
      .catch((err) => {
        if (active) setLoadError(err instanceof Error ? err.message : "Não foi possível carregar as avaliações.");
      });
    return () => {
      active = false;
    };
  }, [applyPage, filter, slug, user?.userId]);

  async function reload() {
    const next = await apiFetch<GameReviewPage>(
      `/api/platform/store/games/${encodeURIComponent(slug)}/reviews?filter=${filter}&limit=10`,
    );
    applyPage(next);
  }

  async function loadMore() {
    if (!page?.nextCursor) return;
    setLoadingMore(true);
    try {
      const next = await apiFetch<GameReviewPage>(
        `/api/platform/store/games/${encodeURIComponent(slug)}/reviews?filter=${filter}&limit=10&cursor=${encodeURIComponent(page.nextCursor)}`,
      );
      setPage(next);
      setItems((cur) => [...cur, ...next.items]);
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

  function startEditing() {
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

  return (
    <section id="avaliacoes" className="scroll-mt-32 space-y-5 rounded-2xl border border-slate-800 bg-[#111827] p-6">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h2 className="font-display text-xl font-extrabold text-white">Avaliações dos jogadores</h2>
          {summary && (
            <p className="mt-1 text-sm">
              <b className={summaryTone(summary)}>{summary.label}</b>
              {summary.totalReviews > 0 && (
                <span className="text-slate-400">
                  {" "}
                  · {summary.positivePercent}% de {summary.totalReviews}{" "}
                  {summary.totalReviews === 1 ? "avaliação positiva" : "avaliações positivas"}
                </span>
              )}
            </p>
          )}
        </div>
        {summary && summary.totalReviews > 0 && (
          <div className="h-2 w-48 overflow-hidden rounded-full bg-rose-500/40" aria-hidden>
            <div className="h-full bg-sky-400" style={{ width: `${summary.positivePercent}%` }} />
          </div>
        )}
      </div>

      {/* Avaliação do próprio jogador */}
      {user && page && (
        page.canReview ? (
          editing ? (
            <div className="space-y-3 rounded-xl border border-sky-500/30 bg-[#0D1321] p-4">
              <b className="text-sm text-white">{own ? "Editar sua avaliação" : "Você recomenda este jogo?"}</b>
              <div className="flex gap-2">
                {[
                  { value: true, label: "👍 Sim, recomendo", active: "border-sky-400 bg-sky-400/15 text-sky-200" },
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
                <span className={`text-[11px] ${trimmedLength < REVIEW_MIN ? "text-slate-500" : "text-slate-400"}`}>
                  {trimmedLength < REVIEW_MIN
                    ? `Mínimo de ${REVIEW_MIN} caracteres`
                    : `${trimmedLength}/${REVIEW_MAX}`}
                </span>
                <div className="flex gap-2">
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
          ) : own ? (
            <div className="space-y-2">
              <div className="flex items-center justify-between gap-2">
                <span className="text-[11px] font-extrabold uppercase tracking-wider text-slate-400">Sua avaliação</span>
                <div className="flex gap-3 text-xs font-bold">
                  <button type="button" onClick={startEditing} className="text-sky-400 hover:underline">
                    Editar
                  </button>
                  <button
                    type="button"
                    disabled={saving}
                    onClick={() => void deleteReview()}
                    className="text-rose-400 hover:underline"
                  >
                    Excluir
                  </button>
                </div>
              </div>
              <ReviewCard review={own} />
            </div>
          ) : (
            <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-dashed border-slate-700 p-4">
              <p className="text-sm text-slate-300">Você tem este jogo. Que tal contar o que achou?</p>
              <button
                type="button"
                onClick={startEditing}
                className="rounded-lg bg-orange-500 px-4 py-2 text-xs font-extrabold text-slate-950 hover:bg-orange-400"
              >
                Escrever avaliação
              </button>
            </div>
          )
        ) : (
          <p className="rounded-xl border border-dashed border-slate-800 p-3 text-xs text-slate-400">
            Só quem tem o jogo na biblioteca pode avaliar.
          </p>
        )
      )}

      <div role="tablist" aria-label="Filtrar avaliações" className="flex gap-1">
        {(
          [
            ["all", "Todas"],
            ["positive", "Positivas"],
            ["negative", "Negativas"],
          ] as const
        ).map(([value, label]) => (
          <button
            key={value}
            type="button"
            role="tab"
            aria-selected={filter === value}
            onClick={() => setFilter(value)}
            className={`rounded-lg px-3.5 py-2 text-xs font-bold transition ${
              filter === value ? "bg-sky-400/15 text-sky-300" : "text-slate-400 hover:bg-slate-800"
            }`}
          >
            {label}
          </button>
        ))}
      </div>

      {loadError ? (
        <p className="text-sm text-rose-300">{loadError}</p>
      ) : !page ? (
        <p className="text-sm text-slate-400">Carregando avaliações…</p>
      ) : items.length === 0 ? (
        <p className="rounded-xl border border-dashed border-slate-800 p-6 text-center text-sm text-slate-400">
          {summary?.totalReviews ? "Nenhuma avaliação neste filtro." : "Ainda não há avaliações. Seja o primeiro!"}
        </p>
      ) : (
        <div className="space-y-3">
          {items.map((review) => (
            <ReviewCard key={review.reviewId} review={review} />
          ))}
        </div>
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
    </section>
  );
}

export function GameCommentsSection({ slug }: { slug: string }) {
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
    <section id="comentarios" className="scroll-mt-32 space-y-5 rounded-2xl border border-slate-800 bg-[#111827] p-6">
      <h2 className="font-display text-xl font-extrabold text-white">
        Comentários{" "}
        {page && page.totalComments > 0 && (
          <span className="font-mono-num text-base text-slate-500">({page.totalComments})</span>
        )}
      </h2>

      {user && (
        <div className="flex gap-3">
          <Avatar iconId={profile?.profileIconId ?? 1} />
          <div className="flex-1 space-y-2">
            <textarea
              value={draft}
              onChange={(e) => setDraft(e.target.value.slice(0, COMMENT_MAX))}
              rows={2}
              placeholder="Escreva um comentário para a comunidade…"
              aria-label="Novo comentário"
              className="w-full resize-y rounded-lg border border-slate-700 bg-[#0D1321] p-3 text-sm text-white placeholder:text-slate-500 focus:border-sky-400 focus:outline-none"
            />
            <div className="flex items-center justify-between">
              <span className="text-[11px] text-slate-500">
                {draft.length}/{COMMENT_MAX}
              </span>
              <button
                type="button"
                disabled={posting || draft.trim().length === 0}
                onClick={() => void postComment()}
                className="rounded-lg bg-sky-400 px-4 py-2 text-xs font-extrabold text-slate-950 hover:bg-sky-300 disabled:opacity-50"
              >
                {posting ? "Enviando…" : "Comentar"}
              </button>
            </div>
          </div>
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
        <ul className="space-y-4">
          {items.map((comment) => (
            <li key={comment.commentId} className="flex gap-3">
              <Avatar iconId={comment.profileIconId} />
              <div className="min-w-0 flex-1">
                <div className="flex flex-wrap items-center gap-2">
                  <b className="text-sm text-white">{comment.playerName}</b>
                  {comment.authorOwnsGame && (
                    <span className="rounded bg-emerald-500/15 px-1.5 py-0.5 text-[10px] font-bold text-emerald-300">
                      Tem o jogo
                    </span>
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
    </section>
  );
}
