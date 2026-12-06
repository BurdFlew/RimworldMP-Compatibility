using System.Collections;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimworldMultiplayer.Api;
using Verse;

namespace ManaOdysseyMultiplayer;

internal static class ForgeDeletion
{
    private static Bindings? native;
    private static string? actionId;

    internal static void Install(Assembly assembly, Harmony harmony)
    {
        if (!Multiplayer.Supports(nameof(Multiplayer.RegisterApplyCallbacks))) return;
        native = Bindings.From(assembly);
        if (native is not { } binding) return;

        var apply = Multiplayer.RegisterApplyCallbacks(binding.ManagerType,
            manager => Local?.BeforeApply(manager), manager => Local?.AfterApply(manager));
        if (apply?.StartsWith("installed|", StringComparison.Ordinal) != true) return;

        actionId = Multiplayer.RegisterAction(typeof(ForgeDeletion), nameof(DeleteOnHost),
            policy: ActionPolicy.CancelNullArguments);
        if (string.IsNullOrEmpty(actionId)) return;

        harmony.Patch(binding.AskDelete,
            prefix: new HarmonyMethod(typeof(ForgeDeletion), nameof(AskPlayer)));
    }

    private static ForgeReplica? Local => Current.Game?.GetComponent<ForgeReplica>();

    private static bool AskPlayer(Window __instance)
    {
        if (!Multiplayer.InSession || native is not { } binding) return true;
        if (binding.WindowPawn.GetValue(__instance) is not Pawn pawn ||
            binding.WindowRecipe.GetValue(__instance) is not { } recipe ||
            binding.Name.GetValue(recipe) is not string id || !Multiplayer.CanControl(Multiplayer.LocalPlayer, pawn))
            return false;

        var name = (string)binding.Label.Invoke(null, new[] { recipe })!;
        var refund = (int)binding.Cost.Invoke(null, new[] { recipe })!;
        var prompt = "MO_ForgeUI_DeleteConfirm".Translate(name.Named("NAME"), pawn.LabelShortCap.Named("PAWN"), refund.Named("N"));
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(prompt, () =>
        {
            var local = Local;
            Multiplayer.RequestAction(actionId!, 1, new object?[] { pawn, id }, (status, value, _) =>
            {
                if (status == ActionStatus.Completed && value is true && ReferenceEquals(local, Local))
                    local?.ObserveDeletion(__instance, pawn, id, name, refund);
            });
        }, destructive: true));
        return false;
    }

    private static bool DeleteOnHost(Pawn pawn, string id)
    {
        if (!Multiplayer.IsHost || native is not { } binding || binding.Forge.GetValue(null) is not { } manager ||
            !Multiplayer.CanControl(Multiplayer.CurrentPlayer, pawn) ||
            !id.StartsWith("MO_Forged_", StringComparison.Ordinal) || id.Length > 32)
            return false;

        var recipe = Recipes(manager).FirstOrDefault(candidate => (string?)binding.Name.GetValue(candidate) == id);
        return recipe != null && ReferenceEquals(binding.Owner.GetValue(recipe), pawn) &&
            binding.Delete.Invoke(manager, new[] { recipe }) is true;
    }

    private static IEnumerable<object> Recipes(object manager) =>
        (native!.All.GetValue(manager) as IEnumerable)?.Cast<object>() ?? Enumerable.Empty<object>();

    internal static Dictionary<string, (Def Spell, Pawn Pawn)> Capture(object manager)
    {
        var found = new Dictionary<string, (Def, Pawn)>(StringComparer.Ordinal);
        var binding = native!;
        foreach (var recipe in Recipes(manager))
            if (binding.Name.GetValue(recipe) is string id && binding.Owner.GetValue(recipe) is Pawn owner &&
                GenDefDatabase.GetDefSilentFail(binding.SpellType, id, false) is Def def)
                found.TryAdd(id, (def, owner));
        return found;
    }

    internal static bool Contains(object manager, string id) =>
        Recipes(manager).Any(recipe => (string?)native!.Name.GetValue(recipe) == id);

    internal static object? Manager => native?.Forge.GetValue(null);

    internal static void Retire(Def spell)
    {
        var binding = native!;
        if (ReferenceEquals(GenDefDatabase.GetDefSilentFail(binding.SpellType, spell.defName, false), spell))
            binding.Unregister.Invoke(null, new object[] { spell });
    }

    internal static void FinishDeletion(Window window, Pawn pawn, string id, string label, int refund)
    {
        var binding = native!;
        if (Manager is { } manager && Find.WindowStack.IsOpen(window) &&
            binding.WindowRecipe.GetValue(window) is { } shown && (string?)binding.Name.GetValue(shown) == id)
        {
            binding.WindowBook.SetValue(window, binding.BookOf.Invoke(manager, new object[] { pawn }));
            binding.WindowRecipe.SetValue(window, null);
            binding.BookEntering.SetValue(window, -1);
            binding.PurseAt.SetValue(window, binding.Now.GetValue(window));
            binding.Version.SetValue(window, (int)binding.Version.GetValue(window)! + 1);
        }

        using (Multiplayer.LocalScope())
            Messages.Message("MO_ForgeUI_Deleted".Translate(label.Named("NAME"), pawn.LabelShortCap.Named("PAWN"), refund.Named("N")),
                MessageTypeDefOf.NeutralEvent, false);
    }

    private sealed record Bindings(Type ManagerType, Type SpellType, PropertyInfo Forge, PropertyInfo All,
        PropertyInfo Name, FieldInfo Owner, MethodInfo Label, MethodInfo Cost, MethodInfo Delete,
        MethodInfo Unregister, MethodInfo BookOf, MethodInfo AskDelete, FieldInfo WindowPawn,
        FieldInfo WindowRecipe, FieldInfo WindowBook, FieldInfo BookEntering, FieldInfo PurseAt,
        FieldInfo Now, FieldInfo Version)
    {
        internal static Bindings? From(Assembly assembly)
        {
            var forge = assembly.GetType("ManaOdyssey.Forge.GameComponent_Spellforge");
            var recipe = assembly.GetType("ManaOdyssey.Forge.SpellRecipe");
            var logic = assembly.GetType("ManaOdyssey.Forge.Spellforge");
            var window = assembly.GetType("ManaOdyssey.Hud.Window_Spellforge");
            var spell = assembly.GetType("ManaOdyssey.SpellDef");
            if (forge == null || recipe == null || logic == null || window == null || spell == null) return null;

            var get = AccessTools.DeclaredProperty(forge, "Get");
            var all = AccessTools.DeclaredProperty(forge, "All");
            var name = AccessTools.DeclaredProperty(recipe, "DefName");
            var owner = AccessTools.DeclaredField(recipe, "owner");
            var label = AccessTools.DeclaredMethod(logic, "NameOf", new[] { recipe });
            var cost = AccessTools.DeclaredMethod(logic, "Cost", new[] { recipe });
            var delete = AccessTools.DeclaredMethod(forge, "Delete", new[] { recipe });
            var unregister = AccessTools.DeclaredMethod(forge, "Unregister", new[] { spell });
            var bookOf = AccessTools.DeclaredMethod(forge, "BookOf", new[] { typeof(Pawn) });
            var ask = AccessTools.DeclaredMethod(window, "AskDelete", Type.EmptyTypes);
            var pawn = AccessTools.DeclaredField(window, "pawn");
            var lookedAt = AccessTools.DeclaredField(window, "lookedAt");
            var book = AccessTools.DeclaredField(window, "book");
            var entering = AccessTools.DeclaredField(window, "bookEntering");
            var purse = AccessTools.DeclaredField(window, "purseAt");
            var now = AccessTools.DeclaredField(window, "now");
            var version = AccessTools.DeclaredField(window, "version");
            if (get?.PropertyType != forge || all == null || name?.PropertyType != typeof(string) ||
                owner?.FieldType != typeof(Pawn) || label?.ReturnType != typeof(string) || cost?.ReturnType != typeof(int) ||
                delete?.ReturnType != typeof(bool) || unregister?.ReturnType != typeof(void) ||
                bookOf == null || ask?.ReturnType != typeof(void) || pawn?.FieldType != typeof(Pawn) ||
                lookedAt?.FieldType != recipe || book?.FieldType != bookOf.ReturnType ||
                entering?.FieldType != typeof(int) || purse?.FieldType != typeof(float) ||
                now?.FieldType != typeof(float) || version?.FieldType != typeof(int))
                return null;

            return new(forge, spell, get, all, name, owner, label, cost, delete, unregister, bookOf, ask, pawn,
                lookedAt, book, entering, purse, now, version);
        }
    }
}

