# Decisions — 테트리니아 심층전투 배경 (두루마리)

- **Deliverable:** still, one PNG 640×360 (게임 기준 해상도, 1080p에서 3배). out/battle_bg.png.
- **Budget:** 45 min.
- **Frame:** 640×360, locked side view. Smallest thing that must read: brazier flame ~20×14 px.
- **Input:** words only ("두루마리가 펼쳐진 어두운 전투 배경") + CLAUDE.md battle UI: scroll unrolled along the bottom, field above, allies left, enemies right.
- **Planes:** sky (night, L 16–30, moon is the lightest sky px) · far ridge (L 23–35, haze .55) · mid ruins wall in courses (L 26–40) · near broken columns L/R (L 29–49) · play: stone floor + braziers · front of play: the scroll (lightest light: parchment L ~75, darkest dark: knobs/roll shade).
- **Shapes:** sky, moon, ridge outline, ruins outline, 2 columns (different heights), rubble heap centre, ground [0,.62,1,.38], 2 braziers + stands at x .185/.815, scroll [.07,.745,.86,.215], 2 rolls + 4 knobs.
- **Forms:** ridge/ruins relief; columns round cylinder; ground plane pitch 62 to horizon; scroll gently bowed (round cylinderX), rolls cylinder, knobs cylinderX.
- **Materials:** stone courses / tiles; parchment grain; wood knobs.
- **Light:** key = cool moon from upper right (az 65, el 40, #a8b8e8, .7); fill .26/.34 (dark); two warm brazier lamps (#ff9a48) landing on floor, columns and scroll; a soft warm front glow on the scroll so the UI area reads.
- **Motion:** none: still.
- **Palette:** night indigo, stone violet-grey, warm ember, parchment, wood; ≤ 256; accent = fire, two places only.
- **Anchor:** none
- **Regions to check:** scroll (parchment, lit, warm), rollL (round), ground (tiles to horizon), ruins (courses), ridge (two values), colL (round).
- **Out of scope:** sockets/tiles/portrait (game draws them), figures, animation.
