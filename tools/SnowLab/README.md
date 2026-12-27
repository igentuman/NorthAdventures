# SnowLab

This test bench runs the installed graphical Valheim client for Linux in a separate directory with a local character and the SnowLab world. It needs Steam running, Vulkan, .NET 8, BepInEx, Jötunn and an installed copy of NorthAdventures. Close the regular client before starting. The test plugin does not need to be installed in the game.

To look around freely, run this from the project root

```bash
SNOWLAB_WALK=1 tools/SnowLab/run.sh
```

The character spawns at the starting stones, invulnerable and invisible to enemies. North is at the top. The grid step is 64 m.

| Z \\ X | −128 | −64 | 0 | 64 | 128 |
|---|---|---|---|---|---|
| 64 | | Dvergr entrance 1 | Dvergr entrance 2 | Dvergr tower | Dolmen |
| 0 | | Goblins | Start | Draugr | |
| −64 | Crypt | Goblin tower | Ruins 07 | Ruins 04 | Sunken Crypt |
| −122 | | | Trees | | |

The row of trees, from west to east, is beech, young beech, fir, pine, snowy fir and snowy pine. Objects and views are defined in [SnowLab.cs](SnowLab.cs). Each location occupies its own sector. To test the game's own snow accumulation, place a building within 96 m of the start on both axes at the default simulation distance.

Every run is silent, including free walks. Set `SNOWLAB_SOUND=1` to hear the game.

The world is created on every run. Exiting the client deletes the temporary saves, including manual changes to the site. To keep a new sample for later tests, add it to the bench code.

## Capturing

```bash
tools/SnowLab/run.sh
```

The client takes 15 screenshots at 1440 × 900 with fixed time and weather, saves them in `tools/SnowLab/shots-final` and closes. Regular mob groups and spawners are disabled on the bench so that enemies do not destroy the buildings. The `complete` file means the series is finished. `materials.txt` lists the active materials, and `snow.txt` records the coordinates and state of pieces with the game's own snow geometry. The client log may contain account identifiers. The PNG files are enough for a comparison.

The `SNOWLAB_MOD` variable sets the absolute path to another folder containing `NorthAdventures.dll`. Older builds also need their `northadventures_winter` file in that folder. `ValheimDir` can be used to specify the game directory. Use a separate screenshot folder for each run. Particles and random location details may differ.

## Sled

```bash
SNOWLAB_SLED=1 SNOWLAB_TIMEOUT=300 tools/SnowLab/run.sh /tmp/snowlab-sled
```

The bench checks placement, cart wood, mob targeting flags and displacement after an off-centre push. It loads the sled with iron, counts the visible cargo crates, tests towing and steering, then checks that the sled keeps moving after the rider jumps off and eventually stops. See `sled.txt` for the measurements.

## Sled kitchen and sleeping shelf

```bash
SNOWLAB_SLED=1 SNOWLAB_KITCHEN=1 SNOWLAB_TIMEOUT=240 tools/SnowLab/run.sh /tmp/snowlab-kitchen
```

This run installs the four modules with the hammer, checks the two grill slots, recipe lists, fuel limit, heat and fermenter, and photographs the sled carrying a full load. Compare `Firebox.png` and `Firebox-later.png` to see the moving flames, and check `Firebox-side.png` for clipping. The test then moves the sled, unloads its zone and requests a respawn after death. Results are in `sled.txt`.

## Sled impacts

```bash
SNOWLAB_SLED=impact tools/SnowLab/run.sh /tmp/snowlab-impact
```

The bench launches sleds in separate lanes on level ground. It checks that they pass through bushes and young trees, wound a beech, fell a snowy fir, break sections off intact and fractured boulders and hit a troll only once with both runners. The speeds in `sled.txt` are measured at launch. The sleds slow down before contact.

## Mob targeting

```bash
SNOWLAB_AGGRO=1 tools/SnowLab/run.sh /tmp/snowlab-aggro
```

The bench checks wild mobs, the raid flag, dungeon altitude, tame status and the player summon faction. An Asksvin hits a troll with a headbutt. The test records the health loss and checks that both mobs target the player once visible. See `aggro.txt` for the results.

## Severe storm

```bash
SNOWLAB_STORM=1 tools/SnowLab/run.sh /tmp/snowlab-storm
```

The bench switches the weather from clear to a severe storm and then to an ordinary snowstorm. `storm.txt` receives the weather variants and the results of the freezing, sprint, campfire, whirl and spawn checks. A single spawner tries to spawn a hare during the severe storm. Once the severe storm ends, the bench checks that the spawner still excludes deer, boars, leeches, necks and greylings and can spawn a hare. At the end, the bench removes the forced weather and checks the selection over 512 periods. The `storm.png` and `ordinary.png` screenshots show the difference from the same spot. If a check fails, the script exits with an error.

## Snowfall coverage

`SNOWLAB_SNOWFALL=1` turns on snowfall and waits 45 seconds for the first wear cycle of the new buildings to pass. The bench captures village roofs, the starting stones, two swamp trees and a boulder from 1.5 m.

```bash
SNOWLAB_SNOWFALL=1 tools/SnowLab/run.sh tools/SnowLab/shots-final
```

