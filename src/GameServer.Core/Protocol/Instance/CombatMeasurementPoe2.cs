using System.Diagnostics;
using GameServer.Core.World;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;

namespace GameServer.Core.Protocol.Instance;

/// <summary>One encounter per stream. Calls from the session are serialized by its lock.
/// Payloads must be immutable snapshots. Disk I/O happens on the consumer.</summary>
public sealed class CombatMeasurementPoe2 : IDisposable
{
    public sealed record Link(long Id, long? Action, uint? Actor, uint? Skill);
    public Link? Current { get; private set; }
    public string Encounter { get; } = Guid.NewGuid().ToString("N");
    public static string ProcessRun { get; } = Guid.NewGuid().ToString("N");
    private readonly string run;
    private readonly Channel<object> queue;
    private readonly Task consumer;
    private long sequence, dropped;
    private readonly uint? focusEntity, focusSkill;
    private readonly bool focusEncounter;
    private bool closed;
    private readonly object gate = new();
    private readonly long origin = Stopwatch.GetTimestamp();
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    public CombatMeasurementPoe2(string folder, string runId, string mode, object build,
        uint? entity = null, uint? skill = null, bool verbose = false, int capacity = 8192)
    {
        run = runId;
        (focusEntity, focusSkill, focusEncounter) = (entity, skill, verbose);
        Directory.CreateDirectory(folder);
        var file = new FileStream(Path.Combine(folder, Encounter + ".jsonl"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        queue = Channel.CreateBounded<object>(new BoundedChannelOptions(capacity) { SingleReader = true });
        consumer = Task.Run(async () =>
        {
            using var writer = new StreamWriter(file);
            while (await queue.Reader.WaitToReadAsync())
            {
                while (queue.Reader.TryRead(out var row))
                    await writer.WriteLineAsync(JsonSerializer.Serialize(row, Options));
                await writer.FlushAsync();
            }
        });
        long beforeUtc = Stopwatch.GetTimestamp();
        long utc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long afterUtc = Stopwatch.GetTimestamp();
        Emit("run", null, null, null, new { mode, build, core_mvid = typeof(InstanceSessionPoe2).Module.ModuleVersionId,
            clock = "session_seconds", timestamp_unit = "s", host_clock = "Stopwatch", frequency_hz = Stopwatch.Frequency,
            origin, utc_anchor_ms = utc, utc_bracket_host_ticks = new[] { beforeUtc, afterUtc }, sync_error_s = (double?)null,
            units = new { pools = "points", rate = "points/s", delay = "s", armour = "rating" },
            capacity, focusEntity, focusSkill, focusEncounter });
    }

    public bool Detail(uint? actor, uint? target, uint? skill) => focusEncounter ||
        focusEntity is uint e && (e == actor || e == target) || focusSkill is uint s && s == skill;

    public Link? Emit(string kind, double? time, uint? actor, uint? target, object data, uint? skill = null,
        Link? parent = null, bool action = false, [CallerFilePath] string file = "", [CallerMemberName] string method = "",
        [CallerLineNumber] int line = 0)
    {
        lock (gate)
        {
            if (closed) return null;
            parent ??= Current;
            var link = new Link(++sequence, action ? sequence : parent?.Action, actor ?? parent?.Actor, skill ?? parent?.Skill);
            var row = new { v = 1, run, encounter = Encounter, seq = sequence, parent = parent?.Id, action = link.Action,
                kind, t = time, host_tick = Stopwatch.GetTimestamp(), actor = link.Actor, target, skill = link.Skill,
                source = new { type = "emulator_calculation", locator = $"src/GameServer.Core/Protocol/Instance/{Path.GetFileName(file)}:{line}#{method}" }, data };
            if (!queue.Writer.TryWrite(row)) dropped++;
            return link;
        }
    }

    public IDisposable Enter(Link? link)
    {
        var previous = Current;
        Current = link;
        return new Restore(() => Current = previous);
    }
    private sealed class Restore(Action restore) : IDisposable { public void Dispose() => restore(); }

    public void Dispose()
    {
        lock (gate)
        {
            if (closed) return;
            closed = true;
            var end = new { v = 1, run, encounter = Encounter, seq = ++sequence, kind = "end", t = (double?)null,
                actor = (uint?)null, target = (uint?)null, skill = (uint?)null, action = (long?)null, parent = (long?)null,
                host_tick = Stopwatch.GetTimestamp(), source = new { type = "emulator_calculation", locator = "CombatMeasurementPoe2.Dispose" },
                data = new { dropped, sampling = "event_driven", clock_uncertainty_s = (double?)null } };
            var enqueue = queue.Writer.WriteAsync(end).AsTask();
            // A failed disk write must not leave disposal waiting for an abandoned full channel.
            Task.WhenAny(enqueue, consumer).GetAwaiter().GetResult();
            queue.Writer.TryComplete();
        }
        consumer.GetAwaiter().GetResult();
    }
}

public sealed partial class InstanceSessionPoe2
{
    private CombatMeasurementPoe2? measure;
    private double observationTime;
    private CombatMeasurementPoe2.Link? interruption;

    public void AttachMeasurement(CombatMeasurementPoe2 recorder)
    {
        lock (_lock)
        {
            measure = recorder;
            recorder.Emit("initial", null, PlayerId, null, new { area = _area?.Id, CombatRules, PlayerAilments,
                life = _playerLife, mana = _playerMana, es = _playerEnergyShield, maxLife = _maximumLife,
                maxMana = _maximumMana, maxEs = _maximumEnergyShield, player_type = _objectType, level = _level,
                monsters = _monsters.Select((m, i) => new { id = MonsterId(i), type = m.VarietyId, life = _monsterLife[i],
                    maximum = m.Object.Life, m.Level, m.LevelStats }).ToArray() });
            MeasureLoadout();
        }
    }

    // Generated message batches have no reliable per-packet parent. Their producer time is distinct from client receipt.
    private void MeasurePackets(IReadOnlyList<byte[]> messages, double now)
    {
        using var batch = measure?.Enter(null);
        foreach (var bytes in messages)
        {
            if (bytes.Length < 15 || bytes[0] != 1 || bytes[1] != 0xcf) continue;
            uint target = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(2));
            measure?.Emit("pool_packet", now, null, target, new { body_hex = Convert.ToHexString(bytes), pool_id = bytes[13] & 7 });
        }
    }

    private string? measuredLoadout;
    private void MeasureLoadout()
    {
        if (measure is null) return;
        var state = new { weapon_set = _weaponSet, weapon = MainHand?.Id, passives = Passives, gems = Gems,
            gear = ActiveRows.SelectMany(row => Equipment[row].Items.Select(e =>
            {
                var type = _itemTypesByHash.GetValueOrDefault(e.Item.TypeHash);
                return new { row, e.Item, type = type?.Id, weapon_base = type?.Weapon,
                    weapon_local = type is null ? null : Poe2ItemProperties.Weapon(e.Item, type, _modTable, Poe2Uniques.Current, _itemTypesByHash),
                    local_stats = type is null ? null : Poe2ItemProperties.Stats(e.Item, type, _modTable, Poe2Uniques.Current, _itemTypesByHash)
                        .Select(s => new { s.Id, s.Value }).ToArray() };
            })).ToArray(),
            sockets = _gems.Select(g => new { slot = g.Key, gem = g.Value.Gem.Effect.Id, g.Value.Level,
                supports = SupportsOf(g.Key).Select(s => new { gem = s.Gem.Effect.Id, s.Level }).ToArray() }).ToArray(),
            maxLife = _maximumLife, maxMana = _maximumMana, maxEs = _maximumEnergyShield };
        var snapshot = JsonSerializer.SerializeToElement(state);
        var encoded = snapshot.GetRawText();
        if (encoded == measuredLoadout) return;
        measuredLoadout = encoded;
        measure.Emit("loadout", observationTime, PlayerId, null, snapshot);
    }
}
