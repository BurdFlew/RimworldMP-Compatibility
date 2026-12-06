using System.Reflection;
using HarmonyLib;
using RimworldMultiplayer.Api;
using Verse;

namespace ManaOdysseyMultiplayer;

internal static class HeldSpells
{
    private static Bindings? native;
    private static string? readAction;
    private static string? steerAction;
    private static int aimRequest;
    private static bool resumingBegin;

    internal static void Install(Assembly assembly, Harmony harmony, Type spellType, MethodInfo contextFor, MethodInfo canAim)
    {
        native = Bindings.From(assembly, spellType, contextFor, canAim);
        if (native is not { } binding) return;

        readAction = Multiplayer.RegisterAction(typeof(HeldSpells), nameof(ReadHeldJob), policy: ActionPolicy.CancelNullArguments);
        steerAction = Multiplayer.RegisterAction(typeof(HeldSpells), nameof(SteerOnHost), policy: ActionPolicy.CancelNullArguments);
        if (string.IsNullOrEmpty(readAction) || string.IsNullOrEmpty(steerAction)) return;

        harmony.Patch(binding.Begin, prefix: new HarmonyMethod(typeof(HeldSpells), nameof(BeginPlayerAim)));
    }

    private static bool BeginPlayerAim(Pawn __0, Def __1)
    {
        if (resumingBegin || !Multiplayer.InSession || native is not { } binding) return true;

        var request = ++aimRequest;
        if (__0 is not { Spawned: true, Map: { } map } pawn || __1 is not { } spell ||
            !binding.IsSteerable(spell) || !SpellOrders.Knows(pawn, spell))
            return true;
        if (!Multiplayer.CanControl(Multiplayer.LocalPlayer, pawn)) return false;

        if (Multiplayer.IsHost)
        {
            if (binding.FindRun(pawn, spell) == null || pawn.CurJob is not { } job) return true;
            OpenSteering(binding, pawn, map, spell, job.loadID);
            return false;
        }

        // The native job can be visible on a guest while its unsaved SpellRun exists only on the host.
        var game = Current.Game;
        Multiplayer.RequestAction(readAction!, 1, new object?[] { pawn, map, spell.defName }, (status, value, _) =>
        {
            if (status != ActionStatus.Completed || value is not int heldJob || heldJob < 0 || request != aimRequest ||
                !Multiplayer.InSession || !ReferenceEquals(game, Current.Game) || !pawn.Spawned || pawn.Map != map ||
                Find.CurrentMap != map || !Find.Selector.IsSelected(pawn) || Find.Targeter.IsTargeting)
                return;

            if (heldJob > 0)
                OpenSteering(binding, pawn, map, spell, heldJob);
            else
            {
                resumingBegin = true;
                try { binding.Begin.Invoke(null, new object[] { pawn, spell }); }
                finally { resumingBegin = false; }
            }
        });
        return false;
    }

    private static void OpenSteering(Bindings binding, Pawn pawn, Map map, Def spell, int heldJob)
    {
        var context = binding.ContextFor.Invoke(null, new object[] { pawn, spell });
        Action<LocalTargetInfo> choose = target =>
        {
            if (!target.IsValid || !pawn.Spawned || pawn.Map != map) return;
            var cell = target.Cell;
            Multiplayer.RequestAction(steerAction!, 1, new object?[]
            {
                pawn, map, spell.defName, heldJob, target.Thing?.thingIDNumber ?? 0, cell.x, cell.z,
            });
        };
        binding.Pick.Invoke(null, new object?[] { context, choose, false });
    }

    private static int ReadHeldJob(Pawn pawn, Map map, string spellName)
    {
        if (ResolveSpell(pawn, map, spellName) is not { } spell) return -1;
        return native!.FindRun(pawn, spell) != null ? pawn.CurJob?.loadID ?? 0 : 0;
    }

