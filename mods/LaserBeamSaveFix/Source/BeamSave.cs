using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using VEF.Weapons;
using Verse;

namespace LaserBeamSaveFix;

[StaticConstructorOnStartup]
internal static class BeamSave
{
    private const string GraphicName = "VWELBeamGraphic";
    private const string DefinitionKey = "ctLaserBeamVisualDef";
    private static readonly ConditionalWeakTable<Thing, LaserBeamDef> SavedDefinitions = new();
    private static readonly Type? GraphicType = AccessTools.TypeByName("VEF.Weapons.LaserBeamGraphic");
    private static readonly FieldInfo? Projectile = AccessTools.DeclaredField(GraphicType, "laserBeam");

    static BeamSave()
    {
        var expose = AccessTools.DeclaredMethod(GraphicType, nameof(Thing.ExposeData));
        var definition = AccessTools.DeclaredPropertyGetter(GraphicType, "LaserBeamDef");
        var draw = AccessTools.DeclaredMethod(GraphicType, "DrawAt", new[] { typeof(Vector3), typeof(bool) });
        if (Projectile?.FieldType != typeof(LaserBeam) || expose is null || definition?.ReturnType != typeof(LaserBeamDef) || draw is null)
        {
            Log.Error("[LaserBeamSaveFix] The installed Vanilla Expanded Framework laser beam methods have changed.");
            return;
        }

        var patches = new Harmony("rimworldmultiplayer.laserbeamsavefix");
        patches.Patch(expose, postfix: new HarmonyMethod(typeof(BeamSave), nameof(ExposeDefinition)));
        patches.Patch(definition, postfix: new HarmonyMethod(typeof(BeamSave), nameof(UseSavedDefinition)));
        patches.Patch(draw, prefix: new HarmonyMethod(typeof(BeamSave), nameof(DrawResolvedBeam)));
    }

    private static bool IsLaserGraphic(Thing beam) => beam.def?.defName == GraphicName;

    private static LaserBeamDef? GetDefinition(Thing beam)
    {
        // The destroyed projectile remains readable until the game serializes its reference.
        var original = (LaserBeam?)Projectile!.GetValue(beam);
        if (original?.def is LaserBeamDef definition)
            return definition;
        return SavedDefinitions.TryGetValue(beam, out var saved) ? saved : null;
    }

    private static void ExposeDefinition(Thing __instance)
    {
        if (!IsLaserGraphic(__instance))
            return;

        if (Scribe.mode == LoadSaveMode.Saving)
        {
            var definition = GetDefinition(__instance);
            Scribe_Defs.Look(ref definition, DefinitionKey);
        }
        else if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            LaserBeamDef? definition = null;
            Scribe_Defs.Look(ref definition, DefinitionKey);
            SavedDefinitions.Remove(__instance);
            if (definition is not null)
                SavedDefinitions.Add(__instance, definition);
        }
    }

    private static void UseSavedDefinition(Thing __instance, ref LaserBeamDef __result)
    {
        if (__result is null && IsLaserGraphic(__instance) && SavedDefinitions.TryGetValue(__instance, out var saved))
            __result = saved;
    }

    // Older saves can lack both references. Stock Tick removes those orphaned visuals.
    private static bool DrawResolvedBeam(Thing __instance) => !IsLaserGraphic(__instance) || GetDefinition(__instance) is not null;
}
