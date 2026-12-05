import { NextResponse } from "next/server";

/** Liveness probe for Docker; does not call the API so a backend outage does not restart the site. */
export function GET() {
  return NextResponse.json({ status: "ok" });
}
