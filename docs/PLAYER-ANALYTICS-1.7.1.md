# Deadlock Helper 1.7.1-dev

## Search and history

On the live Deadlock API, searching for «Окультун» with an activity threshold of five recent matches returned HTTP 404 with the body `No Steam profiles found.` The same UTF-8 query with a zero threshold found the exact display name. The desktop now distinguishes this documented empty response, transient errors, and HTTP 429. Active-first search retries without the minimum activity threshold on an empty response. The search view keeps past results visible during a failure, and labels them as previous results. NFC and ordinal case-insensitive matching affect comparison and the short-lived cache. Display names retain their spelling. Accounts stay distinct by numeric Account ID. Numeric IDs and canonical Steam profile URLs work without Steam sign-in. Vanity links may need the configured resolver if the public index cannot match the alias. [Deadlock API reference](https://api.deadlock-api.com/docs)

The profile and archive use the same account-validated history parser and merge by Match ID. The public match-history endpoint returns one array, so there is no server page or cursor to pass. The client pages that array locally and does not discard rows beyond 500. It retains valid older rows across refreshes. Older records can have `player_match_outcome=0` with a valid player team and match result. Explicit leave or penalty results stay out of the win-rate denominator. The separate hero aggregate confirmed the leading hero, count and wins. Detailed match metadata stays separate from history and is read through the existing cancellable shared cache.

## Real profile validation

Public Steam lookup confirmed `misa`, Account ID `211377163`. 494 raw history rows yielded 424 distinct completed games in the normal-format Ranked/Unranked scope, including records without a scored personal outcome.

| Scope | Leading hero | Graves | Paradox |
| --- | --- | ---: | ---: |
| All available history | Graves (109) | 109 | 18 |
| Beta Season 2 Ranked | Graves (14) | 14 | 4 |
| Beta Season 1 Ranked | Bebop (8) | 4 | 0 |
| Unranked | Graves (91) | 91 | 14 |
| Last 30, all games | Paradox (9) | 7 | 9 |

Graves has 64 wins in 108 scored matches, with 109 played. Beta Season 2 begins at the API timestamp 1793908800 (2026-11-05 20:00 UTC). The client reads half-open intervals from the upstream calendar, uses a bundled snapshot if offline, and refreshes the published intervals in the background. A missing active interval cannot silently widen Ranked into all-time data. [Ranked season metadata](https://api.deadlock-api.com/v1/assets/ranked-seasons)

## Advanced analytics

- Personal matchups request full eligible history for the selected period or hero. A sequential, cancellable worker skips fresh metadata on disk, pauses between uncached transfers and exposes both processed and verified counts. In the live profile the current Ranked season verified **32 of 32** scored match rosters and the previous season verified **22 of 22**. All-history processing can take time and reflects availability and source limits. The top and bottom lists use a minimum of five meetings by default and weight the historical rate by sample size. The full matrix includes smaller samples. Global aggregates remain independent, with their own period and hero selection.
- Laning uses the most recent 50 or 10 eligible matches. Within those matches Ranked and Unranked results have separate curves. Each point uses exact recorded measurements and its own number of matches. The current Ranked Graves period contained 14 available matches and the 10-game selection showed 10. The live all-modes view analyzed all 50 matches with 18 Ranked and 32 Unranked. All 50 supplied 3:00, 6:00 and 9:00 soul records. Exact 5:00 and 10:00 measurements were absent in that sample. An economy distribution appears if at least one exact 10:00 economy record is present.
- Playstyle charts show results, KDA, souls per minute and recorded damage, objectives and healing rates. Its buy-rate denominator contains matches with verified shop-purchase records. A repeat purchase or sale counts once per match, using its first acquisition time. Historic item versions may vary. Kills and deaths by hero require a unique slot in a recorded death event and confirmed opposing teams, with percentages among attributed events.
- Actual lane opponents, time spent on each lane, swaps and lane-opponent damage or economy differences remain unavailable. Match metadata provides `assigned_lane`, a starting assignment, and aggregate `player_damage`. Those fields cannot identify real lane opponents or damage dealt to them. Missing amounts remain empty.

## Presentation and verification

The profile composition retains the avatar, rank, nickname, key metrics and banner height. Main-hero artwork keeps its aspect ratio. The right-side card explains the historical, seasonal and recent picks. Native navigation, Scout, Archive and profile cards share a palette, borders, radii and surface roles. Softer background scaling makes the city visible while denser content layers preserve contrast. Common controls retain their placement across routes. Evidence and sample details sit near their numbers or behind tooltips. [Visual hierarchy](https://www.nngroup.com/articles/principles-visual-design/) · [UI consistency](https://www.nngroup.com/articles/consistency-and-standards/) · [Progressive disclosure](https://www.nngroup.com/articles/progressive-disclosure/) · [Translucence](https://web.dev/articles/backdrop-filter) · [Contrast](https://web.dev/learn/accessibility/color-contrast)

Real-window snapshots are stored locally in `G:/OwerLock/artifacts/ui-1.7.1-checks/actual-ui`. The prior 1.7 profile is `G:/OwerLock/artifacts/ui-1.7-checks/evidence/overview.png`. Automated evidence is in the 1.7.1 checks directory. Actual windows were exercised on the FHD and QHD screens. Responsive browser checks covered 1280×720, 1920×1080 and 2560×1440 and scales through 200%. No OS display setting was changed. Match Review opened directly from the archived match ID 134924960 and displayed 12 recorded player lines. The Steam popup and local-profile dialog were exercised with no account change. Steam OpenID still requires a public configured HTTPS server.
