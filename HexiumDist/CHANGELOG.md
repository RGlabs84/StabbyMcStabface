# Changelog

## 0.1.2

Built against Valheim 1.0.32 (network version 42). Update the server and every player together, as always.

### Added
- **Your game language.** The grip messages ("One-handed grip", "Two-handed grip") and the refusals ("That can't be held
  in one hand / in two hands") now show in the language the game is set to. Built in: English, German, French, Spanish,
  Portuguese (Brazil), Russian, Polish, Chinese (Simplified), Korean and Japanese. **The nine non-English languages are
  machine translations** until native speakers correct them; anything missing shows in English.
- **Fix a word or add a language** without an update: put a `.json` file in
  `BepInEx/config/StabbyMcStabface/Translations/<Language>/`. The current English is kept there as `TEMPLATE-English.json`.
  A broken file is skipped with a warning.

### Unchanged
- Setting names and descriptions stay in English (they are the config file's keys). Nothing new travels between players.

## 0.1.1

Built against Valheim 1.0.32 (network version 42). Update the server and every player together, as always.

### Fixed
- **A spear held in two hands swung butt first.** It is now turned in the hand so the point leads, with both hands on the
  shaft and the head out in front, as on an atgeir.
- **An atgeir held in one hand swung butt first** (alone, with a bomb, beside a shield or a torch). It is now turned so
  the blade leads.
- Other players see the turned weapon too. A spear in one hand, an atgeir in two hands, and either one in a pair look as
  in vanilla.
- Only the look changed: where a swing hits was already decided by the attack, not by the model.

## 0.1.0

First release. Built against Valheim 1.0.31 (network version 42) and BepInExPack for Valheim 5.4.2360.

**Install on the server and on every client, at the same version.** A client with it cannot join a server without it.
**Remove RustyMods DualWielder:** while it is installed, StabbyMcStabface stands down.

### Added
- **Dual wield any two melee weapons**, one-handed or two-handed. Hits 2 and 4 of the combo use the off-hand weapon's
  damage, skill, durability and attack stamina. Pairs move like the Berzerkr axes, or like Skoll and Hati if both weapons
  are knives (a 3-hit combo, so only hit 2 is the off hand's). The secondary attack uses the main-hand weapon.
- **Grip key** (`Grip Toggle`, default I): a two-handed weapon in one hand, or a sword, axe, mace, club or spear in two.
  Moves are borrowed from vanilla weapons. The grip is saved with the item.
- **Swap hands** (`Swap Hands`, default Left Alt). An emptied main hand takes the off-hand weapon.
- **Bombs and other throwables in the off hand**, thrown with the secondary attack button. Only the thrown item is used up.
- Both stowed weapons stay in sight, and an off-hand weapon leaves its own swing trail.
- **Coming from DualWielder:** a character keeps both of the items it had equipped.
- **Use doors, chests and the like with a build tool out** (keyboard and mouse).
- **Faster reload and bow draw**: time multipliers, 0.5 by default. Reload covers crossbows only, draw covers bows only. The draw part switches off beside BowsBeforeHoes.
- **Balance settings** for each way of fighting. Defaults: two-handed in one hand 70% damage and 130% stamina; one-handed
  in two hands 140% damage and 120% stagger; two two-handed weapons 70% damage and 150% stamina each; a one-handed
  off-hand weapon 80% damage.
- **Server authority** (ServerSync, compiled in): every setting but the two keys follows the server, locked to admins.

### Known limits
- Bows, crossbows and staffs are not dual wielded.
- Paired weapons (Berzerkr axes, Skoll and Hati) and fists are left as vanilla.
- Knives cannot be held two-handed.
- A club held in two hands has no secondary attack. A mace keeps its own.
- A spear in a pair or in two hands cannot be thrown.
- While a bomb is in the off hand, the weapon's own secondary attack is not available.
- Use while building does not work on a gamepad.
