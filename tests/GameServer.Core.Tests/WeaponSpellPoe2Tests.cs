using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A weapon's own skill (ItemInherentSkills): the Witch's Withered Wand grants Chaos Bolt, a projectile spell.</summary>
public class WeaponSpellPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Zombie = 0x1001;

    // Chaos Bolt at level 1: GEPL 6193, GESSPL 7957, 5-9 chaos damage, 750 ms cast (live data, 2026-11-29).
    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand", 1,
        1, 3, 1, 0, ["Base"], ItemClass: 8, Wieldable: 2, StartingClasses: [1],
        Grants: new(177, "WeaponGrantedChaosboltPlayer", "Chaos Bolt", 750, [[1, 6193, 7957, 5, 9], [2, 6194, 7958, 7, 13]]));

    [Fact]
    public void The_wand_grants_its_spell_of_weapon_set_one()
    {
        var skills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch), Wand);

        var bolt = Assert.Single(skills, s => s.Id == Poe2StartingSkills.WeaponGrantedSkillId);
        Assert.Equal((6193u, 7957u, Poe2StartingSkills.WeaponSetOneSource), (bolt.EffectsPerLevelRow, bolt.StatSetsPerLevelRow, bolt.Source));
        Assert.Equal(new AttackPoe2(5, 9, 750, Poe2StartingSkills.SpellProjectileRange, Projectile: true), AttackPoe2.Of(bolt));
        Assert.Null(Poe2StartingSkills.Granted(Wand with { Grants = null }));
    }

    // The player at (200, 200), one zombie at (x, y), out of its aggro range so that it stands.
    static InstanceSessionPoe2 InWorld(int x, int y)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, ObjectSize: 3, MaxAgroRange: 1);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(x, y, 20, MonsterObjectPoe2.BaseComponents), variety);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch), Wand)), monsters: [zombie], random: new Random(1));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    // C→S 0x1a5 without a target: the skill used towards (dx, dy) from the player.
    static byte[] CastAt(int dx, int dy) => Convert.FromHexString(
        "01A500" + Poe2StartingSkills.WeaponGrantedSkillId.ToString("X8") + "0400FF00" + dx.ToString("X8") + dy.ToString("X8"));

    static bool HitsZombie(IEnumerable<byte[]> sent) => sent.Any(m => m[0] == 0x01 && m[1] == 0xcf && m[5] == (Zombie & 0xff));

    [Fact]
    public void Walking_during_a_targeted_chaos_bolt_preserves_the_cast()
    {
        var session = InWorld(240, 201);
        var cast = Convert.FromHexString($"01A500{Poe2StartingSkills.WeaponGrantedSkillId:X8}0400FF08{Zombie:X8}000000F0000000C9");
        session.Handle(cast, 1);
        session.Handle(InstanceCombatPoe2Tests.Release, 1);
        session.Handle(Convert.FromHexString("00630080B400000000"), 1.1); // walk east before release at 1.5

        Assert.False(HitsZombie(session.Tick(1.49)));
        Assert.True(HitsZombie(session.Tick(1.65)));
        Assert.InRange(session.MonsterLife(0), 11, 15);
        Assert.False(HitsZombie(session.Tick(1.9)));
    }

    // Live 2026-11-29: a Chaos Bolt cast again while the last was in the air (a held or quick second cast) took that bolt
    // back; it flew through the monster and did nothing.
    [Fact]
    public void A_bolt_in_the_air_still_hits_when_the_next_cast_starts()
    {
        var session = InWorld(240, 201);
        session.Handle(CastAt(80, 0), 1);
        session.Handle(InstanceCombatPoe2Tests.Release, 1);

        session.Handle(CastAt(80, 0), 1.55);                         // the first bolt left at 1.5 and lands at 1.61

        Assert.True(HitsZombie(session.Tick(1.65)));
    }

    [Fact]
    public void A_bolt_cast_at_the_ground_hits_the_first_monster_on_its_way_after_the_cast_and_its_flight()
    {
        var session = InWorld(240, 201);

        var echo = session.Handle(CastAt(80, 0), 1);
        session.Handle(InstanceCombatPoe2Tests.Release, 1);   // the client lets go at once

        Assert.Single(echo);                                          // the action started (0x1c8)
        // Two thirds of the 750 ms cast (its contact), then 40 cells at about 350 cells/s: 1.614.
        Assert.False(HitsZombie(session.Tick(1.59)));
        Assert.True(HitsZombie(session.Tick(1.64)));
        Assert.True(session.MonsterLife(0) is >= 11 and <= 15);
    }

    [Fact]
    public void A_bolt_misses_a_monster_off_its_line()
    {
        var session = InWorld(240, 220);

        session.Handle(CastAt(80, 0), 1);
        session.Handle(InstanceCombatPoe2Tests.Release, 1);   // the client lets go at once

        Assert.False(HitsZombie(session.Tick(3)));
        Assert.Equal(20, session.MonsterLife(0));
    }
}
