using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using RimworldMultiplayer.Api;
using Verse;

namespace DoctorScrubsMultiplayer;

[StaticConstructorOnStartup]
internal static class ScrubsGraphics
{
    private static readonly ConditionalWeakTable<Pawn, WornScrubs> Graphics = new();
    private static readonly ThingDef? Scrubs = DefDatabase<ThingDef>.GetNamedSilentFail("VAE_Apparel_DoctorScrubs");

    private sealed class WornScrubs(int id)
    {
        internal int Id = id;
    }

    static ScrubsGraphics()
    {
        if (Scrubs == null || !Multiplayer.Available || !Multiplayer.Supports(nameof(Multiplayer.LocalScope)))
            return;
        new Harmony("rimworldmultiplayer.doctorscrubs").Patch(
            AccessTools.DeclaredMethod(typeof(Pawn), nameof(Pawn.DynamicDrawPhaseAt)),
            prefix: new HarmonyMethod(typeof(ScrubsGraphics), nameof(BeforeDraw)));
    }

    private static void BeforeDraw(Pawn __instance, DrawPhase __0)
    {
        if (__0 != DrawPhase.EnsureInitialized || !__instance.Spawned || !Multiplayer.InSession || Multiplayer.IsHost)
            return;

        var apparel = __instance.apparel?.WornApparel.FirstOrDefault(item => item.def == Scrubs);
        int id = apparel?.thingIDNumber ?? 0;
        if (Graphics.TryGetValue(__instance, out var seen))
        {
            if (seen.Id == id)
                return;
            seen.Id = id;
        }
        else
        {
            if (id == 0)
                return;
            Graphics.Add(__instance, new WornScrubs(id));
        }

        // Refresh this screen once the authoritative worn list changes.
        using var local = Multiplayer.LocalScope();
        __instance.Drawer.renderer.SetAllGraphicsDirty();
    }
}
