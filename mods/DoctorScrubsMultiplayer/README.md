# Doctor Scrubs Multiplayer

This add-on restores the doctor scrubs texture on the joined player's screen after they use **Force wear**. The host still determines which garment is worn and applies the surgery bonus.

The add-on checks `Multiplayer.InSession` and `Multiplayer.IsHost`. When the original worn apparel changes, it refreshes the native renderer inside `Multiplayer.LocalScope()`. The refresh runs on the player's own screen. It adds no saved fields. [View the source](Source/ScrubsGraphics.cs)

Build from the repository root with `dotnet build mods/DoctorScrubsMultiplayer/Source -c Release`. Install the built add-on on the host and each guest, after Vanilla Apparel Expanded and Rimworld Multiplayer. The Multiplayer build must support `LocalScope`. [Repository build instructions](../../README.md#build)

To check your changes, equip the original scrubs on a host pawn and a guest pawn. Compare the worn texture and surgery bonus on the host, guest, and observer. Save and reconnect both guests. Use **Drop** in the original guest pawn's Gear tab and check that the texture and bonus disappear together.
