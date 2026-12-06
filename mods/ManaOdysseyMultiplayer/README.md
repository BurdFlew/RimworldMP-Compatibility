# MANA Odyssey Multiplayer

This add-on routes players' learned ground and directional spells through the host. It sends the caster, map and spell name with the chosen cell. The host checks control permissions, learned level and the original targeting conditions before running the game's native cast order.

It binds the MANA ODYSSEY 1.0.3 and 1.0.4 Workshop assemblies. It requires RimWorld 1.7 with Royalty, Harmony and a Rimworld Multiplayer build that provides host actions and the player control query. Install the add-on on the host and every guest after both mods.

From the repository root, build with `dotnet build mods/ManaOdysseyMultiplayer/Source -c Release`.

On MANA ODYSSEY 1.0.4, RimWorld 1.7.5028 rev893 and a Rimworld Multiplayer 0.54 development build, guests aimed and cast Fireball and Flame Lance with the original controls, and the host cast Fireball. All three games agreed on the completed casts. Their original mages kept the same spells, points and last cast records when both guests returned to a reopened save.

Self-targeting, targeting an object or pawn, two-click line targeting, steering held spells, artefact-only spells, Spellforge, the Magic Council and other mod systems need their own checks.
