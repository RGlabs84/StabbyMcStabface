# StabbyMcStabface: design

What version 0.1.0 promises, as checkable claims. Written from the code against Valheim 1.0.31.

Claim IDs are stable: a removed claim is struck out with a date, not renumbered.

Words used here: **main hand** is the right hand, **off hand** is the left. A **pair** is two melee weapons, one in each hand.

## 1. What Stabby handles

- **D1.1** A melee weapon is a one-handed or two-handed item with a swinging or area primary attack and one of these weapon
  skills: swords, axes, clubs, polearms, spears (one-handed only), knives (one-handed only), pickaxes. Modded weapons are
  sorted by the same rule.
- **D1.2** These are never treated as melee weapons: thrown and consumed items, bows, crossbows, anything with a projectile
  primary attack, fists, paired weapons (a dual-axe pose or an attack animation starting with `dual`: the Berzerkr axes,
  Skoll and Hati), and the butcher knife (it only hurts tamed animals).
- **D1.3** Items named in `Excluded Items` (default: the chitin harpoon and the five vanilla pickaxes) take no part in dual
  wielding, grip changes or the off hand.
- **D1.4** A throwable is a one-handed item whose primary attack consumes it (bombs, snowballs) and is not excluded.
- **D1.5** Stabby changes the local player only (the back-attach looks of section 8 run for every player seen). Monsters are
  unchanged.

## 2. Which hand an item goes into

- **D2.1** With a melee weapon in the main hand and no shield or torch in the off hand, equipping a second melee weapon puts
  it in the off hand, for 1H+1H, 1H+2H and 2H+2H pairs. It replaces whatever was in the off hand, never the main hand.
- **D2.2** With `Dual Wield` off, or with a two-handed weapon in the pair while `Dual Wield Two Handed` is off, the game
  equips as in vanilla.
- **D2.3** With a shield or torch in the off hand, equipping a weapon replaces the main-hand weapon and keeps the shield or
  torch. A two-handed weapon keeps them only if that weapon is already set to the one-hand grip; otherwise vanilla applies.
- **D2.4** A shield or torch goes beside a two-handed weapon in the main hand only if that weapon is set to the one-hand grip
  or something is already in the off hand. Otherwise vanilla applies and the two-handed weapon is put away.
- **D2.5** A shield or torch replaces an off-hand weapon or bomb and leaves the main hand alone (a two-handed main weapon
  needs `Two Handed In One Hand`; with it off, both are put away as in vanilla).
- **D2.6** A throwable equipped while a melee weapon is in the main hand, with no shield or torch, goes into the off hand. A
  two-handed main weapon then fights one-handed (needs `Two Handed In One Hand`). Otherwise it equips as in vanilla.
  The off-hand throwable needs `Dual Wield`.
- **D2.7** With a throwable in the main hand and an empty off hand, equipping a melee weapon puts the weapon in the main hand
  and moves the throwable to the off hand (needs `Dual Wield`).
- **D2.8** When the main hand is emptied (not merely stowed), an off-hand weapon or throwable moves into it.
- **D2.9** Which hand each item was in is kept (`stabby.hand` on the item): both hands come back after a relog and after
  stowing and drawing the hand items.
- **D2.10** The game's own refusals still apply: broken item, swimming, mid-attack or mid-dodge, missing DLC.
- **D2.11** If another mod's patch has already taken over an equip, Stabby leaves that item alone.
- **D2.12** A character coming from DualWielder, whose save records no hand, keeps both equipped items, whichever of them
  loads first.

## 3. Pairs and combos

- **D3.1** A pair uses a vanilla paired weapon's moves: Skoll and Hati (`KnifeSkollAndHati`) if both weapons are knives,
  otherwise the Berzerkr axes (`AxeBerzerkr`), a knife beside another weapon included. Animation, hit timing, reach and arc come from
  that donor. Damage, multipliers, effects and on-hit extras come from the weapon making the hit.
- **D3.2** Hits 2 and 4 of the primary combo are made with the off-hand weapon: its damage, skill, durability, effects and
  attack stamina. A weapon-pair combo has 4 hits, so the off hand takes two of them, the finisher included. A knife-pair
  combo has 3 hits, so only hit 2 is the off hand's.
- **D3.3** A broken off-hand weapon (durability 0) does not take a hit; the main weapon does.
- **D3.4** The secondary attack is the donor's secondary, made with the main-hand weapon. A spear in a pair cannot be thrown.
- **D3.5** A move that consumes its weapon or fires a projectile is never moved to the off hand.
- **D3.6** If another mod has put a different attack animation on the main weapon for a swing, Stabby leaves that swing as it
  is: no borrowed move, no hand change, no balance multiplier.
