#!/usr/bin/env python3
"""
Development-only relay: forwards Woovi webhooks captured by webhook.site to the local Auth API.

Woovi cannot reach http://localhost, so in development the webhook is registered at webhook.site and
this script polls it and re-posts each new request to the local API with its ORIGINAL body bytes and
x-webhook-signature header. The API still verifies the signature, so the relay cannot inject fake payments.

Never use in production: webhook.site is public and the payload carries the payer's name and CPF.

Configuration (read from the environment or from the repository .env):
  WOOVI_WEBHOOK_RELAY_URL  webhook.site URL or token, e.g. https://webhook.site/1fa57bac-...
  AUTH_API_PORT            local Auth API port (default 5000)

Usage:
  python3 tools/woovi-webhook-relay.py            # forward only requests arriving from now on
  python3 tools/woovi-webhook-relay.py --all      # also forward requests already captured
"""

import json
import os
import re
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

POLL_SECONDS = 10
RATE_LIMIT_PAUSE_SECONDS = 60
FORWARDED_HEADERS = ("x-webhook-signature", "content-type")
REPO_ROOT = Path(__file__).resolve().parent.parent


def read_dotenv() -> dict[str, str]:
    values: dict[str, str] = {}
    env_file = REPO_ROOT / ".env"
    if env_file.exists():
        for line in env_file.read_text(encoding="utf-8").splitlines():
            if "=" in line and not line.lstrip().startswith("#"):
                key, value = line.split("=", 1)
                values[key.strip()] = value.strip()
    return values


def setting(name: str, default: str = "") -> str:
    return os.environ.get(name) or read_dotenv().get(name) or default


def http_json(url: str) -> dict:
    request = urllib.request.Request(url, headers={"Accept": "application/json", "User-Agent": "plataforma-dev-relay"})
    with urllib.request.urlopen(request, timeout=15) as response:
        return json.load(response)


def forward(api_url: str, captured: dict) -> str:
    headers = {key.lower(): (value[0] if isinstance(value, list) else value) for key, value in (captured.get("headers") or {}).items()}
    body = (captured.get("content") or "").encode("utf-8")
    outgoing = {name: headers[name] for name in FORWARDED_HEADERS if headers.get(name)}
    request = urllib.request.Request(api_url, data=body, headers=outgoing, method="POST")
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            return f"HTTP {response.status}"
    except urllib.error.HTTPError as error:
        return f"HTTP {error.code}"
    except urllib.error.URLError as error:
        return f"API indisponível ({error.reason})"


def describe(captured: dict) -> str:
    try:
        payload = json.loads(captured.get("content") or "{}")
    except json.JSONDecodeError:
        return "corpo não-JSON"
    event = payload.get("event") or payload.get("evento") or "?"
    reference = (payload.get("charge") or {}).get("correlationID") or (payload.get("payment") or {}).get("correlationID")
    return f"{event} {reference or ''}".strip()


def main() -> int:
    raw = setting("WOOVI_WEBHOOK_RELAY_URL")
    match = re.search(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", raw)
    if not match:
        print("Defina WOOVI_WEBHOOK_RELAY_URL no .env com a URL do webhook.site.", file=sys.stderr)
        return 1

    token = match.group(0)
    port = setting("AUTH_API_PORT", "5000")
    api_url = f"http://127.0.0.1:{port}/api/payments/woovi/webhook"
    source = f"https://webhook.site/token/{token}/requests?sorting=newest&per_page=50"

    seen: set[str] = set()
    if "--all" not in sys.argv:
        seen = {entry["uuid"] for entry in http_json(source).get("data", [])}
    print(f"Relay ativo: webhook.site/{token[:8]}… -> {api_url} (Ctrl+C para parar)", flush=True)

    while True:
        try:
            # Newest first from the API; forward oldest first so events arrive in order.
            for captured in reversed(http_json(source).get("data", [])):
                if captured["uuid"] in seen or captured.get("method") != "POST":
                    continue
                seen.add(captured["uuid"])
                print(f"{time.strftime('%H:%M:%S')}  {describe(captured)}  -> {forward(api_url, captured)}", flush=True)
        except urllib.error.HTTPError as error:
            if error.code == 429:
                # webhook.site free tier allows few API calls per minute: wait instead of hammering it.
                print(f"{time.strftime('%H:%M:%S')}  webhook.site pediu pausa (429); aguardando {RATE_LIMIT_PAUSE_SECONDS}s", flush=True)
                time.sleep(RATE_LIMIT_PAUSE_SECONDS)
                continue
            print(f"{time.strftime('%H:%M:%S')}  falha ao consultar o webhook.site: {error}", flush=True)
        except (urllib.error.URLError, TimeoutError, json.JSONDecodeError) as error:
            print(f"{time.strftime('%H:%M:%S')}  falha ao consultar o webhook.site: {error}", flush=True)
        time.sleep(POLL_SECONDS)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        print("\nRelay encerrado.")
        sys.exit(0)
