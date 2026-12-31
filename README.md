# SuperLiteLethal

A client-side BepInEx 5 mod that reduces lag in Lethal Company without lowering image quality by default.

## Installation

Put `SuperLiteLethal-<version>.dll` into `BepInEx/plugins`. Remove the DLL of any older version first.
Run the game once, then change settings in `BepInEx/config/me.strictpvp.superlitelethal.cfg`.

## Render quality

In the `[GPU]` section, set `RenderQuality` and restart the game. This setting applies to the active game camera.

| Value | What changes |
|---|---|
| `Original` (default) | Keeps the existing effects and applies the automatic optimizations. |
| `Performance` | Disables screen-space reflections, global illumination and ambient occlusion, plus contact shadows, motion blur and depth of field. |
| `Minimum` | Also disables shadow maps, screen-space shadows, bloom and subsurface scattering. Light can appear to shine through walls. |

Only effects that were active can save rendering time. These presets leave fog and render resolution alone.

## Selected CPU settings

These options are on by default under `[CPU]`. Restart after changing them.

- `SkipRedundantUpdates` also reuses unchanged numeric labels and skips writing identical HUD opacity values. Custom number formats still use the game's formatter.
- `FasterLayoutSorting` reuses hierarchy depths within a single Unity UI layout sort.
- `CacheParameterIds` converts constant animator and material names to Unity IDs when patching the game. Turn it off if another mod needs to intercept the string overloads.
- `CacheSceneSearches` also covers radar entrance positions, elevator and dropship searches, and repeated scans for water on dry moons. Results are dropped as soon as a scene loads or a vehicle, elevator, dropship or entrance appears.

## Performance

Version 0.30.6 with default settings against the same game without the mod. Lower is better.

### Frame cost

| Scene | Without mod | With mod | Change | Speed |
|---|---:|---:|---:|---:|
| Ship | 667.2 ms | 394.4 ms | -41% | 1.69x |
| Dense forest (Vow) | 1119.7 ms | 936.3 ms | -16% | 1.20x |
| Dungeon | 781.5 ms | 524.6 ms | -33% | 1.49x |

**The test machine has no graphics card**, so the CPU also does all the work of the GPU. That is why these times are so long. Compare the two columns, not the milliseconds. Gains on a real graphics card will differ.

### CPU cost per frame

Without the time spent waiting for the picture. The game view was reduced to 160x90 for this table so that the software rendering disturbs it less.

| Work | Ship | Forest | Dungeon |
|---|---:|---:|---:|
| Rendering | 13.02 → 6.13 ms | 9.25 → 7.92 ms | 9.81 → 7.44 ms |
| Physics | 1.23 → 0.83 ms | 2.16 → 1.85 ms | 2.31 → 1.85 ms |
| Scripts | 1.24 → 1.25 ms | 3.61 → 3.22 ms | 2.68 → 2.37 ms |
| Animation | 1.77 → 0.87 ms | 2.66 → 1.19 ms | 2.53 → 1.14 ms |
| UI layout | 0.34 → 0.38 ms | 0.38 → 0.54 ms | 0.35 → 0.36 ms |
| Everything else | 2.32 → 2.14 ms | 6.71 → 6.88 ms | 4.19 → 3.79 ms |
| **Total** | **19.92 → 11.61 ms** | **24.77 → 21.59 ms** | **21.87 → 16.95 ms** |
| **Change** | **-42%** | **-13%** | **-23%** |

### Memory

During the same runs on Vow. The first row is the highest value of a run through all three scenes, averaged over two runs of each. The second row was read after landing.

| | Without mod | With mod | Change |
|---|---:|---:|---:|
| Whole game process | 5.03 GB | 3.86 GB | -23% |
| Allocated by Unity | 1127 MB | 643 MB | -43% |

Without a graphics card, textures and other graphics data are part of the first row.

### Test environment

| | |
|---|---|
| Machine | Cloud container, 4 virtual cores of an Intel Xeon at 2.30 GHz, 16 GB RAM |
| Graphics | None. Software rendering with llvmpipe (Mesa 25.2.8, LLVM 20.1.2) |
| System | Ubuntu 24.04.5, Wine 9.0 with DXVK |
| Game | v81, BepInEx 5, no other gameplay or performance mods |
| Picture | 1920x1080 window, 1280x720 game view, post-processing and volumetric fog off |

### Method

- Both versions used the same moon, map seed, time of day and camera position, with one physics step per frame.
- The game ran three times with the mod and four times without it, in turns. The tables show the average of the runs, each of which is a median over 30 frames (frame cost) or 150 frames (CPU cost).
- Runs of the same version differed by up to 15% in frame cost and 26% in CPU cost, so small differences mean little.

## Building

```
dotnet build -c Release -p:BepInExCore=<path to BepInEx/core> -o out
```

To build against an installed game, add `-p:Managed=<path to Lethal Company_Data/Managed>`. Otherwise the `LethalCompany.GameLibs.Steam` package from NuGet is used.

GitHub Actions builds every push to `main`. A push that raises the version is also published as a new release, and older releases stay available.
