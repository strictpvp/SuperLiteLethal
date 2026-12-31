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

Version 0.29.1 with default settings against the same game without the mod. Lower is better.

### Frame cost

| Scene | Without mod | With mod | Change | Speed |
|---|---:|---:|---:|---:|
| Ship | 668.0 ms | 375.1 ms | -44% | 1.78x |
| Dense forest (Vow) | 1119.2 ms | 876.8 ms | -22% | 1.28x |
| Dungeon | 751.8 ms | 499.1 ms | -34% | 1.51x |

**The test machine has no graphics card**, so the CPU also does all the work of the GPU. That is why these times are so long. Compare the two columns, not the milliseconds. Gains on a real graphics card will differ.

### CPU cost per frame

Without the time spent waiting for the picture. The game view was reduced to 160x90 for this table so that the software rendering disturbs it less.

| Work | Ship | Forest | Dungeon |
|---|---:|---:|---:|
| Rendering | 13.41 → 6.72 ms | 9.52 → 7.74 ms | 9.64 → 7.21 ms |
| Physics | 1.15 → 0.81 ms | 2.05 → 1.68 ms | 2.25 → 1.79 ms |
| Scripts | 1.25 → 1.25 ms | 3.40 → 2.87 ms | 2.83 → 2.44 ms |
| Animation | 1.73 → 0.86 ms | 2.62 → 1.17 ms | 2.46 → 1.10 ms |
| UI layout | 0.34 → 0.38 ms | 0.38 → 0.54 ms | 0.36 → 0.34 ms |
| Everything else | 2.50 → 2.13 ms | 6.54 → 6.15 ms | 4.05 → 3.47 ms |
| **Total** | **20.38 → 12.14 ms** | **24.50 → 20.15 ms** | **21.59 → 16.36 ms** |
| **Change** | **-40%** | **-18%** | **-24%** |

### Memory

During the same runs on Vow. The first row is the highest value of a run through all three scenes, with one run without the mod and two with it. The second row was read after landing.

| | Without mod | With mod | Change |
|---|---:|---:|---:|
| Whole game process | 4.97 GB | 3.85 GB | -23% |
| Allocated by Unity | 1128 MB | 643 MB | -43% |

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
- The game ran twice with the mod and twice without it, in turns. The tables show the average of the two runs, each of which is a median over 30 frames (frame cost) or 150 frames (CPU cost).
- The two runs differed by up to 10% in frame cost and 8% in CPU cost, so small differences mean little.

## Building

```
dotnet build -c Release -p:BepInExCore=<path to BepInEx/core> -o out
```

To build against an installed game, add `-p:Managed=<path to Lethal Company_Data/Managed>`. Otherwise the `LethalCompany.GameLibs.Steam` package from NuGet is used.

GitHub Actions builds every push to `main`. A push that raises the version is also published as a new release, and older releases stay available.
