# Visual overhaul 1.7.0-dev

The desktop shell now has an application mark, live connection status, quick player search and a Steam control in the top bar. General and Appearance have distinct scene and settings areas on wide windows. Scout and the archive use translucent cards and a compact density option. Background selection, darkness, blur, panel opacity, profile scale and decorative motion are persisted in the existing settings. Appearance has a preview and a low-effects preset. The overlay keeps its existing renderer.

The first WebView2 workspace covers Overview, Heroes, Playstyle, Matchups, Laning and Match History. Scout, search, the account dashboard and Match Review open this same profile. The main shell, archive lists, Scout roster, Match Review and settings use the native layer. Native rendering also provides a profile if the runtime is unavailable or the native profile option is selected.

## Design and art

- Statlocker shows how to organize hero and match analyses around short summaries followed by drill-downs. The new profile uses its own six-route structure, colors and chart components. [Features](https://statlocker.gg/features) · [Matchups](https://statlocker.gg/heroes/matchups) · [Match grades example](https://statlocker.gg/images/companion/match-grades.png)
- Deadlock Labs informed the use of hero composition and rank near the player identity. Leetify, Mobalytics and OP.GG informed the placement of time ranges, comparison windows and match history. [Deadlock Labs](https://deadlocklabs.gg/) · [Leetify](https://leetify.com/) · [Mobalytics](https://mobalytics.gg/deadlock) · [OP.GG](https://op.gg/)
- The city scene comes from the project's existing Deadlock Graphical Library selection. The stored background and map image currently contain the same city scene. The hero card and small game portraits come from the existing Deadlock API asset catalog. Local capture evidence uses this artwork with the original credit. The downloadable asset filter continues to enforce the source register. [Credits](CREDITS.md) · [Asset source register](../assets/resource-register.json)
- The local 1.7.0-dev folder uses the two existing city image copies from this workspace. The release packaging command excludes those files. Users can choose an existing authorized art folder from the Overlay settings on a separate machine.

## Rendering and packaging

- The local HTML, CSS and JavaScript use a C# projection of the active Scout profile. Selecting another profile invalidates its generation. The host accepts only bounded, allowlisted commands from the exact local document and checks that target matches and heroes are in the active selection. Local resources come from explicit paths. There is no native object bridge, script injection, external navigation, popup, download or browser permission grant.
- WebView2 starts when a profile is opened and keeps its data directory separate from browser profiles. The HUD and Companion Reader run independently. Native scene blur is cached and the web page applies blur to one image layer. Profile updates reuse unchanged visual regions.
- The portable assembly includes the x64 loader, SDK assemblies and Microsoft notices. The Evergreen runtime is supplied by Windows or installed separately if needed. The native profile is available without it. Use the WebView2Sdk parameter in the build and package scripts with the path to the expanded, verified SDK. The local build used Microsoft-signed NuGet SDK 1.0.4314.35. [Evergreen installation](https://developer.microsoft.com/en-us/microsoft-edge/webview2/) · [WebView2 security guidance](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security)

## Local verification

The prior 1.6 reference is under `G:/OwerLock/artifacts/ui-1.6-checks/evidence-395e2772/ui` and includes synthetic profile data alongside the real match review. The 1.7 captures are under `G:/OwerLock/artifacts/ui-1.7-checks/evidence`. Start with `main.png`, `overview.png`, `heroes.png`, `matchups-global.png` and `laning.png`. The directory also contains Scout, Search, My Profile, history, Match Review, Appearance and Steam Menu. The six HTML views use real public match and profile data. The profile label and roster names were anonymized for the captures.

The HTML captures came from a headless browser with a generated snapshot from the real C# data projection. A separate hidden Windows control ran the actual WebView2 bridge, loaded a real snapshot, and rejected external navigation. The desktop captures use the production controls rendered to offscreen bitmaps. Verification covered five web viewports and the prior native DPI matrix. Physical displays and gameplay performance remain live checks.
