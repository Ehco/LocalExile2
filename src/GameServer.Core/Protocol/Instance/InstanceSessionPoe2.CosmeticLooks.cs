using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The worn cosmetics drawn (PORTING-POE2.md, wave 94; <see cref="Poe2CosmeticLooks"/> has the data): off unless the
/// Gateway gives the session a table (<c>Game_POE2_MTX_DRAW=1</c>). The worn table (0x226) alone draws nothing on the
/// model: the skins, attachments and weapon effects go in the player's Inventories records (0x2f9 to component 8, as an
/// equipment change sends them), the cosmetic-only visual slots as records of their own; a worn pet is an object that
/// follows the player; footprints, apparitions and the like are the player's stats. Each goes out on entering an area
/// and after each pick (0x22c), and every equipment look the session sends is dressed. Not seen live.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>What the worn cosmetics draw; null (the default) draws nothing.</summary>
    public Poe2CosmeticLooks? CosmeticLooks { get; set; }

    // The cosmetic-only visual slots the model was ever given a cosmetic in: an update empties those no longer worn.
    private readonly HashSet<byte> _cosmeticSlotsUsed = [];

    // The stat keys the worn cosmetics last gave the player (sent as 0 once no longer worn).
    private IReadOnlyList<(uint Key, int Value)> _cosmeticStats = [];

    /// <summary>A pet beside the player: its object id, Pet slot, side (+1 slot 18, −1 slot 19), walk, goal (null:
    /// standing) and when its route was last planned.</summary>
    private sealed class SpawnedPet
    {
        public uint Id;
        public byte Slot;
        public int Side;
        public required MonsterWalk Walk;
        public (int X, int Y)? Goal;
        public double PlannedAt = double.NegativeInfinity;
        public required Poe2CosmeticLooks.PetType Type;
    }

    private readonly List<SpawnedPet> _pets = [];

    /// <summary>A pet walks after the player once it is farther than this (cells), to a spot <see cref="PetDistance"/>
    /// beside the player. Ours: the follow distances are the server's PetAi (the client has a <c>ServerPetAi</c> name
    /// only), and neither the .ot (PetAi keys: idle_relaxed_chance, disable_idle_relaxed_repeat,
    /// disable_move_during_idle_relaxed_in_hideout, parsers <c>0x141ddac20</c> / <c>0x141ddac80</c>), Stats nor
    /// GameConstants give them.</summary>
    public const double PetLeash = 14;
    public const int PetDistance = 6;

    // The movement_velocity_+permyriad the pets were last sent (their blob's or a 0x1d3's).
    private int _petPermyriad;

    /// <summary>The pets in the area: (object id, Pet slot, type path).</summary>
    public IReadOnlyList<(uint Id, byte Slot, string Type)> Pets
    {
        get { lock (_lock) return [.. _pets.Select(p => (p.Id, p.Slot, p.Type.Type))]; }
    }

    /// <summary>One line per cosmetic drawn, for the Gateway's log.</summary>
    public Action<string>? CosmeticLog { get; set; }

    // The worn cosmetics the client is told of (WornEntries: owned and known), as (MicrotransactionSlot Id, HASH32).
    private List<(byte Slot, uint Hash)> WornPairs() => [.. WornEntries().Select(w => (w.Slot, w.Hash))];

    // The model's records dressed in the worn cosmetics. In an update (`update`) the cosmetic-only slots once filled
    // and no longer worn go out empty.
    private IReadOnlyList<VisibleItem> DressLooks(IReadOnlyList<VisibleItem> looks, bool update)
    {
        if (CosmeticLooks is not { } table) return looks;
        var worn = WornPairs();
        var filled = table.CosmeticSlotsFilled(worn);
        var dressed = table.Dress(looks, worn, update ? _cosmeticSlotsUsed.Where(s => !filled.Contains(s)).ToList() : null);
        _cosmeticSlotsUsed.UnionWith(filled);
        return dressed;
    }

    /// <summary>On entering (after the worn table) and after a pick: the dressed look, the cosmetics' stats and the pets.
    /// <paramref name="pickedSlot"/> is the slot just picked (null on entering): the pets come again only when a Pet slot
    /// changed.</summary>
    private IEnumerable<byte[]> CosmeticDrawMessages(byte? pickedSlot)
    {
        if (CosmeticLooks is not { } table) yield break;
        var worn = WornPairs();
        bool any = worn.Count > 0 || _cosmeticSlotsUsed.Count > 0 || _cosmeticStats.Count > 0 || _pets.Count > 0;
        if (!any) yield break;
        if (SendEquipmentLook)
        {
            var looks = WornLooks(empty: true);
            _player = _player with { Visible = WornLooks(empty: false) };
            CosmeticLog?.Invoke($"look: {string.Join(", ", looks.Where(l => l.SkinHash != 0 || l.EffectHash != 0 || l.VisualIdentity == 0)
                .Select(l => $"slot {l.Slot} skin 0x{l.SkinVisual:x4}/0x{l.SkinHash:x8} effect 0x{l.EffectVisual:x4}/0x{l.EffectHash:x8}"))}");
            yield return InstanceEquipmentPoe2.Worn(PlayerId, looks, []);
        }
        var stats = table.Stats(worn);
        if (!stats.SequenceEqual(_cosmeticStats))
        {
            var keys = stats.Select(s => s.Key).ToHashSet();
            var gone = _cosmeticStats.Where(s => !keys.Contains(s.Key)).Select(s => (s.Key, 0)).ToList();
            var oldKeys = _cosmeticStats.Select(s => s.Key).ToHashSet();
            _player = _player with { Stats = [.. (_player.Stats ?? []).Where(s => !keys.Contains(s.Key) && !oldKeys.Contains(s.Key)), .. stats] };
            _cosmeticStats = stats;
            CosmeticLog?.Invoke($"stats: {string.Join(", ", stats.Select(s => $"{s.Key}={s.Value}"))}");
            foreach (var m in InstanceCombatPoe2.PlayerStatsUpdate(PlayerId, [.. _player.Stats ?? [], .. gone])) yield return m;
        }
        if (pickedSlot is null or Poe2CosmeticLooks.PetSlot1 or Poe2CosmeticLooks.PetSlot2)
            foreach (var m in RespawnPets(table, worn)) yield return m;
    }

    // The worn pets again: the old ones removed, one object per worn Pet slot beside the player (slot 18 on its right,
    // 19 on its left), each owned by the player (PetAi). A type the blob cannot write is logged and left out.
    private IEnumerable<byte[]> RespawnPets(Poe2CosmeticLooks table, IReadOnlyList<(byte Slot, uint Hash)> worn)
    {
        foreach (var old in _pets) yield return InstanceProtocolPoe2.RemoveObject(old.Id);
        _pets.Clear();
        var player = (_player.GridX, _player.GridY);
        if (InWorld) player = Walk.Cell(_petClock);
        _petPermyriad = PlayerMovementPermyriad;
        foreach (var (slot, type) in table.Pets(worn))
        {
            if (!PetObjectPoe2.CanSerialize(type.Components, type.SharedTimers))
            {
                CosmeticLog?.Invoke($"pet {type.Type}: components {string.Join(", ", type.Components)} not written, not spawned");
                continue;
            }
            int side = slot == Poe2CosmeticLooks.PetSlot1 ? 1 : -1;
            var cell = PetSpot(player, side);
            var pet = new SpawnedPet
            {
                Id = _nextItemId++, Slot = slot, Side = side, Type = type,
                Walk = new MonsterWalk(cell.X, cell.Y, PetObjectPoe2.Speed(_petPermyriad)),
            };
            _pets.Add(pet);
            var obj = new PetObjectPoe2(cell.X, cell.Y, PlayerId, type.Components,
                SharedStates: [.. type.SharedStates.Select(s => s.Default)], MovementPermyriad: _petPermyriad);
            CosmeticLog?.Invoke($"pet 0x{pet.Id:x} {type.Type} (Pet row {type.Row}, slot {slot}) at ({cell.X}, {cell.Y})");
            yield return InstanceProtocolPoe2.CreateObject(pet.Id, InstanceEntities.ObjectTypeHash(type.Type), obj.Blob());
        }
    }

    // The last time the pets were ticked: where the player is when a pick respawns them.
    private double _petClock;

    /// <summary>The player's final movement_velocity_+permyriad as the client has it now: its stat list's, plus the
    /// sprint's increase while sprinting (the sprint's 0x1d3, <see cref="SprintStats"/>).</summary>
    private int PlayerMovementPermyriad => MovementPermyriad + (_sprinting ? SprintMovementPercent * 100 : 0);

    /// <summary>The speed the client walks the pets at now (cells/s), which the server's estimate of them keeps.</summary>
    public double PetSpeed { get { lock (_lock) return PetObjectPoe2.Speed(_petPermyriad); } }

    // Where a pet stands by the player: PetDistance cells to its side, on the walk map; the player's cell when blocked.
    private (int X, int Y) PetSpot((int X, int Y) player, int side)
    {
        (int X, int Y) spot = (player.X + side * PetDistance, player.Y + PetDistance / 2);
        return _walkable is { } walkable && !walkable(spot.X, spot.Y) ? player : spot;
    }

    // Each tick, the pets follow the player (live 2026-12-01: a LandSharkPet "kept teleporting"). The client does not
    // move a pet itself: its PetAi component (vtable 0x1434e8a80) only reads the owner (0x141ddc120), resolves it
    // (0x141ddb7b0 → 0x141ddbb80, which hooks the StatTracking stats) and has no movement; the walk is the server's, a
    // 0x64 direction move as a monster's (MonsterWalk). Two things made it jump:
    // - its speed: the estimate ran at the player's speed × 1.15 (85 cells/s live) while the client walked the pet at its
    //   own 37 (PetObjectPoe2.Speed, no movement stat sent), so the client fell behind until a 0x64 came from 46 cells or
    //   more off, which the client's 0x64 case hard-sets (0x1421593c8). Now the pet carries the player's
    //   movement_velocity_+permyriad (sprint included), sent again whenever it changes, and the estimate walks at the
    //   speed the client computes from it;
    // - the walk stopped at every waypoint of its route (a stop 0x64, then a new move one frame later). Now it stops only
    //   at its spot beside the player; between waypoints it walks on, the route planned again every
    //   MonsterWalk.CorrectionSeconds and when the waypoint is reached, and the estimate carries on past a waypoint as the
    //   client does (MonsterWalk.Overrun) instead of waiting there for the next frame.
    // A pet with no route to the player (cut off by the walk map) is put beside it (0x1dd), the only way there.
    private IEnumerable<byte[]> PetTick(double now)
    {
        _petClock = now;
        if (_pets.Count == 0) yield break;
        int permyriad = PlayerMovementPermyriad;
        if (permyriad != _petPermyriad)
        {
            _petPermyriad = permyriad;
            foreach (var pet in _pets) yield return InstanceCombatPoe2.StatsUpdate(pet.Id, PetObjectPoe2.StatList(permyriad));
        }
        double speed = PetObjectPoe2.Speed(_petPermyriad);
        var player = Walk.Cell(now);
        foreach (var pet in _pets)
        {
            // Past its waypoint the client walks on in the direction until the next move (a wall stops it there).
            if (pet.Walk.Overrun(now) is { } on
                && (_walkable is not { } open || open((int)Math.Round(on.X), (int)Math.Round(on.Y))))
                pet.Walk.WalkOn(on, now);
            var at = pet.Walk.Cell(now);
            if (pet.Goal is null && Distance(at, player) <= PetLeash) continue;
            // Planned again on the correction's beat (so each correction carries a fresh route), and at once when standing,
            // at the waypoint, or at a new speed.
            bool due = now - pet.PlannedAt >= MonsterWalk.CorrectionSeconds - 1e-9;
            if (!due && pet.Goal is not null && pet.Walk.Walking && now < pet.Walk.Arrive && pet.Walk.Speed == speed) continue;
            if (due) pet.PlannedAt = now;
            pet.Walk.Speed = speed;
            var goal = PetSpot(player, pet.Side);
            pet.Goal = goal;
            var next = _walkable is { } walkable ? GridPath.Next(walkable, at, goal, 1, body: 1) : goal;
            if (next == at)
            {
                if (Distance(at, goal) <= 1)
                {
                    // At its spot: it stands until the player is out of the leash again.
                    pet.Goal = null;
                    if (pet.Walk.Stop(now) is { } stop) yield return SendWalk(pet.Id, pet.Walk, stop, now);
                    continue;
                }
                foreach (var m in PutPetBeside(pet, goal, now)) yield return m;
                continue;
            }
            if (pet.Walk.Go(next, now, MonsterCorrectionSeconds) is { } order) yield return SendWalk(pet.Id, pet.Walk, order, now);
        }
    }

    // A pet put on its spot: its walk stopped first (the client keeps walking a stored direction), then 0x1dd.
    private IEnumerable<byte[]> PutPetBeside(SpawnedPet pet, (int X, int Y) spot, double now)
    {
        if (pet.Walk.Stop(now) is { } stop) yield return SendWalk(pet.Id, pet.Walk, stop, now);
        pet.Walk.Place(spot, now);
        pet.Walk.Synced(now);
        pet.Goal = null;
        CosmeticLog?.Invoke($"pet 0x{pet.Id:x}: no route to the player, put at ({spot.X}, {spot.Y})");
        yield return InstanceMovementPoe2.Teleport(pet.Id, spot.X, spot.Y);
    }
}
