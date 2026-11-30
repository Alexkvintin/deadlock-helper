# Development checkpoint and roadmap

19 November 2026. Local development branch `codex/review-data-integrity`, based on the published v1.1.0-beta.1 source (`a139fe6`). The original development worktree and the release worktree's existing scripting changes are preserved. No release or remote update is authorized by this checkpoint.

## Completed before this increment

- Scout roster, public profiles, current-hero history and explained tags; inferred party labels; Match Review with recorded progression, item history, contribution cards and comparison views.
- A portable prerelease was published on 13 November. The local checkpoint `G:/OwerLock/docs/SCOUT-2.2-FINAL.md` records prior validation, remaining limitations and the published version.

## Completed in this increment

- Validated the metadata match, account, hero, duration, timestamps and item IDs before converting values. A duplicate account or ambiguous killer slot is not assigned a player's statistics. A missing killer cannot match a missing roster slot. Final totals and the final chart sample come from the same valid record; an invalid future timestamp no longer hides an otherwise valid completed result.
- Partial recorded timelines and item events remain available without claiming final totals. Near-end samples are represented within the chart's actual time axis. Zero and missing values remain distinct. Chart tooltips now show the exact unrounded recorded number.
- Sale times outside the recorded item/match interval and zero sale sentinels are excluded. Raw upgrade IDs are retained for further research. Item event categories no longer imply unique purchases or a verified final inventory.
- Historical selected-player disk details remain available offline after their online refresh interval. A failed or incomplete refresh no longer replaces an available final result with missing data.
- Removed the unused synchronous item catalogue read in the player detail window. Item asset work is requested only for the Items tab, and updated item ID sets are handled on a later metadata refresh.
- A bounded, in-process cache shares one public metadata response across selected players of the same match. At most 16 matches are retained; complete entries expire after 15 minutes, partial entries after one minute. Requests are cancellable; the profile detail service shares its API cooldown across instances. Only selected player details are persisted. Privacy and README explanations updated.
- HTML export resolves portraits from the runtime asset cache as well as bundled assets. Missing, invalid or oversized files fall back to a placeholder rather than preventing the report from being generated. Team comparisons require six players in each team rather than just 12 total records.

## Validation

- Managed application compiled successfully in this worktree. No native reader rebuild or live game process interaction was needed.
- New `ReviewDataIntegrityTests.cs`: 25 checks, including real zero vs missing values, invalid times, duplicate accounts, partial chart rendering, exact tooltips, sale time bounds, ambiguous killer slots, aged offline cache, shared match response, identity checks, cache eviction, cancellation, offline export placeholders, synthetic runtime portrait, corrupt portrait and incomplete team roster.
- `FinalizationTests.cs`: 46 checks. `ScoutProfileTests.cs`: 128 in the isolated worktree; the prior run against the original workspace's recorded metadata added the 129th check. Scout 33, Scout 2.1 109 and layout suite passed earlier in this increment.
- The older `ReviewTests.cs` HTML portrait assertion originally failed on both the published assembly and the initial change because export ignored runtime portraits. After the fix, the legacy suite passed all 781 checks with the existing runtime cache. The new fixture independently tests a synthetic portrait and the missing/corrupt fallback, without redistributing game artwork. Actual gameplay FPS, mouse latency and physical multi-monitor/DPI remain unmeasured here.
- Final offline managed regression also passed Core (34), Live (`--headless`), Pixel, Connection, LocalSource fixture, HUD/UI and Scout Profile (129, using the saved public metadata fixture). The previously passed Scout/Scout 2.1/layout suites were not repeated after changes limited to HTML export. Unchanged native reader and JavaScript bridge builds/tests were not rerun.

## Next priorities

1. P0 Scout switching: completed in the follow-up below. Keep legacy export fixtures independent of the real runtime cache in subsequent test maintenance.
2. P1: final inventory research checkpoint completed in Live Match Intelligence. Authoritative upgrade/removal semantics or a verified final inventory source remain required. The visible history is improved without inventing equipped items. Build interaction and role analysis only from verified observed data.
3. P1: physical FHD/1440p multi-monitor/DPI and controlled gameplay frame-time measurement when a suitable session is available. No new polling or capture mechanism is needed for the report improvements.
4. Deferred: patch-aware LOW/HIGH calibration requires independent verified reference data and acceptance criteria in `docs/PERFORMANCE-CALIBRATION.md`. Current party membership also requires an authoritative source. Keep unsupported labels disabled.

## Scout profile switching follow-up

Based on `a455125`. Completed the P0 switching task without redesigning Scout or changing Match Review controls.

