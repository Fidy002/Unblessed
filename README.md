# The Unblessed

A co-op action game about hunting gigantic warlords. Made with Godot 4.8 (.NET) and C#.

## Start

1. Clone with [Git LFS](https://git-lfs.com) installed. Models, textures and sounds live there.
2. Open the folder in Godot 4.8, the .NET version. The .NET SDK 10 has to be installed.
3. Press F5. A controller is recommended.

To test co-op on one PC, start two games: `-- --host` in one, `-- --join=127.0.0.1` in the other. Only the window in front listens to the controller. The game uses UDP port 7777.
`-- --alone --hunt` goes straight into a fight, `-- --training` to the training ground, `-- --host-training` there with others. F3 shows the frame rate.

## Where things are

| Folder | What |
| --- | --- |
| `Data` | Classes, weapons and abilities as resources. A new class is a new file here. |
| `Scenes` | `Main`, the arenas and their pieces, actors, effects |
| `Scripts/Core`, `Scripts/Bodies` | Shared rules and mathematics; skeletons, clips, capes, hit shapes |
| `Scripts/Players`, `Scripts/Warlords` | The two sides of every fight |
| `Scripts/Arena`, `Scripts/Effects` | Ground, bell, grass, fire; dust, blood, waves, sound |
| `Scripts/World` | The open land: its plan, ground, cliffs, jump pads, camps, and what can be broken in it |
| `Scripts/Net`, `Scripts/Interface` | Sessions and the course of a hunt; title and bars |
| `Tools` | Scripts that converted the art. `carve_stones.py` gives walls and columns real stones; run it once on every new wall. `build_world.py` writes the chapel, the foundry and the land. `build_biomes.py` makes the ground, the plants and the buildings of the biomes. `build_steps.py` mixes boots, armour and the steps of strays |

## Changing a movement

Every movement of the hero is a file in `Animations/Hero`, made on his own bones, and the game plays exactly these files. To change one:

`Godot --editor --path . -- --animation=Hero/Walk`

This opens `Scenes/Animation/Hero.tscn` with that movement in the animation panel. Click a joint of the skeleton, turn it, press the key button, save. The length of his steps is measured from the movement, so the feet keep up with him however it is changed.

`addons/animation_desk/Bake.tscn` writes what is missing there from the animation library, and never touches a file that exists. Warlords play the library, fitted to their bones, until a file for them exists: `Godot --headless --path . res://addons/animation_desk/Bake.tscn -- Koloss Sword_Regular_A`

Each machine decides about its own player, the host about the warlord and the hunt.

## Credits

The face on the sandbag and the Godot head (`Art/Training`) are the [Godot Engine logo](https://github.com/godotengine/godot/blob/master/misc/logo/LICENSE.txt), © 2017 Andrea Calabró, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Changed: the tile behind it is left out, and `Tools/build_training.py` draws its outline out into a model. The Godot developers do not endorse this game.

Animations: Universal Animation Library by [Quaternius](https://quaternius.com) (CC0). Textures and stones: [Poly Haven](https://polyhaven.com) (CC0). Some sounds: [OpenGameArt](https://opengameart.org) (CC0), see `Sounds/CREDITS.md` for the steps. Letters: IM Fell English by Igino Marini (SIL Open Font License, see `Fonts`).
