# Deadlock Helper 1.4.0-dev

## Notes and encounters

In Scout, select a roster card for a quick preview, then open the full profile or edit a personal note. The **Personal notes** button opens the searchable library with import, export and profile shortcuts. In Match Review, open a player's drilldown and choose **Personal note**. A note follows the player's Steam Account ID. Nicknames and heroes can change. Up to six colored personal tags belong to each note and are separate from calculated Scout indicators.

`%LOCALAPPDATA%\DeadlockOverlay\player-memory.json` stores version 1. The application can read the unversioned notes format and migrate it on the next write. Writes use a flushed temporary file and atomic replacement with the previous good file as a backup. The store limits files to 4 MB, notes to 500 and encounter rows to 6,000. Future schema versions and unreadable stores without a usable backup open read-only. Export excludes encounters. Import merges notes by Account ID and retains the newest revision. Only import files you trust.

An encounter requires a healthy local snapshot with a unique local player and twelve unique Steam accounts in two complete teams. The encounter stores the match, first observed date, participant and local heroes, team relationship and winner when the source provides it. A later valid snapshot updates the same account and match entry. Scout shows previous counts, ally/opponent split and recent encounters. Spectating and incomplete identity data supply no encounter evidence.

## Scout and player history

**Match overview** shows rank and history coverage, MAIN, statistical tags, likely groups and local notes for both teams. Scout settings control the roster highlights. A roster selection opens a small summary with current hero experience, rank, up to two takeaways and the private note. The full profile shows the reason and recurring size of each available likely group. The current roster does not establish party membership.

The **Matches** tab can combine hero, Ranked/Unranked mode, result, date range, duration, KDA, hero damage, objective damage, healing and net worth. The list displays up to 50 matching results from locally available public history. The chart uses up to 20, and profile metadata enrichment is bounded to the 20 most recent completed matches. Numeric filters that depend on metadata require a recorded value. Browsing filters does not start new requests. In **Heroes**, each metric displays the available sample and each hero opens its match history. A win rate requires at least five scored games in the hero overview. The most recent ten and previous ten are compared when all twenty are on the same hero and in the same mode. Signed changes are shown per available metric, including allied healing per minute.

Tactical Insights select up to three distinct observations from compatible recent matches on the displayed hero. The list weighs sample size, recency and relevance. Actions appear separately and depend on the player's role relative to the local team. If compatible history is thin, the fallback can show labeled all-hero results in one mode. The anti-heal shortcut still requires current enemy context, historical allied healing and catalogue-confirmed item effects. HIGH/LOW SKILL remain disabled. Use the existing `PerformanceValidation prepare` and `validate` commands with an independent manifest and redirect their output for reproducibility.

## Match Review

**Compare** shows portraits, exact values, signed deltas and shared-scale bars by metric. Expand the pair for the full K/D/A count breakdown. **Teams** displays totals, team K/D/A where recorded, individual counts and percentage shares. A percentage requires all six recorded values for its team and a positive denominator. The largest comparable share of team hero damage is highlighted only when both teams qualify. Impact Score measures contribution in that match.

The player drilldown lives inside Match Review. It opens the existing Player Profile and notes editor, and returning preserves the selected pair and sort. Scout match history can open a full Match Review when a local report exists for that ID. A verified public refinement takes precedence over the earlier local copy. Reports with no stable Account ID cannot open linked profiles and notes for that player.

Recorded buy and sale events remain in the item timeline. The build view divides the recorded duration into thirds and counts the first event for each known shop item category. Unknown items remain visible in the timeline. These events do not establish the final inventory.

## Validation and package

The installed game and active Helper session were left alone. Tests used isolated local data and offscreen rendering. Results:

| Check | Passed |
| --- | ---: |
| Player Memory integration | 50 |
| Scout profile switching | 101 |
| Scout profile | 128 |
| Stored Ranked match `134924960` | 42 |
| Live Intelligence fixtures | 71 |
| Player Intelligence | 61 |
| Match Review data integrity | 25 |

Offscreen WinForms checks covered 1280×720, 1920×1080 and 2560×1440 at simulated 100%, 125%, 150% and 200% DPI. Screenshots are under `G:/OwerLock/artifacts/player-memory-1.4-checks/validation-49167eb0`. Coverage includes long nicknames, local notes, partial and empty history, scoped cache behavior and an incomplete team total. The recorded Ranked match had twelve players and twelve cached hero portraits.

Public calibration import accepted the fixture's twelve records, all incomplete for calibration. It yielded zero independent holdout labels and validation correctly returned exit code 2. No live party accuracy, Ranked latency or skill-classification results were measured.

Portable Windows x64 package is at `G:/OwerLock/artifacts/DeadlockHelper-1.4.0-dev`. It uses the unchanged Companion Reader binary and its notices from the 1.3.1-dev package. The app's startup and physical UI interactions were left for manual validation. Test fixtures are not part of the portable package.

## Manual verification

1. Enter an own Ranked match, verify the Scout roster and optional highlights, then swap a hero and verify the note stays with the account and the tactical context updates.
2. Reopen the library after restarting Helper, verify note editing and backup/import locally, then confirm returning through Player Profile preserves History filters and the selected Match Review pair.
3. Move the application between the actual displays, including a 1080p monitor, and verify scrolling, modal forms, DPI and focus during the match. Measure FPS and 1% lows with a controlled baseline if needed.
4. Compare postgame totals and progression with the available final source. A provider response may arrive late or omit data. Keep missing metrics and uncertain party evidence distinct.
