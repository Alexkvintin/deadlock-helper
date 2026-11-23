# Real Match Analytics 1.3.1-dev

23 November 2026. The Windows x64 build is in `G:/OwerLock/artifacts/DeadlockHelper-1.3.1-dev`.

## Match Review on recorded Ranked data

The saved public match `134924960` provided two teams of six, 12 distinct heroes and complete final values. The local renders use anonymous labels and 12 cached hero portraits. Hidden King recorded 251,471 hero damage and 56,421 objective damage. Archmother recorded 172,485 hero damage, 18,632 objective damage and led healing with 109,886 versus 75,765.

Compare separates teams and sorts within each side. Click the K/D/A header to sort by (kills + assists) / max(1, deaths), or sort by one of the five other columns. Click two players for signed differences, including teammates. Selections remain tied to the player through sorting. Right-click a row to open the individual review. Impact Score uses two decimals in the row and pair, and the delta uses those displayed values. Colored bars share the same scale across both teams. Zero values may have an empty track and unavailable values show a dash. The overview gives the leading players, team totals and signed team differences. The HTML report labels the data source and omits bars for incomplete comparisons.

The production build excludes the simulated live match and `--ui-review` fixture runner. The layout editor renders empty panel previews for positioning and sizing. To build the existing test fixture entry points, pass `-TestFixtures` to `build.ps1` with a separate output directory. Keep any locally rendered reports with match data outside the distributable.

## Scout and party detection

Scout exposes the ranked badge and hero in separate card fields. Long nicknames have an exact hover label. Win rate uses scored unique matches. Current-hero experience has its own count and hover win rate when five results are available. Player Assessment moves above the detailed cards, gives brief ally or opponent notes, and keeps full evidence in the expandable section. Hero damage, objective damage, ally healing, net worth, deaths, kills plus assists and recent results use comparable current-hero samples. The situational anti-heal link still requires the active opponent and current catalogue.

Party inference abstains from equally strong overlapping lineups and requires four corroborated shared games when any member has fewer than eight eligible recordings. The normal floor remains three shared games across two UTC dates and at least 15% of each member's sample. Hero swaps preserve group identity. In four synthetic independent-player controls with up to three shared games the revised rule inferred zero links. A separate intentionally ambiguous control demonstrates one possible false positive when Steam friends queue separately and repeatedly land on the same team. These controls give no real-world false-positive estimate. The saved metadata still has no verified historical per-player party ID, and current production results remain LIKELY or UNKNOWN.

Scout retains known history when a refresh supplies only a subset or missing fields. Its in-memory team profile and retry tables are capped at 96 accounts. Visible-row summaries are retained for the active roster, and the viewed assessment is reused until the player, evidence or ally/enemy context changes. The existing shared metadata, cancellation and image download paths continue to serve profiles.

## Skill-model preparation

Build `tools/PerformanceValidation.cs` as a console EXE with a reference to the built Helper assembly, `System.Core.dll` and `System.Web.Extensions.dll`. Place it next to that assembly. Run `PerformanceValidation.exe prepare manifest.json dataset.json`, then `PerformanceValidation.exe validate dataset.json`.

The manifest contains `Matches` entries with `Path` to saved public metadata and `Patch` from an independently verified patch inventory. Paths can be relative to the manifest. Each `Labels` entry uses `Account`, `PredictionBefore` and `HoldoutEnd` in Unix seconds, `HoldoutMatch`, `ObservedClass` (low, middle or high), and `LabelSource` identifying the external evaluation method. Use independent player assessments for labels. Review their provenance before importing. The tool checks the label against the holdout match and timestamp, excludes all labeled accounts and holdout match IDs from the comparison set, and filters historical matches by the holdout hero, pre-match rank tier, game mode, patch and duration band. Samples must end before prediction time. Invalid rosters, early exits, conflicting or duplicated final samples, missing fields and duplicate match/account records are excluded. No performance index is used as a validation label.

Validation reports coverage, the confusion matrix, false HIGH/LOW counts grouped by cohort, and agreement across 10, 15 and 20 matches. The strict pipeline processed 288 synthetic metadata rows and an independent scripted holdout, with 47 reference accounts and a stable result across all sample sizes. The targeted real import read 12 rows with no independently verified patch labels or skill assessments, so real calibration did not run. HIGH and LOW remain disabled in the app.

## Verification

- 42 checks on the stored Ranked match, including both team selection paths, score rounding, source labels, missing values, and bar scaling. See `G:/OwerLock/artifacts/real-match-analytics-1.3.1-checks/renders` for the review at three canvas widths.
- 61 Player Intelligence checks. The Scout profile uses the offscreen matrix of 1280×720, 1920×1080 and 2560×1440 at 100–200%. Additional roster renders cover 1280×720 at 200% and 1920×1080 at 150%. Scout switching, profile, Scout 2.1, Live Intelligence and review data integrity regressions passed.
- The isolated Windows x64 package was built and its executable, dependencies, artwork register and unchanged Companion Reader binary were verified on disk.

Live confirmation of the current lobby party, Ranked hero swaps, physical monitor scaling and gameplay performance require separate observations. The earlier objective damage discrepancy remains covered by separate local and public reports.
