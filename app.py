#!/usr/bin/env python3
"""Lightweight Mihomo Local Proxy Web Panel (with rollback, chain view, rule validation, hosts mapping, provider labels)."""
from __future__ import annotations

import base64
import hashlib
import hmac
import ipaddress
import json
import os
import re
import secrets
import shutil
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
from collections import deque
from concurrent.futures import ThreadPoolExecutor, as_completed
from datetime import datetime
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Any, Dict, List, Tuple

import yaml

HOST = os.environ.get("PANEL_HOST", "0.0.0.0")
PORT = int(os.environ.get("PANEL_PORT", "9988"))
MIHOMO_API = os.environ.get("MIHOMO_API", "http://127.0.0.1:9999").rstrip("/")
MIHOMO_SECRET = os.environ.get("MIHOMO_SECRET", "")
PANEL_USER = os.environ.get("PANEL_USER", "admin")
PANEL_PASS = os.environ.get("PANEL_PASS", "")
CONFIG_PATH = Path(os.environ.get("MIHOMO_CONFIG", "/etc/ShellCrash/yamls/config.yaml"))
STATE_PATH = Path(os.environ.get("PANEL_STATE", "/opt/mihomo-panel/state.json"))
HTML_PATH = Path(__file__).parent / "index.html"

_LOCK = threading.RLock()
_SESSIONS: Dict[str, float] = {}
_LOG_BUF: deque[str] = deque(maxlen=600)
_STATS: Dict[str, Any] = {"up": 0, "down": 0, "mem": 0}
_PREV_CONNS: Dict[str, int] = {}
_PREV_TS: float = 0.0
_GROUP_RATES: Dict[str, float] = {}

RULE_TYPES = {
    "DOMAIN", "DOMAIN-SUFFIX", "DOMAIN-KEYWORD", "DOMAIN-WILDCARD",
    "DOMAIN-REGEX", "GEOSITE", "IP-CIDR", "IP-CIDR6", "GEOIP",
    "IP-ASN", "SRC-IP-CIDR", "DST-PORT", "SRC-PORT", "RULE-SET",
}
NO_RESOLVE_TYPES = {"IP-CIDR", "IP-CIDR6", "GEOIP", "IP-ASN", "RULE-SET"}


def _read_state() -> Dict[str, Any]:
    with _LOCK:
        if not STATE_PATH.exists():
            default = {
                "disabled_providers": {},
                "provider_meta": {},
                "custom_rules": [
                    {"group": "普通直连", "type": "IP-CIDR", "value": "192.168.0.0/16", "target": "DIRECT", "note": "局域网直连"},
                    {"group": "普通直连", "type": "IP-CIDR", "value": "10.0.0.0/8", "target": "DIRECT", "note": "局域网直连"},
                    {"group": "普通直连", "type": "IP-CIDR", "value": "172.16.0.0/12", "target": "DIRECT", "note": "局域网直连"},
                ],
                "managed_hosts": [],
                "managed_rules": [],
                "delay_cache": {},
            }
            STATE_PATH.parent.mkdir(parents=True, exist_ok=True)
            STATE_PATH.write_text(json.dumps(default, ensure_ascii=False, indent=2), encoding="utf-8")
            return default
        try:
            d = json.loads(STATE_PATH.read_text(encoding="utf-8"))
            d.setdefault("disabled_providers", {})
            d.setdefault("provider_meta", {})
            d.setdefault("custom_rules", [])
            d.setdefault("managed_hosts", [])
            d.setdefault("managed_rules", [])
            d.setdefault("delay_cache", {})
            return d
        except Exception:
            return {"disabled_providers": {}, "provider_meta": {}, "custom_rules": [], "managed_hosts": [], "managed_rules": []}


def _write_state(state: Dict[str, Any]) -> None:
    with _LOCK:
        STATE_PATH.parent.mkdir(parents=True, exist_ok=True)
        STATE_PATH.write_text(json.dumps(state, ensure_ascii=False, indent=2), encoding="utf-8")


def _mihomo_req(method: str, path: str, body: Any = None, timeout: float = 15.0) -> Any:
    url = f"{MIHOMO_API}{path}"
    data = json.dumps(body).encode("utf-8") if body is not None else None
    headers = {"Content-Type": "application/json"}
    if MIHOMO_SECRET:
        headers["Authorization"] = f"Bearer {MIHOMO_SECRET}"
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        raw = resp.read().decode("utf-8", errors="replace")
        return json.loads(raw) if raw.strip() else {}


def _load_cfg() -> Dict[str, Any]:
    with _LOCK:
        if not CONFIG_PATH.exists():
            return {}
        return yaml.safe_load(CONFIG_PATH.read_text(encoding="utf-8")) or {}


def _validate_and_format_rule(r: Dict[str, Any]) -> Tuple[str, str]:
    """Validate rule fields strictly and return (formatted_rule, host_domain_or_empty)."""
    group = str(r.get("group") or "普通直连").strip()
    rtype = str(r.get("type") or "DOMAIN-SUFFIX").upper().strip()
    val = str(r.get("value") or "").strip()
    target = str(r.get("target") or "DIRECT").strip()
    host_ip = str(r.get("host_ip") or "").strip()

    if rtype not in RULE_TYPES:
        raise ValueError(f"不支持的规则类型: {rtype}")
    if not val or len(val) > 1024 or any(c in val for c in ",\r\n"):
        raise ValueError("规则内容不能为空，且不能包含逗号或换行")
    if not target or any(c in target for c in ",\r\n"):
        raise ValueError("策略目标不能为空，且不能包含逗号或换行")

    host_domain = ""
    if rtype in ("DOMAIN", "DOMAIN-SUFFIX"):
        val = val.lower().rstrip(".")
        try:
            val = val.encode("idna").decode("ascii")
        except UnicodeError:
            raise ValueError(f"域名格式不正确: {val}")
        if len(val) > 253 or any(not re.fullmatch(r"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?", lb) for lb in val.split(".")):
            raise ValueError(f"请填写纯域名（不要带协议/端口/路径）: {val}")
        if group == "自有域名映射" and host_ip:
            ipaddress.ip_address(host_ip)
            host_domain = val
    elif rtype in ("IP-CIDR", "IP-CIDR6", "SRC-IP-CIDR"):
        net = ipaddress.ip_network(val, strict=False)
        if rtype == "IP-CIDR6" and net.version != 6:
            raise ValueError("IP-CIDR6 需要 IPv6 网段")
        val = str(net)
    elif rtype in ("DST-PORT", "SRC-PORT"):
        val = val.replace(" ", "")
        for part in val.split("/"):
            nums = part.split("-")
            if len(nums) not in (1, 2) or any(not n.isdigit() or not 1 <= int(n) <= 65535 for n in nums):
                raise ValueError("端口应为 1-65535（支持 8000-9000 或 / 分隔）")
            if len(nums) == 2 and int(nums[0]) > int(nums[1]):
                raise ValueError("端口范围起点不能大于终点")
    elif rtype == "IP-ASN" and not val.isdigit():
        raise ValueError("IP-ASN 需要填写纯数字")

    line = f"{rtype},{val},{target}"
    if rtype in NO_RESOLVE_TYPES and r.get("no_resolve", True):
        line += ",no-resolve"
    return line, host_domain


