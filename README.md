# SuperLiteLethal

A client-side BepInEx 5 mod that reduces lag in Lethal Company without lowering image quality.

## Installation

Put `SuperLiteLethal-<version>.dll` into `BepInEx/plugins`. Remove the DLL of any older version first.
Run the game once, then change settings in `BepInEx/config/me.strictpvp.superlitelethal.cfg`.

## Performance

Version 0.27.1 with default settings against the same game without the mod. Lower is better.

### Frame cost

| Scene | Without mod | With mod | Change | Speed |
|---|---:|---:|---:|---:|
| Ship | 550.7 ms | 350.6 ms | -36% | 1.57x |
| Dense forest (Vow) | 909.9 ms | 770.2 ms | -15% | 1.18x |
| Dungeon | 673.6 ms | 403.2 ms | -40% | 1.67x |

**The test machine has no graphics card**, so the CPU also does all the work of the GPU. That is why these times are so long. Compare the two columns, not the milliseconds. Gains on a real graphics card will differ.

### CPU cost per frame

Without the time spent waiting for the picture. The game view was reduced to 160x90 for this table so that the software rendering disturbs it less.

| Work | Ship | Forest | Dungeon |
|---|---:|---:|---:|
| Rendering | 10.02 → 8.54 ms | 7.23 → 6.12 ms | 7.77 → 5.86 ms |
| Physics | 0.93 → 0.71 ms | 1.69 → 1.36 ms | 1.91 → 1.38 ms |
| Scripts | 0.97 → 1.00 ms | 2.79 → 2.37 ms | 2.16 → 1.71 ms |
| Animation | 1.39 → 0.69 ms | 1.99 → 0.93 ms | 1.90 → 0.85 ms |
| UI layout | 0.27 → 0.29 ms | 0.31 → 0.44 ms | 0.28 → 0.34 ms |
| Everything else | 1.90 → 1.42 ms | 6.13 → 5.01 ms | 3.36 → 2.78 ms |
| **Total** | **15.48 → 12.65 ms** | **20.14 → 16.23 ms** | **17.38 → 12.92 ms** |
| **Change** | **-18%** | **-19%** | **-26%** |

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
- The two runs differed by up to 12% in frame cost, so small differences mean little.

## Building

```
dotnet build -c Release -p:BepInExCore=<path to BepInEx/core> -o out
```

To build against an installed game, add `-p:Managed=<path to Lethal Company_Data/Managed>`. Otherwise the `LethalCompany.GameLibs.Steam` package from NuGet is used.

GitHub Actions builds every push to `main`. A push that raises the version is also published as a new release, and older releases stay available.
