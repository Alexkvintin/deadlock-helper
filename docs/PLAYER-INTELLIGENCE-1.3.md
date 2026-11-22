# Deadlock Helper 1.3.0-dev

22 November 2026. Local development checkpoint based on v1.2.0-beta.1. The Windows x64 build is in `G:/OwerLock/artifacts/DeadlockHelper-1.3.0-dev`. Keep the executable, Companion Reader, dependencies and assets together.

## Party Detection

Scout evaluates groups of two to six on one side. It compares up to 20 recent completed matches per player from the last 14 days. Every pair must have corroborated same-team history in at least three of **the same matches for the whole group**, across two UTC dates and at least 15% of each member's available sample. Evidence comes from recent completed history and the existing mate-stats response. Results prefer larger recurring groups, then more overlapping games, larger minimum shared share, more days and newer evidence. A player can belong to one displayed group. The existing registry keeps colors and letters stable as unrelated players enter or leave the roster.

The API's `same_party` value is a historical same-team and Steam-friendship proxy. The inspected saved public match metadata did not expose a per-player Party ID. The protocol defines Party IDs in party and hideout objects, but the current public transport does not provide a verified current lobby party roster. The evidence supports **LIKELY** or **UNKNOWN** in production. **CONFIRMED** is reserved for fresh, direct, match-scoped roster evidence. [Deadlock API schema](https://api.deadlock-api.com/openapi.json) · [Game protocol](https://github.com/SteamTracking/Protobufs/blob/master/deadlock/citadel_gcmessages_common.proto)

## Scout, rating and tactical notes

- MAIN requires at least 14 of the latest 20 normal-mode matches on the current hero. The historic main stays visible after a swap. Tags can coexist and the team list includes current-hero experience.
- SMURF uses scored Ranked matches only, requires at least 20 results in the selected ranked sample and uses a strict threshold above 70% by default. Users can raise the threshold. The tag describes a recorded win rate.
- LEAVER counts positive, source-reported early exits within the recorded match duration across the latest 20 completed matches. The threshold is configurable. Missing data and spectating interruptions do not count.
- Player Assessment shows current-hero experience, applicable tags and their evidence. Tactical notes use one mode at a time, require at least five eligible games per statistic and show up to three observations for allies or enemies. Available evidence includes per-minute damage, objective damage, ally healing and economy, deaths per 10 minutes, and recent results. A 10-versus-10 comparison needs the same hero and mode with complete measurements. Economy and cumulative combat metrics are normalized per minute. Recent changes are comparisons against the player's own records.
- The anti-heal shortcut requires a current opponent on the same hero, an available stage-appropriate guide recommendation with an opponent-healing reduction in the item catalogue, and at least five observed matches with ally healing at or above 100/min in at least 60% of the sample. It opens the existing situational list for that opponent and remains conditional on the current build. The normal Counter Items mode stays selected for the overlay.

### Offline skill calibration

The research engine computes a weighted percentile against independent account averages in a matched cohort. It uses 17.5% for duration-adjusted combat ratio, 17.5% for survival, 25% for hero damage, 15% for objective damage, 15% for ally healing and 10% for economy. The combat ratio uses kills plus assists per ten minutes divided by one plus deaths per ten minutes. Survival is inverse deaths per ten minutes. The other totals are rates per ten minutes. Valid zero is retained and missing values are excluded. Exact hero, rank tier, mode, patch and 10-minute duration band must match. The comparison needs at least 30 distinct reference accounts, excluding the evaluated account and its same-match reference rows. Scoring excludes matches that had yet to finish at prediction time.

`tools/PerformanceValidation.cs` is a console tool referencing the built `DeadlockHelper.exe` and `System.Web.Extensions.dll`. Supply one JSON file with a `Baseline` array of `PerformanceSample` and a `Holdout` array of cases. Cases carry Account, PredictionBefore, HoldoutEnd (Unix seconds), History and independently determined ObservedClass (low/middle/high). The tool reports coverage, the confusion counts for each class, and the agreement across 10, 15 and 20 match sample sizes. Synthetic holdout cases exercise agreement and deliberate disagreement. The saved fixture covers one match and lacks a labeled patch/rank/hero cohort with independent holdout data. HIGH SKILL and LOW SKILL stay out of the UI.

## Match Review

The earlier real validation found local objective damage of 3,553 versus public 3,745 for one player. The local capture was at 1,772 seconds and the public final sample at 1,773 seconds. Both sources agreed for the remaining 35 of 36 compared players. The timestamp difference is observable. Its causal link to the discrepancy remains unverified.

The first local summary remains available and is saved before any optional public lookup. For a completed local match with network analysis enabled, the app can attempt a public refinement up to three times within five minutes. Requests are spaced and respect retry headers. A refinement requires a complete 6×6 matching roster, unique accounts, the same hero and team, a consistent winner and duration, and complete final totals taken within three seconds of the public duration. Conflicting equal-time snapshots or missing metrics reject the candidate. An accepted refinement is saved as a separate `-public` report with the original capture time and per-player sample seconds. It can refresh the corresponding visible summary without opening a new window. The public spectator final merge also retains existing values when fields are missing.

Match Review shows leaders for hero damage, objective damage, healing, net worth and Impact Score. Coverage is shown when some totals are missing. In Compare, select two player rows for the signed difference in K/D/A counts, damage, healing, souls and impact points. The impact formula continues to describe contribution within the match. Recorded item events and sales stay in the existing timeline.

## Verification

The integration suite uses synthetic roster and history data plus a stored public metadata fixture. It exercises separate groups across both teams, overlapping pair evidence, stable colors, current-hero tag and counter changes, role-specific tactical notes and anti-heal catalogue gating, profile filters, delayed final revision, missing values, stale responses and signed comparison. The public fixture produced a complete final revision for twelve players.

Final build checks passed for Player Intelligence (53), Live Intelligence (71), Finalization (46) and Scout 2.1 (109). The related Scout switching (101), profile (128) and Review data integrity (25) checks also passed during integration. The offline calibration tool ran the same holdout cases at 10, 15 and 20 matches. It reported both the expected match and intentional misclassification at all three sizes. The executable version, runtime files and the unchanged Companion Reader hash were verified from disk.

Offscreen WinForms rendering covers the Scout profile at 1280×720, 1920×1080 and 2560×1440, each at simulated 100%, 125%, 150% and 200% DPI. Additional images cover missing data, the Ranked history filter and two-player Match Review. Artifacts are under `G:/OwerLock/artifacts/player-intelligence-1.3-checks`.

Manual follow-up covers an actual Ranked hero swap, observed party grouping, the anti-heal shortcut and late report refresh with current live sources. Physical monitor scaling, mouse latency, FPS and 1% lows remain unmeasured for 1.3. Final inventory remains unverified when recorded item history is incomplete.
