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

This opens `Scenes/Animation/Hero.tscn` with that movement in the animation panel. Opening one of these scenes by hand does as well: choose the movement in the panel, bones and joints are there. The body has a rig to take hold of, blue on its left, red on its right, yellow in the middle. As in the rigs of Maya, Blender or Unreal there are only a few handles, and the finer ones come with the one you click:

- Pull a frame to move a hand, a foot or the hips; arms and legs follow, and whoever reaches too far leans towards it. With Ctrl it is turned instead.
- Pull the ring around chest or head to turn it; the back or the neck bends along. Click a hand or a foot for elbow or knee, shoulder and toes, the chest for each part of the back. `All handles` shows everything at once.
- Pull a ball to say where elbow or knee point, the green ball at the tip to aim the weapon (only from the wrist, or with `Tip: whole arm` or B with the whole arm), the ring on the ground to move the whole body.
- Click one for exact work: arrows move it along one axis, squares along two, rings turn it around one, and moving never turns it nor the other way round. With Shift ten times as fine, with Ctrl in steps of 5 cm or 15°, with both 1 cm or 1°. Place and turn can also be typed at the lower left; the button there changes between the axes of the room and those of the bone. Escape while pulling puts it back.
- W, A, S and D fly in every 3D view the pointer is over, without the right button, E and Q go up and down, Shift is faster. The tools that Godot has on W, E and Q are in its toolbar, or on those keys while the pointer is beside the view. In the 2D view W, A, S and D only move the view, Shift is faster.
- K puts what you have changed into the movement as ordinary keys, `Auto key` does so by itself. Bones you have not touched get none; Shift+K keys them all. For a movement made from nothing there is `Whole poses`: with it K always keys all bones, so no pose changes when a later one is made. It is always off until it is clicked, and off again with the next movement, scene or start. Ctrl+Z takes it back. Then save.

`2D posing` in that bar shows the body from ahead, from his right and from above side by side, without perspective, and the views cannot be turned. `Front`, `Side` and `Top` beside it hide or show each. Whatever is pulled moves only within the view it is pulled in: a hand pulled up in the front view stays as far ahead as it was, and a ring or the tip of the weapon turns like the hand of a clock. Arrows, limits of the joints, K and everything else are as in the 3D view. The wheel goes nearer, W, A, S and D or the middle button move both views, F shows the whole body again. To twist hips, chest or head around the length of the body, turn their rings in the view from above, the hips with Ctrl or with the ring around them. Another click on the button brings the 3D view back; the editor remembers which it was.

`Poses` in the bar over the 3D view opens a library to begin with. Type a name and `Keep this pose` keeps the one the body is in, with a small picture, as a file in `Animations/Poses/Hero` (or the name of whatever scene is open). A click on a picture puts that pose into the movement where the timeline is, with a key for every bone, so it stays as it is; Ctrl+Z takes it back. The list at the upper left shows the poses of any other movement instead, which can be clicked just the same, or kept with the right button. In the library the right button puts a pose into the bin.

Elbows, knees, wrists, shoulders, hips, neck and back go only as far as those of a man (`Data/Human.tres`, in degrees, made to be changed; `Scripts/Bodies/human.gd` does the work). Where a hand could only get there with a broken shoulder the elbow swings aside, and then it stops. A joint that is further in a pose already keeps that. The same goes for the way between two poses: the engine turns each bone by the shortest way, which may lead through the back or around the arm. Where it would, the game and the desk take a copy in which that limb goes from pose to pose without ever turning further than the two say. The file and its poses stay as they are, and only movements made pose by pose (`whole_poses`, `replaces`) are looked at. `Human joints` switches all this off for the movement that is open.

