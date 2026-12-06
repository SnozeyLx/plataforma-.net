import {
  isAuthTokensResponse,
  readJson,
  requestAuthApi,
  type AuthTokensResponse,
} from "@/lib/auth-api";

/** Result of renewing the session with a refresh token. */
export type SessionRefreshOutcome =
  | { kind: "ok"; tokens: AuthTokensResponse }
  /** The Auth API answered with an error (401: the session is over). */
  | { kind: "rejected"; status: number; body: unknown }
  /** The Auth API could not be reached, or answered something that is not a token pair. */
  | { kind: "unavailable" };

/**
 * How long a successful renewal is reused for requests that still carry the old refresh cookie.
 * Kept below the Auth API's Jwt:RefreshReuseGraceSeconds (30 s), which covers other server instances.
 */
const reuseWindowMs = 20_000;
const maxRememberedRefreshes = 500;

interface RefreshState {
  inFlight: Map<string, Promise<SessionRefreshOutcome>>;
  recent: Map<string, { outcome: SessionRefreshOutcome; expiresAtMs: number }>;
}

// Shared across route modules (and kept across hot reloads in development).
const stateKey = Symbol.for("plataforma.sessionRefresh");
const globalState = globalThis as typeof globalThis & { [stateKey]?: RefreshState };
const state: RefreshState = (globalState[stateKey] ??= { inFlight: new Map(), recent: new Map() });

/**
 * Renews the session once per refresh token, however many requests ask at the same time.
 *
 * A page opened after the 15-minute access token expired fires several API calls at once, each with the same
 * refresh cookie. Rotating the token once per call made the Auth API see a reused token and end the session.
 * Here the first call does the rotation; the others wait for it, and later calls that still carry the old
 * cookie (the browser has not stored the new one yet) get the same new tokens for a few seconds.
 */
export function refreshSessionTokens(refreshToken: string): Promise<SessionRefreshOutcome> {
  const nowMs = Date.now();
  const remembered = state.recent.get(refreshToken);
  if (remembered && remembered.expiresAtMs > nowMs) {
    return Promise.resolve(remembered.outcome);
  }

  const pending = state.inFlight.get(refreshToken);
  if (pending) {
    return pending;
  }

  const refresh = rotate(refreshToken)
    .then((outcome) => {
      if (outcome.kind === "ok") {
        forgetExpired(Date.now());
        state.recent.set(refreshToken, { outcome, expiresAtMs: Date.now() + reuseWindowMs });
      }
      return outcome;
    })
    .finally(() => state.inFlight.delete(refreshToken));
  state.inFlight.set(refreshToken, refresh);
  return refresh;
}

async function rotate(refreshToken: string): Promise<SessionRefreshOutcome> {
  const response = await requestAuthApi("/refresh", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ refreshToken }),
  });
  if (!response) {
    return { kind: "unavailable" };
  }

  const payload = await readJson(response);
  if (!response.ok) {
    return { kind: "rejected", status: response.status, body: payload };
  }

  return isAuthTokensResponse(payload) ? { kind: "ok", tokens: payload } : { kind: "unavailable" };
}

function forgetExpired(nowMs: number): void {
  for (const [token, entry] of state.recent) {
    if (entry.expiresAtMs <= nowMs || state.recent.size > maxRememberedRefreshes) {
      state.recent.delete(token);
    }
  }
}
