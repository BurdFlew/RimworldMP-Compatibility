# MANA Odyssey Multiplayer

This add-on routes learned and forged spells through the host. The host checks control of the caster, the learned level, the owner of a forged recipe and the original targeting conditions. It then runs Mana Odyssey's native cast order with the chosen ground cell, direction, pawn or object, line, or caster.

It binds the MANA ODYSSEY 1.0.3 and 1.0.4 Workshop assemblies. It requires RimWorld 1.7 with Royalty, Harmony and a Rimworld Multiplayer build that provides host actions, the player control query and snapshot apply callbacks. Install the add-on on the host and every guest after both mods.

From the repository root, build with `dotnet build mods/ManaOdysseyMultiplayer/Source -c Release`.

On MANA ODYSSEY 1.0.4, RimWorld 1.7.5028 rev893 and a Rimworld Multiplayer 0.54 development build, the host and a guest used Spell Parry on themselves, aimed Mending Water at an existing pawn, and drew both endpoints of Wind Wall. Fireball and Flame Lance also passed. The host and guest each inscribed a native Spellforge recipe, kept the same spell and point balance when the save reopened, and cast the restored spell. Each author also hid, showed and deleted their spell in the native book. Delete refunded the original mage once and removed the generated spell definition on the host and both guests.

Steering held spells, solely artefact-granted powers, non-pawn object targets, the Magic Council and other mod systems need separate checks.
