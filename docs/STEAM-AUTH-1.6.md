# Steam OpenID in 1.6

The desktop client and relying party implement OpenID 2.0 with signed assertion verification, authority and return URL checks, claimed identity discovery, bounded session lifetime, nonce replay protection and one-time redemption. The client polls HTTPS with a proof that never enters the browser URL. Windows DPAPI protects the resulting application credential. The official Valve button launches an actual configured sign-in. Guest mode states when the service is unavailable and offers local profile selection. [Steam OpenID and brand guidance](https://steamcommunity.com/dev) · [OpenID 2.0](https://openid.net/specs/openid-authentication-2_0.html)

## Deployment

`steam-auth` contains a Dockerfile, locked Waitress version, bounded production entry point, and `/health` check. Use a single deployment with reliable persistent SQLite storage and TLS at a dedicated hostname. The application's port belongs behind HTTPS ingress. The container user is UID 10001 and needs write access to the data mount.

- Set `DEADLOCK_STEAM_AUTH_ORIGIN` on server and client to the exact public HTTPS origin. Keep `DEADLOCK_STEAM_AUTH_DATABASE` outside the document root. The container defaults to `/data/steam-auth.sqlite3`.
- Route `/`, `/start`, `/callback`, `/poll`, `/session`, `/logout` and optionally `/resolve-vanity` through HTTPS. Keep the public Host header, avoid redirects on the realm and callback, and redact callback query strings and POST bodies in ingress logs.
- Rate-limit public flow creation at the ingress. Set a private server-side `DEADLOCK_STEAM_WEB_API_KEY` only for official vanity URL resolution. OpenID uses no Steam API key.
- The host needs an outbound connection to Steam. Verify certificate, health endpoint and a real login, then test cancellation, desktop restart and sign-out.

For a no-cost first smoke test, a Render Free web service offers an assigned HTTPS URL. Its filesystem is ephemeral, so a restart can invalidate all local sessions. A free service is suitable for a confirmation test, with persistent storage needed for reliable restart behavior. A provisioned Always Free VM with a durable volume is a possible long-lived host, subject to account availability, hostname and TLS configuration. [Render free tier](https://render.com/docs/free) · [Render managed TLS](https://render.com/docs/tls) · [Oracle Always Free](https://www.oracle.com/cloud/free/)

## Status

Eight automated server scenarios include a full HTTP session on a temporary loopback server with a simulated Steam response. They also exercise direct provider discovery and verification with controlled HTTPS responses, replay, expiry, sign-out and saved sessions. Client fixture tests verify backend failure and encrypted credentials on disk.

No public host has been provisioned. The remaining inputs are a trusted hosting account or server, a public HTTPS origin and a real Steam confirmation by the user. The Docker image was not built on this Windows host. The relying-party code and its HTTP path were tested independently.