In the animation panel, `Poses` and `Tracks` beside the list of movements change between two ways to see the one that is open; the editor remembers which. `Tracks` is what Godot shows. `Poses` is one row with a block for each pose, and under it the same for the parts of the body. A lower block is half a pose: only some bones have keys there, the pointer on it says which. The movement runs through all poses in one smooth curve, so a fast swing carries on past its last pose, and a later one only shows late. If it goes astray there, the right button between the two puts a pose on the straight way. Markers have no part in that. Ctrl and the wheel zooms, the wheel or the middle button scrolls. Shift and pull selects all poses on the way, Shift and a click one more, Ctrl+A all; those move together. Ctrl+C copies them, Ctrl+V puts them where the time is, also in another movement, Delete takes them out; the right button has the same. In a row of the body all this is only about those bones. The blue line of the time can be pulled, and so can the strips above and below the blocks. `Mend` only shows when some bones have two keys at almost the same moment, between which they would spin; it leaves the one keyed last.

- Click a block to go there, pull it to have that pose earlier or later.
- Pull between two blocks for more or less time there; all later poses move along.
- Pull the end, or type another number of seconds at the right, to stretch everything. `Fill` appears when the movement is longer than its poses and stretches them to its end.
- Left, right and middle open into arm, hand, each finger, leg and so on. Such a row moves only the keys of its own bones.

None of this makes keys, and no pose passes another. Weapon blows with their own seconds in `Data/Weapons` (`Windup`, `Hit` and so on) keep those until they are changed there too.

`Hold feet` and `Hold hands` keep them in place while hips or back are moved, `Both hands` takes the other hand along with the weapon, `Fingers` shows those too, `Rig` hides it all for the plain joints. The first list at the end shows the white jointed doll in place of the hero, to judge a pose by, or the doll in the stature of a class. The handles sit on whoever is seen, but the movement is always that of the hero: bones turn as they do on the doll, while hands and feet end up where his longer or shorter limbs take them. In the game they are under `Figure` in admin mode. The second list is what the hands hold. It follows the movement that is open and offers the weapons that play it; where a movement belongs to none, any of them or nothing. `Weapon moves` lists what the game asks of each weapon (`WeaponNeeds.cs`): green has its own movement, yellow borrows one, red is missing. A click opens it. In `Movesets`, `White weapons` switches between the stand-ins and the real ones. Neither is saved. The eye at the end of the bar, or G, shows the body alone.

| Folder | What is in there |
| --- | --- |
| `Hero` | everything he does, kicking off a wall, kneeling, the blow that ends a warlord (`Finisher`) and how he shoulders what is heavy (`Shoulder_Loop`) included |
| `Hero/Sword` | what he does with the sword: standing with both hands on it, guard, blows. The katana plays the same. `Data/Weapons` says which seconds of a clip belong to which blow. `Charge`, here and with every other weapon for close combat, is how he draws back while the strong button is held. The game plays it just as it is, and after 0.85 seconds the charged blow follows: keep it that long, and moving until its end |
| `Hero/Climb` | up, down, sideways and hanging on a wall, and over its edge (`Up_1m`) |
| `Hero/Morningstar` `Club` `Bow` `Crossbow` | everything a player does with that weapon: standing, guard, chain, heavy blows, abilities, finisher. The markers `raised`, `hit_from` and `hit_to` time the blow itself; at the finisher they are its two pounds |
| `Hero/Staff` `Daggers` | the same for the staff and the two daggers. The staff: `Idle` standing, `Carry` on his way, `Raise` while the light grows, `Hold` until he lets go, `Cast` as he throws it. Its blows are still those of the club |
| `Movesets` | every blow with a weapon, a folder for each: `Cleaver` `Maul` `Spear` `TwinBlades`. Made once on a mannequin and with the right hand, and fitted to whoever strikes it |
| `Bell` `Saint` `Root` `Wax` `Veil` `Koloss` | how each of them stands, walks, runs, kneels, and goes down while arms that have grown on it strike (`Arms_`). Also blows of its own: `Koloss/Maul/Side.tres` goes before `Movesets/Maul/Side.tres` |
| `Loading` | how the loading screen comes (`In`) and goes (`Out`). Open `Scenes/Loading.tscn` for them; its node `Picture` takes a background picture. Loading begins when `In` has ended |
| `Arm` | the arms that grow on warlords: five blows and what they do for themselves, on a right arm. A left one is its mirror image |
| `Croucher` `Wolf` `Pilgrim` `Sexton` | everything they do |
| `Greed` `Wrath` `Envy` `Pride` `Gluttony` `Lust` `Sloth` | `Choice`: how each class passes its time in the class choice. `Chosen`: with its arms crossed, once it is taken. `Wrath/Stow`: how the arrow goes into the quiver of Envy in between, at the marker `given`; back out of it the same movement runs backwards |
| `Lever` `Portcullis` | how a lever falls and the grille of a gate goes up. To change those, open `Scenes/Modules/Lever.tscn` or `Portcullis.tscn` |

