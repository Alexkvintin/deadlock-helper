"""Steam OpenID 2.0 relying party for Deadlock Helper. Mount the WSGI application at /."""
import datetime as dt
import hashlib
import json
import os
import re
import secrets
import sqlite3
import time
import urllib.parse
import urllib.request
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape

NS = "http://specs.openid.net/auth/2.0"
SELECT = NS + "/identifier_select"
STEAM = "https://steamcommunity.com/openid/login"
CLAIM = "https://steamcommunity.com/openid/id/"
BASE = 76561197960265728
SIGNED = {"op_endpoint", "claimed_id", "identity", "return_to", "response_nonce", "assoc_handle"}
LOGIN_TTL = 300
SESSION_TTL = 30 * 86400


def digest(value):
    return hashlib.sha256(value.encode("ascii")).hexdigest()


def params(encoded):
    pairs = urllib.parse.parse_qsl(encoded, keep_blank_values=True, strict_parsing=True, max_num_fields=32)
    result = dict(pairs)
    if len(result) != len(pairs) or any(len(k) > 100 or len(v) > 2048 for k, v in pairs):
        raise ValueError("Invalid parameters")
    return result


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def verify_steam(assertion):
    opener = urllib.request.build_opener(NoRedirect)
    target = urllib.request.Request(assertion["openid.claimed_id"], headers={"Accept": "application/xrds+xml"})
    with opener.open(target, timeout=8) as response:
        document = response.read(32769)
    if len(document) > 32768 or b"<!DOCTYPE" in document.upper() or b"<!ENTITY" in document.upper():
        return False
    try:
        discovery = ET.fromstring(document)
    except ET.ParseError:
        return False
    namespace = "{xri://$xrd*($v*2.0)}"
    if not any(service.findtext(namespace + "Type") == NS + "/signon" and
               service.findtext(namespace + "URI") == STEAM and
               service.findtext(namespace + "LocalID") in (None, assertion["openid.identity"])
               for service in discovery.iter(namespace + "Service")):
        return False
    fields = {k: v for k, v in assertion.items() if k.startswith("openid.")}
    fields["openid.mode"] = "check_authentication"
    request = urllib.request.Request(STEAM, urllib.parse.urlencode(fields).encode("ascii"))
    with opener.open(request, timeout=8) as response:
        body = response.read(4097)
    validity = [line for line in body.decode("ascii").splitlines() if line.startswith("is_valid:")]
    return len(body) <= 4096 and validity == ["is_valid:true"]