def _sync_rules_and_hosts(cfg: Dict[str, Any], custom_rules: List[Dict[str, Any]], state: Dict[str, Any]) -> None:
    prev_rules = set(state.get("managed_rules") or [])
    prev_hosts = set(state.get("managed_hosts") or [])

    new_rule_lines: List[str] = []
    new_host_keys: List[str] = []
    hosts = dict(cfg.get("hosts") or {})
    for hk in prev_hosts:
        hosts.pop(hk, None)

    for r in custom_rules:
        if r.get("enabled") is False:
            continue
        if not str(r.get("value") or "").strip():
            continue
        line, host_domain = _validate_and_format_rule(r)
        new_rule_lines.append(line)
        if host_domain and r.get("host_ip"):
            hip = str(r["host_ip"]).strip()
            hosts[host_domain] = hip
            new_host_keys.append(host_domain)
            if str(r.get("type") or "").upper() == "DOMAIN-SUFFIX":
                wc = f"+.{host_domain}"
                hosts[wc] = hip
                new_host_keys.append(wc)

    if hosts:
        cfg["hosts"] = hosts
    elif "hosts" in cfg and prev_hosts:
        cfg.pop("hosts", None)

    existing = [str(x) for x in (cfg.get("rules") or [])]
    cleaned = [x for x in existing if x not in prev_rules and x not in new_rule_lines]
    cfg["rules"] = new_rule_lines + cleaned
    state["managed_rules"] = new_rule_lines
    state["managed_hosts"] = new_host_keys


def _snapshot_selections() -> Dict[str, str]:
    """Record current user choice for every Selector group before reload."""
    selections: Dict[str, str] = {}
    try:
        px = (_mihomo_req("GET", "/proxies", timeout=5.0) or {}).get("proxies") or {}
        for name, info in px.items():
            if info.get("type") == "Selector" and info.get("now"):
                selections[name] = str(info["now"])
    except Exception:
        pass
    return selections


def _restore_selections(selections: Dict[str, str]) -> None:
    if not selections:
        return
    try:
        px = (_mihomo_req("GET", "/proxies", timeout=5.0) or {}).get("proxies") or {}
    except Exception:
        return
    for group, target in selections.items():
        info = px.get(group)
        if not info or info.get("type") != "Selector":
            continue
        allowed = info.get("all") or []
        if target in allowed and info.get("now") != target:
            try:
                enc = urllib.parse.quote(group, safe="")
                _mihomo_req("PUT", f"/proxies/{enc}", {"name": target}, timeout=5.0)
            except Exception:
                pass


def _reload_core() -> None:
    """Reload Mihomo via ShellCrash when present so runtime ports (1053/7890/7892/7893) stay intact."""
    import subprocess
    if Path("/etc/init.d/shellcrash").exists():
        subprocess.run(["service", "shellcrash", "restart"], check=True, timeout=25)
        for _ in range(20):
            try:
                _mihomo_req("GET", "/configs", timeout=1.5)
                return
            except Exception:
                time.sleep(0.5)
        raise RuntimeError("ShellCrash 重启后控制 API 未就绪")
    _mihomo_req("PUT", "/configs?force=true", {"path": str(CONFIG_PATH)}, timeout=20.0)


def _save_cfg(cfg: Dict[str, Any], reload_core: bool = True) -> None:
    with _LOCK:
        bak = CONFIG_PATH.with_suffix(".yaml.panel.bak")
        if CONFIG_PATH.exists():
            shutil.copy2(CONFIG_PATH, bak)
        selections = _snapshot_selections() if reload_core else {}
        CONFIG_PATH.write_text(yaml.safe_dump(cfg, allow_unicode=True, sort_keys=False), encoding="utf-8")
        if not reload_core:
            return
        try:
            _reload_core()
            time.sleep(0.35)
            _restore_selections(selections)
        except Exception as err:
            # Automatic rollback to previous working config
            if bak.exists():
                shutil.copy2(bak, CONFIG_PATH)
                try:
                    _reload_core()
                    time.sleep(0.35)
                    _restore_selections(selections)
                except Exception:
                    pass
            raise RuntimeError(f"重载配置失败，已自动回滚旧配置：{err}")


def _resolve_chain(name: str, px: Dict[str, Any], max_depth: int = 6) -> List[str]:
    chain = []
    cur = name
    seen = set()
    for _ in range(max_depth):
        info = px.get(cur)
        if not info:
            break
        nxt = info.get("now")
        if not nxt or nxt in seen:
            break
        seen.add(nxt)
        chain.append(str(nxt))
        cur = str(nxt)
    return chain


def _traffic_listener() -> None:
    while True:
        try:
            url = f"{MIHOMO_API}/traffic"
            headers = {"Authorization": f"Bearer {MIHOMO_SECRET}"} if MIHOMO_SECRET else {}
            req = urllib.request.Request(url, headers=headers)
            with urllib.request.urlopen(req, timeout=60) as resp:
                for raw in resp:
                    line = raw.decode("utf-8", errors="replace").strip()
                    if not line:
                        continue
                    try:
                        obj = json.loads(line)
                        _STATS["up"] = int(obj.get("up") or 0)
                        _STATS["down"] = int(obj.get("down") or 0)
                    except Exception:
                        pass
        except Exception:
            time.sleep(3)


