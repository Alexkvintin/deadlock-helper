# Deadlock Helper 1.5.0-dev

## Match History

Choose your own profile from the Steam menu or from a result in Player Search. **Match History** displays the latest 30 available matches. **Show older matches** advances by 30 through the retrieved history. The player history endpoint returns a list without a cursor, so the app caches at most 500 verified entries per account and paginates locally. Filters can combine hero, result, mode, date range and Match ID. A selector for **Last Match** in Scout opens the latest tracked own local roster. [Deadlock API OpenAPI specification](https://api.deadlock-api.com/openapi.json)

Local summaries and online entries are deduplicated by Match ID and scoped to the selected Steam Account ID. Tooltips identify the source of the main totals. Unknown values stay blank. An archive row opens both recorded teams with heroes, nicknames when available, ranks and pre-match streaks when recorded, stats, and local note indicators. A public Steam nickname fetched today is labeled as current. Opening a match fetches metadata for that match only. It does not fetch all twelve players' histories. The archive preserves local records when online refresh fails.

The on-disk archive uses separate account history caches and per-match roster caches. The 300 local index entries point to existing Match Review files, with fallback import from recent completed local summaries. Up to 80 compact public rosters and 16 online account histories are cached. Public data contributes only where the recorded identities agree. Partial rosters display the available players. Local historical notes use the existing versioned `player-memory.json`; they follow the player's Account ID after restart.

## Player Search and My Profile

Search accepts a Steam nickname, SteamID64, numeric Account ID and a Steam Community profile URL. Ambiguous display names always produce separate candidates. A default activity filter can be disabled. Candidates show their public avatar, activity and the provider's last team-average badge where available. Selecting one opens the existing Scout profile. Its Matches tab shows up to 30 results, charts and filters. Damage and healing charts depend on cached match metadata.

Vanity URLs under `/id/` are matched exactly against the candidate's returned profile URL. If the indexed search cannot find the URL, an optional server resolver can call Valve's `ResolveVanityURL`. Without the resolver, a vanity name that is absent from indexed results requires the numeric ID or `/profiles/` URL. There is no scraping of Steam Community profile pages. [Steamworks ISteamUser](https://partner.steamgames.com/doc/webapi/ISteamUser#ResolveVanityURL)

**My Profile** shows the selected account, an available rank, main hero, win rates, latest 30 matches and a shortcut to the existing filters, hero statistics and graphs. It lists contacts from confirmed encounters scoped to the account and marks existing notes. Steam Verified and Local Linked Profile are separate account states. Only a successful OpenID assertion can establish the first.

## Optional Steam OpenID

The Windows client and a separate Python WSGI service are implemented. The service has not been deployed for this local build. Steam sign-in requires a public HTTPS relying-party origin and one manual end-to-end confirmation. Guest mode and local profile linking work without that service. [Valve Steam OpenID documentation](https://steamcommunity.com/dev) · [OpenID 2.0 specification](https://openid.net/specs/openid-authentication-2_0.html)

1. Run `steam-auth/server.py`'s `create_app()` through a production WSGI server mounted at `/` behind HTTPS. Use a dedicated hostname, a durable private SQLite path, and these server environment variables:

   - `DEADLOCK_STEAM_AUTH_ORIGIN` is the exact public origin, for example `https://auth.example.org`.
   - `DEADLOCK_STEAM_AUTH_DATABASE` points to a writable database outside the HTTP document root.
   - `DEADLOCK_STEAM_WEB_API_KEY` is optional and server-only. It enables Valve vanity resolution and has no role in OpenID.

2. Preserve the public Host header and serve the realm and callback without redirects. Apply ingress limits, keep request bodies and callback query strings out of access logs, and allow outbound HTTPS to Steam.
3. Launch the desktop client with the same `DEADLOCK_STEAM_AUTH_ORIGIN`. The client uses the system browser only after the user chooses sign-in. Verify login, cancellation, restart and sign-out manually.

The browser is directed only to Steam's OpenID endpoint. The service matches its own HTTPS callback and session state, checks the exact claimed Steam identity and discovers its Steam endpoint. It verifies Steam's assertion with `check_authentication`, rejects replayed or expired nonces and allows only the initiating client to redeem the result. The desktop credential is distinct from Steam cookies and protected by DPAPI. If server revocation fails during sign-out, the desktop still removes its local credential and the server copy expires by its own TTL.

## Validation

- **63** archive, search, personal profile and Windows Steam-client checks using local fixtures and offscreen WinForms controls.
- **7** in-process OpenID scenarios cover valid completion, cancellation, expiry, direct provider verification, malicious response rejection, nonce replay, SQLite restart, logout, errors and role/host separation. The Steam response is controlled in these tests.
- **392** regression checks passed for Player Memory, Scout switching, Scout profile, stored Ranked Match Review and Live Intelligence.
- The local archive retained two completed fixtures across a restart and merged a separate 62-row history into 30-row pages.
- A public API run found 20 same-name `misa` candidates. An explicitly selected candidate returned 140 historical rows. The app data layer opened one of those matches with twelve players and twelve complete stat lines. A separate stored Ranked match `134924960` also rendered twelve players and twelve cached portraits.
- Offscreen controls were tested at 1280×720, 1920×1080 and 2560×1440 with simulated scaling from 100% to 200%. Screenshots are under `G:/OwerLock/artifacts/match-archive-1.5-checks/validation-9a592e6d`.

The portable Windows x64 build is at `G:/OwerLock/artifacts/DeadlockHelper-1.5.0-dev`. The Steam service stays separate from the portable package. The game and running Helper were not used during these checks.

Manual checks remaining are browser confirmation against a deployed HTTPS origin, archive navigation after a real completed local match, and physical DPI/scroll behavior on the target monitors.
