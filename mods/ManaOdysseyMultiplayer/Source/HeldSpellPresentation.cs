using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HarmonyLib;
using RimworldMultiplayer.Api;
using UnityEngine;
using Verse;

namespace ManaOdysseyMultiplayer;

internal static class HeldSpellPresentation
{
    private const string Channel = "mana-odyssey.held-effects";
    private const int SampleTicks = 15;
    private static Bindings? native;
    private static bool fastUpdates;
    private static readonly ConditionalWeakTable<object, ActiveHold> Holds = new();

    internal static bool Install(Assembly assembly, Harmony harmony, Type runType)
    {
        if (!Multiplayer.Supports(nameof(Multiplayer.RegisterHostField)) ||
            !Multiplayer.Supports(nameof(Multiplayer.RegisterLocalComponent))) return false;

        native = Bindings.From(assembly, runType);
        if (native is not { } binding) return false;

        var mapType = typeof(HeldSpellMap);
        var nativeRenderer = assembly.GetType("ManaOdyssey.Vfx.MapComponent_Vfx");
        if (nativeRenderer == null || !Multiplayer.Supports(nameof(Multiplayer.RegisterLocalField)) ||
            Multiplayer.RegisterLocalField(nativeRenderer, "instances")?.StartsWith("installed|", StringComparison.Ordinal) != true ||
            Multiplayer.RegisterHostField(mapType, nameof(HeldSpellMap.published))?.StartsWith("installed|", StringComparison.Ordinal) != true ||
            Multiplayer.RegisterLocalComponent(mapType)?.StartsWith("installed|", StringComparison.Ordinal) != true)
            return false;

        fastUpdates = Multiplayer.Supports(nameof(Multiplayer.RegisterPlayerHandler)) &&
            Multiplayer.RegisterPlayerHandler(Channel, Receive)?.StartsWith("installed|", StringComparison.Ordinal) == true;

        harmony.Patch(binding.RunRelease, postfix: new HarmonyMethod(typeof(HeldSpellPresentation), nameof(Started)));
        harmony.Patch(binding.RunTick, postfix: new HarmonyMethod(typeof(HeldSpellPresentation), nameof(Updated)));
        harmony.Patch(binding.RunSteer, postfix: new HarmonyMethod(typeof(HeldSpellPresentation), nameof(Redirected)));
        harmony.Patch(binding.RunEnd, postfix: new HarmonyMethod(typeof(HeldSpellPresentation), nameof(Ended)));
        return true;
    }

    private static void Started(object __instance)
    {
        if (!Multiplayer.InSession || !Multiplayer.IsHost || native is not { } binding ||
            binding.Holding.GetValue(__instance) is not true ||
            binding.Caster.GetValue(__instance) is not Pawn { Map: { } map, CurJob: { } job } pawn ||
            binding.Spell.GetValue(__instance) is not Def spell || Holds.TryGetValue(__instance, out _))
            return;

        object? lance = null;
        Def? graphic = null;
        if (binding.Scratch.GetValue(__instance) is IDictionary state)
        {
            foreach (DictionaryEntry entry in state)
            {
                if (!binding.LanceType.IsInstanceOfType(entry.Value)) continue;
                lance = entry.Value;
                graphic = binding.StepFx.Invoke(spell, new[] { binding.Step.GetValue(entry.Key) }) as Def;
                break;
            }
        }
        if (graphic == null && pawn.Faction?.def.isPlayer != true) return;
        if (map.GetComponent<HeldSpellMap>() is not { } view) return;

        var record = new HeldCast(pawn.thingIDNumber, job.loadID, spell.defName, (int)binding.Until.GetValue(__instance)!, null);
        var hold = new ActiveHold(view, record, lance, graphic, (int)binding.Level.GetValue(__instance)!,
            (float)binding.VisualScale.GetValue(__instance)!,
            (float)binding.Speed.GetValue(binding.Cast.GetValue(__instance))!);
        Holds.Add(__instance, hold);
        Sample(__instance, hold, announce: true);
    }