def _memory_listener() -> None:
    while True:
        try:
            url = f"{MIHOMO_API}/memory"
            headers = {"Authorization": f"Bearer {MIHOMO_SECRET}"} if MIHOMO_SECRET else {}
            req = urllib.request.Request(url, headers=headers)
            with urllib.request.urlopen(req, timeout=60) as resp:
                for raw in resp:
                    line = raw.decode("utf-8", errors="replace").strip()
                    if not line:
                        continue
                    try:
                        obj = json.loads(line)
                        _STATS["mem"] = int(obj.get("inuse") or 0)
                    except Exception:
                        pass
        except Exception:
            time.sleep(3)


def _save_delay_cache(updates: Dict[str, int]) -> None:
    if not updates:
        return
    state = _read_state()
    dc = state.setdefault("delay_cache", {})
    for k, v in updates.items():
        if v is not None:
            dc[str(k)] = int(v)
    _write_state(state)


def _read_live_stats() -> Dict[str, Any]:
    global _PREV_CONNS, _PREV_TS, _GROUP_RATES
    conns_count = 0
    dl_total = 0
    ul_total = 0
    try:
        data = _mihomo_req("GET", "/connections", timeout=3.0) or {}
        conns = data.get("connections") or []
        conns_count = len(conns)
        dl_total = int(data.get("downloadTotal") or 0)
        ul_total = int(data.get("uploadTotal") or 0)
        now = time.monotonic()
        cur_bytes: Dict[str, int] = {}
        for c in conns:
            cid = str(c.get("id") or "")
            tot = int(c.get("download") or 0) + int(c.get("upload") or 0)
            cur_bytes[cid] = tot
        dt = now - _PREV_TS if _PREV_TS > 0 else 0.0
        rates: Dict[str, float] = {}
        if dt >= 0.4:
            for c in conns:
                cid = str(c.get("id") or "")
                prev = _PREV_CONNS.get(cid, cur_bytes.get(cid, 0))
                delta = max(0, cur_bytes.get(cid, 0) - prev)
                if delta <= 0:
                    continue
                bps = delta / dt
                for ch in (c.get("chains") or []):
                    rates[str(ch)] = rates.get(str(ch), 0.0) + bps
            _GROUP_RATES = rates
        _PREV_CONNS = cur_bytes
        _PREV_TS = now
    except Exception:
        pass
    return {
        "ok": True,
        "up": _STATS["up"],
        "down": _STATS["down"],
        "mem": _STATS["mem"],
        "connections": conns_count,
        "download_total": dl_total,
        "upload_total": ul_total,
        "group_rates": {k: round(v) for k, v in _GROUP_RATES.items() if v >= 1},
    }


def _log_listener() -> None:
    while True:
        try:
            url = f"{MIHOMO_API}/logs?level=info"
            headers = {}
            if MIHOMO_SECRET:
                headers["Authorization"] = f"Bearer {MIHOMO_SECRET}"
            req = urllib.request.Request(url, headers=headers)
            with urllib.request.urlopen(req, timeout=60) as resp:
                for raw in resp:
                    line = raw.decode("utf-8", errors="replace").strip()
                    if not line:
                        continue
                    try:
                        obj = json.loads(line)
                        ts = datetime.now().strftime("%Y-%m-%d %H:%M:%S")
                        _LOG_BUF.append(f"{ts} [{obj.get('type', 'info')}] {obj.get('payload', '')}")
                    except Exception:
                        _LOG_BUF.append(line)
        except Exception:
            time.sleep(3)


def _provider_data() -> Tuple[List[Dict[str, Any]], Dict[str, str]]:
    """Return (provider_list, node_to_provider_map)."""
    cfg = _load_cfg()
    state = _read_state()
    meta = state.get("provider_meta") or {}
    disabled = state.get("disabled_providers") or {}
    active = cfg.get("proxy-providers") or {}
    live_info = {}
    try:
        live_info = (_mihomo_req("GET", "/providers/proxies", timeout=5.0) or {}).get("providers") or {}
    except Exception:
        pass

    node_provider_map: Dict[str, str] = {}
    for pname, li in live_info.items():
        if pname not in active or not isinstance(li, dict):
            continue
        for p in (li.get("proxies") or []):
            nm = p.get("name") if isinstance(p, dict) else None
            if nm and nm not in node_provider_map:
                node_provider_map[str(nm)] = pname

    out: List[Dict[str, Any]] = []
    for name, body in active.items():
        if not isinstance(body, dict):
            continue
        li = live_info.get(name) or {}
        m = meta.get(name) or {}
        interval = int(body.get("interval") or 0)
        sub_raw = li.get("subscriptionInfo") if isinstance(li, dict) else None
        sub_info = None
        if isinstance(sub_raw, dict) and sub_raw:
            up = int(sub_raw.get("Upload") or 0)
            down = int(sub_raw.get("Download") or 0)
            total = int(sub_raw.get("Total") or 0)
            expire = int(sub_raw.get("Expire") or 0)
            used = up + down
            remain = max(0, total - used) if total > 0 else 0
            sub_info = {
                "upload": up,
                "download": down,
                "used": used,
                "total": total,
                "remain": remain,
                "expire": expire,
            }
        out.append({
            "name": name,
            "url": body.get("url", ""),
            "enabled": True,
            "auto_refresh": interval > 0,
            "interval": interval,
            "reset_day": int(m.get("reset_day") or 0),
            "updated_at": li.get("updatedAt") or m.get("updated_at") or "",
            "node_count": len(li.get("proxies") or []),
            "status": m.get("status", "成功" if li.get("proxies") else "待刷新"),
            "subscription_info": sub_info,
        })
    for name, body in disabled.items():
        if not isinstance(body, dict) or name in active:
            continue
        m = meta.get(name) or {}
        interval = int(body.get("interval") or 0)
        out.append({
            "name": name,
            "url": body.get("url", ""),
            "enabled": False,
            "auto_refresh": interval > 0,
            "interval": interval,
            "reset_day": int(m.get("reset_day") or 0),
            "updated_at": m.get("updated_at") or "",
            "node_count": 0,
            "status": "已停用",
        })
    order = list(state.get("provider_order") or [])
    if order:
        pos = {n: i for i, n in enumerate(order)}
        out.sort(key=lambda x: (0 if x["name"] in pos else 1, pos.get(x["name"], 9999)))
    return out, node_provider_map


def _classify_delay_error(err: Exception) -> str:
    s = str(err).lower()
    if "503" in s:
        return "503"
    if "504" in s or "timeout" in s or "timed out" in s:
        return "超时"
    if "refused" in s or "reset" in s:
        return "连接失败"
    return "不可用"


