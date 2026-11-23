import datetime as dt
import io
import http.client
import json
import tempfile
import unittest
import urllib.parse
import threading
from pathlib import Path
from unittest.mock import patch
from wsgiref.simple_server import WSGIRequestHandler, make_server

from server import BASE, CLAIM, NS, SIGNED, STEAM, SteamAuth, verify_steam


class ProtocolTest(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.path = str(Path(self.folder.name) / "sessions.sqlite3")
        self.clock = 1795000000
        self.origin = "https://login.example.org"
        self.service = SteamAuth(self.origin, self.path, lambda data: data["openid.sig"] == "valid", lambda: self.clock,
                                 lambda alias: 17 if alias == "example" else None)

    def call(self, route, data=None, method="POST", host="login.example.org"):
        query = urllib.parse.urlencode(data or {})
        env = {"REQUEST_METHOD": method, "PATH_INFO": route, "HTTP_HOST": host, "QUERY_STRING": query if method == "GET" else "",
               "CONTENT_LENGTH": str(len(query)), "wsgi.input": io.BytesIO(query.encode("ascii"))}
        response = []
        raw = b"".join(self.service(env, lambda status, headers: response.append((status, dict(headers)))))
        self.assertEqual(response[0][1]["Cache-Control"], "no-store")
        body = json.loads(raw) if response[0][1]["Content-Type"].startswith("application/json") else raw.decode()
        return response[0][0], body

    def begin(self):
        status, begin = self.call("/start")
        self.assertEqual(status, "200 OK")
        return begin

    def callback(self, start, **updates):
        state = start["transaction"]
        claimed = CLAIM + str(BASE + 17)
        stamp = dt.datetime.fromtimestamp(self.clock, dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        fields = {"state": state, "openid.mode": "id_res", "openid.ns": NS, "openid.op_endpoint": STEAM,
                  "openid.claimed_id": claimed, "openid.identity": claimed,
                  "openid.return_to": self.service.callback(state), "openid.response_nonce": stamp + "fixture-nonce",
                  "openid.assoc_handle": "fixture", "openid.signed": ",".join(sorted(SIGNED)), "openid.sig": "valid"}
        fields.update(updates)
        return self.call("/callback", fields, "GET")[1]

    def poll(self, flow, secret=None):
        return self.call("/poll", {"transaction": flow["transaction"], "secret": secret or flow["secret"]})[1]

    def test_confirmed_restart_and_logout(self):
        flow = self.begin()
        request = urllib.parse.urlsplit(flow["browser"])
        fields = urllib.parse.parse_qs(request.query)
        self.assertEqual(request.netloc, "steamcommunity.com")
        self.assertEqual(fields["openid.realm"], [self.origin + "/"])
        self.assertNotIn(flow["secret"], flow["browser"])
        self.assertEqual(self.poll(flow)["status"], "pending")
        self.assertIn("Confirmed", self.callback(flow))
        self.assertEqual(self.poll(flow, "z" * 43)["status"], "expired")
        verified = self.poll(flow)
        self.assertEqual(verified["account"], 17)
        self.assertEqual(self.poll(flow)["status"], "expired")
        self.service = SteamAuth(self.origin, self.path, now=lambda: self.clock)
        form = {"credential": verified["credential"]}
        self.assertEqual(self.call("/session", form)[1]["account"], 17)
        self.assertEqual(self.call("/logout", form)[1]["status"], "signed-out")
        self.assertEqual(self.call("/session", form)[1]["status"], "expired")

    def test_cancel_and_expiry(self):
        flow = self.begin()
        self.assertIn("Cancelled", self.callback(flow, **{"openid.mode": "cancel"}))
        self.assertEqual(self.poll(flow)["status"], "cancelled")
        other = self.begin()
        self.clock += 301
        self.assertIn("Expired", self.callback(other))
        self.assertEqual(self.poll(other)["status"], "expired")

    def test_forged_identity_endpoint_return_and_signature(self):
        flow = self.begin()
        self.assertEqual(self.callback(flow, **{"openid.sig": "forged"}), "Unverified response")
        self.assertEqual(self.callback(flow, **{"openid.return_to": "https://evil.example/callback"}), "Invalid response")
        self.assertEqual(self.callback(flow, **{"openid.op_endpoint": "https://evil.example/"}), "Invalid response")
        self.assertEqual(self.callback(flow, **{"openid.signed": "identity"}), "Invalid response")
        wrong = CLAIM + str(BASE)
        self.assertEqual(self.callback(flow, **{"openid.claimed_id": wrong, "openid.identity": wrong}), "Invalid Steam identity")
        self.assertEqual(self.poll(flow)["status"], "pending")

    def test_nonce_and_state_replay(self):
        first, second = self.begin(), self.begin()
        self.assertIn("Confirmed", self.callback(first))
        self.assertIn("already", self.callback(first))
        self.assertEqual(self.callback(second), "Repeated response")
        self.assertEqual(self.poll(second)["status"], "pending")

    def test_steam_failure(self):
        flow = self.begin()

        def unreachable(_):
            raise OSError("fixture Steam unreachable")

        self.service.verify = unreachable
        self.assertIn("unavailable", self.callback(flow))
        self.assertEqual(self.poll(flow)["status"], "error")
        retry = self.begin()
        self.assertIn("Steam returned an error", self.callback(retry, **{"openid.mode": "error"}))
        self.assertEqual(self.poll(retry)["status"], "error")

    def test_vanity_and_request_limits(self):
        self.assertEqual(self.call("/resolve-vanity", {"vanity": "example"})[1]["account"], 17)
        self.assertEqual(self.call("/resolve-vanity", {"vanity": "not-known"})[1]["status"], "missing")
        self.assertEqual(self.call("/resolve-vanity", {"vanity": "../x"})[0], "400 Bad Request")
        self.assertEqual(self.call("/poll", {"secret": "x" * 5000})[0], "400 Bad Request")
        self.assertIn(self.origin + "/callback", self.call("/", method="GET")[1])
        self.assertEqual(self.call("/start", host="alternate.example.org")[0], "400 Bad Request")

    def test_direct_provider_verification(self):
        claim = CLAIM + str(BASE + 17)
        discovery = ('<XRD xmlns="xri://$xrd*($v*2.0)"><Service><Type>' + NS + '/signon</Type><URI>'
                     + STEAM + '</URI></Service></XRD>').encode()
        assertion = {"openid.claimed_id": claim, "openid.identity": claim, "openid.mode": "id_res",
                     "openid.return_to": self.origin + "/callback"}

        class Opener:
            def open(self, request, timeout):
                if request.full_url == claim:
                    return io.BytesIO(discovery)
                if request.full_url == STEAM:
                    signed = urllib.parse.parse_qs(request.data.decode())
                    if signed["openid.mode"] == ["check_authentication"] and signed["openid.return_to"] == [assertion["openid.return_to"]]:
                        return io.BytesIO(b"ns:http://specs.openid.net/auth/2.0\nis_valid:true\n")
                raise AssertionError("Unexpected provider request")

        with patch("server.urllib.request.build_opener", return_value=Opener()):
            self.assertTrue(verify_steam(assertion))
            discovery = discovery.replace(b"steamcommunity.com", b"other.example")
            self.assertFalse(verify_steam(assertion))

    def test_loopback_http_flow(self):
        class QuietHandler(WSGIRequestHandler):
            def log_message(self, *_):
                pass

        with make_server("127.0.0.1", 0, self.service, handler_class=QuietHandler) as server:
            thread = threading.Thread(target=server.serve_forever, daemon=True)
            thread.start()
            client = http.client.HTTPConnection("127.0.0.1", server.server_port, timeout=3)
            try:
                def request(method, route, values=None):
                    headers = {"Host": "login.example.org", "Content-Type": "application/x-www-form-urlencoded"}
                    client.request(method, route, urllib.parse.urlencode(values or {}), headers)
                    response = client.getresponse()
                    self.assertEqual(response.status, 200)
                    return response.read()

                self.assertEqual(json.loads(request("GET", "/health"))["status"], "ok")
                start = json.loads(request("POST", "/start"))
                claim = CLAIM + str(BASE + 17)
                stamp = dt.datetime.fromtimestamp(self.clock, dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
                fields = {"state": start["transaction"], "openid.mode": "id_res", "openid.ns": NS,
                          "openid.op_endpoint": STEAM, "openid.claimed_id": claim, "openid.identity": claim,
                          "openid.return_to": self.service.callback(start["transaction"]),
                          "openid.response_nonce": stamp + "http-fixture", "openid.assoc_handle": "fixture",
                          "openid.signed": ",".join(sorted(SIGNED)), "openid.sig": "valid"}
                self.assertIn(b"Confirmed", request("GET", "/callback?" + urllib.parse.urlencode(fields)))
                result = json.loads(request("POST", "/poll", {k: start[k] for k in ("transaction", "secret")}))
                self.assertEqual(result["account"], 17)
                self.assertEqual(json.loads(request("POST", "/session", {"credential": result["credential"]}))["status"], "verified")
            finally:
                client.close()
                server.shutdown()
                thread.join()


if __name__ == "__main__":
    unittest.main(verbosity=2)