- The selection worker has one active selection and at most one pending (latest) selection. Superseded pending work is discarded; identical active selections are retained. Cancellation and HTTP abort happen on workers, outside the UI thread. Every publication is gated by the selection generation and validated account, match and hero.
- Concurrent consumers of the same match share one transport and each retain their own cancellation token. A new profile that needs the current match attaches before the previous consumer is cancelled. The shared transport is cancelled only when its last consumer leaves. Metadata transports run one at a time; actual profile HTTP requests are limited to two across instances. The existing 16-match bound, 15-minute completed/one-minute partial metadata TTLs and provider cooldown are retained.
- Historical disk records and the in-memory selected-player cache remain available while refreshing. A failed or less complete refresh does not replace a verified result; per-record retry suppression avoids repeated immediate retries. Atomic file replacement prevents competing selected-player writes from truncating a valid cache. A changed hero identity does not borrow an older match's statistics.
- The profile updates its selected identity and clears obsolete hit targets immediately; the header indicates loading for the active account only. Worker notifications are coalesced into UI invalidations and hidden/closed profiles cancel unnecessary work. Returning to teams restores the team scroll position.

Validation: controlled local fixtures in `ScoutSwitchTests.cs` cover rapid and sequential switching among all 12 participants, one shared download, repeat-open, cancellation with another consumer still waiting, cancellation of all consumers and queued work, unrelated match switches, late responses, API failure and incomplete refresh, cache retention, and changed hero identities. Final targeted checks: Scout switching 101, Review data integrity 25, Scout profile 128. Physical gameplay responsiveness and real API latency were not measured in this task. No full legacy regression was repeated.

## Resume

### Live Match Intelligence 1.2 development

See [LIVE-MATCH-INTELLIGENCE.md](LIVE-MATCH-INTELLIGENCE.md) for the integrated implementation and verification. The 1.2 dev increment adds roster identity reconciliation, Ranked/spectator perspective gating, team/lane/situational recommendations, manual lane and ownership selection, Scout live synchronization, expanded tactical notes and chronological item event analysis. Remaining real checks are confirmed automatic lane evidence, physical Ranked swaps, real gameplay frame-time/DPI, authoritative inventory and calibrated style cohorts. Do not describe these as completed.

Worktree: `G:/OwerLock/artifacts/review-data-integrity`. Latest local executable: `dist/live-intelligence/DeadlockHelper.exe` (`1.2.0-dev`, kept separate from the previous running build). Run `build.ps1` when the regular output is not locked, then compile the relevant test executables in `tests` against the resulting managed assembly using the .NET Framework x64 compiler; the source workspace retains broader legacy regression fixtures. No new ZIP or GitHub release has been created.

### Live validation and gameplay UX 1.2.1

See [LIVE-VALIDATION-1.2.1.md](LIVE-VALIDATION-1.2.1.md). Local implementation complete for opt-in diagnostic events, multi-opponent lane selection and reversible marks, counter priority/affordability, efficient hero-decoration reuse, succinct tactical profiles, filtered item history and visual player comparison. 71 integrated local checks and related regressions passed. User-supplied spectator match 140709031 delivered 12 player rows and two distinct ticks in ~3.5 seconds; original assignments were available, confirmed actual lanes were not. Local Ranked pregame/hero and lane swaps, real match completion, physical per-monitor DPI and gameplay frame-time remain unverified. Authoritative equipped inventory remains unavailable.

Current local package: `dist/live-validation-1.2.1/DeadlockHelper.exe` (`1.2.1-dev`). Preserve prior packages. Next priority: manual Ranked lifecycle and gameplay latency evidence, then address only reproducible issues. No new release or push.

### v1.2.0 Beta 1

The beta is built from the live-tested 1.2.1-dev code. Full lifecycle validation covered Standard/Unranked, including automatic report display. Comparing three local summaries with the corresponding public results matched objective damage for 35 of 36 players. For the single differing row, the public final sample was one second later than the local capture. The cause remains unverified. Live Ranked hero swaps, confirmed lanes, final inventory, and FPS/1% lows are still open.