public sealed class ForgeReplica : GameComponent
{
    private Dictionary<string, (Def Spell, Pawn Pawn)>? previous;
    private readonly Dictionary<string, (Def Spell, Pawn Pawn)> retiring = new(StringComparer.Ordinal);
    private readonly List<(Window Window, Pawn Pawn, string Id, string Name, int Refund)> confirmations = new();

    public ForgeReplica(Game game) { }

    internal void BeforeApply(object manager) => previous = ForgeDeletion.Capture(manager);

    internal void AfterApply(object manager)
    {
        if (previous is not { } old) return;
        previous = null;
        foreach (var (id, entry) in old)
            if (!ForgeDeletion.Contains(manager, id))
                retiring[id] = entry;
    }

    internal void ObserveDeletion(Window window, Pawn pawn, string id, string name, int refund) =>
        confirmations.Add((window, pawn, id, name, refund));

    public override void GameComponentUpdate()
    {
        if ((retiring.Count == 0 && confirmations.Count == 0) || !Multiplayer.InSession ||
            ForgeDeletion.Manager is not { } manager)
            return;

        // The book arrives before the pawn records that refer to its Defs.
        // Let the native ownership and spell fields finish applying first.
        foreach (var (id, entry) in retiring.ToArray())
        {
            if (!ForgeDeletion.Contains(manager, id))
            {
                if (SpellOrders.IsLearned(entry.Pawn, entry.Spell)) continue;
                ForgeDeletion.Retire(entry.Spell);
            }
            retiring.Remove(id);
        }

        foreach (var reply in confirmations.ToArray())
        {
            if (ForgeDeletion.Contains(manager, reply.Id)) continue;
            confirmations.Remove(reply);
            ForgeDeletion.FinishDeletion(reply.Window, reply.Pawn, reply.Id, reply.Name, reply.Refund);
        }
    }
}
