# Match Review hero art — 1.10.1-dev

## Cause and fix

`HeroImages.Get` created a 48×48 bitmap regardless of the input dimensions. Match Review then used that bitmap for the 118px featured MVP, normal cards, Compare and the selected Replay hero. The main Player Stats banner used `local-art/hero-{id}.png` only when already present, otherwise stretching the same tiny icon. Graves happened to have the proper hero-card art; Yamato did not. The original compact icon renderer remains unchanged for the live overlay, map pins, journal and list-sized visuals.

`HeroArtResolver` now selects by stable Hero ID (or an exact, unique canonical name if the ID is absent). For medium/featured visuals it prefers compatible local splash/card artwork, the reviewed public hero-card cache, existing Scout hero art, medium/cropped art, and finally the original icon. Compact rows prefer the original icon and use a card crop only when it is absent. It rejects undersized or invalid artwork, preserves aspect ratio, uses rounded clipping and high-quality bicubic sampling, and centers fallback icons at no more than their original device-pixel size. Featured portraits have top-biased framing and a subtle bottom fade. MVP's featured portrait is now 142×150 logical pixels.

The source is the existing [Deadlock API hero asset catalogue](https://api.deadlock-api.com/v1/assets/heroes), `images.icon_hero_card`, recorded in `assets/sources.json`. Real cards for the tested heroes were 280×380 or 240×320. No AI re-creation or upscaled technical icon is substituted for missing official artwork. Users may import `local-art/hero-{id}-splash.png`, `-medium.png`, or `-crop.png` alongside the previously supported `hero-{id}.png`. These must be legitimate images. The app does not infer ownership or permission to redistribute them.

The shared decoded cache is bounded to 40 entries and 32 MiB of pixel buffers, and is invalidated by asset revisions or when a newly downloaded card is installed. One shared background queue requests each missing known hero at most once per process; no download runs in paint, and the network preference is respected. Cards are validated, written via a temporary file and cached in `art-library/review-art`; windows receive a repaint notification. Runtime artwork is not included in the distributable. The local user cache was seeded with 20 verified public cards (19 tested roster heroes and Paradox), without overwriting existing files or changing settings.

## Screens

Native Match Summary normal cards, Player Stats header and rival cards, MVP featured and mini cards, Compare player cards, selected Replay hero and the detailed recorded-player window use the resolver. Compact table and lane rows use the icon mode. Replay map pins and journal stay small; pin interpolation is explicitly restored after heatmap rendering. The exported HTML and existing WebView2 profile already use `object-fit: cover` for small icons and `contain` for key art; those are not the native Match Review surfaces and were not redesigned.

## Validation

The two saved real matches 134924960 and 134319322 exercised 19 distinct heroes on both teams: Infernus, Seven, Vindicta, Abrams, Wraith, Haze, Calico, Grey Talon, Shiv, Ivy, Yamato, Lash, Mina, Victor, Billy, Graves, Rem, Silver and Nurse Harrow. The actual WinForms control tree was displayed in nonactivating off-screen windows at FHD/QHD-sized layouts and captured natively, avoiding the active game. The original foreground window was unchanged. Detailed-card scale and fallback rendering were tested at 100%, 125%, 150% and 200%; this is simulated DPI, not a change to the physical monitor settings.

- 70 targeted checks passed, including both real rosters, all review views, scale/fallback, canonical-name lookup, online card fetch and cached promotion; the old version supplied 51 baseline checks/captures.
- 25 integrity checks and 42 real-match comparison/sorting/export checks passed. Impact Score, recorded stats, event model and data sources were not changed.
- `G:/OwerLock/artifacts/ui-1.10.1-checks/before-after.png` compares actual 1.10.0-dev and 1.10.1-dev captures. Full-size screenshots are in `before/` and `native/` there, including MVP, individual heroes, Replay, Compare and detailed views. Names are test labels instead of player nicknames.

## Local package and limits

`G:/OwerLock/artifacts/DeadlockHelper-1.10.1-dev` is the Windows x64 production build. 1.10.0-dev remains alongside it. Historical hero artwork may differ from the current game patch. Some catalogue cards are not high-resolution splash art; they still provide substantially more detail than the 48px icon. Missing/unsupported art remains an honest unscaled fallback offline. Live FPS was not measured, and no system or game settings were modified. There is no GitHub release.
