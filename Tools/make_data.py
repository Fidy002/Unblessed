"""Writes the first class and its weapon. Change them in the editor afterwards; this only saved typing."""
H = "Sword_Heavy_Combo"
ACTIONS = "Free Light1 Light2 Light3 Charge Heavy Heavy2 ChargedHeavy GuardCounter JumpAttack DashAttack Skill Jump Fall Dodge Flask Stagger Stunned Down Defiance Ultimate Finisher Cling Climb Item".split()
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
    ("Finisher", "Thrust", .72, .75, .85, 120, 0, 1, 0, H, .31, .31, .32, .33, .34, ""),
    ("DashAttack", "Side", .2, .14, .42, 26, 3, 0, 18, "Sword_Dash", .08, .22, .275, .39, 1.35, ""),
]
SKILL = ("Skill", "Spin", .32, .24, .5, 48, 4.5, 1, 28, H, 1.42, 1.64, 1.74, 1.94, 2.12, "")
DEFIANCE = ("Defiance", "Spin", .3, .2, .45, 40, 0, 1, 0, H, 0, .3, .375, .555, .76, "", 4)
ULTIMATE = ("Ultimate", "Overhead", .7, .16, .8, 150, 0, 1, 0, H, 1.95, 2.4, 2.53, 2.655, 3.75, "", 6.5)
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
    f.write('[resource]\nscript = ExtResource("type")\nTitle = "Sword and Shield"\nModel = ExtResource("sword")\nOffHand = ExtResource("shield")\nMoves = ['
            + ", ".join(f'SubResource("{m[0]}")' for m in MOVES) + "]\n")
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
