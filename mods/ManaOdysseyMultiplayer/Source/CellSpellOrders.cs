using System.Reflection;
using HarmonyLib;
using RimworldMultiplayer.Api;
using Verse;

namespace ManaOdysseyMultiplayer;

[StaticConstructorOnStartup]
internal static class CellSpellOrders
{
    private const string Package = "jellycreative.amanaodyssey";
    private const string PatchId = "rimworldmultiplayer.manaodyssey";
    private static readonly HashSet<Guid> SupportedAssemblies = new()
    {
        new("aba3c2e4-bbf7-42d9-9516-79d2a61c2266"), // 1.0.3
        new("7a80e629-2800-41c1-8bc4-8298ee9d06bb"), // 1.0.4
    };
    private static readonly Bindings? Native;
    private static readonly string? ActionId;
    [ThreadStatic]
    private static bool applyingOrder;

    static CellSpellOrders()
    {
        if (!Multiplayer.Available ||
            !Multiplayer.Supports(nameof(Multiplayer.RegisterAction)) ||
            !Multiplayer.Supports(nameof(Multiplayer.ControlRefusal)))
            return;

        var assembly = LoadedModManager.RunningModsListForReading
            .Where(mod => string.Equals(mod.PackageIdPlayerFacing, Package, StringComparison.OrdinalIgnoreCase))
            .SelectMany(mod => mod.assemblies.loadedAssemblies)
            .FirstOrDefault(candidate => SupportedAssemblies.Contains(candidate.ManifestModule.ModuleVersionId));
        if (assembly == null) return;

        Native = Bindings.From(assembly);
        if (Native == null) return;

        ActionId = Multiplayer.RegisterAction(typeof(CellSpellOrders), nameof(CastAtCell),
            policy: ActionPolicy.CancelNullArguments);
        if (string.IsNullOrEmpty(ActionId)) return;

        new Harmony(PatchId).Patch(Native.Order,
            prefix: new HarmonyMethod(typeof(CellSpellOrders), nameof(SendPlayerOrder)));
    }

    private static bool SendPlayerOrder(object __0, LocalTargetInfo __1, LocalTargetInfo __2)
    {
        if (!Multiplayer.InSession || applyingOrder || Native is not { } native ||
            !__1.IsValid || __1.HasThing || __2.IsValid ||
            native.ContextCaster.GetValue(__0) is not Pawn { Map: { } map } caster ||
            native.ContextSpell.GetValue(__0) is not Def spell ||
            !native.IsLearnedCellSpell(caster, spell))
            return true;

        if (Multiplayer.CanControl(Multiplayer.LocalPlayer, caster))
        {
            var cell = __1.Cell;
            Multiplayer.RequestAction(ActionId!, 1, new object?[] { caster, map, spell.defName, cell.x, cell.z });
        }
        // Only the host creates the job and its matching native spell request.
        return false;
    }

    private static bool CastAtCell(Pawn caster, Map map, string spellName, int x, int z)
    {
        if (Native is not { } native || !Multiplayer.IsHost || !caster.Spawned || caster.Map != map ||
            !Multiplayer.CanControl(Multiplayer.CurrentPlayer, caster) || spellName.Length > 128)
            return false;

        var cell = new IntVec3(x, 0, z);
        if (!cell.InBounds(map) ||
            GenDefDatabase.GetDefSilentFail(native.SpellType, spellName, false) is not Def spell ||
            !native.IsLearnedCellSpell(caster, spell) ||
            native.CanCast.Invoke(null, new object?[] { caster, spell, null }) is not true ||
            native.ContextFor.Invoke(null, new object[] { caster, spell }) is not { } context)
            return false;

        var target = new LocalTargetInfo(cell);
        if (native.CanAim.Invoke(null, new[] { context, (object)target }) is not true)
            return false;

        applyingOrder = true;
        try
        {
            native.Order.Invoke(null, new[] { context, (object)target, LocalTargetInfo.Invalid });
        }
        finally
        {
            applyingOrder = false;
        }
        return true;
    }

    private sealed record Bindings(Type SpellType, Type CoreType, FieldInfo ContextCaster, FieldInfo ContextSpell,
        FieldInfo Cast, FieldInfo Aim, MethodInfo LevelOf, MethodInfo CanCast, MethodInfo ContextFor,
        MethodInfo CanAim, MethodInfo Order)
    {
        internal bool IsLearnedCellSpell(Pawn caster, Def spell) =>
            spell.GetType() == SpellType &&
            !spell.defName.StartsWith("MO_Forged_", StringComparison.Ordinal) &&
            Cast.GetValue(spell) is { } cast &&
            Aim.GetValue(cast)?.ToString() is "Point" or "Direction" &&
            caster.AllComps.FirstOrDefault(CoreType.IsInstanceOfType) is { } core &&
            LevelOf.Invoke(core, new object[] { spell }) is int level && level > 0;

        internal static Bindings? From(Assembly assembly)
        {
            var spell = assembly.GetType("ManaOdyssey.SpellDef");
            var core = assembly.GetType("ManaOdyssey.Core.CompManaCore");
            var context = assembly.GetType("ManaOdyssey.SpellContext");
            var aiming = assembly.GetType("ManaOdyssey.ManaAim");
            var utility = assembly.GetType("ManaOdyssey.ManaCastUtility");
            if (spell == null || core == null || context == null || aiming == null || utility == null)
                return null;

            var contextCaster = AccessTools.DeclaredField(context, "caster");
            var contextSpell = AccessTools.DeclaredField(context, "spell");
            var cast = AccessTools.DeclaredField(spell, "cast");
            var aim = cast == null ? null : AccessTools.DeclaredField(cast.FieldType, "aim");
            var level = AccessTools.DeclaredMethod(core, "LevelOf", new[] { spell });
            var canCast = AccessTools.DeclaredMethod(utility, "CanCast",
                new[] { typeof(Pawn), spell, typeof(string).MakeByRefType() });
            var contextFor = AccessTools.DeclaredMethod(utility, "ContextFor", new[] { typeof(Pawn), spell });
            var canAim = AccessTools.DeclaredMethod(aiming, "CanAim", new[] { context, typeof(LocalTargetInfo) });
            var order = AccessTools.DeclaredMethod(aiming, "Order",
                new[] { context, typeof(LocalTargetInfo), typeof(LocalTargetInfo) });
            if (contextCaster?.FieldType != typeof(Pawn) || contextSpell?.FieldType != spell ||
                cast == null || aim == null || level is not { IsStatic: false } || level.ReturnType != typeof(int) ||
                canCast is not { IsStatic: true } || canCast.ReturnType != typeof(bool) ||
                contextFor is not { IsStatic: true } || contextFor.ReturnType != context ||
                canAim is not { IsStatic: true } || canAim.ReturnType != typeof(bool) ||
                order is not { IsStatic: true } || order.ReturnType != typeof(void))
                return null;

            return new(spell, core, contextCaster, contextSpell, cast, aim, level, canCast, contextFor, canAim, order);
        }
    }
}