class SteamAuth:
    def __init__(self, origin, database, verify=verify_steam, now=time.time, resolve=None):
        url = urllib.parse.urlsplit(origin)
        if url.scheme != "https" or not url.hostname or url.username or url.password or url.path not in ("", "/") or url.query or url.fragment:
            raise ValueError("Expected the configured public HTTPS origin")
        self.origin = origin.rstrip("/")
        self.authority = url.netloc.lower()
        self.database = database
        self.verify = verify
        self.now = now
        self.resolve = resolve
        with self.db() as db:
            db.executescript("""
                CREATE TABLE IF NOT EXISTS flow (id TEXT PRIMARY KEY, secret TEXT NOT NULL, expires INTEGER NOT NULL,
                    status TEXT NOT NULL, account INTEGER);
                CREATE TABLE IF NOT EXISTS nonce (value TEXT PRIMARY KEY, expires INTEGER NOT NULL);
                CREATE TABLE IF NOT EXISTS session (credential TEXT PRIMARY KEY, account INTEGER NOT NULL, expires INTEGER NOT NULL);
            """)

    def db(self):
        from contextlib import contextmanager

        @contextmanager
        def connect():
            conn = sqlite3.connect(self.database, timeout=5)
            try:
                with conn:
                    yield conn
            finally:
                conn.close()

        return connect()

    def begin(self):
        ident, proof = secrets.token_urlsafe(32), secrets.token_urlsafe(32)
        now = int(self.now())
        with self.db() as db:
            db.execute("BEGIN IMMEDIATE")
            for table in ("flow", "nonce", "session"):
                db.execute("DELETE FROM " + table + " WHERE expires <= ?", (now,))
            if db.execute("SELECT count(*) FROM flow").fetchone()[0] >= 512:
                return "503 Service Unavailable", {"status": "busy"}
            db.execute("INSERT INTO flow VALUES (?, ?, ?, 'pending', NULL)", (ident, digest(proof), now + LOGIN_TTL))
        location = STEAM + "?" + urllib.parse.urlencode({
            "openid.ns": NS, "openid.mode": "checkid_setup",
            "openid.return_to": self.callback(ident), "openid.realm": self.origin + "/",
            "openid.claimed_id": SELECT, "openid.identity": SELECT,
        })
        return "200 OK", {"status": "pending", "transaction": ident, "secret": proof, "browser": location}

    def callback(self, ident):
        return self.origin + "/callback?state=" + ident

    def result(self, form):
        ident = form.get("state", "")
        mode = form.get("openid.mode")
        stamp = int(self.now())
        with self.db() as db:
            flow = db.execute("SELECT status, expires FROM flow WHERE id = ?", (ident,)).fetchone()
        if not flow or flow[0] != "pending" or flow[1] <= stamp:
            return "Expired or already completed"
        if mode in ("cancel", "error"):
            with self.db() as db:
                db.execute("UPDATE flow SET status = ? WHERE id = ? AND status = 'pending'",
                           ("cancelled" if mode == "cancel" else "error", ident))
            return "Cancelled" if mode == "cancel" else "Steam returned an error"
        claimed = form.get("openid.claimed_id", "")
        nonce = form.get("openid.response_nonce", "")
        signed = set(form.get("openid.signed", "").split(","))
        if (mode != "id_res" or form.get("openid.ns") != NS or form.get("openid.op_endpoint") != STEAM
                or form.get("openid.return_to") != self.callback(ident) or form.get("openid.identity") != claimed
                or not claimed.startswith(CLAIM) or not SIGNED <= signed or not form.get("openid.sig")
                or any("openid." + field not in form for field in signed)):
            return "Invalid response"
        number = claimed[len(CLAIM):]
        if not re.fullmatch("[0-9]{17}", number) or not BASE < int(number) <= BASE + (2**32 - 1):
            return "Invalid Steam identity"
        if not 21 <= len(nonce) <= 255:
            return "Invalid nonce"
        try:
            sent = dt.datetime.strptime(nonce[:20], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=dt.timezone.utc).timestamp()
        except ValueError:
            return "Invalid nonce"
        if abs(stamp - sent) > LOGIN_TTL or sent < flow[1] - LOGIN_TTL - 60:
            return "Expired response"
        with self.db() as db:
            if db.execute("SELECT 1 FROM nonce WHERE value = ?", (nonce,)).fetchone():
                return "Repeated response"
        try:
            if not self.verify(form):
                return "Unverified response"
        except (OSError, ValueError):
            with self.db() as db:
                db.execute("UPDATE flow SET status = 'error' WHERE id = ? AND status = 'pending'", (ident,))
            return "Steam verification unavailable"
        with self.db() as db:
            db.execute("BEGIN IMMEDIATE")
            updated = db.execute("UPDATE flow SET status = 'verified', account = ? WHERE id = ? AND status = 'pending' AND expires > ?",
                                 (int(number) - BASE, ident, int(self.now())))
            if updated.rowcount != 1:
                return "Expired or already completed"
            try:
                db.execute("INSERT INTO nonce VALUES (?, ?)", (nonce, stamp + 2 * LOGIN_TTL))
            except sqlite3.IntegrityError:
                db.rollback()
                return "Repeated response"
        return "Confirmed. You can return to Deadlock Helper."

    def poll(self, form):
        ident, proof = form.get("transaction", ""), form.get("secret", "")
        if not re.fullmatch(r"[A-Za-z0-9_-]{43}", proof):
            return "404 Not Found", {"status": "expired"}
        with self.db() as db:
            db.execute("BEGIN IMMEDIATE")
            row = db.execute("SELECT secret, expires, status, account FROM flow WHERE id = ?", (ident,)).fetchone()
            if not row or not secrets.compare_digest(row[0], digest(proof)):
                return "404 Not Found", {"status": "expired"}
            now = int(self.now())
            if row[1] <= now:
                return "200 OK", {"status": "expired"}
            if row[2] != "verified":
                return "200 OK", {"status": row[2]}
            token = secrets.token_urlsafe(32)
            db.execute("DELETE FROM flow WHERE id = ?", (ident,))
            db.execute("INSERT INTO session VALUES (?, ?, ?)", (digest(token), row[3], now + SESSION_TTL))
            return "200 OK", {"status": "verified", "account": row[3], "credential": token, "expires": now + SESSION_TTL}

    def session(self, form, revoke):
        token = form.get("credential", "")
        if not re.fullmatch(r"[A-Za-z0-9_-]{43}", token):
            return "200 OK", {"status": "expired"}
        key = digest(token)
        with self.db() as db:
            if revoke:
                db.execute("DELETE FROM session WHERE credential = ?", (key,))
                return "200 OK", {"status": "signed-out"}
            row = db.execute("SELECT account, expires FROM session WHERE credential = ? AND expires > ?",
                             (key, int(self.now()))).fetchone()
            return "200 OK", ({"status": "verified", "account": row[0], "expires": row[1]} if row else {"status": "expired"})

    def __call__(self, env, start_response):
        method, path = env.get("REQUEST_METHOD"), env.get("PATH_INFO")
        content_type = "application/json"
        status, value = "404 Not Found", {"status": "unknown"}
        try:
            health = method == "GET" and path == "/health"
            if not health and env.get("HTTP_HOST", "").lower() != self.authority:
                raise ValueError("Invalid relying-party authority")
            if health:
                with self.db() as db:
                    db.execute("SELECT 1 FROM flow LIMIT 1")
                status, value = "200 OK", {"status": "ok"}
            elif method == "GET" and path == "/":
                status, content_type = "200 OK", "application/xrds+xml"
                value = ('<?xml version="1.0"?><xrds:XRDS xmlns:xrds="xri://$xrds" xmlns="xri://$xrd*($v*2.0)">'
                         '<XRD><Service><Type>http://specs.openid.net/auth/2.0/return_to</Type><URI>'
                         + escape(self.origin + "/callback") + '</URI></Service></XRD></xrds:XRDS>')
            elif method == "GET" and path == "/callback":
                query = env.get("QUERY_STRING", "")
                if len(query) > 8192:
                    raise ValueError("Query limit")
                value = self.result(params(query))
                status, content_type = "200 OK", "text/plain"
            elif method == "POST" and path in ("/start", "/poll", "/session", "/logout", "/resolve-vanity"):
                length = int(env.get("CONTENT_LENGTH") or 0)
                if not 0 <= length <= 4096:
                    raise ValueError("Request limit")
                form = params(env["wsgi.input"].read(length).decode("ascii")) if length else {}
                if path == "/start":
                    status, value = self.begin()
                elif path == "/poll":
                    status, value = self.poll(form)
                elif path == "/resolve-vanity":
                    alias = form.get("vanity", "")
                    if self.resolve is None:
                        status, value = "200 OK", {"status": "unconfigured"}
                    elif not re.fullmatch("[A-Za-z0-9_-]{1,64}", alias):
                        raise ValueError("Invalid vanity")
                    else:
                        account = self.resolve(alias)
                        status, value = "200 OK", {"status": "resolved", "account": account} if account else {"status": "missing"}
                else:
                    status, value = self.session(form, path == "/logout")
        except (ValueError, UnicodeError):
            status, value, content_type = "400 Bad Request", {"status": "invalid"}, "application/json"
        except (OSError, sqlite3.Error):
            status, value, content_type = "503 Service Unavailable", {"status": "unavailable"}, "application/json"
        body = (json.dumps(value) if isinstance(value, dict) else value).encode("utf-8")
        start_response(status, [("Content-Type", content_type + "; charset=utf-8"), ("Content-Length", str(len(body))),
                                ("Cache-Control", "no-store"), ("X-Content-Type-Options", "nosniff"),
                                ("Referrer-Policy", "no-referrer"), ("Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'")])
        return [body]


def create_app():
    key = os.environ.get("DEADLOCK_STEAM_WEB_API_KEY")

    def resolve(alias):
        url = "https://api.steampowered.com/ISteamUser/ResolveVanityURL/v1/?" + urllib.parse.urlencode({
            "key": key, "vanityurl": alias, "url_type": 1,
        })
        with urllib.request.build_opener(NoRedirect).open(url, timeout=8) as response:
            body = response.read(4097)
        if len(body) > 4096:
            return None
        payload = json.loads(body)
        result = payload.get("response") if isinstance(payload, dict) else None
        if not isinstance(result, dict):
            return None
        number = str(result.get("steamid", ""))
        if result.get("success") == 1 and re.fullmatch("[0-9]{17}", number) and BASE < int(number) <= BASE + (2**32 - 1):
            return int(number) - BASE
        return None

    return SteamAuth(os.environ["DEADLOCK_STEAM_AUTH_ORIGIN"], os.environ["DEADLOCK_STEAM_AUTH_DATABASE"], resolve=resolve if key else None)
