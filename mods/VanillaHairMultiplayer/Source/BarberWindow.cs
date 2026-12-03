using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using RimworldMultiplayer.Api;
using UnityEngine;
using Verse;
using Verse.AI;

namespace VanillaHairMultiplayer;

[StaticConstructorOnStartup]
internal static class BarberWindow
{
    private const string JobName = "VHE_ChangeHairstyle";
    private const string TableName = "VHE_TableBarber";
    internal const string Channel = "vanillahair.barber.open";
    private const int WaitingToil = 1;

    private static readonly Type? Driver = AccessTools.TypeByName("VanillaHairExpanded.JobDriver_ChangeHairstyle");
    private static readonly Type? Dialog = AccessTools.TypeByName("VanillaHairExpanded.Dialog_ChangeHairstyle");
    private static readonly ConstructorInfo? Constructor = Dialog == null || Driver == null
        ? null : AccessTools.Constructor(Dialog, new[] { Driver });
    private static readonly FieldInfo? ChoiceField = Dialog == null ? null : AccessTools.Field(Dialog, "newHairBeardCombo");
    private static readonly FieldInfo? HairField = ChoiceField == null ? null : AccessTools.Field(ChoiceField.FieldType, "hairDef");
    private static readonly FieldInfo? BeardField = ChoiceField == null ? null : AccessTools.Field(ChoiceField.FieldType, "beardDef");
    private static readonly FieldInfo? ColorField = ChoiceField == null ? null : AccessTools.Field(ChoiceField.FieldType, "hairColour");
    private static readonly MethodInfo? ApplyStyle = ChoiceField == null ? null : AccessTools.DeclaredMethod(ChoiceField.FieldType, "ApplyToPawn");
    private static readonly MethodInfo? SetStyle = Dialog == null ? null : AccessTools.DeclaredMethod(Dialog, "SetHairstyle");
    private static readonly FieldInfo? DialogDriver = Dialog == null ? null : AccessTools.Field(Dialog, "jobDriver");
    private static readonly MethodInfo? DialogPawn = Dialog == null ? null : AccessTools.DeclaredPropertyGetter(Dialog, "Pawn");
    private static readonly AccessTools.FieldRef<Pawn_JobTracker, Pawn> TrackerPawn =
        AccessTools.FieldRefAccess<Pawn_JobTracker, Pawn>("pawn");
    private static readonly MethodInfo Clone = AccessTools.DeclaredMethod(typeof(object), "MemberwiseClone");
    private static readonly AccessTools.FieldRef<Thing, sbyte> MapState =
        AccessTools.FieldRefAccess<Thing, sbyte>("mapIndexOrState");
    private static readonly FieldInfo Drawer = AccessTools.Field(typeof(Pawn), "drawer");
    private static readonly FieldInfo StoryPawn = AccessTools.Field(typeof(Pawn_StoryTracker), "pawn");
    private static readonly FieldInfo StylePawn = AccessTools.Field(typeof(Pawn_StyleTracker), "pawn");
    private static readonly ConditionalWeakTable<Window, Preview> Previews = new();
    private static readonly string? CompleteAction;
    private static readonly bool installed;

    internal static bool Active => installed && Multiplayer.InSession;

    static BarberWindow()
    {
        if (!Multiplayer.Supports(nameof(Multiplayer.RegisterWindowRule))) return;
        if (Driver == null || Dialog == null || Constructor == null || ChoiceField == null
            || HairField == null || BeardField == null || ColorField == null || SetStyle == null
            || DialogDriver == null || DialogPawn == null || ApplyStyle == null)
            return;
        var open = Driver.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .FirstOrDefault(method => method.Name.StartsWith("<MakeNewToils>", StringComparison.Ordinal)
                && PatchProcessor.GetOriginalInstructions(method).Any(instruction =>
                    instruction.operand is MethodInfo call && call.DeclaringType == typeof(WindowStack)
                    && call.Name == nameof(WindowStack.Add)));
        var order = AccessTools.DeclaredMethod(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob),
            new[] { typeof(Job), typeof(JobTag?), typeof(bool) });
        var draw = AccessTools.DeclaredMethod(Dialog, nameof(Window.WindowOnGUI));
        var contents = AccessTools.DeclaredMethod(Dialog, nameof(Window.DoWindowContents));
        var close = AccessTools.DeclaredMethod(Dialog, nameof(Window.PostClose));
        if (open == null || order == null || draw == null || contents == null || close == null
            || !Calls(draw, ApplyStyle) || !Calls(contents, DialogPawn))
        {
            Log.Warning("[Vanilla Hair Multiplayer] The barber dialog or job changed. Support was skipped.");
            return;
        }

