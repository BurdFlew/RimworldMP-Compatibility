using System.Globalization;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimworldMultiplayer.Api;
using Verse;

namespace ManaOdysseyMultiplayer;

internal static class CouncilBribes
{
    private static Bindings? Native;
    private static PublishedOwnership? Ownership;
    private static string? QuoteAction;
    private static string? PayAction;

    [ThreadStatic]
    private static PaymentScope? payment;

    internal static void Install(Assembly assembly, Harmony harmony)
    {
        if (!Multiplayer.Supports(nameof(Multiplayer.RegisterLocalMethod)) ||
            Bindings.From(assembly) is not { } native ||
            PublishedOwnership.FromLoadedBuild() is not { } ownership ||
            Multiplayer.RegisterLocalMethod(typeof(Confirmation), nameof(Confirmation.Pay))?
                .StartsWith("installed|", StringComparison.Ordinal) != true)
            return;

        QuoteAction = Multiplayer.RegisterAction(typeof(CouncilBribes), nameof(QuoteBribe),
            policy: ActionPolicy.CancelNullArguments);
        PayAction = Multiplayer.RegisterAction(typeof(CouncilBribes), nameof(PayBribe),
            policy: ActionPolicy.CancelNullArguments);
        if (string.IsNullOrEmpty(QuoteAction) || string.IsNullOrEmpty(PayAction)) return;

        Native = native;
        Ownership = ownership;
        harmony.Patch(native.ClickBribe, prefix: new HarmonyMethod(typeof(CouncilBribes), nameof(AskHost)));
        harmony.Patch(native.BribeMap, prefix: new HarmonyMethod(typeof(CouncilBribes), nameof(UseQuotedMap)));
        harmony.Patch(native.Silver, postfix: new HarmonyMethod(typeof(CouncilBribes), nameof(UsePayersSilver)));
    }

