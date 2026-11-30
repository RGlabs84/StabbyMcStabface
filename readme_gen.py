"""Generated blocks for README.src.md (called by libs-Tools/readme-forge/forge_readme.py).

The Ledger and the settings tables are read from StabbyConfig.cs, and the borrowed moves from Donors.cs, so the store page
always shows what the DLL ships with. Anything this file cannot read, or does not know a name for, stops the forge.

NOT read from the code: which setting applies to which way of fighting (Patches/AttackPatch.cs, Swing.Balance). If that
method changes, change LEDGER below.
"""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))

# What each rune seals on this page (the rune legend's last column).
RUNE_SEALS = {
    "ᛏ": "the name: a blade for the war god",
    "ᛞ": "what is new",
    "ᚾ": "what you need to know first",
    "ᚺ": "two weapons, a storm of blows",
    "ᚢ": "the grip",
    "ᚲ": "bombs in the off hand",
    "ᛒ": "using things while building",
    "ᛊ": "reload and draw",
    "ᛉ": "the server's authority",
    "ᛃ": "the ledger of numbers",
    "ᚠ": "the toolbox",
    "ᚷ": "multiplayer",
    "ᛗ": "other mods",
    "ᛚ": "the settings",
    "ᛟ": "the credits",
}


def _read(name):
    with open(os.path.join(HERE, name), encoding="utf-8-sig") as fh:
        return fh.read()


def _literal(text):
    """A C# default value as the page shows it."""
    text = text.strip()
    if text in ("true", "false"):
        return "on" if text == "true" else "off"
    if text.startswith('"'):
        return text.strip('"').replace(",", ", ")
    if text.startswith("KeyCode."):
        return text.split(".", 1)[1]
    if re.fullmatch(r"\d+(\.\d+)?f", text):
        return text[:-1]
    raise SystemExit(f"readme_gen: do not know how to show the default {text!r}")


def _settings():
    """{field name: dict(section, key, default, what, order)} for every ConfigEntry in StabbyConfig.cs."""
    src = _read("StabbyConfig.cs")
    sections = dict(re.findall(r'private const string (\w+) = "(\d\d [^"]*)";', src))
    declared = set(re.findall(r"internal static ConfigEntry<[^>]+> (\w+);", src))
    rng = re.search(r"AcceptableValueRange<float>\(([\d.]+)f, ([\d.]+)f\)", src)
    template = re.search(r'new ConfigDescription\(\$"([^"]*)\{what\}([^"]*)"', src)
    balance = re.search(r"Multiplier\(cfg, (\w+), key, value, what\);", src)
    if not (sections and declared and rng and template and balance):
        raise SystemExit("readme_gen: StabbyConfig.cs no longer has the shape this reads")

    found = {}

    def add(field, section, key, default, what, order):
        if section not in sections:
            raise SystemExit(f"readme_gen: unknown section constant {section!r}")
        found[field] = dict(section=sections[section], key=key, default=default, what=what, order=order)

    for m in re.finditer(r'(\w+) = cfg\.Bind\((\w+),\s*"([^"]+)",\s*("(?:[^"\\]|\\.)*"|[\w.]+),\s*"((?:[^"\\]|\\.)*)"\)', src):
        field, section, key, default, what = m.groups()
        add(field, section, key, _literal(default), re.sub(r"^(SERVER|LOCAL): ", "", what), m.start())
    for m in re.finditer(r'(\w+) = Multiplier\(cfg,\s*(?:(\w+),\s*)?"([^"]+)",\s*([\d.]+f),\s*"([^"]*)"\);', src):
        field, section, key, default, what = m.groups()
        text = re.sub(r"^SERVER: ", "", template.group(1)) + what + template.group(2)
        text += f" ({rng.group(1)} to {rng.group(2)})"
        add(field, section or balance.group(1), key, _literal(default), text, m.start())

    if set(found) != declared:
        raise SystemExit(f"readme_gen: settings not read: {sorted(declared - set(found))}, unknown: {sorted(set(found) - declared)}")
    return found


class _Match:
    def __init__(self, kind, arg):
        self._g = (kind, arg)

    def group(self, i):
        return self._g[i - 1]


def _key(forge, name):
    return forge.token(_Match("key", name))


def _cell(forge, settings, field, higher_is_better):
    """A percentage with its gauge: green squares are in the player's favour, orange against."""
    if field is None:
        return "⬜ 100%"
    value = float(settings[field]["default"])
    delta = round((value - 1.0) * 100)
    favour = delta if higher_is_better else -delta
    return f"{forge.token(_Match('gauge', str(favour)))} **{round(value * 100)}%**"


