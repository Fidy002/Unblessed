"""Writes the first class and the weapons. Change them in the editor afterwards; this only saved typing."""
H = "Sword_Heavy_Combo"
ACTIONS = "Free Light1 Light2 Light3 Charge Heavy Heavy2 ChargedHeavy GuardCounter JumpAttack DashAttack Skill Jump Fall Dodge Flask Stagger Stunned Down Defiance Ultimate Finisher Cling Climb Draw Loose Bash RollAttack Reload Item".split()
SWINGS = "Side Overhead Thrust Spin Back Cast".split()
MOVES = [
    ("Light1", "Side", .2, .12, .34, 16, 1, 0, 14, "Sword_Regular_A", 0, .15, .2, .305, .8, "Sword_Regular_A_Rec"),
    ("Light2", "Side", .2, .13, .4, 19, 1.2, 0, 14, "Sword_Regular_B", .02, .16, .2, .325, 1, "Sword_Regular_B_Rec"),
    ("Light3", "Overhead", .42, .13, .5, 28, 1.6, 0, 14, "Sword_Regular_C", .03, .45, .6, .73, 1.45, ""),
    ("Heavy", "Side", .12, .18, .5, 34, 1.4, 1, 0, H, .31, .34, .375, .55, .76, ""),
    ("Heavy2", "Side", .58, .21, .62, 38, 1.4, 1, 26, H, .76, .98, 1.08, 1.22, 1.42, ""),
    ("ChargedHeavy", "Overhead", .26, .14, .65, 62, 1.8, 1, 0, H, 2.27, 2.45, 2.53, 2.655, 3.75, ""),
    ("GuardCounter", "Overhead", .24, .14, .45, 46, 1.4, 1, 26, "Sword_Regular_C", .4, .53, .6, .73, 1.45, ""),
    ("JumpAttack", "Overhead", .24, .15, .45, 38, 0, 1, 26, H, 2.27, 2.45, 2.53, 2.655, 3.75, ""),
    # The windup ends with the blade in the belly. It stays there, is turned, and torn out at the end of Active.
    ("Finisher", "Thrust", .72, .75, .85, 120, 0, 1, 0, "Finisher", 0, .45, .72, 1.47, 2.32, ""),
    ("DashAttack", "Side", .2, .14, .42, 26, 3, 0, 18, "Sword_Dash", .08, .22, .275, .39, 1.35, ""),
]
SKILL = ("Skill", "Spin", .32, .24, .5, 48, 4.5, 1, 28, H, 1.42, 1.64, 1.74, 1.94, 2.12, "")
DEFIANCE = ("Defiance", "Spin", .3, .2, .45, 40, 0, 1, 0, H, 0, .3, .375, .555, .76, "", 4)
ULTIMATE = ("Ultimate", "Overhead", .7, .16, .8, 150, 0, 1, 0, H, 1.95, 2.4, 2.53, 2.655, 3.75, "", 6.5)
A, B, C = "Sword_Regular_A", "Sword_Regular_B", "Sword_Regular_C"
NONE = ("", 0, 0, 0, 0, 0, "")
# title, model, what else is true of it, its moves, those in which nobody stops him, and which of them shoot: arrows, fan, free, pierces
WEAPONS = {
    # Slow, for both hands. It cuts nothing: it beats whoever it meets off his feet. Fully drawn back, and from the air, it shakes the ground.
    "Club": ("Club", dict(Hands=2, Tip=1.12, Thickness=.13, Heel=.45, GuardBoth=1.25, Jolt=1.9, Blunt=True, StandOff=1.05, Pitch=.8, ChargeFrom=1.95, ChargeTo=2.4), [
        ("Light1", "Overhead", .5, .15, .6, 27, 1.1, 0, 19, "Sword_Attack", 0, .31, .36, .5, 1.15, ""),
        ("Light2", "Side", .46, .19, .55, 29, 1.2, 0, 19, H, .02, .32, .375, .555, .76, ""),
        ("Light3", "Overhead", .64, .15, .8, 42, 1.5, 1, 24, H, 1.95, 2.4, 2.53, 2.655, 3.6, ""),
        ("Heavy", "Overhead", .22, .15, .75, 48, 1.2, 1, 0, H, 2.36, 2.43, 2.53, 2.655, 3.6, ""),
        ("Heavy2", "Spin", .62, .24, .7, 46, 1.8, 1, 32, H, 1.42, 1.64, 1.74, 1.94, 2.12, ""),
        ("ChargedHeavy", "Overhead", .26, .14, .95, 84, 1.6, 1, 0, H, 2.4, 2.45, 2.53, 2.655, 3.75, "", 3.6),
        ("GuardCounter", "Side", .34, .18, .6, 50, 1.3, 1, 30, H, .05, .33, .375, .555, .76, ""),
        ("JumpAttack", "Overhead", .3, .15, .75, 50, 0, 1, 32, H, 2.27, 2.45, 2.53, 2.655, 3.75, "", 2.6),
        ("DashAttack", "Side", .32, .16, .6, 36, 2.6, 1, 25, "Sword_Dash", .08, .22, .275, .39, 1.35, ""),
        ("RollAttack", "Back", .3, .16, .5, 24, 1.3, 0, 18, B, .02, .16, .2, .325, 1, B + "_Rec"),
    ], "Light3 Heavy Heavy2 ChargedHeavy JumpAttack DashAttack GuardCounter", {}, None),
    # A spiked ball on a chain. It comes a little later than the hand, reaches further, and tears wounds that bleed whatever is on it.
    "Morningstar": ("Morning star", dict(Hands=1, Tip=1.174, Thickness=.15, GuardBoth=1.6, Jolt=1.25, Bleed=.55, Blunt=True, StandOff=1.1, Pitch=.92,
                                         Eye=(.0009, 0, .426), Chain=.4, Drop=.2182, Radius=.1605), [
        ("Light1", "Side", .3, .2, .34, 18, 1, 0, 15, A, 0, .15, .2, .33, .8, A + "_Rec"),
        ("Light2", "Back", .27, .2, .36, 20, 1.1, 0, 15, B, .02, .16, .2, .35, 1, B + "_Rec"),
        ("Light3", "Spin", .46, .3, .5, 30, 1.6, 0, 18, H, 1.42, 1.64, 1.74, 1.96, 2.12, ""),
        ("Heavy", "Side", .2, .25, .55, 36, 1.5, 1, 0, H, .31, .34, .375, .57, .76, ""),
        ("Heavy2", "Side", .6, .27, .62, 40, 1.5, 1, 28, H, .76, .98, 1.08, 1.25, 1.42, ""),
        ("ChargedHeavy", "Overhead", .3, .2, .75, 70, 1.8, 1, 0, H, 2.3, 2.45, 2.53, 2.67, 3.75, ""),
        ("GuardCounter", "Overhead", .28, .19, .48, 44, 1.4, 1, 26, C, .4, .53, .6, .74, 1.45, ""),
        ("JumpAttack", "Overhead", .26, .2, .5, 42, 0, 1, 27, H, 2.27, 2.45, 2.53, 2.67, 3.75, ""),
        ("DashAttack", "Side", .24, .2, .45, 28, 2.8, 0, 19, "Sword_Dash", .08, .22, .275, .41, 1.35, ""),
        ("RollAttack", "Back", .22, .2, .4, 19, 1.4, 0, 15, B, .05, .16, .2, .35, 1, B + "_Rec"),
        ("Skill", "Spin", .4, .32, .55, 54, 4, 1, 30, H, 1.42, 1.64, 1.74, 1.96, 2.12, ""),
    ], "ChargedHeavy Heavy2 Skill", {}, None),
    # A quick shot, or one that is drawn for as long as he likes. No guard: he strikes with the stave and gets arrows back.
    "Bow": ("Bow", dict(Hands=3, Tip=.8, Thickness=.16, Heel=-.6, Blunt=True, Top=(-.0018, .7506, -.284), Bottom=(-.0005, -.7502, -.2578)), [
        ("Draw", "Side", 0, 0, 0, 0, 0, 0, 12, *NONE),
        ("Bash", "Thrust", .16, .14, .4, 9, 1, 0, 14, "Shield_OneShot", 0, .02, .04, .17, .83, ""),
        ("Skill", "Thrust", .85, .05, .5, 16, 0, 0, 28, *NONE),
        ("Ultimate", "Thrust", 1.25, .05, .8, 150, 0, 1, 0, *NONE),
    ], "", dict(Skill=(5, 26, False, False), Ultimate=(1, 0, True, True)), ("Arrow", {})),
    # One bolt that hits like a hammer, flat and fast, and then a long while to load the next.
    "Crossbow": ("Crossbow", dict(Hands=4, Tip=.684, Thickness=.16, Heel=-.3, Blunt=True, Gives=0, String=.011,
                                  Top=(-.2605, .0876, .4685), Bottom=(.2581, .0876, .4682), Latch=(0, .0876, .254), Fore=(0, -.0192, .294)), [
        ("Draw", "Side", 0, 0, 0, 0, 0, 0, 10, *NONE),
        ("Reload", "Side", 0, 0, 0, 0, 0, 0, 6, *NONE),
        ("Bash", "Side", .24, .13, .42, 13, 1.1, 0, 15, A, 0, .15, .2, .305, .8, A + "_Rec"),
        ("Skill", "Thrust", .7, .05, .6, 88, 0, 1, 30, *NONE),
        ("Ultimate", "Thrust", 1.2, .05, .8, 60, 0, 1, 0, *NONE),
    ], "", dict(Skill=(1, 0, False, True), Ultimate=(9, 46, True, True)),
        ("Bolt", dict(Length=.4, Damage=62, Weakest=1, Nock=.06, Draw=.2, Least=1, Quick=1, After=.4, Nimble=1, Speed=66, Gravity=4, Walk=2.1, Most=10, Back=7, PerBash=1, Reload=1.45, Jolt=2.2))),
}
KEYS = "Windup Active Recovery Damage Lunge Heavy Breath Clip From Draw Hit HitEnd To Rest Shock".split()


