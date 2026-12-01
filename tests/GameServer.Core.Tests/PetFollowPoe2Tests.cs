using System.Buffers.Binary;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A worn pet following the player (InstanceSessionPoe2.CosmeticLooks.cs PetTick; live 2026-12-01 the pet "kept
/// teleporting"): it walks at the speed the client gives it from the player's movement_velocity_+permyriad, never stops
/// on the way, stops at its spot, and is put beside the player only when it has no route.</summary>
public class PetFollowPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    // WASD east and west (dx ±180) and the stop, in lockstep (no cell); the dodge roll (live 2026-11-04).
    static readonly byte[] East = Convert.FromHexString("00630080B400000000");
    static readonly byte[] West = Convert.FromHexString("006300BF4C00000000");
    static readonly byte[] Stop = Convert.FromHexString("0063000000000000");
    static readonly byte[] DodgeUse = Convert.FromHexString("01A500000001030400FF0000000007FFFFFFE8");

    const uint KiwiHash = 0x66666666;

    static readonly Poe2CosmeticLooks.PetType Kiwi = new(0, "Metadata/Pet/Kiwi/Basic",
        ["Positioned", "Stats", "Pathfinding", "Buffs", "Life", "Animated", "Actor", "PetAi", "Functions"], "Metadata/Pet/Kiwi/Basic.ao", []);

    static readonly Poe2CosmeticLooks Table = new([new(18, "Pet", null, 15, false)], [new(KiwiHash, 0, 0, [], [], Kiwi)]);

    static (InstanceSessionPoe2 Session, IReadOnlyList<byte[]> Entered) Enter(int movementPermyriad = 0,
        Func<int, int, bool>? walkable = null)
    {
        var player = new PlayerObjectPoe2(200, 200, 58, Skills: Poe2StartingSkills.For(Accounts.Poe2Classes.Of(Accounts.CharacterClass.Warrior)),
            Stats: movementPermyriad == 0 ? null : [(Poe2CharacterStats.MovementVelocityPermyriad, movementPermyriad)]);
        var session = new InstanceSessionPoe2(player, walkSpeed: DirectionWalk.DefaultSpeed * (1 + movementPermyriad / 10000.0),
            walkable: walkable);
        session.SetUpShop(0, [KiwiHash], new Poe2Microtransactions([new("Kiwi", 14, KiwiHash, "")]), null);
        session.SetUpCosmetics([new(18, KiwiHash)], null);
        session.CosmeticLooks = Table;
        return (session, session.Handle(AreaGenerated, 0));
    }

    static ushort Id(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m);
    static uint Object(byte[] m) => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2));

    // A 0x64's direction and cell.
    static (int Dx, int Dy, int X, int Y) Move(byte[] m)
    {
        int at = 13;
        Span<int> v = stackalloc int[4];
        for (int i = 0; i < 4; i++) Assert.True(InstanceMovementPoe2.TryReadCompactInt(m, ref at, out v[i]));
        return (v[0], v[1], v[2], v[3]);
    }

    // Ticks at the client's 30 frames a second from `from` to `to`, keeping the messages to the pet.
    static List<byte[]> Run(InstanceSessionPoe2 session, uint pet, double from, double to) =>
        [.. RunWithPlayer(session, pet, from, to).Select(s => s.Message)];

    // The same, with where the player was when each message went.
    static List<((int X, int Y) Player, byte[] Message)> RunWithPlayer(InstanceSessionPoe2 session, uint pet, double from, double to)
    {
        var sent = new List<((int X, int Y), byte[])>();
        for (double t = from; t <= to + 1e-9; t += 1 / 30.0)
            sent.AddRange(session.Tick(t).Where(m => m.Length >= 6 && Object(m) == pet).Select(m => (session.Walk.Cell(t), m)));
        return sent;
    }

    [Fact]
    public void A_pet_is_made_as_fast_as_the_player()
    {
        var (session, entered) = Enter(movementPermyriad: 10000);
        uint pet = Assert.Single(session.Pets).Id;

        var create = entered.Single(m => Id(m) == 0x2f7 && Object(m) == pet);
        Assert.Equal(InstanceProtocolPoe2.CreateObject(pet, InstanceEntities.ObjectTypeHash(Kiwi.Type),
            new PetObjectPoe2(200 + InstanceSessionPoe2.PetDistance, 200 + InstanceSessionPoe2.PetDistance / 2, session.PlayerId,
                Kiwi.Components, SharedStates: [], MovementPermyriad: 10000).Blob()), create);
        // Pet.ot's base_speed 37 doubled, as the player's.
        Assert.Equal(74, session.PetSpeed, 6);
        Assert.Equal(session.Walk.Speed, session.PetSpeed, 6);
    }

    [Fact]
    public void Without_a_movement_stat_the_pet_walks_at_its_base_speed_and_its_blob_has_only_its_life()
    {
        Assert.Equal(PetObjectPoe2.BaseSpeed, PetObjectPoe2.Speed(0));
        Assert.Equal(PetObjectPoe2.BaseSpeed * 1.5, PetObjectPoe2.Speed(5000), 6);
        Assert.Equal(0, PetObjectPoe2.Speed(-20000));   // the client clamps the stat at −10000
        Assert.Equal([(Poe2CharacterStats.MaximumLife, 100)], PetObjectPoe2.StatList(0));
        var (session, _) = Enter();
        Assert.Equal(DirectionWalk.DefaultSpeed, session.PetSpeed);
    }

    [Fact]
    public void The_pet_follows_the_running_player_without_a_stop_or_a_jump_and_stops_at_its_spot()
    {
        // On a walk map: the route comes in waypoints (GridPath, at most 16 cells on), each of which used to end in a stop.
        var (session, _) = Enter(movementPermyriad: 10000, walkable: (_, _) => true);
        uint pet = session.Pets[0].Id;

        session.Handle(East, 0);
        var running = RunWithPlayer(session, pet, 1 / 30.0, 3);

        // Only direction moves: no stop on the way, no hard set (0x1dd), all heading east.
        Assert.True(running.Count >= 10, $"{running.Count} moves");
        Assert.All(running, s => Assert.Equal(InstanceMovementPoe2.DirectionMoveEchoId, Id(s.Message)));
        Assert.All(running, s => Assert.True(Move(s.Message) is { Dx: > 0, Dy: 0 }));
        // It keeps up at the player's speed: each move goes from no farther behind the player than when it set off (the
        // leash), and a correction goes out every MonsterWalk.CorrectionSeconds (one frame's rounding late at most).
        Assert.All(running, s => Assert.True(s.Player.X - Move(s.Message).X <= InstanceSessionPoe2.PetLeash,
            $"pet at {Move(s.Message).X}, player at {s.Player.X}"));
        Assert.True(running.Count >= (int)(2.5 / (MonsterWalk.CorrectionSeconds + 1 / 30.0)));

        session.Handle(Stop, 3);
        var stopping = Run(session, pet, 3 + 1 / 30.0, 5);
        var stops = stopping.Where(m => Id(m) == InstanceMovementPoe2.DirectionMoveEchoId && Move(m) is { Dx: 0, Dy: 0 }).ToList();
        var stop = Move(Assert.Single(stops));
        Assert.Same(stops[0], stopping[^1]);
        var standing = session.Walk.Cell(5);
        var spot = (standing.X + InstanceSessionPoe2.PetDistance, standing.Y + InstanceSessionPoe2.PetDistance / 2);
        Assert.True(Math.Abs(stop.X - spot.Item1) <= 1 && Math.Abs(stop.Y - spot.Item2) <= 1, $"stopped at {stop.X}, {stop.Y}");
        Assert.DoesNotContain(stopping, m => Id(m) == InstanceMovementPoe2.TeleportId);
        Assert.Empty(Run(session, pet, 5 + 1 / 30.0, 6));
    }

    [Fact]
    public void A_sprint_gives_the_pet_the_sprints_speed_too()
    {
        var (session, _) = Enter();
        uint pet = session.Pets[0].Id;
        session.Handle(East, 0);
        session.Handle(DodgeUse, 0.1);

        var sent = Run(session, pet, 1 / 30.0, 0.7);

        Assert.True(session.Sprinting);
        Assert.Contains(InstanceCombatPoe2.StatsUpdate(pet,
            [(Poe2CharacterStats.MaximumLife, 100), (Poe2CharacterStats.MovementVelocityPermyriad, 5000)]), sent);
        Assert.Equal(DirectionWalk.DefaultSpeed * 1.5, session.PetSpeed, 6);
        Assert.Equal(session.Walk.Speed, session.PetSpeed, 6);

        // The sprint ends at the stop: the pet's stat goes back with it.
        session.Handle(Stop, 0.8);
        Assert.Contains(InstanceCombatPoe2.StatsUpdate(pet, PetObjectPoe2.StatList(0)), Run(session, pet, 0.8 + 1 / 30.0, 0.9));
        Assert.Equal(DirectionWalk.DefaultSpeed, session.PetSpeed);
    }

    [Fact]
    public void A_pet_with_no_route_to_the_player_is_put_beside_it()
    {
        // The pet's spot on entering, (206, 203), walled in by a ring of blocked cells.
        static bool Walkable(int x, int y) => Math.Max(Math.Abs(x - 206), Math.Abs(y - 203)) != 2;
        var (session, _) = Enter(walkable: Walkable);
        uint pet = session.Pets[0].Id;

        session.Handle(West, 0);
        session.Handle(Stop, 1);
        var sent = Run(session, pet, 1 / 30.0, 2);

        var standing = session.Walk.Cell(2);
        var spot = (standing.X + InstanceSessionPoe2.PetDistance, standing.Y + InstanceSessionPoe2.PetDistance / 2);
        Assert.Contains(InstanceMovementPoe2.Teleport(pet, spot.Item1, spot.Item2), sent);
        // Standing there: nothing more.
        Assert.Empty(Run(session, pet, 2 + 1 / 30.0, 3));
    }
}