# (way of fighting, damage setting, stamina setting, stagger setting)
LEDGER = [
    ("**Two-handed weapon in one hand**", "TwoInOneDamage", "TwoInOneStamina", None),
    ("**One-handed weapon in two hands**", "OneInTwoDamage", None, "OneInTwoStagger"),
    ("**Two two-handed weapons**, each", "DualTwoHandedDamage", "DualTwoHandedStamina", None),
    ("**Two one-handed weapons**, main hand", None, None, None),
    ("**Two one-handed weapons**, off hand", "OffHandDamage", None, None),
    ("**Mixed pair**, the two-handed one", "TwoInOneDamage", "TwoInOneStamina", None),
    ("**Mixed pair**, one-handed in the main hand", None, None, None),
    ("**Mixed pair**, one-handed in the off hand", "OffHandDamage", None, None),
]


def ledger(forge):
    s = _settings()
    out = ["| How you fight | Damage | Attack stamina | Stagger |", "|---|---|---|---|"]
    for name, damage, stamina, stagger in LEDGER:
        out.append(f"| {name} | {_cell(forge, s, damage, True)} | {_cell(forge, s, stamina, False)} | {_cell(forge, s, stagger, True)} |")
    return "\n".join(out)


def timings(forge):
    s = _settings()
    out = ["| Action | Time it takes | Setting |", "|---|---|---|"]
    for name, field in (("**Crossbow reload**", "CrossbowReloadTime"), ("**Bow draw**", "BowDrawTime")):
        out.append(f"| {name} | {_cell(forge, s, field, False)} | {_key(forge, s[field]['key'])} |")
    return "\n".join(out)


DONOR_NAMES = {
    "SwordIron": "iron sword",
    "AxeIron": "iron axe",
    "MaceIron": "iron mace",
    "SpearBronze": "bronze spear",
    "THSwordKrom": "Krom",
    "Battleaxe": "battleaxe",
    "SledgeIron": "iron sledge",
    "AtgeirIron": "iron atgeir",
    "AxeBerzerkr": "Berzerkr axes",
    "KnifeSkollAndHati": "Skoll and Hati",
}
FAMILY_NAMES = {
    "Greatsword": "Greatsword", "Battleaxe": "Battleaxe", "Sledge": "Sledge", "Atgeir": "Atgeir",
    "Sword": "Sword", "Axe": "Axe", "Mace": "Mace or club", "Spear": "Spear",
}
NO_SECONDARY = {"SledgeIron"}   # game data: these donors have no secondary attack


def _name(table, key):
    if key not in table:
        raise SystemExit(f"readme_gen: no page name for {key!r} (Donors.cs changed?)")
    return table[key]


def moves(forge):
    src = _read("Donors.cs")
    out = ["| You hold | It swings like | Its secondary is |", "|---|---|---|"]
    for table, grip in (("OneHanded", "in one hand"), ("TwoHanded", "in two hands")):
        block = re.search(r"Dictionary<Family, Moves> " + table + r" = new Dictionary<Family, Moves>\s*\{(.*?)\n        \};", src, re.S)
        rows = re.findall(r'Family\.(\w+), new Moves \{ Primary = "(\w+)", Secondary = "(\w+)" \}', block.group(1)) if block else []
        if len(rows) != 4:
            raise SystemExit(f"readme_gen: read {len(rows)} rows of {table} from Donors.cs, expected 4")
        for family, primary, secondary in rows:
            second = "nothing" if secondary in NO_SECONDARY else f"the {_name(DONOR_NAMES, secondary)}'s"
            out.append(f"| **{_name(FAMILY_NAMES, family)}** {grip} | the {_name(DONOR_NAMES, primary)} | {second} |")
    pairs = dict(re.findall(r'private const string (DualWeapons|DualKnives) = "(\w+)";', src))
    if len(pairs) != 2:
        raise SystemExit("readme_gen: the pair donors are not in Donors.cs")
    for key, label in (("DualWeapons", "**A pair** of weapons"), ("DualKnives", "**Two knives**")):
        out.append(f"| {label} | {_name(DONOR_NAMES, pairs[key])} | theirs, struck with your main hand |")
    return "\n".join(out)


def _table(forge, local):
    s = _settings()
    out = ["| Section | Setting | Default | What it does |", "|---|---|---|---|"]
    for e in sorted(s.values(), key=lambda e: (e["section"], e["order"])):
        if e["section"].endswith("(local)") != local:
            continue
        what = e["what"].replace("|", "\\|")
        out.append(f"| {e['section']} | {_key(forge, e['key'])} | {e['default']} | {what} |")
    return "\n".join(out)


def settings_synced(forge):
    return _table(forge, False)


def settings_local(forge):
    return _table(forge, True)