See [release notes](RELEASE-v1.2.0-beta.1.md) and the [GitHub release](https://github.com/Alexkvintin/deadlock-helper/releases/tag/v1.2.0-beta.1).

### Player Intelligence 1.3.0-dev

Local checkpoint with recurring-roster party evidence, offline skill calibration, Scout Player Assessment and comparable history windows, a situational anti-heal shortcut, two-player comparison and separate verified public-final revisions. Reproducible checks and remaining manual validation are in [Player Intelligence 1.3](PLAYER-INTELLIGENCE-1.3.md).

Next priorities are a full Ranked lifecycle with actual hero swaps, source checks for delayed public totals and controlled FPS/1% low measurement. Calibration requires patch-, rank-, hero- and mode-matched cohorts with independent holdout labels before user-facing skill tags can be considered.

### Real Match Analytics 1.3.1-dev

Sortable team comparison and exact player differences validated on stored Ranked match `134924960` with 12 cached portraits. Scout card readability, tactical notes, history retention and uncertain party handling were refined. The calibration tool imports public metadata and enforces historical and holdout separation. Real skill validation requires independently labeled, patch-matched cohorts. See [Real Match Analytics 1.3.1](REAL-MATCH-ANALYTICS-1.3.1.md).

### Player Memory and Tactical Intelligence 1.4.0-dev

Local notes, colored tags, verified own-match encounters, Scout quick preview, historical filters, hero summaries, ranked tactical observations, compact Pair Compare, Team Breakdown and in-place Match Review drilldown are implemented. See [Player Memory 1.4](PLAYER-MEMORY-1.4.md) for navigation, storage, test evidence and package details.

Next validation is a manual Ranked match covering encounter recording, hero swaps, navigation and physical monitor scaling. Independent patch- and hero-matched holdout samples are still needed for skill labels. The current local package is `G:/OwerLock/artifacts/DeadlockHelper-1.4.0-dev`.

### Match Archive, Player Search and Steam account 1.5.0-dev

Local and public match history share one Match ID index. Completed match rosters, stable-account notes, global search and a guest or linked personal profile work without an active game. Steam OpenID is implemented as an optional HTTPS relying party and Windows client. A public callback deployment and a manual Steam confirmation remain prerequisites for a production sign-in.

The current local Windows x64 package is `G:/OwerLock/artifacts/DeadlockHelper-1.5.0-dev`. See [Match Archive and Steam 1.5](MATCH-ARCHIVE-STEAM-1.5.md) for tests, deployment inputs and live validation.

### Native UI redesign and core fixes 1.6.0-dev

Search, Match History and My Profile use virtualized cards and dashboard summaries. Scout and Match Review use the shared dark surfaces. Profiles expose headline stats and distinct Most Played, MAIN and Playstyle evidence. Settings have dedicated sections for Scout, player tags, party detection, data and performance.

The local Windows x64 package is `G:/OwerLock/artifacts/DeadlockHelper-1.6.0-dev`. See [UI research](UI-REDESIGN-RESEARCH-1.6.md), [architecture and verification](UI-ARCHITECTURE-1.6.md) and [Steam deployment](STEAM-AUTH-1.6.md). The next manual checkpoints are physical display scaling, a live hero swap with the new UI and Steam confirmation with a deployed HTTPS relying party.

### Visual overhaul, hero analytics and Steam stability 1.7.0-dev

Delivered a local hybrid shell with a WebView2 profile, real-data hero charts, independent personal and global team matchups, recorded early-game snapshots, persistent appearance controls and owner-managed Steam menus. Match Review, archive and the Scout roster share the new native scene treatment. See [visual overhaul](VISUAL-OVERHAUL-1.7.md), [hero analytics](HERO-ANALYTICS-1.7.md) and [Steam stability](STEAM-STABILITY-1.7.md).

The local Windows x64 build is `G:/OwerLock/artifacts/DeadlockHelper-1.7.0-dev`. Remaining validation covers in-game resource usage, physical DPI and focus behavior, and a real Steam confirmation with a deployed HTTPS relying party. Lane opponent identification and patch-matched peer comparisons require source coverage beyond the available public match history.

### Search, season filters and player analytics 1.7.1-dev

Unicode search translates the public API's empty response and falls back to the active-independent index. The profile distinguishes historical, seasonal and recent hero preferences. It now exposes the full eligible history for team matchups, season-aware early game aggregates, purchase frequencies and hero-attributed combat events. The visual treatment was verified in native and WebView2 windows. See [1.7.1 technical notes and real-data verification](PLAYER-ANALYTICS-1.7.1.md).

The local Windows x64 build is `G:/OwerLock/artifacts/DeadlockHelper-1.7.1-dev`. Public Steam hosting, patch-specific peer baselines and ground truth for actual lane opponents remain pending.

### Visual consistency and Notes 2.0 in 1.8.0-dev

The local Windows x64 build is `G:/OwerLock/artifacts/DeadlockHelper-1.8.0-dev`. Native settings and dialogs, Scout, Profile, Playstyle, Matchups, Laning, the archive and Match Review use the shared style. Notes preserve the existing local storage format. The new editor supports colored tags and verified encounters.

See [visual redesign 1.8](VISUAL-REDESIGN-1.8.md) for screenshots, regression, resources and known limits. Live game frame times, physical mixed-DPI window movement and real Steam confirmation remain separate validation tasks.

### Match Intelligence and replay in 1.9.0-dev

Native rail painting is isolated from parent transparency. Match Review now supports normal and compact scoreboards, player statistics, MVP, initial lane assignments, measured graphs, comparison and a real 2D replay. Public match 134924960 supplied twelve sampled paths and a verified build 6860 map. Cached analysis survives reopening without the network.

The Windows x64 build is `G:/OwerLock/artifacts/DeadlockHelper-1.9.0-dev`. See [Match Intelligence 1.9](MATCH-INTELLIGENCE-1.9.md) for desktop validation, the exact timing sources and the local screenshots.

Future work requires historical outcome baselines, independently verified lane opponents, stronger inventory semantics and additional demo header codecs. Live frame-time and resource validation remain pending. Exact map version will continue to gate the use of artwork.

### Replay 2.0 and Match Review polish in 1.9.1-dev

The Windows x64 build is `G:/OwerLock/artifacts/DeadlockHelper-1.9.1-dev`. Review now has event-based playback and a virtualized journal, zoom and following, scoped trails, synchronized graph cursors, selected intervals, team series and verified damage-source rolls. The existing match cache supports known and incomplete recordings.

See [Replay 2.0 and Match Review 1.9.1](REPLAY-2.0-1.9.1.md) for native screenshots, resource measurements and limitations. Next validation covers live frame times, physical mixed-DPI movement, older map headers and full inventory semantics.

### Replay Intelligence and Match Review UX 1.10.0-dev

Delivered Replay 2.1 with cursor zoom, sampled heatmaps, five event bands, time-range filtering, linked combat participants and inferred nearby-kill clusters. The selected hero, replay event and comparison identities stay separate. Player Stats includes economy share and confirmed named damage sources; MVP compares team leaders without changing the score formula. Graphs use targeted hover invalidation and observed endpoint differences. Lanes adds early measured economies for assigned cohorts.

The production Windows x64 build is `G:/OwerLock/artifacts/DeadlockHelper-1.10.0-dev`; 1.9.1 remains available. See [Replay 2.1 verification and limitations](REPLAY-2.1-1.10.md) for the native real-match evidence (482 checks), supporting regression (888 checks), resource measurements and comparison screenshots. Next priorities are controlled live frame-time validation, longer playback, mixed physical DPI, historical map codecs, and verified inventory and lane semantics. No GitHub release was published.

### Hero portrait quality fix 1.10.1-dev

Match Review now resolves medium/featured hero art separately from compact icons, using a bounded shared image cache and optional background public card retrieval. Native MVP, Player Stats, Compare, Match Summary, selected Replay and recorded detail cards share the resolver. The analytics and replay logic remain intact. See [portrait quality fix and verification](HERO-PORTRAITS-1.10.1.md) for two real matches, 19 heroes, before/after screenshots, 70 targeted and 67 supporting checks. Local x64 package: `G:/OwerLock/artifacts/DeadlockHelper-1.10.1-dev`. No release published.

### Living Replay 3.0 and direct navigation 1.11.0-dev

Added the optional full-demo provider using local Boon parsing, public match lookup, import, bounded cache and a metadata fallback. The replay presents recorded world-object observations, damage and action evidence, individual hero samples and optional versioned map locations. Direct Match Review/Replay navigation is available in the archive and player profiles. [Real-match verification, limitations, screenshots and GIF](LIVING-REPLAY-3.0-1.11.md) records two full demos and 367 checks. Local Windows x64 package: `G:/OwerLock/artifacts/DeadlockHelper-1.11.0-dev`. Further work covers exact neutral/prop entity lifetimes, reward attribution, historical builds and controlled game frame-time tests. No publication was made.

### Replay HUD and item presentation 1.11.1-dev

Added recorded health panels for both teams, selection/follow, saved HUD and journal options, and a Russian-UI English item-name preference. Replay inventory icons are requested from the verified item identity, with the Boon catalogue for the recorded build and the public asset API; missing images have explicit placeholders. See [validation and limitations](REPLAY-HUD-1.11.1.md). The previous package is preserved; no release publication.

### Release candidate for v1.11.1 Beta 1

Counter Items now uses the existing live item snapshot, stage, confirmed roster and available lane data. The main app has automatic cards with optional manual controls. The Replay details and HUD use the same exact recorded second. The map groups nearby markers at low zoom and uses distinct icons for different objects. The portable build includes the full replay runtime and the pinned Companion Reader. [Release notes](RELEASE-v1.11.1-beta.1.md)

Remaining validation covers current lane switches in a live Ranked match, mixed physical DPI and controlled frame-time comparisons. Reliable slot counts require an explicit source field. Independent, patch-matched calibration is still needed for skill ratings. Steam OpenID requires a public HTTPS service.