    private static void Updated(object __instance)
    {
        if (Holds.TryGetValue(__instance, out var hold) && hold.Graphic != null &&
            Find.TickManager.TicksGame - hold.LastSample >= SampleTicks)
            Sample(__instance, hold);
    }

    private static void Redirected(object __instance)
    {
        if (Holds.TryGetValue(__instance, out var hold) && hold.Graphic != null)
            Sample(__instance, hold, announce: true);
    }

    private static void Ended(object __instance)
    {
        if (!Holds.TryGetValue(__instance, out var hold)) return;
        Holds.Remove(__instance);
        hold.Map.Remove(hold.Record);
    }

    private static void Sample(object run, ActiveHold hold, bool announce = false)
    {
        if (hold.Graphic != null && native is { } binding && hold.Lance != null)
        {
            var pos = (Vector3)binding.LancePosition.GetValue(hold.Lance)!;
            var aim = (Vector3)binding.Aim.GetValue(run)!;
            hold.LastSample = Find.TickManager.TicksGame;
            if (hold.Record.Beam is { } current && current.X == pos.x && current.Z == pos.z &&
                current.AimX == aim.x && current.AimZ == aim.z) return;
            hold.Record = hold.Record with { Beam = new BeamSample(hold.Graphic.defName, pos.x, pos.z, aim.x, aim.z,
                hold.LastSample, hold.Speed, hold.Scale, hold.Level) };
        }
        hold.Map.Publish(hold.Record, announce);
    }

    internal static void Announce(string snapshot)
    {
        if (fastUpdates && snapshot.Length <= 16384) Multiplayer.SendToAll(Channel, snapshot);
    }

    private static void Receive(string json)
    {
        if (!Multiplayer.InSession || Multiplayer.IsHost || Current.Game == null) return;
        var snapshot = JsonSerializer.Deserialize<MapSnapshot>(json);
        if (snapshot == null) return;
        Find.Maps.FirstOrDefault(map => map.uniqueID == snapshot.Map)?.GetComponent<HeldSpellMap>()?.Receive(snapshot);
    }

    internal static object? Play(Map map, BeamSample beam, Vector3 position)
    {
        if (native is not { } binding || GenDefDatabase.GetDefSilentFail(binding.VfxType, beam.Graphic, false) is not Def def)
            return null;
        var handle = binding.Play.Invoke(null, new object[] { def, map, position, 0f, beam.Scale, beam.Level, 0u });
        binding.Silence.Invoke(handle, null);
        return handle;
    }

    internal static void Position(object handle, Vector3 position) => native!.SetPosition.Invoke(handle, new object[] { position });
    internal static void RemoveVisual(object handle) => native!.StopVisual.Invoke(handle, null);

    private sealed class ActiveHold(HeldSpellMap map, HeldCast record, object? lance, Def? graphic, int level, float scale, float speed)
    {
        internal HeldCast Record = record;
        internal int LastSample;
        internal HeldSpellMap Map { get; } = map;
        internal object? Lance { get; } = lance;
        internal Def? Graphic { get; } = graphic;
        internal int Level { get; } = level;
        internal float Scale { get; } = scale;
        internal float Speed { get; } = speed;
    }

    internal sealed record HeldCast(int Pawn, int Job, string Spell, int Until, BeamSample? Beam);
    internal sealed record BeamSample(string Graphic, float X, float Z, float AimX, float AimZ, int Tick, float Speed, float Scale, int Level);
    internal sealed record MapSnapshot(int Map, int Revision, HeldCast[] Casts);