`roofs.txt` shows how many exposed roof sections have visible initial snow at an accumulation between 0 and 25% (excluding zero). In a successful check, both numbers are equal and greater than zero. If the sample is empty, the transition to accumulation could not be checked. The two series can be opened in [comparison mode](compare.html#snowfall).

## Santa hats

```bash
SNOWLAB_HATS=1 tools/SnowLab/run.sh tools/SnowLab/shots-hats
```

The bench places seven Dvergr variants and a Greydwarf in a row south of the start with their AI disabled, then captures the row and each head from the front, side and back. `hats.txt` lists the number of hats on each creature. The script exits with an error unless every Dvergr has one and the Greydwarf has none. Suits, hair and beards are random, so repeat the run to see other combinations.

## Frosted creatures

```bash
SNOWLAB_FROST=1 SNOWLAB_TIMEOUT=420 tools/SnowLab/run.sh /tmp/frost
```

The bench shows every creature in the game in turn from two sides, eight to a sheet, in `frost-00.png` and onwards. `frost.txt` lists the sheet, position, faction and materials of each one. The script exits with an error if a Deep North creature has frost, or if any other creature or its ragdoll has none or loses it with stars. `SNOWLAB_MOBS=Boar,Troll` limits the run to the named prefabs.

## Boss lantern

```bash
SNOWLAB_LANTERN=1 SNOWLAB_TIMEOUT=300 tools/SnowLab/run.sh tools/SnowLab/shots-lantern
```

The bench checks the starter kit, the recipe and the hidden map. It then sets the eight defeat keys in turn and compares the direction of the beam with the position of each altar. `lantern.txt` lists the results, and the script exits with an error if a check fails. The screenshots show the beam from three sides at night and on a clear morning. It also measures the height of the hand and the tilt of the lantern while the character stands, runs, and runs with a shield and with a sword (`Lantern-hand-*.png`). With `SNOWLAB_WALK=1`, the character starts with the lantern in hand.

## Ice crystals

```bash
SNOWLAB_CRYSTALS=1 SNOWLAB_TIMEOUT=500 tools/SnowLab/run.sh /tmp/crystals
```

The bench keeps the natural terrain and vegetation, visits nine distances from 200 to 9,400 m, counts the generated crystals and captures the nearest one at each stop. It then clears a spot near the start, hits a crystal with a sword, an axe and a stone pickaxe, and throws dynamite at another. `crystals.txt` lists the results, and the script exits with an error if a check fails.

## Scrap piles

```bash
SNOWLAB_SCRAP=1 SNOWLAB_TIMEOUT=500 tools/SnowLab/run.sh /tmp/scrap
```

The bench keeps the natural terrain and vegetation, visits all 20 places in the third ring and checks that each has exactly one pile. It captures the first four and mines out the first with a bronze pickaxe. `scrap.txt` lists the results, and the script exits with an error if a check fails.

## Abbys and female draugr

```bash
SNOWLAB_UNDEAD=1 SNOWLAB_TIMEOUT=400 tools/SnowLab/run.sh /tmp/undead
```

The bench lets an Abbys and then eight female draugr attack the player, records every blow, and checks the drops. It then draws 3,000 species for each zone. `undead.txt` lists the results, and the script exits with an error if a check fails. With `SNOWLAB_WALK=1`, one of each stands 20 m north of the character.

## Mountain slopes

With `SNOWLAB_MOUNTAINS=1`, the bench keeps the terrain of the SnowLab seed, disables vegetation and moves the player to the southern slope of the ridge at X = 1184, Z = −3200. The camera captures five views from distances of 6 to 550 m. To look around freely, add `SNOWLAB_WALK=1`.

```bash
SNOWLAB_MOUNTAINS=1 SNOWLAB_MOD=/path/to/old/build tools/SnowLab/run.sh tools/SnowLab/shots-original
SNOWLAB_MOUNTAINS=1 tools/SnowLab/run.sh tools/SnowLab/shots-final
```

To compare them, open [compare.html#mountains](compare.html#mountains). The bench does not create material and building reports for these shots.

## Deep snow

```bash
SNOWLAB_DRIFTS=1 tools/SnowLab/run.sh /tmp/drifts
SNOWLAB_DRIFTS=1 SNOWLAB_VANILLA=1 tools/SnowLab/run.sh /tmp/drifts-vanilla
SNOWLAB_DRIFTS=sites SNOWLAB_TIMEOUT=400 tools/SnowLab/run.sh /tmp/drifts-sites
```

The first run keeps the natural terrain and vegetation and captures the snow at 130, 450, 1,500, 5,000, 8,000 and 9,000 m from the center, before and after a trench is trodden. `drifts.txt` records the depth mask (1 is 2.1 m of snow) and the share of ground where building is allowed. At 1,500 m the bench also drops a gift and walks a boar through the snow. The script exits with an error if either stays buried.

At 8,000 m the view crosses the line where the game's terrain shader starts raising snow by itself, so a seam would show in `Border-side.png`. With `SNOWLAB_VANILLA=1` the bench removes the mod's patches and captures the original Deep North for comparison.

The `sites` run visits the two starting houses, the eight boss locations and six kinds of ruins, villages and entrances. `buried.txt` lists interactive objects whose top is less than 0.3 m above the snow, with the mask and height for each. `SNOWLAB_TIMEOUT` raises the default limit of 180 seconds.

## Comparing buildings and trees

To view two series, put the original PNG files in `tools/SnowLab/shots-original` and the new ones in `tools/SnowLab/shots-final`, then open [compare.html](compare.html) in a browser. The arrows switch between pairs, and clicking a screenshot opens it at its original size.

```bash
SNOWLAB_MOD=/path/to/old/build tools/SnowLab/run.sh tools/SnowLab/shots-original
tools/SnowLab/run.sh
```