LOGIN_HTML = r"""<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8" />
<meta name="viewport" content="width=device-width, initial-scale=1.0, viewport-fit=cover" />
<meta name="apple-mobile-web-app-capable" content="yes" />
<meta name="theme-color" content="#2a303c" />
<title>登录 · mihomo-panel</title>
<style>
  :root { color-scheme: dark; --bg:#2a303c; --card:#242933; --inner:#1c2129; --border:#373f4e; --text:#e2e8f0; --muted:#8b95a7; --primary:#9fe88d; --primary-ink:#142316; --danger:#f08080; }
  * { box-sizing: border-box; margin: 0; padding: 0; }
  body { min-height: 100vh; display: flex; align-items: center; justify-content: center; background: var(--bg); color: var(--text); font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", "PingFang SC", "Microsoft YaHei", sans-serif; padding: 20px; }
  .card { width: 100%; max-width: 360px; background: var(--card); border: 1px solid var(--border); border-radius: 16px; padding: 28px 24px 24px; box-shadow: 0 18px 48px rgba(0,0,0,.32); }
  .brand { display: flex; flex-direction: column; align-items: center; gap: 10px; margin-bottom: 22px; }
  .logo { width: 52px; height: 52px; border-radius: 14px; background: #fff; display: flex; align-items: center; justify-content: center; box-shadow: 0 6px 18px rgba(0,0,0,.22); }
  h1 { font-size: 18px; font-weight: 700; letter-spacing: .2px; }
  .sub { font-size: 12px; color: var(--muted); }
  .field { margin-bottom: 14px; }
  label { display: block; font-size: 12px; color: var(--muted); margin-bottom: 6px; }
  input[type=text], input[type=password] { width: 100%; padding: 10px 12px; border-radius: 10px; border: 1px solid var(--border); background: var(--inner); color: var(--text); font-size: 14px; outline: none; transition: border-color .15s, box-shadow .15s; }
  input[type=text]:focus, input[type=password]:focus { border-color: var(--primary); box-shadow: 0 0 0 3px rgba(159,232,141,.16); }
  .row { display: flex; align-items: center; justify-content: space-between; margin: 2px 0 18px; font-size: 12px; color: var(--muted); }
  .row label { display: flex; align-items: center; gap: 6px; margin: 0; cursor: pointer; }
  button { width: 100%; padding: 11px; border: none; border-radius: 10px; background: var(--primary); color: var(--primary-ink); font-size: 14px; font-weight: 700; cursor: pointer; transition: filter .15s; }
  button:hover { filter: brightness(.95); }
  button:disabled { opacity: .6; cursor: wait; }
  .err { min-height: 18px; margin-top: 12px; text-align: center; font-size: 12px; color: var(--danger); }
</style>
</head>
<body>
  <form class="card" id="loginForm">
    <div class="brand">
      <div class="logo">
        <svg viewBox="0 0 64 64" width="38" height="38"><path d="M12 14l13 10h14l13-10v24c0 10-9 16-20 16S12 48 12 38z" fill="#16a34a"/><path d="M20 33l8 3-1 4-8-3zm24 0l-8 3 1 4 8-3z" fill="#fff"/><path d="M28 45l4-4 4 4" fill="none" stroke="#fff" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"/></svg>
      </div>
      <h1>Mihomo Panel</h1>
      <div class="sub">请输入账号密码以管理代理面板</div>
    </div>
    <div class="field"><label for="user">用户名</label><input id="user" type="text" autocomplete="username" value="admin" required /></div>
    <div class="field"><label for="pass">密码</label><input id="pass" type="password" autocomplete="current-password" placeholder="请输入密码" autofocus required /></div>
    <div class="row"><label><input id="remember" type="checkbox" checked /> 记住登录 30 天</label></div>
    <button id="btn" type="submit">登 录</button>
    <div class="err" id="err"></div>
  </form>
<script>
document.getElementById('loginForm').addEventListener('submit', async (e) => {
  e.preventDefault();
  const btn = document.getElementById('btn');
  const err = document.getElementById('err');
  err.textContent = '';
  btn.disabled = true;
  try {
    const r = await fetch('/api/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        user: document.getElementById('user').value.trim(),
        password: document.getElementById('pass').value,
        remember: document.getElementById('remember').checked,
      }),
    });
    const d = await r.json();
    if (r.ok && d.ok) { location.replace('/'); return; }
    err.textContent = d.error || '用户名或密码错误';
  } catch {
    err.textContent = '网络请求失败，请重试';
  }
  btn.disabled = false;
});
</script>
</body>
</html>
"""


