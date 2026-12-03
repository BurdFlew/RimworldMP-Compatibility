using System.Reflection;
using HarmonyLib;
using RimworldMultiplayer.Api;
using Verse;
using Verse.AI;

namespace VanillaFishingMultiplayer;

[StaticConstructorOnStartup]
internal static class CatchOwnership
{
    private static readonly FieldInfo? DriverField;

    static CatchOwnership()
    {
        if (!Multiplayer.Supports(nameof(Multiplayer.ProductionScope)))
            return;

        // The no-Odyssey variant makes and spawns its catch in this native
        // job callback. Check the body before wrapping a compiler-generated name.
        var driverType = AccessTools.TypeByName("VCE_Fishing.JobDriver_Fish");
        if (driverType == null)
            return;

        var closure = driverType.GetNestedType("<>c__DisplayClass13_0", BindingFlags.NonPublic);
        var output = closure == null ? null
            : AccessTools.DeclaredMethod(closure, "<MakeNewToils>b__3", Type.EmptyTypes);
        DriverField = closure == null ? null : AccessTools.Field(closure, "<>4__this");
        if (output == null || DriverField?.FieldType != driverType || !CreatesAndPlacesCatch(output))
        {
            Log.Warning("[Vanilla Fishing Multiplayer] The catch callback changed. Fishing support was skipped.");
            return;
        }

        new Harmony("rimworldmultiplayer.vanillafishing").Patch(output,
            prefix: new HarmonyMethod(typeof(CatchOwnership), nameof(BeforeCatch)),
            finalizer: new HarmonyMethod(typeof(CatchOwnership), nameof(AfterCatch)));
    }

    private static bool CreatesAndPlacesCatch(MethodInfo method)
    {
        var calls = PatchProcessor.GetOriginalInstructions(method)
            .Select(instruction => instruction.operand).OfType<MethodInfo>().ToArray();
        return calls.Any(call => call.DeclaringType == typeof(ThingMaker) && call.Name == nameof(ThingMaker.MakeThing))
            && calls.Any(call => call.DeclaringType == typeof(GenSpawn) && call.Name == nameof(GenSpawn.Spawn));
    }

    private static void BeforeCatch(object __instance, out IDisposable? __state)
    {
        __state = Multiplayer.IsHost && DriverField?.GetValue(__instance) is JobDriver driver
            && driver.pawn is { } fisher ? Multiplayer.ProductionScope(fisher) : null;
    }

    private static void AfterCatch(IDisposable? __state) => __state?.Dispose();
}
