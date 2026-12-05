import { NextResponse } from "next/server";
import {
  clearTwoFactorChallengeCookie,
  forwardClientIpHeaders,
  isAuthTokensResponse,
  isSameOriginMutation,
  readJson,
  readRequestJson,
  readTwoFactorChallenge,
  requestAuthApi,
  setAuthCookies,
  setTwoFactorChallengeCookie,
  upstreamUnavailable,
} from "@/lib/auth-api";

export async function POST(request: Request): Promise<NextResponse> {
  if (!isSameOriginMutation(request)) {
    return NextResponse.json({ title: "Origem da requisição não permitida." }, { status: 403 });
  }

  const body = await readRequestJson(request);
  if (body === null) {
    return NextResponse.json({ title: "Envie um corpo JSON válido." }, { status: 400 });
  }

  const upstream = await requestAuthApi("/login", {
    method: "POST",
    headers: forwardClientIpHeaders(request.headers, { "Content-Type": "application/json" }),
    body: JSON.stringify(body),
  });

  if (!upstream) {
    return upstreamUnavailable();
  }

  const payload = await readJson(upstream);
  if (!upstream.ok) {
    // Right password, 2FA on: keep the challenge in an HttpOnly cookie and ask the page for the code.
    const challenge = upstream.status === 401 ? readTwoFactorChallenge(payload) : null;
    if (challenge) {
      const response = NextResponse.json({ twoFactorRequired: true });
      setTwoFactorChallengeCookie(response, challenge.challengeToken, challenge.expiresInSeconds);
      return response;
    }

    return NextResponse.json(payload, { status: upstream.status });
  }

  if (!isAuthTokensResponse(payload)) {
    return upstreamUnavailable();
  }

  const response = NextResponse.json({ authenticated: true });
  setAuthCookies(response, payload);
  clearTwoFactorChallengeCookie(response);
  return response;
}
