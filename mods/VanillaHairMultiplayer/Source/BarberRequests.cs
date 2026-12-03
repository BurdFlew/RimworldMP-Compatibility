using System.Globalization;
using System.Runtime.CompilerServices;
using RimworldMultiplayer.Api;
using UnityEngine;
using Verse;
using Verse.AI;

namespace VanillaHairMultiplayer;

public sealed class BarberRequests : GameComponent
{
    private sealed record Requester(int Slot);

    private readonly ConditionalWeakTable<Job, Requester> requesters = new();
    private readonly Dictionary<(int Pawn, int Job), double> submitted = new();
    private double nextCheck;

    public BarberRequests(Game game) { }

    internal static BarberRequests? Current => Verse.Current.Game?.GetComponent<BarberRequests>();

    internal void Remember(Job job, int slot) => requesters.AddOrUpdate(job, new Requester(slot));

    internal int Recipient(Pawn pawn, Job job, IReadOnlyList<MpPlayer> roster)
    {
        if (requesters.TryGetValue(job, out var requester)
            && roster.Any(player => player.Slot == requester.Slot && !player.IsSpectator)
            && Multiplayer.CanControl(requester.Slot, pawn))
            return requester.Slot;
        return roster.Where(player => player.Connected && !player.IsSpectator && Multiplayer.CanControl(player.Slot, pawn))
            .Select(player => player.Slot).DefaultIfEmpty(-1).First();
    }

    public override void GameComponentUpdate()
    {
        if (!BarberWindow.Active) return;
        var now = Time.realtimeSinceStartupAsDouble;
        if (now < nextCheck) return;
        nextCheck = now + 0.75;
        foreach (var row in submitted.Where(row => row.Value < now).ToArray())
            submitted.Remove(row.Key);
        if (!Multiplayer.IsHost) return;

        var roster = Multiplayer.Players;
        var local = Multiplayer.LocalPlayer;
        foreach (var map in Find.Maps)
        foreach (var pawn in map.mapPawns.AllPawnsSpawned)
        {
            if (BarberWindow.WaitingDriver(pawn) is not { job: { } job }) continue;
            var receiver = Recipient(pawn, job, roster);
            if (receiver == local)
                Offer(pawn, job.loadID);
            else if (receiver >= 0)
                Multiplayer.SendToPlayer(receiver, BarberWindow.Channel,
                    FormattableString.Invariant($"{pawn.thingIDNumber},{job.loadID}"));
        }
    }

    internal static void Receive(string message)
    {
        var parts = message.Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var pawnId)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var jobId))
            return;
        var pawn = Find.Maps.SelectMany(map => map.mapPawns.AllPawnsSpawned)
            .FirstOrDefault(candidate => candidate.thingIDNumber == pawnId);
        if (pawn != null) Current?.Offer(pawn, jobId);
    }

    private void Offer(Pawn pawn, int jobId)
    {
        if (submitted.ContainsKey((pawn.thingIDNumber, jobId))
            || BarberWindow.WaitingDriver(pawn) is not { job: { } job } driver || job.loadID != jobId)
            return;
        BarberWindow.Open(driver);
    }

    internal void Submitted(Pawn pawn, int jobId) =>
        submitted[(pawn.thingIDNumber, jobId)] = Time.realtimeSinceStartupAsDouble + 3;
}