- **D3.7** Idle and movement pose follow the pair's donor.
- **D3.8** Blocking and parrying use the main-hand weapon, not the off-hand weapon or throwable.
- **D3.9** The game counts both held items for equipment modifiers, so two weapons' movement penalties add up.

## 4. Grips

- **D4.1** The `Grip Toggle` key (default **I**) switches the main-hand weapon between one-hand and two-hand grip.
- **D4.2** Going to two hands puts the off-hand item (weapon, shield, torch or throwable) back into the inventory.
- **D4.3** A grip the weapon or the server does not allow is refused with a centre message ("That can't be held in one hand"
  or "That can't be held in two hands"). A change shows "One-handed grip" or "Two-handed grip" at the top left.
  Since 0.1.2 these four messages follow the game language (9L: English + 9 built in, overrides in
  `BepInEx/config/StabbyMcStabface/Translations/`); a language that lacks a word shows the English.
- **D4.4** Knives cannot be held two-handed. Pickaxes (if removed from the excluded list) have no other grip.
- **D4.5** A grip that differs from the weapon's vanilla one is stored on the item (`stabby.grip`) and travels with it in the
  character save.
- **D4.6** While anything is in the off hand the main weapon counts as one-handed; the stored choice applies again when the
  off hand is empty.
- **D4.7** A grip other than vanilla borrows its moves from this table. The pose follows the primary donor, except beside a
  shield or torch, where the game's own pose stays.

| Weapon and grip | Primary from | Secondary from |
|---|---|---|
| Greatsword in one hand | iron sword | iron sword |
| Battleaxe in one hand | iron axe | iron axe |
| Sledge in one hand | iron mace | iron mace |
| Atgeir in one hand | bronze spear | iron sword |
| Sword in two hands | Krom | Krom |
| Axe in two hands | battleaxe | battleaxe |
| Mace or club in two hands | iron sledge | the weapon's own (the sledge has none) |
| Spear in two hands | iron atgeir | iron atgeir (the spear cannot be thrown) |

- **D4.8** A mace or club held in two hands keeps its own secondary attack (a club has none), because the sledge has none.
- **D4.9** A borrowed swing costs the weapon's own attack stamina for that button, times the balance multiplier. Where the
  weapon has no swinging attack for that button (a spear's throw, a sledge's missing secondary), the donor's cost is used.
- **D4.10** A borrowed swing keeps the weapon's own damage, force and stagger multipliers for that button, so each percentage
  in section 6 is a percentage of what the weapon itself does. Where the weapon has no swinging attack for that button, the
  donor's multipliers are used.
- **D4.11** While only the main weapon is stowed (what eating does when the game finds the food's prefab, which in
  testing it did not), an off-hand weapon or throwable does not attack.

## 5. Throwables in the off hand

- **D5.1** With a melee weapon in the main hand and a throwable in the off hand, the secondary attack button throws it, with
  the throwable's own attack and the vanilla throw animation.
- **D5.2** Only the throwable is used up. The main-hand weapon stays in the inventory and in the hand.
- **D5.3** While a throwable is in the off hand, the main weapon's own secondary attack is not available. Its primary attack
  is unaffected by the throwable (a two-handed weapon still uses its one-hand moves).
- **D5.4** A throwable never takes a hit in a combo.
- **D5.5** A throwable in the main hand behaves as in vanilla.

## 6. Balance

Defaults from `StabbyConfig.cs`. Every value is the server's, 0.1 to 5, where 1.0 changes nothing.

| How you fight | Damage | Attack stamina | Stagger | Settings |
|---|---|---|---|---|
| Two-handed weapon in one hand | 70% | 130% | 100% | `Two Handed In One Hand Damage`, `... Stamina` |
| One-handed weapon in two hands | 140% | 100% | 120% | `One Handed In Two Hands Damage`, `... Stagger` |
| Pair of two two-handed weapons, each | 70% | 150% | 100% | `Dual Two Handed Damage`, `... Stamina` |
| Mixed pair: the two-handed weapon, either hand | 70% | 130% | 100% | `Two Handed In One Hand Damage`, `... Stamina` |
| Mixed pair: the one-handed weapon in the main hand | 100% | 100% | 100% | none |
| Mixed pair: the one-handed weapon in the off hand | 80% | 100% | 100% | `Off Hand Damage` |
| Pair of one-handed weapons: main hand | 100% | 100% | 100% | none |
| Pair of one-handed weapons: off hand | 80% | 100% | 100% | `Off Hand Damage` |

