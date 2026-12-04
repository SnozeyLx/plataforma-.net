import { NextResponse } from "next/server";
import { forwardClientIpHeaders, requestPlatformApi, upstreamUnavailable } from "@/lib/auth-api";

export const dynamic = "force-dynamic";

// Same limit the Auth API enforces; anything larger is rejected before being forwarded.
const maxWebhookBodyBytes = 256 * 1024;
const signatureHeader = "x-webhook-signature";

/**
 * Public Woovi webhook on the portal domain, mirroring the Auth API path
 * (`/api/payments/woovi/webhook`). Woovi calls it server-to-server, without
 * session cookies, so it is not part of the authenticated `/api/platform` proxy.
 * The raw body and signature are forwarded untouched: the Auth API verifies the
 * RSA signature and is the only place that decides whether an event is valid.
 */
export async function POST(request: Request): Promise<NextResponse> {
  const declaredLength = Number(request.headers.get("content-length") ?? "0");
  if (declaredLength > maxWebhookBodyBytes) {
    return new NextResponse(null, { status: 413 });
  }

  const body = await request.arrayBuffer();
  if (body.byteLength > maxWebhookBodyBytes) {
    return new NextResponse(null, { status: 413 });
  }

  const baseHeaders: Record<string, string> = {
    "Content-Type": request.headers.get("content-type") ?? "application/json",
  };
  const signature = request.headers.get(signatureHeader);
  if (signature) {
    baseHeaders[signatureHeader] = signature;
  }

  const upstream = await requestPlatformApi("/payments/woovi/webhook", {
    method: "POST",
    headers: forwardClientIpHeaders(request.headers, baseHeaders),
    body,
  });
  if (!upstream) {
    // A non-2xx answer makes Woovi retry the delivery later, so nothing is lost.
    return upstreamUnavailable();
  }

  const headers = new Headers({ "Cache-Control": "no-store" });
  const contentType = upstream.headers.get("content-type");
  if (contentType) {
    headers.set("Content-Type", contentType);
  }

  const responseBody = upstream.status === 204 ? null : await upstream.arrayBuffer();
  return new NextResponse(responseBody, { status: upstream.status, headers });
}
