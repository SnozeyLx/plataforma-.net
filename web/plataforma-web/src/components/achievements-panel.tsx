"use client";

import Image from "next/image";
import { useEffect, useMemo, useState } from "react";
import { apiFetch } from "@/lib/platform-api";
import type {
  GameAchievementGroup,
  GameAchievementItem,
  PlatformAchievementItem,
} from "@/lib/platform-types";

type Scope = "platform" | "games";
type Filter = "all" | "unlocked" | "locked";
type Sort = "recent" | "rarity" | "name";

/** Normalised achievement row shared by platform and game lists. */
interface AchievementRow {
  code: string;
  name: string;
  description: string | null;
  points: number;
  targetProgress: number;
  progressCurrent: number;
  completedAtUtc: string | null;
  globalUnlockPercent: number;
  icon: string;
}

const BADGE_ICONS: Record<string, string> = {
  ember: "🔥",
  spark: "✨",
  friends: "🤝",
  web: "🌐",
  webgl: "🌐",
  collector: "💎",
  trophy: "🏆",
  star: "⭐",
};

const RARE_THRESHOLD = 10;

function badgeIcon(key: string | undefined): string {
  if (!key) return "🏆";
  return BADGE_ICONS[key.toLowerCase()] ?? "🏆";
}

function formatUnlockDate(value: string): string {
  return new Date(value).toLocaleDateString("pt-BR", {
    day: "2-digit",
    month: "short",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });
}

function fromPlatform(item: PlatformAchievementItem): AchievementRow {
  return { ...item, globalUnlockPercent: item.globalUnlockPercent ?? 0, icon: badgeIcon(item.badgeIconKey) };
}

function fromGame(item: GameAchievementItem): AchievementRow {
  return { ...item, icon: "🏆" };
}

export function AchievementsPanel() {
  const [scope, setScope] = useState<Scope>("platform");
  const [filter, setFilter] = useState<Filter>("all");
  const [sort, setSort] = useState<Sort>("recent");
  const [platform, setPlatform] = useState<PlatformAchievementItem[] | null>(null);
  const [games, setGames] = useState<GameAchievementGroup[] | null>(null);
  const [selectedSlug, setSelectedSlug] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    void apiFetch<PlatformAchievementItem[]>("/api/platform/platform-achievements")
      .then((res) => active && setPlatform(res))
      .catch(() => active && setPlatform([]));
    void apiFetch<GameAchievementGroup[]>("/api/platform/game-achievements")
      .then((res) => {
        if (!active) return;
        setGames(res);
        setSelectedSlug((current) => current ?? res[0]?.slug ?? null);
      })
      .catch(() => active && setGames([]));
    return () => {
      active = false;
    };
  }, []);

  const selectedGame = games?.find((g) => g.slug === selectedSlug) ?? null;

  const rows: AchievementRow[] | null = useMemo(() => {
    if (scope === "platform") return platform ? platform.map(fromPlatform) : null;
    if (!games) return null;
    return selectedGame ? selectedGame.achievements.map(fromGame) : [];
  }, [scope, platform, games, selectedGame]);

  const visible = useMemo(() => {
    if (!rows) return [];
    const filtered = rows.filter((r) =>
      filter === "all" ? true : filter === "unlocked" ? Boolean(r.completedAtUtc) : !r.completedAtUtc,
    );
    return [...filtered].sort((a, b) => {
      if (sort === "name") return a.name.localeCompare(b.name, "pt-BR");
      if (sort === "rarity") return a.globalUnlockPercent - b.globalUnlockPercent;
      // recent: unlocked first (newest), then locked by closest to completion
      if (a.completedAtUtc && b.completedAtUtc) return b.completedAtUtc.localeCompare(a.completedAtUtc);
      if (a.completedAtUtc) return -1;
      if (b.completedAtUtc) return 1;
      return b.progressCurrent / b.targetProgress - a.progressCurrent / a.targetProgress;
    });
  }, [rows, filter, sort]);

  const total = rows?.length ?? 0;
  const unlocked = rows?.filter((r) => r.completedAtUtc).length ?? 0;
  const percent = total > 0 ? Math.round((unlocked * 100) / total) : 0;
  const pointsEarned = rows?.filter((r) => r.completedAtUtc).reduce((sum, r) => sum + r.points, 0) ?? 0;

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap gap-2 text-xs font-bold">
        {(
          [
            { id: "platform", label: "Conquistas da Plataforma" },
            { id: "games", label: `Conquistas dos Jogos${games ? ` (${games.length})` : ""}` },
          ] as const
        ).map((item) => (
          <button
            key={item.id}
            type="button"
            onClick={() => setScope(item.id)}
            className={`rounded-xl px-4 py-2 transition ${
              scope === item.id
                ? "bg-orange-500 text-slate-950"
                : "border border-slate-700 text-slate-300 hover:border-orange-400"
            }`}
          >
            {item.label}
          </button>
        ))}
      </div>

      <div className={scope === "games" ? "grid gap-5 lg:grid-cols-[280px_1fr]" : ""}>
        {scope === "games" && (
          <aside className="space-y-2">
            {games === null ? (
              <p className="text-xs text-slate-400">Carregando jogos…</p>
            ) : games.length === 0 ? (
              <p className="rounded-xl border border-slate-800 bg-[#111827] p-4 text-xs text-slate-400">
                Nenhum jogo da sua biblioteca possui conquistas ainda.
              </p>
            ) : (
              games.map((game) => {
                const pct = game.totalCount > 0 ? Math.round((game.unlockedCount * 100) / game.totalCount) : 0;
                const active = game.slug === selectedSlug;
                return (
                  <button
                    key={game.slug}
                    type="button"
                    onClick={() => setSelectedSlug(game.slug)}
                    className={`flex w-full items-center gap-3 rounded-xl border p-3 text-left transition ${
                      active ? "border-sky-400/60 bg-[#162033]" : "border-slate-800 bg-[#111827] hover:border-slate-600"
                    }`}
                  >
                    {game.iconUrl ? (
                      <Image src={game.iconUrl} alt="" width={40} height={40} className="rounded-lg" unoptimized />
                    ) : (
                      <span className="flex h-10 w-10 items-center justify-center rounded-lg bg-slate-800 text-lg">🎮</span>
                    )}
                    <span className="min-w-0 flex-1">
                      <b className="block truncate text-sm text-white">{game.name}</b>
                      <span className="text-[11px] text-slate-400">
                        {game.unlockedCount} de {game.totalCount} · {pct}%
                      </span>
                      <span className="mt-1 block h-1 overflow-hidden rounded-full bg-slate-800">
                        <span className="block h-full bg-sky-400" style={{ width: `${pct}%` }} />
                      </span>
                    </span>
                  </button>
                );
              })
            )}
          </aside>
        )}

        <section className="space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-6">
          <div className="flex flex-wrap items-end justify-between gap-4">
            <div>
              <h2 className="font-display text-xl font-extrabold text-white">
                {scope === "platform" ? "Conquistas ON FIRE" : selectedGame?.name ?? "Conquistas do Jogo"}
              </h2>
              <p className="text-xs text-slate-400">
                Você desbloqueou <b className="text-white">{unlocked}</b> de <b className="text-white">{total}</b>{" "}
                ({percent}%) · {pointsEarned} XP
              </p>
            </div>
            <div className="flex flex-wrap gap-2 text-[11px] font-bold">
              <select
                value={filter}
                onChange={(e) => setFilter(e.target.value as Filter)}
                className="rounded-lg border border-slate-700 bg-[#0A0E17] px-2 py-1.5 text-slate-200"
              >
                <option value="all">Todas</option>
                <option value="unlocked">Desbloqueadas</option>
                <option value="locked">Bloqueadas</option>
              </select>
              <select
                value={sort}
                onChange={(e) => setSort(e.target.value as Sort)}
                className="rounded-lg border border-slate-700 bg-[#0A0E17] px-2 py-1.5 text-slate-200"
              >
                <option value="recent">Mais recentes</option>
                <option value="rarity">Mais raras</option>
                <option value="name">Nome (A-Z)</option>
              </select>
            </div>
          </div>
          <div className="h-2 overflow-hidden rounded-full bg-slate-800">
            <div className="h-full bg-gradient-to-r from-orange-500 to-amber-300" style={{ width: `${percent}%` }} />
          </div>

          {rows === null ? (
            <p className="text-xs text-slate-400">Carregando conquistas…</p>
          ) : visible.length === 0 ? (
            <p className="text-xs text-slate-400">Nenhuma conquista para exibir com este filtro.</p>
          ) : (
            <ul className="space-y-2">
              {visible.map((ach) => (
                <AchievementRowView key={ach.code} ach={ach} />
              ))}
            </ul>
          )}
        </section>
      </div>
    </div>
  );
}

