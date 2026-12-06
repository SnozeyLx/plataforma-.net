import { NextResponse } from "next/server";

export interface AuthTokensResponse {
  tokenType: string;
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  refreshToken: string;
  refreshTokenExpiresAtUtc: string;
}

export interface CurrentUserResponse {
  userId: string;
  email: string;
}

export const accessTokenCookie = "platform_access";
export const refreshTokenCookie = "platform_refresh";
/** Short-lived 2FA login challenge, kept server-side only (HttpOnly) between the password and code steps. */
export const twoFactorChallengeCookie = "platform_2fa_challenge";
const twoFactorChallengePath = "/api/auth/login";

export async function requestAuthApi(
  path: string,
  init?: RequestInit,
): Promise<Response | null> {
  const baseUrl = (process.env.AUTH_API_BASE_URL ?? "http://localhost:5000").replace(
    /\/+$/,
    "",
  );

  try {
    return await fetch(`${baseUrl}/api/auth${path}`, {
      ...init,
      cache: "no-store",
      redirect: "manual",
    });
  } catch {
    return null;
  }
}

export async function requestPlatformApi(
  path: string,
  init?: RequestInit,
): Promise<Response | null> {
  const baseUrl = (process.env.AUTH_API_BASE_URL ?? "http://localhost:5000").replace(
    /\/+$/,
    "",
  );

  try {
    return await fetch(`${baseUrl}/api${path}`, {
      ...init,
      cache: "no-store",
      redirect: "manual",
    });
  } catch {
    return null;
  }
}

export async function requestApiHealth(): Promise<Response | null> {
  const baseUrl = (process.env.AUTH_API_BASE_URL ?? "http://localhost:5000").replace(
    /\/+$/,
    "",
  );

  try {
    return await fetch(`${baseUrl}/health`, {
      cache: "no-store",
      redirect: "manual",
    });
  } catch {
    return null;
  }
}

export async function readJson(response: Response): Promise<unknown> {
  try {
    return await response.json();
  } catch {
    return null;
  }
}

export async function readRequestJson(request: Request): Promise<unknown> {
  try {
    return await request.json();
  } catch {
    return null;
  }
}

export function isAuthTokensResponse(value: unknown): value is AuthTokensResponse {
  if (typeof value !== "object" || value === null) {
    return false;
  }

  const tokens = value as Record<string, unknown>;
  return (
    typeof tokens.accessToken === "string" &&
    typeof tokens.refreshToken === "string" &&
    typeof tokens.accessTokenExpiresAtUtc === "string" &&
    typeof tokens.refreshTokenExpiresAtUtc === "string"
  );
}

export function setAuthCookies(
  response: NextResponse,
  tokens: AuthTokensResponse,
): void {
  const secure = process.env.NODE_ENV === "production";

  response.cookies.set(accessTokenCookie, tokens.accessToken, {
    httpOnly: true,
    secure,
    sameSite: "lax",
    path: "/",
    expires: new Date(tokens.accessTokenExpiresAtUtc),
  });
  response.cookies.set(refreshTokenCookie, tokens.refreshToken, {
    httpOnly: true,
    secure,
    sameSite: "lax",
    path: "/",
    expires: new Date(tokens.refreshTokenExpiresAtUtc),
  });
}

export function setTwoFactorChallengeCookie(
  response: NextResponse,
  challengeToken: string,
  expiresInSeconds: number,
): void {
  response.cookies.set(twoFactorChallengeCookie, challengeToken, {
    httpOnly: true,
    secure: process.env.NODE_ENV === "production",
    sameSite: "strict",
    // Only sent to /api/auth/login and /api/auth/login/2fa.
    path: twoFactorChallengePath,
    maxAge: Math.max(30, Math.min(expiresInSeconds, 600)),
  });
}

export function clearTwoFactorChallengeCookie(response: NextResponse): void {
  response.cookies.set(twoFactorChallengeCookie, "", {
    httpOnly: true,
    secure: process.env.NODE_ENV === "production",
    sameSite: "strict",
    path: twoFactorChallengePath,
    maxAge: 0,
  });
}

/** Reads the 2FA challenge the Auth API returns (401 problem) when the password is right but a code is needed. */
export function readTwoFactorChallenge(
  payload: unknown,
): { challengeToken: string; expiresInSeconds: number } | null {
  if (typeof payload !== "object" || payload === null) {
    return null;
  }

  const problem = payload as Record<string, unknown>;
  if (problem.twoFactorRequired !== true || typeof problem.challengeToken !== "string") {
    return null;
  }

  return {
    challengeToken: problem.challengeToken,
    expiresInSeconds:
      typeof problem.challengeExpiresInSeconds === "number" ? problem.challengeExpiresInSeconds : 300,
  };
}

export function clearAuthCookies(response: NextResponse): void {
  response.cookies.set(accessTokenCookie, "", {
    httpOnly: true,
    secure: process.env.NODE_ENV === "production",
    sameSite: "lax",
    path: "/",
    maxAge: 0,
  });
  response.cookies.set(refreshTokenCookie, "", {
    httpOnly: true,
    secure: process.env.NODE_ENV === "production",
    sameSite: "lax",
    path: "/",
    maxAge: 0,
  });
}

export function isSameOriginMutation(request: Request): boolean {
  const origin = request.headers.get("origin");
  if (origin === null) {
    return true;
  }

  const forwardedHost = request.headers.get("x-forwarded-host")?.split(",")[0]?.trim();
  const host = forwardedHost ?? request.headers.get("host");
  const forwardedProtocol = request.headers.get("x-forwarded-proto")?.split(",")[0]?.trim();
  const protocol = forwardedProtocol ?? new URL(request.url).protocol.replace(/:$/, "");

  try {
    const originUrl = new URL(origin);
    if (host && originUrl.host.toLowerCase() === host.toLowerCase()) {
      return originUrl.protocol === `${protocol}:`;
    }

    return originUrl.origin === new URL(request.url).origin;
  } catch {
    return false;
  }
}

export function forwardClientIpHeaders(
  sourceHeaders: Headers,
  baseHeaders: Record<string, string> = {},
): Record<string, string> {
  const headers: Record<string, string> = { ...baseHeaders };
  const forwardedFor = sourceHeaders.get("x-forwarded-for");
  const realIp = sourceHeaders.get("x-real-ip");
  if (forwardedFor) {
    headers["x-forwarded-for"] = forwardedFor;
  } else if (realIp) {
    headers["x-forwarded-for"] = realIp;
  }

  return headers;
}

export function upstreamUnavailable(): NextResponse {
  return NextResponse.json(
    { title: "A API de autenticação está indisponível." },
    { status: 502 },
  );
}