The game only lays on top what it cannot know beforehand: where somebody aims, how far away the wall or the ground is, how long the limbs of this one have grown, where a blow has to land. How far a step or a grip carries is measured from the movement, so feet and hands stay where they are however it is changed.

The markers above the keys of a blow say what happens when: `raised` drawn back as far as it goes, in a leap `jump` for the feet leaving the ground, `hit_from` and `hit_to` for when it cuts. Drag them along if you move those poses. The clips run as fast as a man would strike; the game stretches them for giants. The light blows of the sword have a second half, `Old/Sword_Light1_Rec`; there, or in a blow that is longer than it needs to be, `free` says from when on he can do something else. Three more let him out sooner, once the blade has passed: `roll` for the roll, `next` for the next blow and all else that has a button, `walk` for walking away. The right button on the strip above the poses puts them there or takes them away; they can stand in the first half or in the second. Without them the values in `Player.cs` count. What the player presses earlier waits for its marker. Only the abilities of the classes and the finisher that are still cut out of a longer clip, such as `Old/Sword_Heavy_Combo`, have these moments in their files in `Data`.

In `Poses` they lie above the row: red from when to when it hurts, blue for the others. Pull them; they go along when poses are pulled or stretched.

`Hit area` shows where a blow of the hero hurts, worked out as the game does it (`HitShape`): red is all the weapon and the arm that holds it pass through from `hit_from` to `hit_to`, however slowly. That is thicker than the steel, `HitThick` metres around it and `HitOver` beyond its point, to be set for each weapon in `Data/Weapons`. Beside it is whom it is to hit, a man or a boss as large as in the game. Pull him by the green ring; what is hit lights up. The tooltip of the button says in numbers when and how far, and whether he is hit. In the game a blow carries whoever strikes forward. On the desk he stays, and the target comes closer by that step. Blows of foes and shots do not show this yet, and a finisher always hits.

Every movement of the hero can have versions for one class, one weapon, against one foe, or any of these together. The name of the file is all there is to it: `Animations/Hero/Own/Finisher@Wrath+Club+Koloss.tres`, always class, weapon, foe, and whatever is left out is any. The most exact one is played: class, weapon and foe; class and foe; weapon and foe; foe; class and weapon; class; weapon; then what the weapon has anyway, such as `Club/Finisher`, and last the general one. Before the `@` stands what a button does (`Light1`, `Heavy`, `Finisher`, see `PlayerAction`), or else the name of the movement without the folder of its weapon (`Idle`, `Walk`). The foe is whoever the finisher is for, or whom he has his eye on. `Own versions` in the editor lists them, makes a new one as a copy of what was played until now, and puts one into the bin.

A new movement can start as a few written poses, `Bake.tscn -- Pose Hero Shoulder_Idle poses.json` (several at once, with the weapon in hand: `Poses Hero many.json`): where hips, feet and fists are, where the blade points. All bones get their keys at the same moments, and the rest is done in the editor. That one is how he stands with his sword when nobody is after him (`Ease` of the weapon).

How a weapon lies in the hand and what a blow with it weighs is in its file in `Data/Weapons` as well: `Lean` tilts the grip across the palm, so that the wrist need not bend as far to point straight ahead (sword, katana and daggers have 25 degrees; whoever changes it turns the weapon in every movement), and under "Weight" are how long both stand still when it lands (`Stop`), the push of the picture (`Push`) and how long before the cut the swing is heard (`Heard`).

