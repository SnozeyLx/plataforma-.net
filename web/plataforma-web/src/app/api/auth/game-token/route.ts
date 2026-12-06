import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import {
  accessTokenCookie,
  clearAuthCookies,
  refreshTokenCookie,
  requestAuthApi,
  setAuthCookies,
  upstreamUnavailable,
} from "@/lib/auth-api";
import { refreshSessionTokens } from "@/lib/session-refresh";

export const dynamic = "force-dynamic";

async function validateAccessToken(accessToken: string): Promise<boolean> {
  const upstream = await requestAuthApi("/me", {
    headers: { Authorization: `Bearer ${accessToken}` },
  });
  return Boolean(upstream?.ok);
}

export async function GET(): Promise<NextResponse> {
  const cookieStore = await cookies();
  const accessToken = cookieStore.get(accessTokenCookie)?.value;
  const refreshToken = cookieStore.get(refreshTokenCookie)?.value;

  if (!accessToken && !refreshToken) {
    return NextResponse.json(
      { accessToken: null },
      { status: 401, headers: { "Cache-Control": "no-store" } },
    );
  }

  if (accessToken && (await validateAccessToken(accessToken))) {
    return NextResponse.json(
      { accessToken },
      { headers: { "Cache-Control": "no-store" } },
    );
  }

  if (!refreshToken) {
    const response = NextResponse.json(
      { accessToken: null },
      { status: 401, headers: { "Cache-Control": "no-store" } },
    );
    clearAuthCookies(response);
    return response;
  }

  const refreshed = await refreshSessionTokens(refreshToken);
  if (refreshed.kind === "unavailable") {
    return upstreamUnavailable();
  }

  if (refreshed.kind !== "ok") {
    const response = NextResponse.json(
      { accessToken: null },
      { status: 401, headers: { "Cache-Control": "no-store" } },
    );
    clearAuthCookies(response);
    return response;
  }

  const refreshedTokens = refreshed.tokens;
  const response = NextResponse.json(
    { accessToken: refreshedTokens.accessToken },
    { headers: { "Cache-Control": "no-store" } },
  );
  setAuthCookies(response, refreshedTokens);
  return response;
}
