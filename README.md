# SuperLiteLethal

A client-side BepInEx 5 mod that reduces lag in Lethal Company without lowering image quality.

## Installation

Put `SuperLiteLethal-<version>.dll` into `BepInEx/plugins`. Remove the DLL of any older version first.
Run the game once, then change settings in `BepInEx/config/me.strictpvp.superlitelethal.cfg`.

## Performance

Version 0.28.1 with default settings against the same game without the mod. Lower is better.

### Frame cost

| Scene | Without mod | With mod | Change | Speed |
|---|---:|---:|---:|---:|
| Ship | 745.8 ms | 380.8 ms | -49% | 1.96x |
| Dense forest (Vow) | 1356.5 ms | 975.5 ms | -28% | 1.39x |
| Dungeon | 820.7 ms | 523.0 ms | -36% | 1.57x |

**The test machine has no graphics card**, so the CPU also does all the work of the GPU. That is why these times are so long. Compare the two columns, not the milliseconds. Gains on a real graphics card will differ.

### CPU cost per frame

Without the time spent waiting for the picture. The game view was reduced to 160x90 for this table so that the software rendering disturbs it less.

| Work | Ship | Forest | Dungeon |
|---|---:|---:|---:|
| Rendering | 14.43 → 6.61 ms | 10.45 → 7.21 ms | 9.54 → 7.50 ms |
| Physics | 1.39 → 0.83 ms | 2.80 → 1.87 ms | 2.44 → 1.88 ms |
| Scripts | 1.42 → 1.25 ms | 4.03 → 3.16 ms | 2.42 → 3.17 ms |
| Animation | 2.08 → 0.86 ms | 2.88 → 1.14 ms | 2.40 → 1.13 ms |
| UI layout | 0.35 → 0.38 ms | 0.40 → 0.54 ms | 0.33 → 0.39 ms |
| Everything else | 2.35 → 1.96 ms | 5.89 → 5.39 ms | 4.20 → 3.79 ms |
| **Total** | **22.03 → 11.89 ms** | **26.43 → 19.30 ms** | **21.33 → 17.86 ms** |
| **Change** | **-46%** | **-27%** | **-16%** |

### Memory

Measured once each, after landing on Vow.

| | Without mod | With mod | Change |
|---|---:|---:|---:|
| Whole game process | 4.67 GB | 3.50 GB | -25% |
| Allocated by Unity | 1127 MB | 694 MB | -38% |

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
- The two runs differed by up to 21% in frame cost and 35% in CPU cost, so small differences mean little. Script time in the dungeon differed the most.

## Building

```
dotnet build -c Release -p:BepInExCore=<path to BepInEx/core> -o out
```

To build against an installed game, add `-p:Managed=<path to Lethal Company_Data/Managed>`. Otherwise the `LethalCompany.GameLibs.Steam` package from NuGet is used.

GitHub Actions builds every push to `main`. A push that raises the version is also published as a new release, and older releases stay available.
