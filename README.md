# The Unblessed

A co-op action game about hunting gigantic warlords. Made with Godot 4.8 (.NET) and C#.

## Start

1. Clone with [Git LFS](https://git-lfs.com) installed. Models, textures and sounds live there.
2. Open the folder in Godot 4.8, the .NET version. The .NET SDK 10 has to be installed.
3. Press F5. A controller is recommended.

To test co-op on one PC, start two games: `-- --host` in one, `-- --join=127.0.0.1` in the other. Only the window in front listens to the controller. The game uses UDP port 7777.
`-- --alone --hunt` goes straight into a fight, `-- --alone --fort` to the fort in the snow, `-- --classes` to the seven classes side by side, `-- --training` within seconds to the training ground without the island (`--test` and `--lab` mean the same), `-- --host-training` there with others. F3 shows the frame rate.

## Test area

`Scenes/TestArea.tscn`, the training ground, is a plain piece of ground with a sandbag, a wall, an edge, a slope and stairs, without the island. Open it and press F6, start with `-- --training`, or choose Training ground in the title menu. The title itself lies over it as well: the island is only raised for a hunt. With guests the host calls the foes. Its pieces under `Land` can be pulled about in the editor, the markers `Start`, `Sandbag` and `Open` say where the hero begins, where the sandbag hangs and where foes come. Y with View, or Tab, gives the controller to the panel that calls bosses and small enemies; View alone, or M, puts everything back. Class and weapon are changed in the menu under Class choice. The first foe of each kind takes a moment, as it is only read then.

## Where things are

| Folder | What |
| --- | --- |
| `Data` | Classes, weapons and abilities as resources. A new class is a new file here. `Data/Grounds`: how the ground tears open, spreads and heals under an attack, as curves to edit in the inspector |
| `Scenes` | `Main`, the arenas and their pieces, actors, effects |
| `Scripts/Core`, `Scripts/Bodies` | Shared rules and mathematics; skeletons, clips, capes, hit shapes |
| `Scripts/Players`, `Scripts/Warlords` | The two sides of every fight |
| `Scripts/Arena`, `Scripts/Effects` | Ground, bell, grass, fire; dust, blood, waves, sound |
| `Scripts/World` | The open land: its plan, ground, cliffs, jump pads, camps, and what can be broken in it |
| `Scripts/Net`, `Scripts/Interface` | Sessions and the course of a hunt; title and bars |
| `Tools` | Scripts that converted the art. `build_mannequin.py` makes the mannequin, and with `all` behind the project path also the seven in the statures of the classes; how tall, broad and round each is stands in `Data/Statures`, and the game reads the same files, so run it again after a change there. `build_dummy_weapons.py` makes the white weapons they hold. `carve_stones.py` gives walls and columns real stones; run it once on every new wall. `build_world.py` writes the chapel, the foundry and the land. `build_biomes.py` makes the ground, the plants and the buildings of the biomes. `build_fort.py` makes the pieces of the fort in the snow; `Scenes/Fort/SnowFort.tscn`, how they stand together, is changed by hand. `build_lever.py` makes the lever and the step at the gates. `make_blood_pattern.py` makes the pattern by which blood lies on a hero. `build_grounds.py` makes what the ground turns into under an attack, one picture for each element. `build_steps.py` mixes boots, armour and the steps of strays |

## Changing a movement

Every movement is a file in `Animations`, made on the very body that plays it, and the game plays exactly these files. To change one:

`Godot --editor --path . -- --animation=Hero/Walk`

This opens `Scenes/Animation/Hero.tscn` with that movement in the animation panel. Opening one of these scenes by hand does as well: choose the movement in the panel, bones and joints are there. The body has a rig to take hold of, blue on its left, red on its right:

- Pull a cube to move a hand, a foot or the hips; arms and legs follow. With Ctrl it is turned instead.
- Pull a ring to turn that part, a ball to say where elbow or knee point, the green ball to aim the weapon, the ring on the ground to move the whole body.
- Click one to get the arrows and rings of the editor for exact work.
- K puts the whole pose into the movement as ordinary keys, `Auto key` does so by itself. Ctrl+Z takes it back. Then save.

`Hold feet` and `Hold hands` keep them in place while hips or back are moved, `Both hands` takes the other hand along with the weapon, `Fingers` shows those too, `Rig` hides it all for the plain joints. The first list at the end shows the white jointed doll in place of the hero, to judge a pose by, or the doll in the stature of a class; those are only looked at, without handles. In the game they are under `Figure` in admin mode. The second list is what the hands hold: the weapon of the movement that is open, another one, or none. In `Movesets`, `White weapons` switches between the stand-ins and the real ones. Neither is saved. The eye at the end of the bar, or G, shows the body alone.

| Folder | What is in there |
| --- | --- |
| `Hero` | everything he does, climbing, kicking off a wall, kneeling, bow and crossbow, the blow that ends a warlord (`Finisher`) and how he shoulders what is heavy (`Shoulder_Loop`) included |
| `Hero/Morningstar` `Club` `Bow` `Crossbow` | everything a player does with that weapon: standing, guard, chain, heavy blows, abilities, finisher. The markers `raised`, `hit_from` and `hit_to` time the blow itself; at the finisher they are its two pounds |
| `Movesets` | every blow with a weapon, a folder for each: `Cleaver` `Maul` `Spear` `TwinBlades`. Made once on a mannequin and with the right hand, and fitted to whoever strikes it |
| `Bell` `Saint` `Root` `Wax` `Veil` `Koloss` | how each of them stands, walks, runs, kneels, and goes down while arms that have grown on it strike (`Arms_`). Also blows of its own: `Koloss/Maul/Side.tres` goes before `Movesets/Maul/Side.tres` |
| `Loading` | how the loading screen comes (`In`) and goes (`Out`). Open `Scenes/Loading.tscn` for them; its node `Picture` takes a background picture. Loading begins when `In` has ended |
| `Arm` | the arms that grow on warlords: five blows and what they do for themselves, on a right arm. A left one is its mirror image |
| `Croucher` `Wolf` `Pilgrim` `Sexton` | everything they do |
| `Greed` `Wrath` `Envy` `Pride` `Gluttony` `Lust` `Sloth` | `Choice`: how each class stands in the class choice |
| `Lever` `Portcullis` | how a lever falls and the grille of a gate goes up. To change those, open `Scenes/Modules/Lever.tscn` or `Portcullis.tscn` |

The game only lays on top what it cannot know beforehand: where somebody aims, how far away the wall or the ground is, how long the limbs of this one have grown, where a blow has to land. How far a step or a grip carries is measured from the movement, so feet and hands stay where they are however it is changed.

The markers above the keys of a blow say what happens when: `raised` drawn back as far as it goes, in a leap `jump` for the feet leaving the ground, `hit_from` and `hit_to` for when it cuts. Drag them along if you move those poses. The clips run as fast as a man would strike; the game stretches them for giants. For the hero these moments are fixed: `Strike` in the code says which seconds of the clip they are.

A new movement can start as a few written poses, `Bake.tscn -- Pose Hero Shoulder_Idle poses.json` (several at once, with the weapon in hand: `Poses Hero many.json`): where hips, feet and fists are, where the blade points. All bones get their keys at the same moments, and the rest is done in the editor. That one is how he stands with his sword when nobody is after him (`Ease` of the weapon).

Movements with too many poses to work on can be thinned out, `Bake.tscn -- Few Hero Roll`. What they were lies in `Animations/Originals`, and the button "Original" next to the eye puts back the one that is open.

`addons/animation_desk/Bake.tscn` writes what is missing there from the animation library, makes the scenes to work in, and never touches a movement that exists: `Godot --headless --path . res://addons/animation_desk/Bake.tscn -- Koloss Sword_Regular_A`. With `-- Koloss Maul/Side` that body gets its own version of a blow all share, which starts out the same.

## Classes

A class is a whole body in `Art/Classes/<Name>`: `<Name>.glb` on the skeleton of the hero, and for each of its meshes a material `<Name>_<mesh>.tres`. It moves like the hero, with the same movements and weapons. One line in `Wardrobe.classes` puts it under `Figure` in admin mode.

Joints called `hang_<what>_<thread>_<joint>` swing by themselves (`Hangings.cs`): `coat`, `vest` and `scarf` have a weight of their own, anything else swings like a pouch. Joints called `hold_<what>` are where he holds or wears something that is a model of its own.

`Tools/classes` makes one out of a painted figure that stands straight with its arms lowered; ComfyUI with Pixal3D has to run on this machine. `greed.json` says for Greed what lies where in the picture:

1. `greed_pictures.py` takes the picture apart into coat, legs, head and hand, `sculpt.py` makes a dense model of each.
2. `camera.py` finds out where each was seen from, `place.py` puts them together.
3. `bake.py` (Blender) makes a light mesh of them, `dress.py` lays the picture itself on it, sharp.
4. `bind.py` hangs it on the skeleton and writes model and materials.

In the import settings of the model `generate_lods` stays off: thinned out, skirts that swing are torn.

### Class choice

`Scenes/ClassChoice.tscn` shows all seven side by side, posed like Fidy's picture of them. It is in the title menu, and on the training ground in the menu there as well, where a change shows at once. Left and right go through the seven, A takes one: that doll is then played, with embers at its feet in the choice. Up and down change the weapon, among all in `Data/Weapons`. By itself it starts with F6 or `-- --classes`.

It stands in for Appearance for now. `Classes.On` in `Scripts/Items/Classes.cs` is the one switch that brings Appearance back; found items and boons are the same either way. The admin mode is under Controls meanwhile. Where each one stands and how large it is there are the nodes under `Classes`, how it is seen is `Camera`.

Each is a scene of its own, `Scenes/Animation/<Class>.tscn`: the white doll in its stature, and what it holds or wears. Its pose is one movement, `Animations/<Class>/Choice.tres`, changed like any other: `Godot --editor --path . -- --animation=Greed/Choice`. What it holds hangs on its bones, each thing a node named after it with `Held` below; Wrath's hammer and Sloth's katanas stand on the ground.

Once a class has its finished body in `Art/Classes`, tick `Finished` on its scene: that body takes the pose in place of the doll. What it brings along itself goes into the list `Lent`, by the names of the nodes, and is then hidden.

The white things are made by `Tools/build_dummy_weapons.py`.

Each machine decides about its own player, the host about the warlord and the hunt.

## Credits

The face on the sandbag and the Godot head (`Art/Training`) are the [Godot Engine logo](https://github.com/godotengine/godot/blob/master/misc/logo/LICENSE.txt), © 2017 Andrea Calabró, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Changed: the tile behind it is left out, and `Tools/build_training.py` draws its outline out into a model. The Godot developers do not endorse this game.

Animations: Universal Animation Library by [Quaternius](https://quaternius.com) (CC0). Textures and stones: [Poly Haven](https://polyhaven.com) (CC0). The crust and the scree of the ash land (`Art/Biomes/Textures/Ash*`) are made out of its earth and its slate by `Tools/build_biomes.py`. The ground under an attack (`Art/Effects/Grounds_*`) is drawn by `Tools/build_grounds.py`, with the grain of a few of these textures in it. The fort in the snow: see `Art/Fort/CREDITS.md`. Some sounds: [OpenGameArt](https://opengameart.org) (CC0), see `Sounds/CREDITS.md` for the steps. Letters: IM Fell English by Igino Marini (SIL Open Font License, see `Fonts`).