class Handler(BaseHTTPRequestHandler):
    def log_message(self, fmt: str, *args: Any) -> None:
        return

    def _json(self, payload: Any, code: int = 200) -> None:
        raw = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(raw)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(raw)

    def _read_body(self) -> Dict[str, Any]:
        length = int(self.headers.get("Content-Length") or "0")
        if length <= 0:
            return {}
        return json.loads(self.rfile.read(length).decode("utf-8"))

    def _get_auth_creds(self) -> Tuple[str, str, bool]:
        """Return (user, pass_or_hash, is_hashed). Env var PANEL_PASS takes precedence."""
        if PANEL_PASS:
            return PANEL_USER, PANEL_PASS, False
        st = _read_state()
        pa = st.get("panel_auth") or {}
        if isinstance(pa, dict) and pa.get("pass_hash"):
            return str(pa.get("user") or "admin"), str(pa["pass_hash"]), True
        return "", "", False

    def _verify_creds(self, user: str, pwd: str) -> bool:
        expected_user, expected_secret, is_hashed = self._get_auth_creds()
        if not expected_secret:
            return True
        if not hmac.compare_digest(user, expected_user):
            return False
        if is_hashed:
            got_hash = hashlib.sha256(pwd.encode("utf-8")).hexdigest()
            return hmac.compare_digest(got_hash, expected_secret)
        return hmac.compare_digest(pwd, expected_secret)

    def _get_cookie(self, name: str) -> str:
        raw_cookie = self.headers.get("Cookie") or ""
        prefix = name + "="
        for part in raw_cookie.split(";"):
            part = part.strip()
            if part.startswith(prefix):
                return part[len(prefix):].strip()
        return ""

    def _get_session_token(self) -> str:
        return self._get_cookie("mp_session")

    def _is_authenticated(self) -> bool:
        _, expected_secret, _ = self._get_auth_creds()
        if not expected_secret:
            return True
        tok = self._get_session_token()
        if tok:
            exp = _SESSIONS.get(tok)
            if exp and exp > time.time():
                return True
            if tok in _SESSIONS:
                _SESSIONS.pop(tok, None)
        if self._get_cookie("mp_logged_out") == "1":
            return False
        auth = self.headers.get("Authorization") or ""
        if auth.startswith("Basic "):
            try:
                decoded = base64.b64decode(auth[6:].strip()).decode("utf-8")
                if ":" in decoded:
                    user, pwd = decoded.split(":", 1)
                    if self._verify_creds(user, pwd):
                        return True
            except Exception:
                pass
        return False

    def _check_auth(self, redirect_html: bool = False) -> bool:
        if self._is_authenticated():
            return True
        if redirect_html:
            self.send_response(302)
            self.send_header("Location", "/login")
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            return False
        self._json({"ok": False, "error": "unauthorized"}, 401)
        return False

    def do_GET(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path
        if path == "/login":
            if self._is_authenticated():
                self.send_response(302)
                self.send_header("Location", "/")
                self.end_headers()
                return
            raw = LOGIN_HTML.encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Content-Length", str(len(raw)))
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(raw)
            return
        is_html = path in ("/", "/index.html")
        if not self._check_auth(redirect_html=is_html):
            return
        if is_html:
            raw = HTML_PATH.read_bytes()
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Content-Length", str(len(raw)))
            self.end_headers()
            self.wfile.write(raw)
            return

        if path == "/api/health":
            self._json({"ok": True, "has_zashboard_backup": False})
            return

        if path == "/api/subscriptions":
            providers, _ = _provider_data()
            subs = []
            for p in providers:
                subs.append({
                    "id": p.get("name", ""),
                    "name": p.get("name", ""),
                    "url": p.get("url", ""),
                    "active": bool(p.get("enabled", True)),
                    "count": p.get("count", 0),
                    "subscriptionInfo": p.get("subscriptionInfo") or {},
                    "updated": p.get("updated", ""),
                })
            self._json({"ok": True, "subscriptions": subs})
            return

        if path == "/api/rules":
            state = _read_state()
            self._json({"ok": True, "rules": state.get("custom_rules") or []})
            return

        if path == "/api/state":
            try:
                configs = _mihomo_req("GET", "/configs", timeout=5.0)
                online = True
            except Exception:
                configs = {}
                online = False
            state = _read_state()
            delay_cache = state.get("delay_cache") or {}
            providers, node_provider_map = _provider_data()
            groups = []
            all_nodes = []
            try:
                px = (_mihomo_req("GET", "/proxies", timeout=5.0) or {}).get("proxies") or {}
                for name, info in px.items():
                    ptype = info.get("type")
                    hist = info.get("history") or []
                    live_delay = hist[-1].get("delay") if hist else None
                    delay = live_delay if (live_delay is not None and live_delay > 0) else delay_cache.get(name, live_delay)
                    if ptype in ("Selector", "URLTest", "Fallback", "LoadBalance"):
                        groups.append({
                            "name": name,
                            "type": ptype,
                            "now": info.get("now", ""),
                            "chain": _resolve_chain(name, px),
                            "all": info.get("all") or [],
                            "delay": delay,
                        })
                    elif ptype not in ("Direct", "Reject", "Compatible", "Pass", "RejectDrop"):
                        all_nodes.append({
                            "name": name,
                            "type": ptype,
                            "provider": node_provider_map.get(name, ""),
                            "delay": delay,
                        })
            except Exception:
                pass
            self._json({
                "ok": True,
                "online": online,
                "mode": configs.get("mode", "rule"),
                "mixed_port": configs.get("mixed-port", 7890),
                "providers": providers,
                "node_provider_map": node_provider_map,
                "delay_cache": delay_cache,
                "custom_rules": state.get("custom_rules") or [],
                "groups": groups,
                "nodes": all_nodes[:200],
            })
            return

        if path == "/api/stats":
            self._json(_read_live_stats())
            return

        if path == "/api/connections":
            try:
                data = _mihomo_req("GET", "/connections", timeout=5.0) or {}
                items = []
                for c in (data.get("connections") or []):
                    meta = c.get("metadata") or {}
                    host = str(meta.get("host") or meta.get("destinationIP") or "")
                    dst_port = str(meta.get("destinationPort") or "")
                    src_ip = str(meta.get("sourceIP") or "")
                    target = f"{host}:{dst_port}" if (host and dst_port) else host
                    items.append({
                        "id": str(c.get("id") or ""),
                        "target": target,
                        "host": host,
                        "src": src_ip,
                        "network": str(meta.get("network") or "").upper(),
                        "type": str(meta.get("type") or ""),
                        "rule": str(c.get("rule") or ""),
                        "rule_payload": str(c.get("rulePayload") or ""),
                        "chains": list(c.get("chains") or []),
                        "download": int(c.get("download") or 0),
                        "upload": int(c.get("upload") or 0),
                        "start": str(c.get("start") or ""),
                    })
                items.sort(key=lambda x: x["download"] + x["upload"], reverse=True)
                self._json({
                    "ok": True,
                    "count": len(items),
                    "download_total": int(data.get("downloadTotal") or 0),
                    "upload_total": int(data.get("uploadTotal") or 0),
                    "connections": items[:300],
                })
            except Exception as err:
                self._json({"ok": False, "error": str(err)}, 500)
            return

        if path == "/api/system/config":
            try:
                cfg = _mihomo_req("GET", "/configs", timeout=5.0) or {}
                ver = {}
                try:
                    ver = _mihomo_req("GET", "/version", timeout=3.0) or {}
                except Exception:
                    pass
                eu, es, _ = self._get_auth_creds()
                self._json({
                    "ok": True,
                    "version": ver.get("version", ""),
                    "auth": {
                        "enabled": bool(es),
                        "user": eu or "admin",
                        "via_env": bool(PANEL_PASS),
                    },
                    "config": {
                        "mode": cfg.get("mode", "rule"),
                        "allow-lan": bool(cfg.get("allow-lan", False)),
                        "ipv6": bool(cfg.get("ipv6", False)),
                        "unified-delay": bool(cfg.get("unified-delay", False)),
                        "tcp-concurrent": bool(cfg.get("tcp-concurrent", False)),
                        "log-level": str(cfg.get("log-level", "info")),
                        "mixed-port": int(cfg.get("mixed-port") or 0),
                        "redir-port": int(cfg.get("redir-port") or 0),
                        "tproxy-port": int(cfg.get("tproxy-port") or 0),
                        "tun": bool((cfg.get("tun") or {}).get("enable", False)),
                    },
                })
            except Exception as err:
                self._json({"ok": False, "error": str(err)}, 500)
            return

        if path == "/api/logs":
            qs = urllib.parse.parse_qs(parsed.query)
            q = (qs.get("q") or [""])[0].strip().lower()
            lvl = (qs.get("level") or [""])[0].strip().lower()
            lines = list(_LOG_BUF)
            if lvl in ("info", "warning", "error", "debug"):
                lines = [ln for ln in lines if f"[{lvl}]" in ln.lower()]
            if q:
                lines = [ln for ln in lines if q in ln.lower()]
            self._json({"ok": True, "lines": lines[-250:]})
            return

        if path == "/api/logs/export":
            today = datetime.now().strftime("%Y-%m-%d")
            lines = [ln for ln in _LOG_BUF if ln.startswith(today)] or list(_LOG_BUF)
            raw = ("\n".join(lines) + "\n").encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "text/plain; charset=utf-8")
            self.send_header("Content-Disposition", f'attachment; filename="mihomo-{today}.log"')
            self.send_header("Content-Length", str(len(raw)))
            self.end_headers()
            self.wfile.write(raw)
            return

        self._json({"ok": False, "error": "not found"}, 404)

    def do_POST(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path
        try:
            body = self._read_body()
        except Exception as err:
            self._json({"ok": False, "error": f"invalid json: {err}"}, 400)
            return

        if path == "/api/login":
            user = str(body.get("user") or "").strip()
            pwd = str(body.get("password") or "")
            remember = bool(body.get("remember", True))
            if not self._verify_creds(user, pwd):
                return self._json({"ok": False, "error": "用户名或密码错误"}, 401)
            tok = secrets.token_urlsafe(32)
            max_age = 30 * 86400 if remember else 86400
            _SESSIONS[tok] = time.time() + max_age
            raw = json.dumps({"ok": True}).encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Set-Cookie", f"mp_session={tok}; Path=/; HttpOnly; SameSite=Lax; Max-Age={max_age}")
            self.send_header("Set-Cookie", "mp_logged_out=; Path=/; HttpOnly; SameSite=Lax; Max-Age=0")
            self.send_header("Content-Length", str(len(raw)))
            self.end_headers()
            self.wfile.write(raw)
            return

        if path == "/api/logout":
            tok = self._get_session_token()
            if tok:
                _SESSIONS.pop(tok, None)
            raw = json.dumps({"ok": True}).encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Set-Cookie", "mp_session=; Path=/; HttpOnly; SameSite=Lax; Max-Age=0")
            self.send_header("Set-Cookie", "mp_logged_out=1; Path=/; HttpOnly; SameSite=Lax; Max-Age=86400")
            self.send_header("Content-Length", str(len(raw)))
            self.end_headers()
            self.wfile.write(raw)
            return

        if not self._check_auth():
            return

        try:
            if path == "/api/mode":
                mode = str(body.get("mode") or "rule")
                if mode not in ("rule", "global", "direct"):
                    return self._json({"ok": False, "error": "invalid mode"}, 400)
                _mihomo_req("PATCH", "/configs", {"mode": mode}, timeout=10.0)
                return self._json({"ok": True, "mode": mode})

            if path == "/api/proxy":
                group = str(body.get("group") or "")
                target = str(body.get("target") or "")
                enc = urllib.parse.quote(group, safe="")
                _mihomo_req("PUT", f"/proxies/{enc}", {"name": target}, timeout=10.0)
                return self._json({"ok": True})

            if path == "/api/node/delay":
                name = str(body.get("name") or "").strip()
                if not name:
                    return self._json({"ok": False, "error": "缺少节点名称"}, 400)
                try:
                    enc = urllib.parse.quote(name, safe="")
                    r = _mihomo_req(
                        "GET",
                        f"/proxies/{enc}/delay?timeout=2500&url=https://www.gstatic.com/generate_204",
                        timeout=4.0,
                    )
                    d = int(r.get("delay") or 0)
                    _save_delay_cache({name: d})
                    return self._json({"ok": True, "name": name, "delay": d, "error": ""})
                except Exception as exc:
                    _save_delay_cache({name: -1})
                    return self._json({"ok": True, "name": name, "delay": -1, "error": _classify_delay_error(exc)})

            if path == "/api/group/delay":
                group = str(body.get("group") or "").strip()
                if not group:
                    return self._json({"ok": False, "error": "缺少策略组名称"}, 400)
                enc = urllib.parse.quote(group, safe="")
                res = _mihomo_req(
                    "GET",
                    f"/group/{enc}/delay?timeout=2500&url=https://www.gstatic.com/generate_204",
                    timeout=8.0,
                )
                delays = res if isinstance(res, dict) else {}
                _save_delay_cache({k: int(v) for k, v in delays.items() if isinstance(v, (int, float))})
                return self._json({"ok": True, "group": group, "delays": delays})

            if path == "/api/test-all":
                px = (_mihomo_req("GET", "/proxies", timeout=5.0) or {}).get("proxies") or {}
                targets = [
                    name for name, info in px.items()
                    if info.get("type") not in ("Selector", "URLTest", "Fallback", "LoadBalance", "Direct", "Reject", "Compatible", "Pass", "RejectDrop")
                ]

                def _probe(n: str) -> Tuple[str, Dict[str, Any]]:
                    try:
                        enc = urllib.parse.quote(n, safe="")
                        r = _mihomo_req(
                            "GET",
                            f"/proxies/{enc}/delay?timeout=2500&url=https://www.gstatic.com/generate_204",
                            timeout=3.8,
                        )
                        return n, {"delay": int(r.get("delay") or 0), "error": ""}
                    except Exception as exc:
                        return n, {"delay": -1, "error": _classify_delay_error(exc)}

                results: Dict[str, Dict[str, Any]] = {}
                with ThreadPoolExecutor(max_workers=32) as ex:
                    for fut in as_completed([ex.submit(_probe, n) for n in targets]):
                        n, info = fut.result()
                        results[n] = info
                _save_delay_cache({k: v["delay"] for k, v in results.items()})
                return self._json({"ok": True, "results": results})

            if path == "/api/providers/add":
                name = str(body.get("name") or "").strip()
                url = str(body.get("url") or "").strip()
                auto_refresh = bool(body.get("auto_refresh", True))
                interval_hours = max(1, int(body.get("interval_hours") or 48))
                if not name or not url:
                    return self._json({"ok": False, "error": "名称和订阅链接不能为空"}, 400)
                cfg = _load_cfg()
                cfg.setdefault("proxy-providers", {})[name] = {
                    "type": "http",
                    "url": url,
                    "path": f"./providers/{name}.yaml",
                    "interval": interval_hours * 3600 if auto_refresh else 0,
                    "health-check": {
                        "enable": True,
                        "url": "https://www.gstatic.com/generate_204",
                        "interval": 300,
                    },
                }
                for grp in (cfg.get("proxy-groups") or []):
                    if isinstance(grp, dict) and "use" in grp and name not in grp["use"]:
                        grp["use"].append(name)
                _save_cfg(cfg, reload_core=True)
                reset_day = int(body.get("reset_day") or 0)
                if reset_day < 0 or reset_day > 31:
                    reset_day = 0
                state = _read_state()
                state.setdefault("provider_meta", {})[name] = {
                    "updated_at": datetime.now().strftime("%Y/%m/%d %H:%M:%S"),
                    "status": "成功",
                    "reset_day": reset_day,
                }
                _write_state(state)
                return self._json({"ok": True})

            if path == "/api/providers/edit":
                old_name = str(body.get("old_name") or "").strip()
                new_name = str(body.get("name") or old_name).strip()
                url = str(body.get("url") or "").strip()
                auto_refresh = bool(body.get("auto_refresh", True))
                interval_hours = max(1, int(body.get("interval_hours") or 48))
                if not old_name or not new_name or not url:
                    return self._json({"ok": False, "error": "名称和订阅链接不能为空"}, 400)
                cfg = _load_cfg()
                state = _read_state()
                active = cfg.setdefault("proxy-providers", {})
                disabled = state.setdefault("disabled_providers", {})
                meta = state.setdefault("provider_meta", {})
                interval = interval_hours * 3600 if auto_refresh else 0

                if old_name in active:
                    entry = dict(active.pop(old_name))
                    entry["url"] = url
                    entry["interval"] = interval
                    entry["path"] = f"./providers/{new_name}.yaml"
                    active[new_name] = entry
                    if old_name != new_name:
                        for grp in (cfg.get("proxy-groups") or []):
                            if isinstance(grp, dict) and "use" in grp and old_name in grp["use"]:
                                grp["use"] = [new_name if x == old_name else x for x in grp["use"]]
                    _save_cfg(cfg, reload_core=True)
                elif old_name in disabled:
                    entry = dict(disabled.pop(old_name))
                    entry["url"] = url
                    entry["interval"] = interval
                    entry["path"] = f"./providers/{new_name}.yaml"
                    disabled[new_name] = entry
                else:
                    return self._json({"ok": False, "error": "未找到该订阅"}, 404)

                m = meta.pop(old_name, {})
                m["updated_at"] = datetime.now().strftime("%Y/%m/%d %H:%M:%S")
                m["status"] = "已更新链接"
                if "reset_day" in body:
                    try:
                        rd = int(body.get("reset_day") or 0)
                        m["reset_day"] = rd if 1 <= rd <= 31 else 0
                    except Exception:
                        pass
                meta[new_name] = m
                _write_state(state)
                return self._json({"ok": True})

            if path == "/api/providers/refresh":
                name = str(body.get("name") or "").strip()
                selections = _snapshot_selections()
                enc = urllib.parse.quote(name, safe="")
                _mihomo_req("PUT", f"/providers/proxies/{enc}", timeout=30.0)
                _restore_selections(selections)
                state = _read_state()
                pm = state.setdefault("provider_meta", {})
                m = dict(pm.get(name) or {})
                m["updated_at"] = datetime.now().strftime("%Y/%m/%d %H:%M:%S")
                m["status"] = "成功"
                pm[name] = m
                _write_state(state)
                return self._json({"ok": True})

            if path == "/api/providers/reorder":
                name = str(body.get("name") or "").strip()
                direction = str(body.get("direction") or "").strip()
                if direction not in ("up", "down"):
                    return self._json({"ok": False, "error": "无效的排序方向"}, 400)
                cfg = _load_cfg()
                state = _read_state()
                active = cfg.get("proxy-providers") or {}
                disabled = state.get("disabled_providers") or {}
                all_names = list(active.keys()) + [k for k in disabled.keys() if k not in active]
                cur_order = [n for n in (state.get("provider_order") or []) if n in all_names]
                for n in all_names:
                    if n not in cur_order:
                        cur_order.append(n)
                if name not in cur_order:
                    return self._json({"ok": False, "error": "未找到该订阅"}, 404)
                idx = cur_order.index(name)
                new_idx = idx - 1 if direction == "up" else idx + 1
                if 0 <= new_idx < len(cur_order):
                    cur_order[idx], cur_order[new_idx] = cur_order[new_idx], cur_order[idx]
                state["provider_order"] = cur_order
                _write_state(state)
                # Also reorder proxy-providers and proxy-groups[].use in config.yaml
                new_active = {n: active[n] for n in cur_order if n in active}
                for k, v in active.items():
                    if k not in new_active:
                        new_active[k] = v
                cfg["proxy-providers"] = new_active
                for grp in (cfg.get("proxy-groups") or []):
                    if isinstance(grp, dict) and isinstance(grp.get("use"), list):
                        u = list(grp["use"])
                        grp["use"] = sorted(u, key=lambda x: cur_order.index(x) if x in cur_order else 9999)
                _save_cfg(cfg, reload_core=False)
                return self._json({"ok": True, "order": cur_order})

            if path == "/api/providers/toggle":
                name = str(body.get("name") or "").strip()
                enabled = bool(body.get("enabled", True))
                cfg = _load_cfg()
                state = _read_state()
                active = cfg.setdefault("proxy-providers", {})
                disabled = state.setdefault("disabled_providers", {})
                if enabled and name in disabled:
                    active[name] = disabled.pop(name)
                    for grp in (cfg.get("proxy-groups") or []):
                        if isinstance(grp, dict) and "use" in grp and name not in grp["use"]:
                            grp["use"].append(name)
                elif not enabled and name in active:
                    disabled[name] = active.pop(name)
                    for grp in (cfg.get("proxy-groups") or []):
                        if isinstance(grp, dict) and "use" in grp and name in grp["use"]:
                            grp["use"].remove(name)
                _write_state(state)
                _save_cfg(cfg, reload_core=True)
                return self._json({"ok": True})

            if path == "/api/providers/auto":
                name = str(body.get("name") or "").strip()
                auto_refresh = bool(body.get("auto_refresh", False))
                interval_hours = max(1, int(body.get("interval_hours") or 48))
                cfg = _load_cfg()
                state = _read_state()
                if name in (cfg.get("proxy-providers") or {}):
                    cfg["proxy-providers"][name]["interval"] = interval_hours * 3600 if auto_refresh else 0
                    _save_cfg(cfg, reload_core=True)
                elif name in (state.get("disabled_providers") or {}):
                    state["disabled_providers"][name]["interval"] = interval_hours * 3600 if auto_refresh else 0
                    _write_state(state)
                return self._json({"ok": True})

            if path == "/api/providers/delete":
                name = str(body.get("name") or "").strip()
                cfg = _load_cfg()
                state = _read_state()
                (cfg.get("proxy-providers") or {}).pop(name, None)
                (state.get("disabled_providers") or {}).pop(name, None)
                (state.get("provider_meta") or {}).pop(name, None)
                for grp in (cfg.get("proxy-groups") or []):
                    if isinstance(grp, dict) and "use" in grp and name in grp["use"]:
                        grp["use"].remove(name)
                _write_state(state)
                _save_cfg(cfg, reload_core=True)
                return self._json({"ok": True})

            if path == "/api/connections/close":
                cid = str(body.get("id") or "").strip()
                if cid:
                    enc = urllib.parse.quote(cid, safe="")
                    _mihomo_req("DELETE", f"/connections/{enc}", timeout=5.0)
                else:
                    _mihomo_req("DELETE", "/connections", timeout=5.0)
                return self._json({"ok": True})

            if path == "/api/system/auth":
                if PANEL_PASS:
                    return self._json({"ok": False, "error": "当前由环境变量 PANEL_PASS 托管，请在启动脚本中修改"}, 400)
                user = str(body.get("user") or "admin").strip() or "admin"
                pwd = str(body.get("password") or "")
                state = _read_state()
                if not pwd:
                    state.pop("panel_auth", None)
                    _write_state(state)
                    return self._json({"ok": True, "enabled": False, "message": "已清除密码，恢复免密访问"})
                state["panel_auth"] = {
                    "user": user,
                    "pass_hash": hashlib.sha256(pwd.encode("utf-8")).hexdigest(),
                }
                _write_state(state)
                return self._json({"ok": True, "enabled": True, "user": user, "message": "登录密码已保存，刷新页面即可生效"})

            if path == "/api/system/config":
                allowed = {}
                for k in ("allow-lan", "ipv6", "unified-delay", "tcp-concurrent"):
                    if k in body:
                        allowed[k] = bool(body[k])
                if "log-level" in body:
                    lv = str(body["log-level"]).lower()
                    if lv in ("silent", "error", "warning", "info", "debug"):
                        allowed["log-level"] = lv
                if not allowed:
                    return self._json({"ok": False, "error": "无有效配置项"}, 400)
                _mihomo_req("PATCH", "/configs", allowed, timeout=10.0)
                return self._json({"ok": True, "applied": allowed})

            if path == "/api/system/action":
                act = str(body.get("action") or "").strip()
                if act == "flush_fakeip":
                    _mihomo_req("POST", "/cache/fakeip/flush", {}, timeout=10.0)
                    return self._json({"ok": True, "message": "已清空 FakeIP 缓存"})
                if act == "flush_dns":
                    _mihomo_req("POST", "/cache/dns/flush", {}, timeout=10.0)
                    return self._json({"ok": True, "message": "已清空 DNS 缓存"})
                if act == "update_geo":
                    _mihomo_req("POST", "/configs/geo", {}, timeout=60.0)
                    return self._json({"ok": True, "message": "GEO 数据库已更新"})
                if act == "reload_config":
                    selections = _snapshot_selections()
                    _reload_core()
                    time.sleep(0.35)
                    _restore_selections(selections)
                    return self._json({"ok": True, "message": "配置已重载（已保留节点选择）"})
                if act == "restart_core":
                    selections = _snapshot_selections()
                    if Path("/etc/init.d/shellcrash").exists():
                        _reload_core()
                    else:
                        _mihomo_req("POST", "/restart", {}, timeout=15.0)
                    time.sleep(0.5)
                    _restore_selections(selections)
                    return self._json({"ok": True, "message": "内核已重启"})
                return self._json({"ok": False, "error": "未知操作"}, 400)

            if path == "/api/apply":
                _reload_core()
                return self._json({"ok": True})

            if path == "/api/rules/save":
                rules = body.get("rules") or []
                state = _read_state()
                cfg = _load_cfg()
                _sync_rules_and_hosts(cfg, rules, state)
                state["custom_rules"] = rules
                _save_cfg(cfg, reload_core=True)
                _write_state(state)
                return self._json({"ok": True})

            return self._json({"ok": False, "error": "unknown endpoint"}, 404)
        except ValueError as err:
            return self._json({"ok": False, "error": str(err)}, 400)
        except urllib.error.HTTPError as err:
            return self._json({"ok": False, "error": f"Mihomo API HTTP {err.code}"}, 502)
        except Exception as err:
            return self._json({"ok": False, "error": str(err)}, 500)


def main() -> None:
    threading.Thread(target=_log_listener, daemon=True, name="mihomo-log-stream").start()
    threading.Thread(target=_traffic_listener, daemon=True, name="mihomo-traffic-stream").start()
    threading.Thread(target=_memory_listener, daemon=True, name="mihomo-memory-stream").start()
    server = ThreadingHTTPServer((HOST, PORT), Handler)
    print(f"Mihomo Local Proxy Panel listening on http://{HOST}:{PORT}/")
    server.serve_forever()


if __name__ == "__main__":
    main()
