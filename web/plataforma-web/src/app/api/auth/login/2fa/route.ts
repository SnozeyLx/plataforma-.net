import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import {
  clearTwoFactorChallengeCookie,
  forwardClientIpHeaders,
  isAuthTokensResponse,
  isSameOriginMutation,
  readJson,
  readRequestJson,
  requestAuthApi,
  setAuthCookies,
  twoFactorChallengeCookie,
  upstreamUnavailable,
} from "@/lib/auth-api";

/**
 * Second login step. The browser sends only the code; the challenge stays in the HttpOnly cookie set by
 * POST /api/auth/login, so page scripts never see it.
 */
export async function POST(request: Request): Promise<NextResponse> {
  if (!isSameOriginMutation(request)) {
    return NextResponse.json({ title: "Origem da requisição não permitida." }, { status: 403 });
  }

  const challengeToken = (await cookies()).get(twoFactorChallengeCookie)?.value;
  if (!challengeToken) {
    return NextResponse.json(
      { title: "A verificação expirou. Entre com e-mail e senha novamente.", expired: true },
      { status: 401 },
    );
  }

  const body = await readRequestJson(request);
  if (body === null || typeof body !== "object") {
    return NextResponse.json({ title: "Envie um corpo JSON válido." }, { status: 400 });
  }

  const { code, recoveryCode } = body as { code?: unknown; recoveryCode?: unknown };
  const upstream = await requestAuthApi("/login/2fa", {
    method: "POST",
    headers: forwardClientIpHeaders(request.headers, { "Content-Type": "application/json" }),
    body: JSON.stringify({
      challengeToken,
      code: typeof code === "string" ? code : null,
      recoveryCode: typeof recoveryCode === "string" ? recoveryCode : null,
      clientPlatform: "Web",
    }),
  });
  if (!upstream) {
    return upstreamUnavailable();
  }

  const payload = await readJson(upstream);
  if (!upstream.ok) {
    const response = NextResponse.json(payload, { status: upstream.status });
    // An expired or invalidated challenge cannot be retried: send the person back to the password step.
    if (
      upstream.status === 401 &&
      typeof payload === "object" &&
      payload !== null &&
      String((payload as { title?: unknown }).title ?? "").startsWith("A verificação expirou")
    ) {
      clearTwoFactorChallengeCookie(response);
    }
    return response;
  }

  if (!isAuthTokensResponse(payload)) {
    return upstreamUnavailable();
  }

  const response = NextResponse.json({ authenticated: true });
  setAuthCookies(response, payload);
  clearTwoFactorChallengeCookie(response);
  return response;
}
