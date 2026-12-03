# Vanilla Fishing Multiplayer

This example covers the Vanilla Fishing Expanded job used when Odyssey is disabled. A catch belongs to the original fisher's colony.

The add-on opens `Multiplayer.ProductionScope(fisher)` before the mod creates and places a catch. The host assigns ownership when `ThingMaker.MakeThing` creates the fish, before it can stack with another item. Existing stacks keep their owners when placement moves them aside. The finalizer closes the scope even if the native callback fails. Mod authors can use the same API with a `using` block around their own item creation and placement. [View the source](Source/CatchOwnership.cs)

Build the project and install the add-on on the host and each guest after Vanilla Fishing Expanded and Rimworld Multiplayer. This example requires a Multiplayer build with API 8 production scope support.
