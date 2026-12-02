import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import {
  accessTokenCookie,
  clearAuthCookies,
  isAuthTokensResponse,
  readJson,
  refreshTokenCookie,
  requestAuthApi,
  setAuthCookies,
  upstreamUnavailable,
} from "@/lib/auth-api";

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

  const refreshResponse = await requestAuthApi("/refresh", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ refreshToken }),
  });

  if (!refreshResponse) {
    return upstreamUnavailable();
  }

  const refreshedTokens = await readJson(refreshResponse);
  if (!refreshResponse.ok || !isAuthTokensResponse(refreshedTokens)) {
    const response = NextResponse.json(
      { accessToken: null },
      { status: 401, headers: { "Cache-Control": "no-store" } },
    );
    clearAuthCookies(response);
    return response;
  }

  const response = NextResponse.json(
    { accessToken: refreshedTokens.accessToken },
    { headers: { "Cache-Control": "no-store" } },
  );
  setAuthCookies(response, refreshedTokens);
  return response;
}
