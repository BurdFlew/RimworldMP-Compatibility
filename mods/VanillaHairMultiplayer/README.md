# Vanilla Hair Multiplayer

This example keeps the original Vanilla Hair Expanded barber table and its native dialog. The player who orders the job sees their own preview. Confirm sends the chosen hair, beard, and color to the host. The original barber job applies the style when it finishes.

- `RegisterWindowRule` lets the requested native dialog open on the player's game. The native portrait draws a local copy of the pawn under `LocalScope`, so the live pawn can keep ticking and be saved while the preview is open.
- `RegisterPlayerHandler` and `SendToPlayer` deliver the current barber job to the player responsible for it. The add-on reads waiting jobs from the native save.
- `RegisterAction` and `RequestAction` send Confirm or Cancel to the host. The action checks the player, pawn, table, and current job before advancing that job.

Build with `dotnet build mods/VanillaHairMultiplayer/Source/VanillaHairMultiplayer.csproj -c Release`. Install the built add-on on the host and every guest, after Vanilla Hair Expanded and Rimworld Multiplayer. The host needs the public player messaging, window rules, and action APIs.

Tested on RimWorld 1.7.5028 rev893 and a Multiplayer 0.54 candidate. The check covered hairstyle selection in separate colonies, two returning guests, and an old save with two waiting barber jobs and a first-time late guest.