    private sealed record Bindings(FieldInfo Holding, FieldInfo Caster, FieldInfo Spell, FieldInfo Until, FieldInfo Scratch,
        FieldInfo Level, PropertyInfo VisualScale, PropertyInfo Cast, FieldInfo Speed, FieldInfo Aim,
        Type LanceType, FieldInfo LancePosition, FieldInfo Step, MethodInfo StepFx, Type VfxType,
        MethodInfo RunRelease, MethodInfo RunTick, MethodInfo RunSteer, MethodInfo RunEnd,
        MethodInfo Play, MethodInfo Silence, MethodInfo SetPosition, MethodInfo StopVisual)
    {
        internal static Bindings? From(Assembly assembly, Type run)
        {
            var lanceEffect = assembly.GetType("ManaOdyssey.SpellEffect_Lance");
            var lance = lanceEffect?.GetNestedType("Lance", BindingFlags.NonPublic);
            var player = assembly.GetType("ManaOdyssey.Vfx.VfxPlayer");
            var visualDef = assembly.GetType("ManaOdyssey.Vfx.VfxDef");
            var spell = AccessTools.Field(run, "spell");
            var cast = AccessTools.Property(run, "Cast");
            if (lanceEffect == null || lance == null || player == null || visualDef == null || spell == null || cast == null)
                return null;

            var holding = AccessTools.Field(run, "holding");
            var caster = AccessTools.Field(run, "caster");
            var until = AccessTools.Field(run, "holdEndTick");
            var scratch = AccessTools.Field(run, "scratch");
            var level = AccessTools.Field(run, "level");
            var scale = AccessTools.Property(run, "VisualScale");
            var speed = AccessTools.Field(cast.PropertyType, "steerSpeed");
            var aim = AccessTools.Field(run, "aimPos");
            var lancePos = AccessTools.Field(lance, "pos");
            var step = AccessTools.Field(lanceEffect, "step");
            var stepFx = AccessTools.Method(spell.FieldType, "StepFx", new[] { typeof(string) });
            var release = AccessTools.DeclaredMethod(run, "Release", Type.EmptyTypes);
            var tick = AccessTools.DeclaredMethod(run, "HoldTick", Type.EmptyTypes);
            var steer = AccessTools.DeclaredMethod(run, "Steer", new[] { typeof(LocalTargetInfo) });
            var end = AccessTools.DeclaredMethod(run, "EndHold", Type.EmptyTypes);
            var play = AccessTools.Method(player, "Play", new[] { visualDef, typeof(Map), typeof(Vector3), typeof(float), typeof(float), typeof(int), typeof(uint) });
            var silence = play == null ? null : AccessTools.Method(play.ReturnType, "Silence", Type.EmptyTypes);
            var setPos = play == null ? null : AccessTools.Method(play.ReturnType, "SetPosition", new[] { typeof(Vector3) });
            var stop = play == null ? null : AccessTools.Method(play.ReturnType, "Stop", Type.EmptyTypes);
            if (holding?.FieldType != typeof(bool) || caster?.FieldType != typeof(Pawn) || until?.FieldType != typeof(int) ||
                scratch == null || level?.FieldType != typeof(int) || scale?.PropertyType != typeof(float) ||
                speed?.FieldType != typeof(float) || aim?.FieldType != typeof(Vector3) || lancePos?.FieldType != typeof(Vector3) ||
                step?.FieldType != typeof(string) || stepFx?.ReturnType != visualDef || release == null || tick == null ||
                steer == null || end == null || play == null || silence == null || setPos == null || stop == null)
                return null;
            return new(holding, caster, spell, until, scratch, level, scale, cast, speed, aim, lance, lancePos, step, stepFx,
                visualDef, release, tick, steer, end, play, silence, setPos, stop);
        }
    }
}

// The single host field uses the existing map-component snapshot path. Native saves never contain its contents.
public sealed class HeldSpellMap(Map map) : MapComponent(map)
{
    public string published = "";
    private static readonly ConditionalWeakTable<HeldSpellMap, Runtime> Local = new();

    internal void Publish(HeldSpellPresentation.HeldCast cast, bool announce)
    {
        var runtime = Local.GetValue(this, static _ => new Runtime());
        runtime.Host[cast.Pawn] = cast;
        Publish(runtime, announce);
    }

    internal void Remove(HeldSpellPresentation.HeldCast cast)
    {
        var runtime = Local.GetValue(this, static _ => new Runtime());
        if (runtime.Host.TryGetValue(cast.Pawn, out var last) && last.Job == cast.Job)
        {
            runtime.Host.Remove(cast.Pawn);
            Publish(runtime, announce: true);
        }
    }

