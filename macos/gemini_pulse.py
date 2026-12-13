#!/usr/bin/env python3
"""
Gemini Pulse for macOS — Menu Bar / Terminal Quota Monitor
Your AI Quota. Always in Sight.
"""
import glob
import json
import os
import ssl
import subprocess
import time
import urllib.request


def get_running_pids() -> set[int]:
    try:
        out = subprocess.check_output(["pgrep", "-f", "language_server"], text=True)
        return {int(line.strip()) for line in out.splitlines() if line.strip().isdigit()}
    except Exception:
        return set()


def discover_endpoint():
    pids = get_running_pids()
    if not pids:
        return None
    daemon_dir = os.path.expanduser("~/.gemini/antigravity/daemon")
    files = sorted(glob.glob(os.path.join(daemon_dir, "hub_*.json")), key=os.path.getmtime, reverse=True)
    for path in files:
        try:
            with open(path, "r", encoding="utf-8") as f:
                data = json.load(f)
            if data.get("pid") in pids and data.get("csrfToken"):
                return data
        except Exception:
            continue
    return None


def fetch_rpc(ep: dict, method: str):
    port = ep.get("httpsPort") or ep.get("httpPort")
    scheme = "https" if ep.get("httpsPort") else "http"
    url = f"{scheme}://127.0.0.1:{port}/exa.language_server_pb.LanguageServerService/{method}"
    req = urllib.request.Request(
        url,
        data=b"{}",
        headers={
            "Content-Type": "application/json",
            "Connect-Protocol-Version": "1",
            "x-codeium-csrf-token": ep["csrfToken"],
        },
        method="POST",
    )
    ctx = ssl._create_unverified_context() if scheme == "https" else None
    with urllib.request.urlopen(req, timeout=4, context=ctx) as resp:
        return json.loads(resp.read().decode("utf-8"))


def main():
    ep = discover_endpoint()
    if not ep:
        print("GEMINI | Offline")
        print("---")
        print("Antigravity is not running")
        return
    try:
        data = fetch_rpc(ep, "RetrieveUserQuotaSummary")
        email = plan = None
        try:
            us = fetch_rpc(ep, "GetUserStatus").get("userStatus", {})
            email = us.get("email")
            plan = us.get("userTier", {}).get("name")
        except Exception:
            pass

        groups = data.get("response", data).get("groups", [])
        fh_pct = wk_pct = None
        for g in groups:
            if "gemini" in g.get("displayName", "").lower():
                for b in g.get("buckets", []):
                    pct = max(0.0, min(100.0, float(b.get("remainingFraction", 0)) * 100.0))
                    if b.get("window") == "5h":
                        fh_pct = pct
                    elif b.get("window") == "weekly":
                        wk_pct = pct
        fh_str = f"{fh_pct:.0f}%" if fh_pct is not None else "--"
        wk_str = f"{wk_pct:.0f}%" if wk_pct is not None else "--"
        print(f"✦ GEMINI | 5H {fh_str} | WEEK {wk_str} | LIVE")
        print("---")
        if email:
            print(f"Account: {email}")
        if plan:
            print(f"Plan: {plan}")
        print(f"5-Hour Remaining: {fh_str}")
        print(f"Weekly Remaining: {wk_str}")
    except Exception as exc:
        print(f"GEMINI | Sync Error ({exc})")


if __name__ == "__main__":
    main()
