# NorthAdventures assets

Open `AssetProject` in Unity 6000.0.75f1 with Linux Build Support and Windows Build Support (Mono) and select **North Adventures → Build assets**. The same build can be started from the repository root with

```bash
"$HOME/Unity/Hub/Editor/6000.0.75f1/Editor/Unity" \
  -batchmode -quit -projectPath "$PWD/AssetProject" -buildTarget StandaloneLinux64 \
  -executeMethod NorthAssets.Build -logFile -
```

The builder reads ZIP files from `NorthAdventures/models` and MP3 files from `NorthAdventures/sounds`, creates prefabs and copies of the recordings in `AssetProject/Assets/Generated`, and checks that they load by name from the finished bundles. Running it again overwrites the generated files.

One run builds `northadventures_winter` in both `Build/win-x64` (Direct3D 11 and Vulkan) and `Build/linux-x64` (OpenGL Core and Vulkan). The Release build embeds both bundles in `NorthAdventures.dll`. The plugin loads the one for the current operating system. The bundle in `LocalOnly` stays in the project.

## Snow

`northadventures_winter` includes the `NorthLeaves` shader for a copy of the foliage texture, `NorthSnow` for rocks and buildings, `NorthFrost` for the rime and snow on creatures, `NorthGlow` for cooling the emission textures of Ashlands creatures, and `NorthFlame` for the fire inside the sled stove. After changing `.shader` files, rebuild the bundle and the plugin. [SnowLab](../tools/SnowLab/README.md) lets you compare the result in the game client.

## Sounds

Both winter bundles include both recordings. Unity imports them as mono for positional audio. The source MP3 files remain stereo.

| Name for `LoadAsset<AudioClip>` | Event | Length in Unity | Source MP3 |
| --- | --- | --- | --- |
| `NA_SantaGreeting` | Santa on the ground | 5.12 s | `331333__metaepitome__santa-claus-merry-christmas-ho-ho-ho.mp3` |
| `NA_SleighFlyby` | Low sleigh flyby | 28.19 s | `551326__sounds-mp3__santa-claus-laughing.mp3` |

## Models

Run `blender --background --factory-startup --python tools/SledModel/sled.py` from the repository root to regenerate `NA_Sled.zip` before rebuilding the bundle. The sled faces +Z, with the runner soles at Y = 0. All wood, including the modules' boards and barrel, uses the material slot `NA_SledWood`. The plugin replaces that slot with the cart material and displays up to four cargo crates from the game. The other textures are shrunk to the cart texture's pixel size and imported without filtering. Blender previews use the fallback wood and show all five modules. The stove, embers, sleeping shelf, rear workbench, cauldron and mead kit are separate meshes. Keep their origins aligned with the sled so hammer previews snap to the correct positions.

| Name for `LoadAsset<GameObject>` | Size | Origin |
| --- | --- | --- |
| `NA_SantaHat` | brim width 0.30 m | center of the brim |
| `NA_GiftBox` | height with bow 0.50 m | center of the bottom |
| `NA_EvilSanta` | height with horns 2.40 m | between the feet at ground level |

The hat, gift and sled are in both winter bundles. The monster faces +Z and is stored in `Build/LocalOnly/northadventures_evilsanta`. The sizes are provisional. All three prefabs are static, with unit scale and no colliders or game logic. To be animated, the monster will need a weighted skeleton.

In the monster archive `VLEQLYE4LRTRO69EG9RCQ36TL_FBX.zip`, the `License.txt` file states "Personal Use only (Students)". A copy is stored next to the local bundle. Before publishing the mod or the source archives, check the distribution rights for all three models. The hat and gift archives contain no licenses.
