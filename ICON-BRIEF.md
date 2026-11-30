# StabbyMcStabface: store icon brief

**What it is:** a Valheim mod about holding weapons your own way: a melee weapon in each hand, two-handers in one hand,
one-handers in two, bombs in the off hand. The tone is cheerful menace: the name is a joke, the weapons are not.

**What we need:** one icon, for the Hexium and Thunderstore pages and mod managers.

## Format

- PNG, **256 × 256 px**, 32-bit RGBA. The stores refuse any other size.
- It must still read at **64 × 64 px**, the size in a mod manager's list: one bold silhouette, no fine detail.
- No text, no logo, no frame.
- Transparent or a plain dark background; it must read on both light and dark pages.

## Idea

- **The one thing to say:** a weapon in each hand.
- A grinning Viking face with two blades crossed behind it, or two fists each holding a different weapon (a short blade and
  an axe) crossed in front.
- Two clearly **different** weapons would tell the story better than a matching pair: matching pairs already exist in the game.

## Style

- Hand-painted, earthy Norse palette, soft painted shading, a thin dark outline.
- Burnt orange (`a04a12`) is the page's banner colour. If the approved icon has another signature colour, change the
  colour on the name and chapter banners in `README.src.md` to match it.
- Original art. Do not trace or copy the game's icons or another mod's.

## Approval and delivery

1. The owner sees the art and approves it. Nothing goes into the package before that.
2. The approved file is saved as `HexiumDist/icon.png`.
3. `python3 fold-package.py` checks that it is there and 256 × 256.

**Approved 30 November:** the owner confirmed the root `icon.png` (a grinning, bearded Viking over two crossed blades) as
the icon to ship. `HexiumDist/icon.png` is a copy of it.