    private void Publish(Runtime runtime, bool announce)
    {
        published = JsonSerializer.Serialize(new HeldSpellPresentation.MapSnapshot(base.map.uniqueID,
            ++runtime.Revision, runtime.Host.Values.ToArray()));
        if (announce) HeldSpellPresentation.Announce(published);
    }

    internal void Receive(HeldSpellPresentation.MapSnapshot snapshot)
    {
        var runtime = Local.GetValue(this, static _ => new Runtime());
        if (snapshot.Revision <= runtime.Revision) return;
        runtime.Revision = snapshot.Revision;
        runtime.Casts = snapshot.Casts;
    }

    internal string? SpellFor(int pawn, int job) => Read(Local.GetValue(this, static _ => new Runtime()))
        .FirstOrDefault(cast => cast.Pawn == pawn && cast.Job == job && cast.Until > Find.TickManager.TicksGame)?.Spell;

    public override void MapComponentUpdate()
    {
        if (!Multiplayer.InSession || Multiplayer.IsHost) return;
        var runtime = Local.GetValue(this, static _ => new Runtime());
        var casts = Read(runtime);
        var tick = Find.TickManager.TicksGame;
        var drawing = Find.CurrentMap == base.map && RimWorld.Planet.WorldRendererUtility.DrawingMap;
        using var local = Multiplayer.LocalScope();
        foreach (var cast in casts)
        {
            if (!drawing || cast.Until <= tick || cast.Beam is not { } beam) continue;
            runtime.Visible.TryGetValue(cast.Job, out var visual);
            var caster = visual?.Caster ?? base.map.mapPawns.AllPawnsSpawned.FirstOrDefault(pawn => pawn.thingIDNumber == cast.Pawn);
            // Job updates may arrive before the next map-component snapshot. A beam ends as soon as
            // the copy no longer has its original cast, even if it still holds the last beam sample.
            if (caster is not { Spawned: true } || caster.Map != base.map || caster.CurJob?.loadID != cast.Job) continue;
            var position = Vector3.MoveTowards(new Vector3(beam.X, 0, beam.Z), new Vector3(beam.AimX, 0, beam.AimZ),
                Mathf.Max(0, tick - beam.Tick) * beam.Speed / 60f);
            var cell = position.ToIntVec3();
            if (!cell.InBounds(base.map) || cell.Fogged(base.map)) continue;
            if (visual == null)
            {
                if (HeldSpellPresentation.Play(base.map, beam, position) is not { } handle) continue;
                runtime.Visible.Add(cast.Job, visual = new Visual(caster, handle));
            }
            else HeldSpellPresentation.Position(visual.Handle, position);
            visual.Seen = true;
        }
        runtime.Removed.Clear();
        foreach (var (job, visual) in runtime.Visible)
        {
            if (!visual.Seen)
            {
                HeldSpellPresentation.RemoveVisual(visual.Handle);
                runtime.Removed.Add(job);
            }
            visual.Seen = false;
        }
        foreach (var job in runtime.Removed) runtime.Visible.Remove(job);
    }

    private HeldSpellPresentation.HeldCast[] Read(Runtime runtime)
    {
        if (runtime.Applied != published)
        {
            // Baselines provide the current effect to a game that just arrived. An older map
            // snapshot cannot undo a redirect or revive a cast after its immediate message.
            if (!string.IsNullOrEmpty(published) &&
                JsonSerializer.Deserialize<HeldSpellPresentation.MapSnapshot>(published) is { } snapshot)
                Receive(snapshot);
            runtime.Applied = published;
        }
        return runtime.Casts;
    }

    private sealed class Visual(Pawn caster, object handle)
    {
        internal Pawn Caster { get; } = caster;
        internal object Handle { get; } = handle;
        internal bool Seen;
    }

    private sealed class Runtime
    {
        internal readonly Dictionary<int, HeldSpellPresentation.HeldCast> Host = new();
        internal readonly Dictionary<int, Visual> Visible = new();
        internal readonly List<int> Removed = new();
        internal string? Applied;
        internal int Revision;
        internal HeldSpellPresentation.HeldCast[] Casts = [];
    }
}