def move(m):
    lines = [f"Action = {ACTIONS.index(m[0])}", f"Swing = {SWINGS.index(m[1])}"]
    for k, v in zip(KEYS, m[2:]):
        lines.append(f"{k} = " + ("true" if v else "false") if k == "Heavy" else f'{k} = "{v}"' if isinstance(v, str) else f"{k} = {float(v)}")
    return "\n".join(['script = ExtResource("move")'] + lines)


def script(name, id):
    return f'[ext_resource type="Script" path="res://Scripts/Data/{name}.cs" id="{id}"]'


with open("Data/Weapons/SwordAndShield.tres", "w", newline="\n") as f:
    f.write('[gd_resource type="Resource" script_class="WeaponType" format=3]\n\n' + script("WeaponType", "type") + "\n" + script("WeaponMove", "move")
            + '\n[ext_resource type="PackedScene" path="res://Art/Weapons/Sword.glb" id="sword"]\n[ext_resource type="PackedScene" path="res://Art/Weapons/Shield.glb" id="shield"]\n\n')
    for m in MOVES:
        f.write(f'[sub_resource type="Resource" id="{m[0]}"]\n{move(m)}\n\n')
    f.write('[resource]\nscript = ExtResource("type")\nTitle = "Sword and shield"\nModel = ExtResource("sword")\nOffHand = ExtResource("shield")\nEase = "Shoulder_Idle"\nMoves = ['
            + ", ".join(f'SubResource("{m[0]}")' for m in MOVES) + "]\n")


