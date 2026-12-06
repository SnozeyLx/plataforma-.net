import { cookies } from "next/headers";
import {
  accessTokenCookie,
  readJson,
  refreshTokenCookie,
  requestAuthApi,
  type AuthTokensResponse,
} from "@/lib/auth-api";
import { refreshSessionTokens } from "@/lib/session-refresh";

type GameSessionResult =
  | { kind: "authenticated"; accessToken: string; refreshedTokens?: AuthTokensResponse }
  | { kind: "unauthenticated" }
  | { kind: "unavailable" }
  | { kind: "upstream-error"; status: number; body: unknown };

async function validateAccessToken(accessToken: string): Promise<Response | null> {
  return requestAuthApi("/me", {
    headers: { Authorization: `Bearer ${accessToken}` },
  });
}

export async function resolveGameSession(): Promise<GameSessionResult> {
  const cookieStore = await cookies();
  const accessToken = cookieStore.get(accessTokenCookie)?.value;
  const refreshToken = cookieStore.get(refreshTokenCookie)?.value;

  if (accessToken) {
    const userResponse = await validateAccessToken(accessToken);
    if (!userResponse) {
      return { kind: "unavailable" };
    }

    if (userResponse.ok) {
      return { kind: "authenticated", accessToken };
    }

    if (userResponse.status !== 401) {
      return {
        kind: "upstream-error",
        status: userResponse.status,
        body: await readJson(userResponse),
      };
    }
  }

  if (!refreshToken) {
    return { kind: "unauthenticated" };
  }

  const refreshed = await refreshSessionTokens(refreshToken);
  if (refreshed.kind === "unavailable") {
    return { kind: "unavailable" };
  }

  if (refreshed.kind === "rejected") {
    return refreshed.status === 401
      ? { kind: "unauthenticated" }
      : { kind: "upstream-error", status: refreshed.status, body: refreshed.body };
  }

  const refreshedTokens = refreshed.tokens;

  const userResponse = await validateAccessToken(refreshedTokens.accessToken);
  if (!userResponse) {
    return { kind: "unavailable" };
  }

  if (!userResponse.ok) {
    if (userResponse.status === 401) {
      return { kind: "unauthenticated" };
    }

    return {
      kind: "upstream-error",
      status: userResponse.status,
      body: await readJson(userResponse),
    };
  }

  return {
    kind: "authenticated",
    accessToken: refreshedTokens.accessToken,
    refreshedTokens,
  };
}
