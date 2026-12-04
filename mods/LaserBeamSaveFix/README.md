# Laser Beam Save Fix

[Download the tested add-on](https://github.com/General1337/RimworldMP-Compatibility/raw/refs/heads/main/mods/LaserBeamSaveFix/LaserBeamSaveFix.zip). Extract the `LaserBeamSaveFix` folder into RimWorld's `Mods` folder. Everyone in the multiplayer session should enable it after Vanilla Weapons Expanded - Laser.

The add-on preserves an active beam's visual style and remaining lifetime across save and reload. A beam from an older save with missing projectile and style data is skipped when drawing and removed by the framework on tick.

To build the source, run `dotnet build Source/LaserBeamSaveFix.csproj -c Release` here using the .NET 10 SDK. The project uses public game and Harmony reference packages and retrieves the pinned Vanilla Expanded Framework compiler reference. The install needs `About/About.xml` and `Assemblies/LaserBeamSaveFix.dll`.
