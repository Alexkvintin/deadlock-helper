# Deadlock Helper 1.10.0-dev — Replay 2.1 and Match Review

Local Windows x64 build: `G:/OwerLock/artifacts/DeadlockHelper-1.10.0-dev`. The previous 1.9.1-dev package is untouched. The new package contains the production assembly (no test-fixture flag), existing local artwork, WebView2, Zstandard and the unchanged Companion Reader with its notices. No remote release or game changes were made.

## Replay 2.1

- Brighter version-matched map, highlighted participant routes, full-map reset, cursor-anchored zoom with a short animation when motion is enabled, following and focus on nearby recorded kills. Missing map artwork falls back to the coordinate grid.
- Heatmap of the selected hero counts recorded valid position samples in the selected time interval. Heat is a cached 32×32 raster, not a reconstructed route or an estimate of occupancy between samples. Interpolation remains limited to adjacent supported positions, with death and displacement checks.
- Five timeline bands distinguish linked enemy kills, other deaths, objectives, acquisitions and sales. Clustered markers and the virtual journal preserve original event timestamps. Click an event to seek and highlight known participants and the logged death position. Previous/next also traverses distinct events at the same timestamp. Temporary event focus does not overwrite the independent comparison player.
- Shift+drag selects a range; the Range button selects ±60 seconds around the cursor; right click clears it. Range affects the journal, timeline markers and heat samples. The golden regions denote inferred nearby kills, not confirmed team fights. The heuristic requires at least two distinct victims and three distinct linked participants, within 25 seconds and 2,200 world units of the seed event. It may miss genuine fights and cannot establish attendance or initiation.
- The right card distinguishes the last measured K/D/A and souls from the exact event timestamp. It shows recorded item icons, recent transactions and available rank, and links to detailed stats and profile. Compact layouts retain the journal and use a shorter timeline.

## Match Review

The existing seven views remain. Player Stats adds economy share to damage, structure and healing shares, alongside kill participation and team economy comparison. The named damage matrix retains verified opposing-player damage separately from aggregate source rollups; only exact class names matched to an ability asset and the recorded hero or recorded ability ID are shown. Icons use the existing bounded asset loader and are unavailable offline until cached. The older cache remains readable and offers refresh when named-source data is absent. These breakdowns are not a guarantee of full ability or final-inventory coverage.

MVP compares the two team leaders across five normalized inputs with explicit percentages; the original Impact Score formula, weights and conditions are unchanged. Graphs use cached plot layers and local cursor invalidation; the selected interval tooltip gives a delta only when both exact endpoint samples exist. Team series and economy difference have distinct legends; missing measurements remain blank. Lanes shows the existing starting assignment and observed map-route minutes plus measured early soul totals for each assigned cohort at shared checkpoints. Those totals are not a reconstruction of actual lane matchups, swaps, or lane winners.

## Verification

- Real match 134924960: 12 sampled paths, validated map build 6860, item events, exact enemy kill selection, named damage and 68 observed player-minute route windows. Real match 134319322: independent roster, positions and timeline, without reusing the previous match's map identity; a separate incomplete fixture verifies unavailable-data states.
- Final isolated native WinForms suite: **482 checks passed**. The run covered full and compact windows, FHD and QHD monitors, 1280×720, max/restore, Russian and English, 130 page transitions, event selection, comparison preservation, heat and range, and actual cached metadata. Real account names are replaced by test labels in screenshots.
- Final supporting regression: **888 checks passed** (archive, memory, Scout, live intelligence logic, real metadata, review integrity, native/WebView2 profile and Steam menu). No live game or account operation was performed.
- A 15-second replay run used 1,047 ms CPU in the test process and produced 240 map paints; 3 seconds paused produced zero map paints and 15.6 ms process CPU. Working set was 119 MiB. GDI count was 28 before and after 48 route transitions. These are specific local measurements, not gameplay FPS or a proof of absence of all leaks.
- Production executable reports `1.10.0-dev`, PE machine `0x8664`, with the same reader SHA-256 as 1.9.1. See the local checksum list in the package.

## Visual evidence

`G:/OwerLock/artifacts/ui-1.10-checks/before-after.png` compares actual pre/post native captures. Full-size screenshots in `native/` include `13-replay-qhd.png`, `13f-replay-heat-qhd.png`, `13c-replay-1280.png`, `07b-player-analytics-fhd.png`, `08-mvp-fhd.png`, `09b-lane-economy-fhd.png`, `10b-graphs-selection-fhd.png` and `13e-replay-second-match-ru.png`. The visual references were Statlocker, Deadlock Labs Replay and DeadLyze; the application continues to use its own layouts and existing resources.

## Remaining validation

- Real gameplay FPS, 1% Low, frame times and long-running playback beyond the measured interval require separate controlled measurement. No new FPS capture tool, overlay hook, or game polling was installed in this stage; currently available process CPU and working-set diagnostics are not substitutes for frame-time data.
- Physical mixed-DPI testing beyond the existing monitor/layout checks, broader historical map build coverage, complete inventory semantics and verified dynamic lane assignments remain open. The current data does not confirm all events or exact ability art across historical patches.
