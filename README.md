# SuperLiteLethal

A client-side BepInEx 5 mod that reduces lag in Lethal Company without lowering image quality.

## Installation

Put `SuperLiteLethal-<version>.dll` into `BepInEx/plugins`. Remove the DLL of any older version first.
Run the game once, then change settings in `BepInEx/config/me.strictpvp.superlitelethal.cfg`.

## Building

```
dotnet build -c Release -p:BepInExCore=<path to BepInEx/core> -o out
```

To build against an installed game, add `-p:Managed=<path to Lethal Company_Data/Managed>`. Otherwise the `LethalCompany.GameLibs.Steam` package from NuGet is used.

Every push to `main` is built by GitHub Actions and uploaded to the `latest` pre-release, replacing the previous build.
