# UI architecture and validation for 1.6

## Rendering

The existing .NET Framework shell, Scout services, account cache, Match Archive, Player Memory and game overlay remain the integration points. Main archive surfaces use one double-buffered card control with viewport-only painting, a binary row lookup, keyboard navigation and the shared dark scroll rail. Profile and Scout use the existing drawing path, with shared typography, hero banners, visual metric cards, portraits, tooltips and segmented tabs. Match Review keeps the original calculation and uses the dark rail for dashboard navigation. Settings categories preserve existing settings storage and separate account data and diagnostics from match controls.

WebView2 for .NET Framework was considered. Evergreen requires a runtime on the host, with installation on systems that lack it. Fixed Version requires a second runtime in the portable distribution and a separate security-update lifecycle. For this milestone the original executable remains sufficient for startup, rendering and offscreen verification on the supported system. This avoids a browser process and a JavaScript privilege bridge. Native smooth settings scroll respects the Windows animation preference. [WebView2 Runtime choices](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/evergreen-vs-fixed-version)

## Hero identity and Playstyle

The asset catalog records explicit numeric ID, public name, class name, portrait and card art. Stable IDs remain distinct from roster slots and array order. History, archived metadata and local observations retain their source context. Unrecognized IDs receive a placeholder. Official card art is shown at a suitable aspect ratio and cached separately from the portable package. The Valve sign-in image is the asset documented for OpenID actions.

`HeroPreference` separates most-played heroes and ties from MAIN. MAIN requires a unique hero with at least 10 of the latest 20 identified normal games, or at least half the available history with 20 identified games. A recent 10/10 tie without a longer distinguishing sample leaves MAIN unassigned. Scout applies the badge only to the hero currently selected. The profile labels whether the visible stats cover the latest 20, the latest 30 or a narrower filter.

Playstyle uses combat damage per minute, net worth per minute, objective damage per minute, allied healing per minute, deaths per ten minutes, and exact recorded economy at 10:00 where available. The range bar shows where that player's average lies inside their recorded range. Different units never share an axis. The scope can be one hero or all heroes and can select Ranked or Unranked. Small samples are called preliminary. Hero, rank, mode and patch matched cohorts are required for comparative strengths and weaknesses. No such cohorts were added here.

### Real fixture examples

Ranked match `134924960`, measured against the recorded duration. Each row is one player-match.

| Hero | Hero damage/min | Net worth/min | Objective damage/min | Ally healing/min | Deaths/10 min |
| --- | ---: | ---: | ---: | ---: | ---: |
| Graves | 943.8 | 1,090.0 | 133.2 | 0 | 1.3 |
| Nurse Harrow | 792.4 | 1,064.3 | 78.5 | 293.1 | 0.5 |
| Shiv | 902.5 | 1,060.4 | 114.5 | 0 | 0.8 |

## Before and after

| 1.5 | 1.6 |
| --- | --- |
| Archive and personal profile used native tabular lists. | Match cards show the hero and result first, with short metadata and direct drilldown. |
| Search used a row grid plus a separate selection toolbar. | Player cards distinguish name, account, activity and rank, with row actions and activity/rank ordering. |
| Player profile began with a large header and stacked buttons above the main totals. | A compact banner and segmented routes expose the seven core metrics, recent matches and hero context immediately. |
| Scout controls were a single settings form. | Dedicated Scout, Player Tags, Party Detection, Privacy & Data and Performance sections use the shared controls. |

Local snapshots are in `G:/OwerLock/artifacts/ui-1.6-checks/evidence-395e2772/ui`. The 1.5 comparison images are under `G:/OwerLock/artifacts/match-archive-1.5-checks/validation-625f3b30`. Player search and personal dashboard snapshots use controlled fixture identities and history. The Russian Playstyle and Match Review snapshots use stored Ranked metadata.

## Verification and limits

The release-shaped package is under `G:/OwerLock/artifacts/DeadlockHelper-1.6.0-dev`. Automated validation uses local records, simulated scaling, real artwork references and screenshots rendered without visible windows. The archived Ranked fixture covers both teams and all twelve portraits. Tests cover 1280×720, 1920×1080 and 2560×1440 with simulated 100%, 125%, 150% and 200% DPI, long names, missing pictures, offline history, clearing and opening views, hero swaps, note persistence and stale search responses.

The seven regression suites passed 478 checks. Archive and Windows account tests passed 63 checks. The new Hero ID, MAIN, Playstyle and offscreen suite passed 86 checks. Eight separate server scenarios passed.

Physical monitor scaling, live mouse behavior and frame-time still need an interactive check. Full Steam confirmation requires HTTPS deployment. Standalone Windows dialogs can still use native system styling. Hero metadata and locally available art determine coverage for historical and newer IDs.