        CompleteAction = Multiplayer.RegisterAction(typeof(BarberWindow), nameof(Complete));
        if (CompleteAction == null
            || Multiplayer.RegisterWindowRule(Dialog, "local")?.StartsWith("installed|", StringComparison.Ordinal) != true
            || Multiplayer.RegisterPlayerHandler(Channel, BarberRequests.Receive)?.StartsWith("installed|", StringComparison.Ordinal) != true)
            return;

        var patches = new Harmony("rimworldmultiplayer.vanillahair");
        patches.Patch(order, prefix: Hook(nameof(RememberOrder)));
        patches.Patch(open, prefix: Hook(nameof(SuppressNativeOpen)));
        patches.Patch(draw, transpiler: Hook(nameof(KeepNativePreviewLocal)));
        patches.Patch(contents, prefix: Hook(nameof(BeforePreview)), transpiler: Hook(nameof(UsePortraitPawn)),
            finalizer: Hook(nameof(AfterPreview)));
        patches.Patch(SetStyle, prefix: Hook(nameof(RememberChoice)));
        patches.Patch(close, prefix: Hook(nameof(SubmitOnClose)));
        installed = true;
    }

    private static HarmonyMethod Hook(string name) => new(typeof(BarberWindow), name);

    private static bool Calls(MethodInfo method, MethodInfo target) =>
        PatchProcessor.GetOriginalInstructions(method).Any(instruction => instruction.Calls(target));

    private static IEnumerable<CodeInstruction> KeepNativePreviewLocal(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        var isLocal = AccessTools.DeclaredMethod(typeof(BarberWindow), nameof(HasLocalPreview));
        foreach (var instruction in instructions)
        {
            if (!instruction.Calls(ApplyStyle!))
            {
                yield return instruction;
                continue;
            }

            // VHE normally dirties and changes the real pawn on every GUI event.
            // Preserve that behavior for single-player windows.
            var applyNative = generator.DefineLabel();
            var resume = generator.DefineLabel();
            yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction);
            yield return new CodeInstruction(OpCodes.Call, isLocal);
            yield return new CodeInstruction(OpCodes.Brfalse, applyNative);
            yield return new CodeInstruction(OpCodes.Pop); // Pawn
            yield return new CodeInstruction(OpCodes.Pop); // HairBeardCombination reference
            yield return new CodeInstruction(OpCodes.Br, resume);
            yield return instruction.WithLabels(applyNative);
            yield return new CodeInstruction(OpCodes.Nop).WithLabels(resume);
        }
    }

    private static bool HasLocalPreview(Window window) => Previews.TryGetValue(window, out _);

    private static IEnumerable<CodeInstruction> UsePortraitPawn(IEnumerable<CodeInstruction> instructions)
    {
        var read = AccessTools.DeclaredMethod(typeof(BarberWindow), nameof(PawnForDraw));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(DialogPawn!))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = read;
            }
            yield return instruction;
        }
    }

    private static void RememberOrder(Pawn_JobTracker __instance, Job? __0)
    {
        if (!Active || !Multiplayer.IsHost || __0?.def?.defName != JobName) return;
        var slot = Multiplayer.CurrentPlayer;
        if (Multiplayer.CanControl(slot, TrackerPawn(__instance)))
            BarberRequests.Current?.Remember(__0, slot);
    }

    private static bool SuppressNativeOpen() => !Active;

    internal static JobDriver? WaitingDriver(Pawn pawn)
    {
        var driver = pawn.jobs?.curDriver;
        return pawn.Spawned && !pawn.Dead && pawn.story != null && pawn.style != null
            && driver != null && driver.GetType() == Driver && driver.CurToilIndex == WaitingToil
            && pawn.CurJob?.targetA.Thing is { Destroyed: false } table && table.def.defName == TableName
            ? driver : null;
    }

    internal static void Open(JobDriver driver)
    {
        if (Find.WindowStack.Windows.Any(window => window.GetType() == Dialog)) return;
        var window = (Window)Constructor!.Invoke(new object[] { driver });
        using (Multiplayer.LocalScope())
        {
            Previews.Add(window, new Preview(driver.pawn, driver.job.loadID));
            Find.WindowStack.Add(window);
        }
    }

    private static Pawn CopyForPortrait(Pawn original, Appearance choice)
    {
        // The portrait owns its render caches and appearance. The real pawn can
        // keep ticking and be saved while the native dialog changes this copy.
        var copy = (Pawn)Clone.Invoke(original, null)!;
        MapState(copy) = -1;
        copy.holdingOwner = null;
        copy.story = (Pawn_StoryTracker)Clone.Invoke(original.story, null)!;
        StoryPawn.SetValue(copy.story, copy);
        copy.style = (Pawn_StyleTracker)Clone.Invoke(original.style, null)!;
        StylePawn.SetValue(copy.style, copy);
        Drawer.SetValue(copy, null);
        copy.story.hairDef = choice.Hair;
        copy.style.beardDef = choice.Beard;
        copy.story.HairColor = choice.Color;
        return copy;
    }

    private static void BeforePreview(Window __instance, out IDisposable? __state)
    {
        __state = null;
        if (!Previews.TryGetValue(__instance, out var preview)) return;
        var scope = Multiplayer.LocalScope();
        try
        {
            var selection = ReadChoice(__instance);
            if (preview.Shown != selection)
            {
                if (preview.Portrait != null) PortraitsCache.SetDirty(preview.Portrait);
                preview.Portrait = CopyForPortrait(preview.Pawn, selection);
                preview.Shown = selection;
            }
            __state = scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    private static void AfterPreview(IDisposable? __state) => __state?.Dispose();

    private static Pawn PawnForDraw(Window window) =>
        Previews.TryGetValue(window, out var preview) && preview.Portrait is { } portrait
            ? portrait : ((JobDriver)DialogDriver!.GetValue(window)!).pawn;

    private static Appearance ReadChoice(Window window)
    {
        var combo = ChoiceField!.GetValue(window)!;
        return new Appearance((HairDef?)HairField!.GetValue(combo),
            (BeardDef?)BeardField!.GetValue(combo), (Color)ColorField!.GetValue(combo)!);
    }

    private static bool RememberChoice(Window __instance)
    {
        if (!Previews.TryGetValue(__instance, out var preview)) return true;
        preview.Choice = ReadChoice(__instance);
        return false;
    }

    private static bool SubmitOnClose(Window __instance)
    {
        if (!Previews.TryGetValue(__instance, out var preview)) return true;
        Previews.Remove(__instance);
        if (preview.Portrait != null) PortraitsCache.SetDirty(preview.Portrait);
        if (!Active || WaitingDriver(preview.Pawn)?.job.loadID != preview.JobId) return false;

        BarberRequests.Current?.Submitted(preview.Pawn, preview.JobId);
        var choice = preview.Choice ?? Appearance.Read(preview.Pawn);
        Multiplayer.RequestAction(CompleteAction!, 1, new object?[]
        {
            preview.Pawn, preview.JobId, preview.Choice.HasValue, choice.Hair?.defName ?? "",
            choice.Beard?.defName ?? "", choice.Color.r, choice.Color.g, choice.Color.b
        });
        return false;
    }

    public static bool Complete(Pawn? pawn, int jobId, bool confirmed, string? hairName, string? beardName,
        float red, float green, float blue)
    {
        if (!Active || !Multiplayer.IsHost || pawn == null || WaitingDriver(pawn) is not { job: { } job } driver
            || job.loadID != jobId)
            return false;
        var slot = Multiplayer.CurrentPlayer;
        var requests = BarberRequests.Current;
        if (requests == null || requests.Recipient(pawn, job, Multiplayer.Players) != slot
            || !Multiplayer.CanControl(slot, pawn) || Multiplayer.UseRefusal(slot, job.targetA.Thing).Length != 0)
            return false;

        if (confirmed)
        {
            var hair = string.IsNullOrEmpty(hairName) ? null : DefDatabase<HairDef>.GetNamedSilentFail(hairName);
            var beard = string.IsNullOrEmpty(beardName) ? null : DefDatabase<BeardDef>.GetNamedSilentFail(beardName);
            if (hair == null || (!string.IsNullOrEmpty(beardName) && beard == null)
                || !ChannelColor(red) || !ChannelColor(green) || !ChannelColor(blue))
                return false;
            var window = (Window)Constructor!.Invoke(new object[] { driver });
            var combo = ChoiceField!.GetValue(window)!;
            HairField!.SetValue(combo, hair);
            BeardField!.SetValue(combo, beard);
            ColorField!.SetValue(combo, new Color(red, green, blue, 1f));
            ChoiceField.SetValue(window, combo);
            SetStyle!.Invoke(window, null);
        }
        driver.ReadyForNextToil();
        return true;
    }

    private static bool ChannelColor(float value) => value is >= 0 and <= 1;

    private sealed class Preview(Pawn pawn, int jobId)
    {
        internal Pawn Pawn { get; } = pawn;
        internal int JobId { get; } = jobId;
        internal Pawn? Portrait { get; set; }
        internal Appearance? Shown { get; set; }
        internal Appearance? Choice { get; set; }
    }

    private readonly record struct Appearance(HairDef? Hair, BeardDef? Beard, Color Color)
    {
        internal static Appearance Read(Pawn pawn) => new(pawn.story.hairDef, pawn.style.beardDef, pawn.story.HairColor);
    }

}
