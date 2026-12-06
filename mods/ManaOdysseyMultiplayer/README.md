# MANA Odyssey Multiplayer

This add-on routes learned and forged spells through the host. The host checks control of the caster, the learned level, the owner of a forged recipe and the original targeting conditions. It then runs Mana Odyssey's native cast order with the chosen ground cell, direction, pawn or object, line, or caster.

When you click a steerable spell while it is active, the add-on opens the original targeting picker on your game. The host checks that the same cast is still running before moving its effect.

It binds the MANA ODYSSEY 1.0.3 and 1.0.4 Workshop assemblies. It requires RimWorld 1.7 with Royalty, Harmony and a Rimworld Multiplayer build that provides host actions, the player control query and snapshot apply callbacks. Install the add-on on the host and every guest after both mods.

From the repository root, build with `dotnet build mods/ManaOdysseyMultiplayer/Source -c Release`.

On MANA ODYSSEY 1.0.4, RimWorld 1.7.5028 rev893 and a Rimworld Multiplayer 0.54 development build, the host and a guest used Spell Parry on themselves, aimed Mending Water at an existing pawn, and drew both endpoints of Wind Wall. Fireball and Flame Lance also passed. The host and guest each inscribed a native Spellforge recipe, kept the same spell and point balance when the save reopened, and cast the restored spell. Each author also hid, showed and deleted their spell in the native book. Delete refunded the original mage once and removed the generated spell definition on the host and both guests.

The host and a guest redirected an active Sun Lance after reopening the save. The host, original guest and late guest each used Cloud Litter to move the selected steel, and all three games saw it arrive. The late guest received both existing level-one Spellforge spells on the first connection. Both original authors cast their spells after the save reopened and both guests returned.

Guests can see Sun Lance's fire without seeing the beam. Corpse targets, other held spells, solely artefact-granted powers, the Magic Council, summons and published Multiplayer builds need separate checks.