function AchievementRowView({ ach }: { ach: AchievementRow }) {
  const unlocked = Boolean(ach.completedAtUtc);
  const rare = ach.globalUnlockPercent > 0 && ach.globalUnlockPercent < RARE_THRESHOLD;
  const showProgress = !unlocked && ach.targetProgress > 1;
  const progressPct = Math.min(100, Math.round((ach.progressCurrent * 100) / Math.max(1, ach.targetProgress)));

  return (
    <li
      className={`flex items-center gap-4 rounded-xl border p-3 ${
        unlocked ? "border-emerald-500/30 bg-emerald-950/15" : "border-slate-800 bg-[#162033]"
      }`}
    >
      <span
        className={`flex h-14 w-14 shrink-0 items-center justify-center rounded-xl text-2xl ${
          unlocked
            ? rare
              ? "bg-gradient-to-br from-amber-400/40 to-orange-600/40 ring-2 ring-amber-400/70"
              : "bg-gradient-to-br from-sky-500/30 to-emerald-500/30"
            : "bg-slate-800 grayscale opacity-50"
        }`}
      >
        {ach.icon}
      </span>
      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-center gap-2">
          <b className={`text-sm ${unlocked ? "text-white" : "text-slate-300"}`}>{ach.name}</b>
          {rare && (
            <span className="rounded-full bg-amber-950 px-2 py-0.5 text-[10px] font-extrabold text-amber-300">RARA</span>
          )}
        </div>
        <p className="text-xs text-slate-400">{ach.description}</p>
        {showProgress && (
          <div className="mt-1.5 flex items-center gap-2">
            <span className="h-1.5 w-40 overflow-hidden rounded-full bg-slate-800">
              <span className="block h-full bg-sky-400" style={{ width: `${progressPct}%` }} />
            </span>
            <span className="font-mono-num text-[10px] text-slate-400">
              {ach.progressCurrent} / {ach.targetProgress}
            </span>
          </div>
        )}
      </div>
      <div className="shrink-0 text-right">
        <span className={`font-mono-num text-xs font-extrabold ${unlocked ? "text-emerald-400" : "text-amber-300"}`}>
          +{ach.points} XP
        </span>
        <span className="block text-[10px] text-slate-400">
          {unlocked ? `Desbloqueada em ${formatUnlockDate(ach.completedAtUtc!)}` : "Bloqueada"}
        </span>
        <span className="block text-[10px] text-slate-500">
          {ach.globalUnlockPercent.toLocaleString("pt-BR", { maximumFractionDigits: 1 })}% dos jogadores
        </span>
      </div>
    </li>
  );
}
