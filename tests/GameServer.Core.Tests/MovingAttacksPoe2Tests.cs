using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class MovingAttacksPoe2Tests
{
    const uint Shot = Poe2StartingSkills.WeaponAttackId, Arrow = InstanceGemsPoe2.FirstGemSkillId;
    static readonly byte[] East = Convert.FromHexString("00630080B400000000");
    static readonly byte[] North = Convert.FromHexString("0063000080B4000000");
    static readonly byte[] Release = Convert.FromHexString("01AC00");

    static readonly Poe2Items.ItemType Bow = new("Metadata/Items/Weapons/TwoHandWeapons/Bows/FourBow1",
        2191, "Crude Bow", 111853806, 2, 4, 1, 46436, ["Base", "Mods", "Weapon", "Sockets"],
        ItemClass: 13, Stance: 4, Weapon: new(6, 9, 800, 120, 500), Attack: new(700, 800, Projectile: true),
        Wieldable: Poe2Items.BowWieldable, ClassName: "Bow");

    // The same bow and shot speed in both cases. Only the socketed skill's effect type changes.
    static InstanceSessionPoe2 Ranger(bool mobile = true, Func<int, int, bool>? walkable = null)
    {
        string[] types = ["Attack", "Projectile", "RangedAttack", "Bow"];
        var gem = new Poe2Gems.Gem("Metadata/Items/Gems/SkillGemLightningArrow", 524, "Lightning Arrow",
            524, 524, 524, 1, Poe2Gems.SkillKind, 1, 0, 100, 0,
            new(524, "LightningArrowPlayer", 524, "lightning_arrow", "Lightning Arrow",
                Types: mobile ? [.. types, "UsableWhileMoving"] : types),
            [new(1, 1, [1], new(0, 0, [new(0, 0, Projectiles: 1, Flags: Poe2Gems.HitFlags.Projectile)]))],
            SkillTypes: types, Weapons: [Poe2Items.BowWieldable]);
        var table = new Poe2Gems([gem], []);
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        var row = Poe2Classes.Of(CharacterClass.Ranger);
        var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(row, Bow), Poe2StartingSkills.WeaponSetOneSource);
        var player = new PlayerObjectPoe2(200, 200, 100, Mana: 48, ClassRow: row.Index,
            Skills: [.. Poe2StartingSkills.For(row, Bow), .. InstanceGemsPoe2.Skills(table, gems, hand)]);
        var session = new InstanceSessionPoe2(player, weapon: Bow, itemTypes: new Dictionary<string, Poe2Items.ItemType>
            { [Bow.Id] = Bow }, gems: gems, gemTable: table, walkable: walkable);
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        session.Handle(East, 0);
        return session;
    }

    static byte[] Press(uint skill) => Convert.FromHexString($"01A500{skill:X8}0400FF000000001400000000");

    static bool Starts(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m) == InstanceSkillsPoe2.ActionStartedId;

    // A ground action starts with its flags at byte 13, then the player's two compact coordinates.
    static (int X, int Y) From(IEnumerable<byte[]> messages)
    {
        var action = Assert.Single(messages, Starts);
        int at = 15;
        Assert.True(InstanceMovementPoe2.TryReadCompactInt(action, ref at, out int x));
        Assert.True(InstanceMovementPoe2.TryReadCompactInt(action, ref at, out int y));
        return (x, y);
    }

    [Theory]
    [InlineData(Shot)]
    [InlineData(Arrow)]
    public void A_held_shot_repeats_from_the_cell_reached_while_walking(uint skill)
    {
        var session = Ranger();
        Assert.Equal((200, 200), From(session.Handle(Press(skill), 0)));
        Assert.DoesNotContain(session.Tick(0.4), Starts);
        Assert.Equal(Poe2Build.Is100 ? (215, 200) : (200, 200), session.Walk.Cell(0.4));
        Assert.Equal(Poe2Build.Is100 ? (230, 200) : (200, 200), From(session.Tick(0.81)));
        Assert.Equal(skill, session.HeldSkillId);
    }

    [Fact]
    public void An_untagged_gem_does_not_inherit_the_bows_mobile_basic_attack()
    {
        var session = Ranger(mobile: false);
        Assert.Equal((200, 200), From(session.Handle(Press(Arrow), 0)));
        session.Handle(Release, 0.1);
        Assert.Equal((200, 200), session.Walk.Cell(0.6));
        Assert.True(session.Walk.Cell(1).X > 200);
    }

    [Fact]
    public void Shooting_on_the_move_still_stops_at_the_wall()
    {
        var session = Ranger(walkable: (x, _) => x != 211);
        Assert.Equal((200, 200), From(session.Handle(Press(Arrow), 0)));
        Assert.Equal(Poe2Build.Is100 ? (210, 200) : (200, 200), From(session.Tick(0.81)));
    }

    [Fact]
    public void A_roll_interrupting_a_mobile_shot_steers_only_its_remaining_distance()
    {
        var session = Ranger();
        Assert.Equal((200, 200), From(session.Handle(Press(Shot), 0)));
        session.Handle(Release, 0.1);
        var launch = From(session.Handle(Press(Poe2StartingSkills.DodgeRollId), 0.25));
        Assert.Equal(Poe2Build.Is100 ? (209, 200) : (200, 200), launch);
        session.Handle(Convert.FromHexString("02E60000"), 0.35);
        session.Handle(North, 0.75);
        var end = session.RollEnd!.Value;
        Assert.Equal(launch.X + 43, end.X);
        Assert.InRange(end.Y, 211, 212);
        session.Tick(1.25);
        Assert.Equal(end, session.Walk.Cell(1.25));
        Assert.Equal((end.X, end.Y + 37), session.Walk.Cell(2.25));
    }
    // One press, no position corrections. The synthetic bow takes 800 ms, with contact halfway through.
    [Theory]
    [InlineData("straight", 215, 200, 218, 200, 237, 200)]
    [InlineData("turn", 204, 211, 206, 209, 204, 233)]
    [InlineData("wall", 210, 200, 210, 200, 210, 200)]
    [InlineData("roll", 216, 200, null, null, 244, 200)]
    public void Lightning_Arrow_tracks_the_same_cells_as_walking_through_release_and_recovery(
        string route, int contactX, int contactY, int? spawnX, int? spawnY, int xAtOne, int yAtOne)
    {
        bool Walkable(int x, int y) => route != "wall" || x < 211;
        var walking = Ranger(walkable: Walkable);
        var firing = Ranger(walkable: Walkable);
        firing.ProjectileGeometry = true;
        Assert.Single(firing.Handle(Press(Arrow), 0), Starts);
        if (!Poe2Build.Is100)
        {
            // The older profile holds the archer still.
            firing.Handle(Release, 0.06);
            firing.Tick(0.4);
            Assert.Equal((200, 200), firing.Walk.Cell(0.4));
            return;
        }

        void Steer(InstanceSessionPoe2 session, int ms, double time)
        {
            if (route == "turn" && ms == 100) session.Handle(North, time);
            if (route == "roll" && ms == 200)
            {
                Assert.Single(session.Handle(Press(Poe2StartingSkills.DodgeRollId), time), Starts);
                session.Handle(Release, time);
            }
            if (route == "roll" && ms == 270) session.Handle(Convert.FromHexString("02E60000"), time);
            session.Tick(time);
        }

        int xAfterRoll = 0;
        for (int ms = 0; ms <= 2500; ms++)
        {
            double time = ms / 1000.0;
            if (ms == 60) firing.Handle(Release, time);
            Steer(walking, ms, time);
            Steer(firing, ms, time);
            var cell = firing.Walk.Cell(time);
            Assert.Equal(walking.Walk.Cell(time), cell);
            if (route == "wall") Assert.True(cell.X < 211);
            if (ms < 400 || route == "roll") Assert.Null(firing.LastRelease);
            if (ms == 400)
            {
                Assert.Equal((contactX, contactY), cell);
                if (route != "roll")
                {
                    Assert.NotNull(firing.LastRelease);
                    var shot = firing.LastRelease.Value.Release;
                    Assert.Equal(cell, Poe2Projectiles.CellOf(shot.Origin));
                    Assert.Equal((spawnX!.Value, spawnY!.Value), shot.SpawnCell);
                }
            }
            if (ms == 1000) Assert.Equal((xAtOne, yAtOne), cell);
            if (ms == 1500) xAfterRoll = cell.X;
            if (ms == 2500 && route == "roll") Assert.Equal(xAfterRoll + 37, cell.X);
        }
    }

    // The bow is equipped, and its weapon skill is supplied as the Gateway would supply it.
    // Keep the skill record's Stats and SkillStats distinct so the tests exercise their wire merge.
    static InstanceSessionPoe2 Archer(
        IReadOnlyList<(uint Key, int Value)>? stats = null,
        IReadOnlyList<(uint Key, int Value)>? skillStats = null,
        IReadOnlyList<(uint Key, int Value)>? playerStats = null)
    {
        var row = Poe2Classes.Of(CharacterClass.Ranger);
        var skills = Poe2StartingSkills.For(row, Bow).Select(s => s.Id != Shot ? s : s with
        {
            Stats = [.. s.Stats ?? [], .. stats ?? []], SkillStats = skillStats,
        }).ToArray();
        var player = new PlayerObjectPoe2(200, 200, 100, Mana: 48, ClassRow: row.Index, Skills: skills, Stats: playerStats);
        var target = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(220, 200, 1000, MonsterObjectPoe2.BaseComponents));
        var session = new InstanceSessionPoe2(player, weapon: Bow, monsters: [target], random: new Random(1),
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Bow.Id] = Bow }) { CombatRules = false };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        session.Handle(East, 0);
        return session;
    }

    [Theory]
    [InlineData("Stats")]
    [InlineData("SkillStats")]
    [InlineData("Player")]
    public void A_movement_ban_takes_precedence_over_the_bow_and_an_explicit_permission(string source)
    {
        var allow = (InstanceSessionPoe2.CanPerformSkillWhileMovingKey, 1);
        var ban = (InstanceSessionPoe2.CannotPerformSkillsWhileMovingKey, 1);
        var session = source switch
        {
            "Stats" => Archer(stats: [allow, ban]),
            "SkillStats" => Archer(stats: [allow], skillStats: [ban]),
            _ => Archer(stats: [allow], playerStats: [ban]),
        };
        Assert.Equal((200, 200), From(session.Handle(Press(Shot), 0)));
        session.Handle(Release, 0.1);
        Assert.Equal((200, 200), session.Walk.Cell(0.4));
        Assert.True(session.Walk.Cell(1).X > 200);
    }

    [Fact]
    public void An_explicit_permission_in_the_wire_record_and_a_zero_ban_allow_walking()
    {
        var session = Archer(skillStats: [(InstanceSessionPoe2.CanPerformSkillWhileMovingKey, 1),
            (InstanceSessionPoe2.CannotPerformSkillsWhileMovingKey, 0)]);
        Assert.Equal((200, 200), From(session.Handle(Press(Shot), 0)));
        Assert.True(session.Walk.Cell(0.4).X > 200);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Turning_or_stopping_before_the_arrow_leaves_keeps_the_targeted_shot(bool stop)
    {
        var session = Archer();
        uint target = session.MonsterId(0);
        var press = Convert.FromHexString($"01A500{Shot:X8}0400FF08{target:X8}000000DC000000C8");
        Assert.Single(session.Handle(press, 0), Starts);
        var turn = stop ? Convert.FromHexString("0063000000000000") : North;
        Assert.DoesNotContain(session.Handle(turn, 0.1), Starts);
        Assert.DoesNotContain(session.Tick(0.15), Starts);
        Assert.Equal(Shot, session.HeldSkillId);
        Assert.Equal(target, session.HeldTarget);
        session.Handle(Release, 0.2);
        var at = session.Walk.Cell(0.4);
        if (Poe2Build.Is100)
        {
            Assert.True(at.X > 200);
            if (stop) Assert.Equal(200, at.Y);
            else Assert.True(at.Y > 200);
        }
        else Assert.Equal((200, 200), at);
        var landed = session.Tick(1.25);
        Assert.DoesNotContain(landed, Starts);
        Assert.Single(landed, m => BinaryPrimitives.ReadUInt16BigEndian(m) == InstanceSkillsPoe2.ActionHitId
            && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == session.PlayerId);
        Assert.InRange(1000 - session.MonsterLife(0), 6, 9);
    }

}
