# Laser Beam Save Fix

[Download the tested add-on](https://github.com/General1337/RimworldMP-Compatibility/raw/refs/heads/main/mods/LaserBeamSaveFix/LaserBeamSaveFix.zip). Extract the `LaserBeamSaveFix` folder into RimWorld's `Mods` folder. Everyone in the multiplayer session should enable it after Vanilla Weapons Expanded - Laser.

The add-on preserves an active beam's visual style and age across save and reload. When an older save lacks both the projectile and the style data, the add-on discards the orphaned visual after the map loads.

To build the source, run `dotnet build Source/LaserBeamSaveFix.csproj -c Release` here using the .NET 10 SDK. The project uses public game and Harmony reference packages and retrieves the pinned Vanilla Expanded Framework compiler reference. The install needs `About/About.xml` and `Assemblies/LaserBeamSaveFix.dll`.