The blows of the hero are made anew by hand, one file for each blow of each weapon (`Animations/Hero/Katana/Light1.tres`). Each begins as a single pose and its markers. As long as it has no second pose the game plays the one from before, which lies in `Animations/Hero/Old` and is named in `metadata/replaces` of the new file; from the second pose on the new one counts, with its own markers. "Original" shows the one from before, and once more goes back; where another version of the new one is kept in `Animations/Originals`, as of the sword's `Light1` and `Heavy2`, it puts that one in its place, and Ctrl+Z takes it back. "Weapon moves" says which are still empty. In `Data/Weapons`, `Rest` and the seconds of a move only belong to the one from before.

Movements with too many poses to work on can be thinned out, `Bake.tscn -- Few Hero Roll`. What they were lies in `Animations/Originals`, and the button "Original" next to the eye puts back the one that is open. Where a handful of poses is worth more than the last bit of likeness, say how many: `Bake.tscn -- Least Hero Sword/Light1=4` puts four of them where they come closest to the original, and bones that hardly move keep one key at the beginning. That is how the sword's light blows were made.

`addons/animation_desk/Bake.tscn` writes what is missing there from the animation library, makes the scenes to work in, and never touches a movement that exists: `Godot --headless --path . res://addons/animation_desk/Bake.tscn -- Koloss Sword_Idle`. With `-- Koloss Maul/Side` that body gets its own version of a blow all share, which starts out the same.

## Classes

`Scenes/ClassChoice.tscn` shows all seven side by side, as in Fidy's picture of them, and below them perks, weapon and stats (`ClassPage.cs`). It is in the title menu, and on the training ground in the menu there as well, where a change shows at once. Left and right go through the seven, A takes one: it crosses its arms and is played from then on. The one looked at stands in a light from above. Every class has one weapon that is always its own, and its stats: both are in the list `kinds` in `Scripts/Items/Classes.cs`. Staff, katana and daggers have `Bound` ticked in `Data/Weapons`: they belong to their class and are never found. A weapon he finds and puts on lasts until the run is over. The stats do nothing yet, the places for perks are empty. By itself it starts with F6 or `-- --classes`.

It stands in for Appearance for now. `Classes.On` in `Scripts/Items/Classes.cs` is the one switch that brings Appearance back; found items and boons are the same either way. The admin mode is under Controls meanwhile. Where each one stands and how large it is there are the nodes under `Classes`, how it is seen is `Camera`.

Each is a scene of its own, `Scenes/Animation/<Class>.tscn`: the white doll in its stature, and what it holds or wears. Its two movements, `Choice` and `Chosen` in `Animations/<Class>`, are changed like any other: `Godot --editor --path . -- --animation=Greed/Choice`. All `Choice` are 6 seconds long and run together, because some of them touch each other. The dolls are only seen in admin mode; otherwise the hero follows their bones, dressed as the player is, and their things are in colour (`Art/Props/Carried`, one material each). What it holds hangs on its bones, each thing a node named after it with `Held` below; Wrath's hammer and Sloth's katanas stand on the ground.

The white things are made by `Tools/build_dummy_weapons.py`.

Each machine decides about its own player, the host about the warlord and the hunt.

## Credits

The face on the sandbag and the Godot head (`Art/Training`) are the [Godot Engine logo](https://github.com/godotengine/godot/blob/master/misc/logo/LICENSE.txt), © 2017 Andrea Calabró, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Changed: the tile behind it is left out, and `Tools/build_training.py` draws its outline out into a model. The Godot developers do not endorse this game.

Animations: Universal Animation Library by [Quaternius](https://quaternius.com) (CC0). Textures and stones: [Poly Haven](https://polyhaven.com) (CC0). The crust and the scree of the ash land (`Art/Biomes/Textures/Ash*`) are made out of its earth and its slate by `Tools/build_biomes.py`. The ground under an attack (`Art/Effects/Grounds_*`) is drawn by `Tools/build_grounds.py`, with the grain of a few of these textures in it. The fort in the snow: see `Art/Fort/CREDITS.md`. Some sounds: [OpenGameArt](https://opengameart.org) (CC0), see `Sounds/CREDITS.md` for the steps. Letters: IM Fell English by Igino Marini (SIL Open Font License, see `Fonts`).
