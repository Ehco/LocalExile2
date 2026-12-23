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

    /// <summary>A pet beside the player: its object id, Pet slot, side (+1 slot 18, −1 slot 19), walk and goal.</summary>
    private sealed class SpawnedPet
    {
        public uint Id;
        public byte Slot;
        public int Side;
        public required MonsterWalk Walk;
        public (int X, int Y)? Goal;
        public required Poe2CosmeticLooks.PetType Type;
    }

    private readonly List<SpawnedPet> _pets = [];

    /// <summary>A pet walks after the player once it is farther than this (cells), to a spot <see cref="PetDistance"/>
    /// beside the player.</summary>
    public const double PetLeash = 14;
    public const int PetDistance = 6;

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
            foreach (var m in InstanceCombatPoe2.PlayerStatsUpdate(PlayerId, WithSlow([.. _player.Stats ?? [], .. gone]))) yield return m;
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
                Walk = new MonsterWalk(cell.X, cell.Y, PetSpeed()),
            };
            _pets.Add(pet);
            var obj = new PetObjectPoe2(cell.X, cell.Y, PlayerId, type.Components,
                SharedStates: [.. type.SharedStates.Select(s => s.Default)]);
            CosmeticLog?.Invoke($"pet 0x{pet.Id:x} {type.Type} (Pet row {type.Row}, slot {slot}) at ({cell.X}, {cell.Y})");
            yield return InstanceProtocolPoe2.CreateObject(pet.Id, InstanceEntities.ObjectTypeHash(type.Type), obj.Blob());
        }
    }

    // The last time the pets were ticked: where the player is when a pick respawns them.
    private double _petClock;

    // The estimate walks the pet at the client's speed for it (PetObjectPoe2.Speed). It used to run at the player's speed
    // × 1.15 (85.1 cells/s with Game_POE2_MOVE_SPEED=100) while the client walked the pet at 37: a 0x64 bends a lagging
    // object back onto the line but does not close a lag along it, so the gap grew with every second of following until a
    // 0x64 came 46 cells or more from the client's pet, which the client hard-sets (0x1421593c8): the teleports.
    private static double PetSpeed() => PetObjectPoe2.Speed;

    // Where a pet stands by the player: PetDistance cells to its side, on the walk map; the player's cell when blocked.
    private (int X, int Y) PetSpot((int X, int Y) player, int side)
    {
        (int X, int Y) spot = (player.X + side * PetDistance, player.Y + PetDistance / 2);
        return _walkable is { } walkable && !walkable(spot.X, spot.Y) ? player : spot;
    }

    /// <summary>A pet this far (cells) from the player is put beside it (<see cref="TeleportPetToOwner"/>). The official
    /// server teleports a left-behind pet to its owner: five pet .ot files handle Positioned.on_position_set "when
    /// forced-teleported to owner" / "when teleported to owner" (TriceratopsPet, LightningTriceratopsPet,
    /// JusticeGriffonFoalPet, GiantRat, OtterPet/Otters). Its distance is not in the client; this one is the client's own
    /// snap distance for a 0x64 (dist² ≥ 0x844, 0x1421593c8), chosen by the user (2026-12-01).</summary>
    public const double PetTeleport = 46;

    // A pet left behind put beside its owner: its walk stopped first (a 0x64 stop leaves the position alone; without it the
    // client would walk on in the stored direction from the new cell), then 0x1dd, Positioned's position set, which the
    // .ot's on_position_set answers. It follows again from there.
    private IEnumerable<byte[]> TeleportPetToOwner(SpawnedPet pet, (int X, int Y) spot, double now)
    {
        if (pet.Walk.Stop(now) is { } stop) yield return SendWalk(pet.Id, pet.Walk, stop, now);
        pet.Walk.Place(spot, now);
        pet.Walk.Synced(now);
        pet.Goal = null;
        CosmeticLog?.Invoke($"pet 0x{pet.Id:x}: {PetTeleport} cells or more behind, put beside the player at ({spot.X}, {spot.Y})");
        yield return InstanceMovementPoe2.Teleport(pet.Id, spot.X, spot.Y);
    }

    // Each tick: a pet PetTeleport or more from the player is put beside it; one farther than PetLeash walks (0x64, as a
    // monster) to its spot beside the player, the route planned again as the player moves; it stops there.
    private IEnumerable<byte[]> PetTick(double now)
    {
        _petClock = now;
        if (_pets.Count == 0) yield break;
        var player = Walk.Cell(now);
        foreach (var pet in _pets)
        {
            if (pet.Walk.Tick(now) is { } arrived) { pet.Goal = null; yield return SendWalk(pet.Id, pet.Walk, arrived, now); }
            var at = pet.Walk.Cell(now);
            if (Distance(at, player) >= PetTeleport)
            {
                foreach (var m in TeleportPetToOwner(pet, PetSpot(player, pet.Side), now)) yield return m;
                continue;
            }
            if (pet.Goal is null && Distance(at, player) <= PetLeash) continue;
            var goal = PetSpot(player, pet.Side);
            if (pet.Goal is { } g && Distance(g, goal) < 3 && pet.Walk.Walking) continue;
            pet.Goal = goal;
            var next = _walkable is { } walkable ? GridPath.Next(walkable, at, goal, 1, body: 1) : goal;
            pet.Walk.Speed = PetSpeed();
            if (pet.Walk.Go(next, now, MonsterCorrectionSeconds) is { } order) yield return SendWalk(pet.Id, pet.Walk, order, now);
        }
    }
}
