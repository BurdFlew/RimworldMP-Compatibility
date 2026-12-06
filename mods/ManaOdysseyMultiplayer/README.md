# MANA Odyssey Multiplayer

Install this add-on on the host and each joined game, after MANA ODYSSEY and Rimworld Multiplayer. MANA ODYSSEY requires Royalty and Harmony.

Build from the repository root with `dotnet build mods/ManaOdysseyMultiplayer/Source -c Release`. Use the resulting add-on folder as a local RimWorld mod.

## Tested scope

On December 6, 2026, a joined player redirected Sun Lance and Cloud Titan in MANA ODYSSEY 1.0.4 on RimWorld 1.7.5028 rev893 and Workshop Multiplayer 0.54. The host and a second joined player saw the matching effects. Stop ended Cloud Titan early for everyone. A save reopened without the old Sun Lance effect.

Earlier Multiplayer 0.54 development tests covered native targeting, restoring original Spellforge recipes, refunding a deleted recipe once, and selected corpse casts. Compatibility remains partial. Council payments and letters, artefact actions, summons and other spell paths need qualification with this version.