    private static bool SteerOnHost(Pawn pawn, Map map, string spellName, int heldJob, int targetId, int x, int z)
    {
        if (heldJob <= 0 || pawn.CurJob?.loadID != heldJob || ResolveSpell(pawn, map, spellName) is not { } spell ||
            native is not { } binding || binding.FindRun(pawn, spell) is not { } run)
            return false;

        var cell = new IntVec3(x, 0, z);
        var target = targetId == 0 && cell.InBounds(map) ? new LocalTargetInfo(cell) : SpellOrders.ResolveThing(map, targetId);
        var context = binding.ContextFor.Invoke(null, new object[] { pawn, spell });
        if (!target.IsValid || binding.CanAim.Invoke(null, new[] { context, (object)target }) is not true) return false;

        binding.Steer.Invoke(run, new object[] { target });
        return true;
    }

    private static Def? ResolveSpell(Pawn pawn, Map map, string spellName)
    {
        if (!Multiplayer.IsHost || native is not { } binding || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.Map != map ||
            !Multiplayer.CanControl(Multiplayer.CurrentPlayer, pawn) || spellName.Length > 128)
            return null;
        return GenDefDatabase.GetDefSilentFail(binding.SpellType, spellName, false) is Def spell &&
            binding.IsSteerable(spell) && SpellOrders.Knows(pawn, spell) ? spell : null;
    }

    private sealed record Bindings(Type SpellType, Type CompType, FieldInfo Cast, FieldInfo Steerable,
        FieldInfo CurrentRun, FieldInfo RunSpell, FieldInfo Holding, MethodInfo ContextFor, MethodInfo CanAim,
        MethodInfo Begin, MethodInfo Pick, MethodInfo Steer)
    {
        internal bool IsSteerable(Def spell) => spell.GetType() == SpellType &&
            Cast.GetValue(spell) is { } cast && Steerable.GetValue(cast) is true;

        internal object? FindRun(Pawn pawn, Def spell) =>
            pawn.AllComps.FirstOrDefault(CompType.IsInstanceOfType) is { } comp && CurrentRun.GetValue(comp) is { } run &&
            ReferenceEquals(RunSpell.GetValue(run), spell) && Holding.GetValue(run) is true ? run : null;

        internal static Bindings? From(Assembly assembly, Type spellType, MethodInfo contextFor, MethodInfo canAim)
        {
            var comp = assembly.GetType("ManaOdyssey.CompManaCast");
            var run = assembly.GetType("ManaOdyssey.SpellRun");
            var aim = assembly.GetType("ManaOdyssey.ManaAim");
            if (comp == null || run == null || aim == null) return null;

            var cast = AccessTools.DeclaredField(spellType, "cast");
            var steerable = cast == null ? null : AccessTools.DeclaredField(cast.FieldType, "steer");
            var current = AccessTools.DeclaredField(comp, "current");
            var runSpell = AccessTools.Field(run, "spell");
            var holding = AccessTools.DeclaredField(run, "holding");
            var begin = AccessTools.DeclaredMethod(aim, "Begin", new[] { typeof(Pawn), spellType });
            var pick = AccessTools.DeclaredMethod(aim, "Pick", new[] { contextFor.ReturnType, typeof(Action<LocalTargetInfo>), typeof(bool) });
            var steer = AccessTools.DeclaredMethod(run, "Steer", new[] { typeof(LocalTargetInfo) });
            if (cast == null || steerable?.FieldType != typeof(bool) || current?.FieldType != run ||
                runSpell?.FieldType != spellType || holding?.FieldType != typeof(bool) ||
                begin is not { IsStatic: true } || begin.ReturnType != typeof(void) ||
                pick is not { IsStatic: true } || pick.ReturnType != typeof(void) ||
                steer is not { IsStatic: false } || steer.ReturnType != typeof(void))
                return null;

            return new(spellType, comp, cast, steerable, current, runSpell, holding, contextFor, canAim, begin, pick, steer);
        }
    }
}