def value(v):
    if isinstance(v, bool):
        return str(v).lower()
    return f"Vector3{v}" if isinstance(v, tuple) else str(v)


def values(d):
    return "".join(f"{k} = {value(v)}\n" for k, v in d.items())


for file, (title, traits, moves, firm, volleys, shot) in WEAPONS.items():
    scenes = {"Model": file}
    if "Eye" in traits:
        scenes.update(Ball="Ball", Link="Link")
    with open(f"Data/Weapons/{file}.tres", "w", newline="\n") as f:
        f.write('[gd_resource type="Resource" script_class="WeaponType" format=3]\n\n' + script("WeaponType", "type") + "\n" + script("WeaponMove", "move") + "\n")
        if shot:
            f.write(script("Shot", "shot") + "\n")
        for n in [*scenes.values(), *([shot[0]] if shot else [])]:
            f.write(f'[ext_resource type="PackedScene" path="res://Art/Weapons/{n}.glb" id="{n}"]\n')
        f.write("\n")
        for m in moves:
            f.write(f'[sub_resource type="Resource" id="{m[0]}"]\n{move(m)}\n')
            if m[0] in firm.split():
                f.write("Firm = true\n")
            if m[0] in volleys:
                f.write(values(dict(zip(("Arrows", "Fan", "Costless", "Pierces"), volleys[m[0]]))))
            f.write("\n")
        if shot:
            f.write(f'[sub_resource type="Resource" id="Shot"]\nscript = ExtResource("shot")\nArrow = ExtResource("{shot[0]}")\n{values(shot[1])}\n')
        f.write(f'[resource]\nscript = ExtResource("type")\nTitle = "{title}"\n' + "".join(f'{k} = ExtResource("{n}")\n' for k, n in scenes.items()) + values(traits)
                + ('Shot = SubResource("Shot")\n' if shot else "") + "Moves = [" + ", ".join(f'SubResource("{m[0]}")' for m in moves) + "]\n")
for name, m, extra in [("Whirl", SKILL, ""), ("Defiance", DEFIANCE, "Mana = 25.0\nCooldown = 14.0\n"), ("Judgement", ULTIMATE, "")]:
    with open(f"Data/Abilities/{name}.tres", "w", newline="\n") as f:
        f.write('[gd_resource type="Resource" script_class="Ability" format=3]\n\n' + script("Ability", "type") + "\n" + script("WeaponMove", "move")
                + f'\n\n[sub_resource type="Resource" id="Move"]\n{move(m)}\n\n[resource]\nscript = ExtResource("type")\nTitle = "{name}"\nMove = SubResource("Move")\n{extra}')
with open("Data/Classes/Wanderer.tres", "w", newline="\n") as f:
    f.write('[gd_resource type="Resource" script_class="PlayerClass" format=3]\n\n' + script("PlayerClass", "type")
            + '\n[ext_resource type="Resource" path="res://Data/Weapons/SwordAndShield.tres" id="weapon"]\n'
            + "".join(f'[ext_resource type="Resource" path="res://Data/Abilities/{n}.tres" id="{n}"]\n' for n in ("Whirl", "Defiance", "Judgement"))
            + '\n[resource]\nscript = ExtResource("type")\nTitle = "Wanderer"\nWeapon = ExtResource("weapon")\n'
            'Skill = ExtResource("Whirl")\nDefiance = ExtResource("Defiance")\nUltimate = ExtResource("Judgement")\n')
