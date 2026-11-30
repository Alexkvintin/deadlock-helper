# Privacy

Deadlock Helper does not require an application account and does not collect product analytics or automatically upload feedback, screenshots or logs.

The local helper reads match data from the running game using read-only process access. It communicates with the desktop application through a private child-process output pipe. It does not inject code or install game input hooks.

Online features request public match data, hero and item assets, and recommendation data. Match discovery can send the locally detected Steam account ID to the public match API; manual connections send the entered match ID. These requests necessarily expose ordinary connection metadata to their destination services. They do not send Steam passwords or authentication cookies.

Optional screen recognition processes the relevant game regions locally. Captured images are not uploaded. Settings, cache files and diagnostic logs are stored locally. Logs may contain match identifiers and errors.

Feedback buttons open GitHub in your browser. You decide what to type, attach and submit. Repository access controls apply while the project is private. No feedback is sent automatically.

## Player Scout

When Scout network analysis is enabled, valid participant Account IDs from the existing match source are sent to `api.deadlock-api.com` to retrieve public ranks, history and hero aggregates. Rank icons are retrieved from its asset endpoints. No Steam credentials or screenshots are sent. Scout and its network analysis can be disabled independently in Scout Settings.

Public responses are cached under `%LOCALAPPDATA%\DeadlockOverlay\scout-cache`, normally reused for 30 minutes. This directory contains player identifiers and public statistics and is not included in release packages. Cache files remain on disk until removed; close the application before deleting this cache folder if desired. Statistical tags are local heuristic descriptions, not verified personal attributes or proof of misconduct. Shared recent matches are not proof of party membership.

Scout also requests public historical teammate aggregates with the API's `same_party` filter. The provider defines this using same-team participation and friendship at match start, not an authoritative current party identifier. Scout combines this with recent same-team history to mark a group as likely; these correlated signals cannot confirm a current party. No separate Steam friends-list login or private API key is requested. Party display and inferred-group display can be disabled in Scout Settings. Rank timestamps and group evidence are retained alongside the public profile cache.

Opening a Scout player profile can request that player's public Steam profile, hero artwork and metadata for up to 20 displayed completed matches. One cancellable worker processes only the selected profile; the team-list view does not start these metadata requests. The Steam endpoint may return other public fields, including friends; the application uses the avatar URL and discards those other fields without persisting them. Avatar images are downloaded only from supported Steam image hosts. No Steam authentication or forced live profile refresh is used.

Selected-player match totals and images are cached locally in `scout-cache\profiles`. Valid match details are reused for seven days, unavailable results for six minutes, avatar images for seven days and hero artwork for 30 days. These are refresh intervals, not automatic deletion periods. Cached files remain until removed and are excluded from release packages. Disabling Scout/network analysis or leaving the profile cancels outstanding profile work. Clicking the Steam profile link opens the selected player's public Steam page in your browser.

The profile cache also retains the selected player's recorded timeline (up to 600 samples) and item events (up to 256). Match metadata includes the roster; to avoid downloading the same match for several selected players, condensed public statistics for up to 16 recent matches are temporarily shared in memory (15 minutes for complete details, one minute for partial details, or until eviction/process exit). Other players' raw metadata is not written to disk. Only requested profiles are persisted. Opening a match-review player window can request that match through the same cache service, subject to the saved Scout network preference. Closing the player window cancels its worker. New local summary files retain the player's existing Steam identifier so these public records can be matched; older reports lacking that identifier cannot be enriched reliably. Historical details remain usable offline past their refresh interval and are upgraded on an online refresh.

The optional live-state diagnostics write timestamps, source labels, match IDs, hero/team/lane numbers and recommendation context counts to the local log. These events exclude nicknames, account IDs, raw packets and credentials. The setting defaults to off.

Online roster display may download missing hero portraits from the asset URLs in sources.json and team emblems from the credited public asset repository into art-library. Requests contain hero/team asset names, not Steam credentials or screenshots. These runtime images and player caches are excluded from release archives. Party letter/color assignments are cached locally for the current match.

Match Review can also fetch the public hero-card image for its recorded heroes when network analysis is enabled. These requests use the same public asset catalogue, contain no account IDs, and save images to `art-library/review-art` for reuse offline. No picture is uploaded from the user's machine.

Full Replay works on completed matches. Its explicit online lookup requests the public demo URL by Match ID and retrieves the recording from the validated Valve replay host. Importing a local `.dem`, `.dem.bz2`, or `.dem.zst` parses that file in a local worker process. With online analysis enabled, the worker may retrieve the recorded build's public game catalog. It does not upload the imported recording, chat, credentials or screenshots. The parsed cache under `match-intelligence/full-demo` stores player identities, sampled positions, match actions and world-object observations. Temporary downloaded/unpacked files are removed after processing. Reopening a completed recording can use the bounded cache offline.

## Personal notes and encounters

Personal notes, custom tags and previously encountered players are stored in `%LOCALAPPDATA%\DeadlockOverlay\player-memory.json` and its local `.bak` backup. The file can contain Steam Account IDs, nicknames, match IDs, teams, heroes, timestamps and results. Encounters are recorded only for matches where the local player and a complete 6×6 roster are identified by the local source. The file stays on the device.

The notes library can export a JSON file with the notes, custom tags, timestamps, associated nicknames and Steam Account IDs. The program asks for confirmation and leaves out encounter history. User-created exports may contain private information. Opening a player's public profile remains subject to the Scout network setting.

## Match Archive and Steam accounts

Match Archive keeps a bounded local index of saved reports, public history grouped by Steam Account ID and compact copies of selected public match rosters in `%LOCALAPPDATA%\DeadlockOverlay\match-archive`. Player Search sends the entered nickname or vanity name to the public search provider. Direct lookup sends the account ID. An optional Steam resolver sends the vanity name to the configured service. Images are loaded from supported public Steam CDN hosts.

Locally linked profiles are stored in settings and do not establish ownership. Optional Steam OpenID sends the browser directly to Steam. The configured relying party receives a signed assertion and the SteamID, keeps a hashed application credential and validates it separately from the Steam browser session. Windows DPAPI protects the application credential on disk. No Steam passwords, cookies, Steam Guard codes, private notes or encounter history are sent to the relying party. Sign-out deletes the local application credential and attempts remote revocation.