- **D6.1** Each hit does the damage in this table, relative to the weapon making it and the move it borrows.
- **D6.2** A pair's secondary attack takes the main-hand weapon's row.
- **D6.3** `Two Handed In One Hand` and `One Handed In Two Hands` govern the grips. Pairs are governed by `Dual Wield` and
  `Dual Wield Two Handed`, not by the grip toggles.

## 7. Keys

- **D7.1** `Grip Toggle` (default **I**) and `Swap Hands` (default **Left Alt**) are each player's own, never synced. `None`
  turns a key off.
- **D7.2** `Swap Hands` exchanges the two weapons of a pair. It does nothing with a shield, torch or throwable in the off hand.
- **D7.3** Neither key works while dead, mid-attack, mid-dodge, with a build tool out, or while the game is not taking player
  input (chat, console, menus).

## 8. Looks

- **D8.1** A stowed off-hand weapon or throwable gets its own back position (offset towards the left shoulder and crossed),
  for the melee, two-handed, atgeir and tool (knives, bombs) back slots, so two stowed weapons do not sit inside each other. A stowed off-hand knife or bomb hangs on the other hip.
- **D8.2** Other players see the off-hand item, the pose and the attack animations.
- **D8.3** An off-hand weapon cuts the swing trail as the main-hand weapon does, for every player who sees it.
- **D8.4** A spear held in two hands (atgeir pose) and an atgeir held in one hand (alone, with a bomb, beside a shield or
  torch) are turned end for end in the hand, so the point leads the borrowed swings, for every player who sees them. A
  spear in one hand and an atgeir in two hands sit as in vanilla, and so does either one in a pair.

## 9. Use while building

- **D9.1** With a build tool out and `Use While Building` on, looking at something usable (door, chest and the like) and
  pressing Use works. No on-screen prompt is shown.
- **D9.2** Hotbar keys and the radial menu never act on what is looked at while a build tool is out: an item stand cannot
  take a weapon that way. With the build menu itself open, Use does not interact.
- **D9.3** Keyboard and mouse only. With a gamepad active it stays vanilla.

## 10. Reload and draw times

- **D10.1** With `Crossbow Reload Enabled`, reload time is multiplied by `Crossbow Reload Time` (default 0.5) for every
  crossbow (Crossbows skill). The grappling hook and the lightning staff also reload; they are not changed.
- **D10.2** With `Bow Draw Enabled`, draw time is multiplied by `Bow Draw Time` (default 0.5) for bows (Bows skill).
  The fishing rod's cast is not changed.
- **D10.3** Weapon skill still shortens both, as in vanilla.
- **D10.4** On a machine with BowsBeforeHoes (`Azumatt.BowsBeforeHoes`), the draw part is off whatever the setting says, and
  one log line says so the first time a bow is drawn. The reload part stays on.

## 11. Server authority

- **D11.1** Every setting except the two keys is synced from the server with ServerSync (compiled in): 18 synced, 2 local.
- **D11.2** With `Lock Configuration` on (default), only the server and admins can change synced settings. An admin's change
  in game goes to the server and on to every player.
- **D11.3** The mod is required on both ends at the same version. A client without it, or with another version, is
  disconnected by the server.
- **D11.4** A client with it that joins a server without it is logged out with "StabbyMcStabface is not installed on the
  server."
- **D11.5** In single player and on a hosted world, the local config file is the source of truth.
- **D11.6** An edit to the source-of-truth config file is read again within about a second and reaches connected players.
- **D11.7** When a rule about what may be held changes (`Dual Wield`, `Dual Wield Two Handed`, the two grip toggles,
  `Excluded Items`), held items are checked again after any attack in progress: an off-hand item no longer allowed goes back
  to the inventory, and a grip no longer allowed is ignored.
- **D11.8** Stabby adds no network messages of its own besides ServerSync's. Damage travels in vanilla hit data.

## 12. Living with other mods

- **D12.1** If RustyMods DualWielder (`RustyMods.DualWielder`) is loaded, Stabby applies no game patches and logs one
  warning. Its version check and config sync stay on.
- **D12.2** The package depends only on BepInExPack for Valheim.

## Not in v1

- Dual wielding bows, crossbows or staffs (only reload and draw times change).
- Dual wielding or regripping paired weapons and fists.
- A two-hand grip for knives.
- Custom animations.
- Gamepad use while building.