    private static bool AskHost(Window __instance)
    {
        if (!Multiplayer.InSession || Native is not { } native) return true;
        var map = Find.CurrentMap;
        if (map == null || !HasPawn(map, Multiplayer.LocalPlayer))
            map = Find.Maps.FirstOrDefault(candidate => HasPawn(candidate, Multiplayer.LocalPlayer));
        if (map == null) return false;

        Multiplayer.RequestAction(QuoteAction!, 1, new object?[] { map }, (status, result, _) =>
        {
            if (status != ActionStatus.Completed || result is not string reply ||
                !Find.WindowStack.Windows.Contains(__instance))
                return;
            if (!int.TryParse(reply, NumberStyles.None, CultureInfo.InvariantCulture, out int fee))
            {
                if (reply.Length > 0) Messages.Message(reply, MessageTypeDefOf.RejectInput, false);
                return;
            }

            var days = (float)native.BribeDays.GetValue(null)!;
            var confirmation = new Confirmation(__instance, map, fee);
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("MO_Bribe_Confirm".Translate(
                fee.ToString("N0").Named("FEE"), days.ToString("0").Named("DAYS")), confirmation.Pay));
        });
        return false;
    }

    private static string QuoteBribe(Map map)
    {
        if (!TryScope(map, out var scope, out var notoriety)) return "";
        var previous = payment;
        payment = scope;
        try
        {
            return Native!.CannotBribe.Invoke(notoriety, null) as string ??
                ((int)Native.BribeFee.Invoke(notoriety, null)!).ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            payment = previous;
        }
    }

    private static bool PayBribe(Map map, int quotedFee)
    {
        if (quotedFee < 0 || !TryScope(map, out var scope, out var notoriety)) return false;
        var previous = payment;
        payment = scope;
        try
        {
            return Native!.BribeFee.Invoke(notoriety, null) is int fee && fee == quotedFee &&
                Native.Bribe.Invoke(notoriety, null) is true;
        }
        finally
        {
            payment = previous;
        }
    }

    private static bool TryScope(Map map, out PaymentScope scope, out object notoriety)
    {
        scope = null!;
        notoriety = null!;
        int player = Multiplayer.CurrentPlayer;
        if (!Multiplayer.IsHost || !map.IsPlayerHome || !HasPawn(map, player) ||
            Multiplayer.Player(player) is not { Connected: true, IsSpectator: false } member ||
            Native?.Notoriety.GetValue(null) is not { } component || member.Colony < 0)
            return false;
        var rules = Ownership?.Rules.GetValue(null);
        if (member.Colony > 0 && rules == null) return false;
        scope = new PaymentScope(map, member.Colony, rules);
        notoriety = component;
        return true;
    }

    private static bool HasPawn(Map map, int player) => map.IsPlayerHome &&
        map.mapPawns.AllPawnsSpawned.Any(pawn => pawn.RaceProps.Humanlike && !pawn.IsPrisoner &&
            pawn.Faction?.IsPlayer == true && Multiplayer.CanControl(player, pawn));

    private static bool UseQuotedMap(ref Map __result)
    {
        if (payment is not { } scope) return true;
        __result = scope.Map;
        return false;
    }

    private static void UsePayersSilver(ref IEnumerable<Thing> __result, Map __0)
    {
        if (payment is { Colony: > 0 } scope && scope.Map == __0 && Ownership is { } ownership)
            __result = __result.Where(thing => ownership.Owner.Invoke(scope.Rules, new object[] { thing }) is int owner &&
                owner == scope.Colony);
    }

    private sealed record PaymentScope(Map Map, int Colony, object? Rules);

    // Steam 0.54's control and use queries also permit taking shared or loose
    // items. A bribe needs the actual owner of a stack. Read the existing
    // owner table only on the exact Workshop module whose contract we tested.
    private sealed record PublishedOwnership(PropertyInfo Rules, MethodInfo Owner)
    {
        private static readonly Guid Workshop054 = new("650db408-0d8e-4045-9ae4-0b32cb63c4f8");

        internal static PublishedOwnership? FromLoadedBuild()
        {
            var multiplayer = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly =>
                assembly.GetName().Name == "ColonyTogether.Prototype" &&
                assembly.ManifestModule.ModuleVersionId == Workshop054);
            var context = multiplayer?.GetType("ColonyTogether.OwnershipContext");
            var rules = context == null ? null : AccessTools.DeclaredProperty(context, "Rules");
            var owner = rules == null ? null : AccessTools.DeclaredMethod(rules.PropertyType, "Owner", new[] { typeof(Thing) });
            return rules?.GetMethod is { IsStatic: true } && owner is { IsStatic: false } && owner.ReturnType == typeof(int)
                ? new(rules, owner) : null;
        }
    }

    private sealed record Confirmation(Window Window, Map Map, int Fee)
    {
        internal void Pay()
        {
            if (!Find.WindowStack.Windows.Contains(Window)) return;
            Multiplayer.RequestAction(PayAction!, 1, new object?[] { Map, Fee }, (status, result, _) =>
            {
                if (status == ActionStatus.Completed && result is true && Find.WindowStack.Windows.Contains(Window))
                    Window.Close();
            });
        }
    }

    private sealed record Bindings(PropertyInfo Notoriety, PropertyInfo BribeDays, MethodInfo BribeMap,
        MethodInfo ClickBribe, MethodInfo CannotBribe, MethodInfo BribeFee, MethodInfo Bribe, MethodInfo Silver)
    {
        internal static Bindings? From(Assembly assembly)
        {
            var notoriety = assembly.GetType("ManaOdyssey.Council.GameComponent_Notoriety");
            var events = assembly.GetType("ManaOdyssey.Council.CouncilEvents");
            var window = assembly.GetType("ManaOdyssey.Hud.Window_CouncilLetter");
            if (notoriety == null || events == null || window == null) return null;

            var singleton = AccessTools.DeclaredProperty(notoriety, "Self");
            var days = AccessTools.DeclaredProperty(notoriety, "BribeDays");
            var map = AccessTools.DeclaredPropertyGetter(notoriety, "BribeMap");
            var click = AccessTools.DeclaredMethod(window, "ClickBribe", Type.EmptyTypes);
            var refuse = AccessTools.DeclaredMethod(notoriety, "CannotBribe", Type.EmptyTypes);
            var fee = AccessTools.DeclaredMethod(notoriety, "BribeFee", Type.EmptyTypes);
            var bribe = AccessTools.DeclaredMethod(notoriety, "Bribe", Type.EmptyTypes);
            var silver = AccessTools.DeclaredMethod(events, "Silver", new[] { typeof(Map) });
            if (singleton?.PropertyType != notoriety || days?.PropertyType != typeof(float) ||
                map?.ReturnType != typeof(Map) || click?.ReturnType != typeof(void) ||
                refuse?.ReturnType != typeof(string) || fee?.ReturnType != typeof(int) ||
                bribe?.ReturnType != typeof(bool) || silver?.ReturnType != typeof(IEnumerable<Thing>))
                return null;
            return new(singleton, days, map, click, refuse, fee, bribe, silver);
        }
    }
}
