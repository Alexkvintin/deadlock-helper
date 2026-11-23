# Hero analytics 1.7.0-dev

| View | Evidence |
| --- | --- |
| Overview | Up to 30 recent completed normal-format games. Win rates, average per-match KDA, per-minute economy, hero damage, objectives and healing, and deaths per 10 minutes. Final metadata powers the detailed rates, with a count for each measure. |
| Heroes | Per-hero selection, exact Ranked and Unranked filters, 10/20/30 game windows, a sortable roster, trend charts, time series for recorded economy, damage categories and result history. Missing chart values leave gaps. |
| Recent form | Latest 10 and previous 10 within the selected time-ordered hero and mode scope. Both windows require 10 games. Each measurement also reports its own coverage. |
| Playstyle | Recorded combat, economy, objectives, ally healing, survival, observed ranges and explanatory notes. Positive observations cite repeated recorded values. A peer cohort matched by hero, rank, mode and patch is unavailable. |
| Personal matchups | Verified final 6×6 roster, selected player and hero, exact source match mode and agreement between the recorded winning side and public history. Each distinct enemy hero contributes at most one result per match. |
| Global matchups | Separate Deadlock API aggregate for the selected mode and a rolling 30-day window. Requires at least 100 games per pairing. The date window may include multiple patches. The lookup runs on demand and shares its bounded per-mode cache across profiles. |
| Laning | Recorded opening checkpoints through 10:00 for the selected match. Souls at 0:00, 5:00 or 10:00 require the exact source timestamp. Last hits use the source creep-kill counter. Denies, kills, deaths and total damage to heroes are recorded counters. |

Personal results with 1–4 scored encounters are marked insufficient, 5–9 are preliminary, and ranking starts at 10. For the same opponent hero, multiple presences in one game still count once. Personal results can also span patches, since the input history lacks a dependable patch ID. Both personal and global views describe enemy team presence. The source's lane field is a starting assignment. Actual lane opponents, lane swaps, damage against those opponents and an opponent-relative lane lead remain unavailable. Pre-game hero swaps require separate live validation.

Profile metadata still uses Scout's existing shared cache and cancellation lifecycle. Cache payloads now retain opposing heroes on verified rosters and recorded early checkpoints. Older payloads remain readable. A partial refresh preserves previously confirmed data. The profile requests at most 30 metadata records for its active scope, with existing transport limits and cooldown handling.

On public match 134924960, Graves had six verified opposing heroes and early samples at 3:00, 6:00 and 9:00. There were no exact 5:00 and 10:00 checkpoints. The visual sample used three real Graves match records, including two Ranked matches, with one saved public player history and an independently retrieved global Ranked sample. [Deadlock API documentation](https://api.deadlock-api.com/docs)
