import { translateApiProblem } from "@/lib/password-policy";

export interface ApiProblem {
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
}

export async function readProblem(response: Response): Promise<ApiProblem | null> {
  try {
    return (await response.json()) as ApiProblem;
  } catch {
    return null;
  }
}

export async function apiFetch<T>(
  path: string,
  init?: RequestInit,
  fallbackError = "Não foi possível concluir a operação.",
): Promise<T> {
  const response = await fetch(path, {
    cache: "no-store",
    ...init,
    headers: {
      ...(init?.body && !(init.body instanceof FormData)
        ? { "Content-Type": "application/json" }
        : {}),
      ...(init?.headers ?? {}),
    },
  });

  if (!response.ok) {
    const problem = await readProblem(response);
    throw new Error(translateApiProblem(problem, fallbackError));
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export function resolveAvatarPath(profileIconId?: number | null): string {
  const safeId =
    typeof profileIconId === "number" && profileIconId >= 1 && profileIconId <= 8
      ? profileIconId
      : 1;
  return `/profile-icons/avatar-${safeId}.svg`;
}

export const BANNER_THEMES = [
  { id: 1, name: "Cobalt Ignition", css: "from-slate-900 via-blue-950 to-orange-950" },
  { id: 2, name: "Abyssal Cyan", css: "from-slate-950 via-cyan-950 to-indigo-950" },
  { id: 3, name: "Ember Core", css: "from-zinc-950 via-orange-950 to-amber-950" },
  { id: 4, name: "Violet Arena", css: "from-slate-950 via-indigo-950 to-purple-950" },
  { id: 5, name: "Emerald Turbo", css: "from-slate-950 via-emerald-950 to-cyan-950" },
  { id: 6, name: "Turned Steel", css: "from-slate-900 via-slate-800 to-zinc-950" },
] as const;

export function getBannerThemeClass(themeId?: number | null): string {
  return (
    BANNER_THEMES.find((theme) => theme.id === themeId)?.css ??
    BANNER_THEMES[0].css
  );
}

export function formatPlaytime(seconds: number): string {
  if (!seconds || seconds < 60) {
    return "< 1 min";
  }
  const hours = seconds / 3600;
  if (hours >= 1) {
    return `${hours.toFixed(1)} h`;
  }
  return `${Math.round(seconds / 60)} min`;
}
