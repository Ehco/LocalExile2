using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The supports' pierce and chains on an attack's projectiles: pierced first, each contact by its own roll, then
/// chained to monsters not struck yet, and gone again with the support.</summary>
public class AttackSkillsPoe2TestsPierceChain
{
    const uint GemId = InstanceGemsPoe2.FirstGemSkillId, SkillSlots = 63;
    const int Life = 100_000, Never = 4001, Half = 4002, Pierce = 4003, Always = 4004, Chain = 4005, ChainTwice = 4006,
        PierceLess = 4007, ChainLess = 4008, Fork = 4009;
    static readonly byte[] Release = Convert.FromHexString("01AC00");
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly Poe2Items.ItemType Bow =
        new("Metadata/Items/Weapons/Bow", 1, "Bow", 1, 2, 3, 1, 1, [], Weapon: new(10, 10, 800, 120, 500), Wieldable: Poe2Items.BowWieldable);

    static Poe2Supports.Support Support(int row, params (string Stat, int Value)[] stats) =>
        new(row, $"Test {row}", $"Test{row}Player", 1, 1, ["Projectile"], [], [], false, false, [new(1, 100, stats.ToDictionary(s => s.Stat, s => s.Value))]);
    static readonly Poe2Supports Supports = new(
    [
        Support(Never, ("base_chance_to_pierce_%", 0)), Support(Half, ("base_chance_to_pierce_%", 50)),
        Support(Pierce, ("base_chance_to_pierce_%", 100)), Support(Always, ("always_pierce", 1)),
        Support(Chain, ("number_of_chains", 1)), Support(ChainTwice, ("number_of_chains", 2)),
        Support(PierceLess, ("base_chance_to_pierce_%", 100), ("support_pierce_projectile_damage_+%_final_if_pierced_enemy", -20)),
        Support(ChainLess, ("number_of_chains", 2), ("support_chain_hit_damage_+%_final_after_chaining", -30)),
        Support(Fork, ("projectiles_fork", 1), ("support_fork_forked_projectile_damage_+%_final", -30))
            with { Excluded = ["ProjectileNoCollision"] },
    ], []);

    static Poe2Gems.Gem GemOf(Poe2Supports.Support s) => new("Metadata/Items/Gems/SupportGem" + s.Row, s.Row, s.Name, (uint)(0x50000000 + s.Row),
        s.Row, s.Row, 1, Poe2Gems.SupportKind, 1, 0, 0, 0, new Poe2Gems.Effect(s.Row, s.Effect, (uint)s.Row, null, null),
        [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [new(0, 0)]))], GemType: 1);

    static readonly string[] Arrow = ["Attack", "Projectile", "RangedAttack"];
    static Poe2Gems.Gem Attack(int projectiles = 1, int pierce = 0, int chains = 0, params Poe2Gems.StatSet[] sets) =>
        new("Metadata/Items/Gems/Shot", 700, "Shot", 700, 700, 700, 1, Poe2Gems.SkillKind, 1, 0, 0, 0,
            new Poe2Gems.Effect(700, "TestShot", 700, "test_shot", "Shot", Types: Arrow, Sets: sets.Length > 0 ? sets : null),
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0,
                [new(0, 0, Projectiles: projectiles, Pierce: pierce, Chains: chains, Flags: Poe2Gems.HitFlags.Projectile)]))], SkillTypes: Arrow);
    static Poe2Gems.StatSet Set(string id, string[] flags, params (string Stat, int Value)[] stats) => new(id, flags, stats.ToDictionary(s => s.Stat, s => s.Value));

    /// <summary>Rolls given in advance; it counts them.</summary>
    sealed class Rolls(params double[] values) : Random
    {
        public int Taken;
        public override double NextDouble() => Taken < values.Length ? values[Taken++] : throw new InvalidOperationException("one roll too many");
    }

    sealed class Range
    {
        public readonly InstanceSessionPoe2 Session;
        public readonly List<(int Monster, int Damage)> Hits = [];
        readonly int _count;
        double _now;

        public Range(Poe2Gems.Gem gem, int[] supports, (int X, int Y)[] monsters, Random? rolls = null, Func<int, int, bool>? walkable = null)
        {
            _count = monsters.Length;
            var table = Poe2Gems.WithSupports(new([gem, .. Supports.Supports.Select(GemOf)], []), Supports);
            int[] gems = [Poe2Gems.Encode(700, 1, 0), .. supports.Select((row, k) => Poe2Gems.EncodeSupport(row, 1, 0, k))];
            var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, Bow), Poe2StartingSkills.WeaponSetOneSource);
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6,
                    Skills: [new(Poe2StartingSkills.PunchId, 0, 0, hand.Stats), .. InstanceGemsPoe2.Skills(table, gems, hand)]), walkable: walkable,
                monsters: [.. monsters.Select(m => new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
                    new MonsterObjectPoe2(m.X, m.Y, Life, MonsterObjectPoe2.BaseComponents)))],
                random: new Random(1), gems: gems, gemTable: table) { AilmentRandom = rolls ?? new Rolls() };
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        }

        /// <summary>One use straight ahead, and all it strikes, in order.</summary>
        public int[] Shoot(double step = 0.001, double seconds = 3, int x = 50, int y = 0)
        {
            Hits.Clear();
            Session.Handle(Convert.FromHexString("01A500" + GemId.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8")), _now);
            Session.Handle(Release, _now);
            Run(seconds, step);
            return Struck;
        }

        public int[] Struck => [.. Hits.Select(h => h.Monster)];

        public void Run(double seconds, double step = 0.001)
        {
            for (double end = _now + seconds; _now < end - 1e-9;)
            {
                _now = Math.Round(Math.Min(end, _now + step), 6);
                int[] before = [.. Enumerable.Range(0, _count).Select(Session.MonsterLife)];
                Session.Tick(_now);
                for (int i = 0; i < _count; i++)
                    if (Session.MonsterLife(i) < before[i]) Hits.Add((i, before[i] - Session.MonsterLife(i)));
            }
        }

        // The support in the gem's first socket: out onto the cursor, or in from there.
        public void Socket(bool place)
        {
            string at = SkillSlots.ToString("X8") + Session.SkillSlots.Single().Id.ToString("X8") + "00000000";
            string message = place == Poe2Build.Is100 ? "003900" + at + "FF0000" : "003800" + at + "00FF0000";
            Assert.NotEmpty(Session.Handle(Convert.FromHexString(message), _now));
        }
    }

    // Three in a row, and one off the line that only a chain can reach, nearest to the first.
    static readonly (int X, int Y)[] Row = [(215, 200), (230, 200), (245, 200), (215, 210)];

    // One straight shot east. A single fork can hit the two targets at +/-60 degrees.
    // A second fork at either of them would also hit a target due east of that one.
    static readonly (int X, int Y)[] Branches = [(215, 200), (225, 183), (225, 217), (235, 200), (240, 183), (240, 217)];

    [Theory]
    [InlineData(0.001)]
    [InlineData(0.5)]
    public void Fork_replaces_the_shot_with_two_children_once_and_reduces_only_their_damage(double step)
    {
        var range = new Range(Attack(), [Fork], Branches);
        range.Shoot(step);
        Assert.Equal([(0, 10), (1, 7), (2, 7)], range.Hits.OrderBy(h => h.Monster));
        Assert.Equal([0], new Range(Attack(sets: Set("TestShot", ["projectiles_cannot_fork"])), [Fork], Branches).Shoot(step));
    }

    [Fact]
    public void Fork_respects_a_wall_on_one_side_and_the_shots_remaining_range()
    {
        Assert.Equal([0, 2], new Range(Attack(), [Fork], Branches, walkable: (_, y) => y > 190).Shoot());
        Assert.Equal([0], new Range(Attack(), [Fork], [(250, 200), (265, 174), (265, 226)]).Shoot());
    }

    [Fact]
    public void Fork_turns_with_the_incoming_shot_and_respects_support_exclusions()
    {
        var gem = Attack();
        (int, int)[] vertical = [(200, 215), (183, 225), (217, 225), (200, 235)];
        Assert.Equal([0, 1, 2], new Range(gem, [Fork], vertical).Shoot(x: 0, y: 50).Order());
        var excluded = gem with { Effect = gem.Effect with { Types = [.. Arrow, "ProjectileNoCollision"] } };
        Assert.Equal([0], new Range(excluded, [Fork], Branches).Shoot());
    }

    [Fact]
    public void Pierce_precedes_fork_and_each_child_can_chain_without_hitting_an_old_target()
    {
        Assert.Equal([0, 3], new Range(Attack(), [Pierce, Fork], Branches).Shoot());
        var range = new Range(Attack(pierce: 1), [Fork, Chain], [(210, 200), .. Branches]);
        range.Shoot();
        Assert.Equal([(0, 10), (1, 10), (2, 7), (3, 7), (5, 7), (6, 7)], range.Hits.OrderBy(h => h.Monster));
    }

    [Fact]
    public void Children_chaining_towards_the_same_monster_share_their_history()
    {
        var range = new Range(Attack(), [Fork, Chain], Branches[..4]);
        range.Shoot();
        Assert.Equal([(0, 10), (1, 7), (2, 7), (3, 7)], range.Hits.OrderBy(h => h.Monster));
    }

    [Theory]
    [InlineData(0.001)]
    [InlineData(0.5)]
    public void Each_chain_leg_has_its_own_reach_within_the_original_range(double step)
    {
        var range = new Range(Attack(), [Fork, ChainTwice], [(210, 200), (214, 193), (231, 193), (252, 193)]);
        Assert.Equal([0, 1, 2, 3], range.Shoot(step));
        var tooFar = new Range(Attack(), [Fork, ChainTwice], [(220, 200), (225, 191), (245, 191), (273, 191)]);
        Assert.Equal([0, 1, 2], tooFar.Shoot(step));
    }

    [Fact]
    public void Removing_fork_only_affects_later_shots()
    {
        var range = new Range(Attack(), [Fork], Branches);
        range.Shoot(seconds: 0.001);
        range.Socket(place: false);
        range.Run(2);
        Assert.Equal([0, 1, 2], range.Struck.Order());
        Assert.Equal([0], range.Shoot());
        range.Socket(place: true);
        Assert.Equal([0, 1, 2], range.Shoot().Order());
    }

    [Theory]
    [InlineData(new int[0], new[] { 0 })]
    [InlineData(new[] { Never }, new[] { 0 })]
    [InlineData(new[] { Pierce }, new[] { 0, 1, 2 })]
    [InlineData(new[] { Always }, new[] { 0, 1, 2 })]
    [InlineData(new[] { Half, Half }, new[] { 0, 1, 2 })]       // 50 % and 50 %
    [InlineData(new[] { Chain }, new[] { 0, 3 })]
    [InlineData(new[] { Pierce, Chain }, new[] { 0, 1, 2 })]    // it pierces before it would chain
    public void A_shot_strikes_what_its_supports_let_it(int[] supports, int[] struck) =>
        Assert.Equal(struck, new Range(Attack(), supports, Row).Shoot());

    [Theory]
    [InlineData(new[] { 0.6 }, new[] { 0 })]
    [InlineData(new[] { 0.4, 0.5 }, new[] { 0, 1 })]
    [InlineData(new[] { 0.4, 0.49, 0.9 }, new[] { 0, 1, 2 })]
    public void Each_monster_struck_has_its_own_roll(double[] values, int[] struck)
    {
        var rolls = new Rolls(values);
        Assert.Equal(struck, new Range(Attack(), [Half], Row, rolls).Shoot());
        Assert.Equal(values.Length, rolls.Taken);
    }

    [Fact]
    public void The_gem_s_own_pierces_go_first_and_need_no_roll()
    {
        var rolls = new Rolls(0.9);
        Assert.Equal([0, 1], new Range(Attack(pierce: 1), [Half], Row, rolls).Shoot());
        Assert.Equal(1, rolls.Taken);
    }

    [Fact]
    public void A_shot_that_does_not_pierce_the_next_one_chains_from_there_past_those_struck()
    {
        // The first is the nearest to the second, and pierced already: the chain goes on to the third.
        (int, int)[] monsters = [(215, 200), (225, 200), (225, 215)];
        Assert.Equal([0, 1, 2], new Range(Attack(), [Half, Chain], monsters, new Rolls(0.1, 0.9, 0.9)).Shoot());
    }

    [Theory]
    [InlineData(0, new int[0], new[] { 0 })]
    [InlineData(0, new[] { Chain }, new[] { 0, 1 })]
    [InlineData(0, new[] { ChainTwice }, new[] { 0, 1, 2 })]
    [InlineData(1, new[] { Chain }, new[] { 0, 1, 2 })]         // with the gem's own
    [InlineData(1, new[] { ChainTwice, Chain }, new[] { 0, 1, 2, 3 })]
    public void Chains_add_up_and_reach_each_monster_once(int own, int[] supports, int[] struck)
    {
        (int, int)[] monsters = [(220, 200), (220, 212), (220, 224), (220, 236)];
        Assert.Equal(struck, new Range(Attack(chains: own), supports, monsters).Shoot());
    }

    [Fact]
    public void A_chain_needs_a_new_monster_in_reach()
    {
        Assert.Equal([0], new Range(Attack(), [ChainTwice], [(220, 200), (220, 205 + (int)AttacksPoe2.ChainCells)]).Shoot());
        Assert.Equal([0, 1], new Range(Attack(), [ChainTwice], [(220, 200), (220, 212)]).Shoot());   // and not back
    }

    [Fact]
    public void A_skill_whose_projectiles_never_pierce_or_chain_stays_so()
    {
        Assert.Equal([0, 3], new Range(Attack(sets: Set("TestShot", ["cannot_pierce"])), [Pierce, Chain], Row).Shoot());
        var noChain = Attack(sets: Set("TestShot", ["base_projectiles_cannot_chain"]));
        Assert.Equal([0], new Range(noChain, [Chain], Row).Shoot());
        Assert.Equal([0, 1, 2], new Range(noChain, [Pierce, Chain], Row).Shoot());
    }

    [Theory]
    [InlineData(Pierce, new[] { 0, 1, 2 })]
    [InlineData(Chain, new[] { 0, 3 })]
    public void Taking_the_support_out_gives_the_next_shot_its_own_behavior_again(int support, int[] supported)
    {
        var range = new Range(Attack(), [support], Row);
        Assert.Equal(supported, range.Shoot());
        range.Socket(place: false);
        Assert.Equal([0], range.Shoot());
        range.Socket(place: true);
        Assert.Equal(supported, range.Shoot());

        // One in the air keeps what it left with.
        range.Hits.Clear();
        range.Shoot(seconds: 0.001);
        while (range.Hits.Count == 0) range.Run(0.001);
        range.Socket(place: false);
        range.Run(2);
        Assert.Equal(supported, range.Struck);
    }

    [Fact]
    public void The_damage_a_support_takes_off_counts_from_the_first_pierce_or_chain_on()
    {
        Assert.Equal((0, 10), Assert.Single(HitsOf([])));
        Assert.Equal([(0, 10), (1, 8), (2, 8)], HitsOf([PierceLess]));
        Assert.Equal([(0, 10), (3, 7), (1, 7)], HitsOf([ChainLess]));

        static List<(int, int)> HitsOf(int[] supports)
        {
            var range = new Range(Attack(), supports, Row);
            range.Shoot();
            return range.Hits;
        }
    }

    [Fact]
    public void Each_arrow_of_a_volley_has_its_own_pierces()
    {
        var range = new Range(Attack(projectiles: 3), [Pierce], [(203, 200), (206, 200)]);
        range.Shoot(step: 0.05);
        Assert.Equal((30, 30), (Life - range.Session.MonsterLife(0), Life - range.Session.MonsterLife(1)));
        range = new Range(Attack(projectiles: 3), [], [(203, 200), (206, 200)]);
        range.Shoot(step: 0.05);
        Assert.Equal((30, 0), (Life - range.Session.MonsterLife(0), Life - range.Session.MonsterLife(1)));
    }

    // An explosion at each monster struck; the wall is for a shot that struck none.
    [Theory]
    [InlineData(0.001)]
    [InlineData(0.5)]
    public void A_shot_that_pierced_does_not_burst_again_at_the_wall(double step)
    {
        var gem = Attack(sets: [Set("TestShot", ["base_is_projectile"]),
            Set("DetonatingArrowExplosionPlayer", ["is_area_damage"], ("active_skill_base_area_of_effect_radius", 8))]);
        Func<int, int, bool> walkable = (x, _) => x < 240;
        (int, int)[] monsters = [(215, 200), (238, 206)];       // the second stands by the wall, off the line
        Assert.Contains(1, new Range(gem, [Pierce], [(215, 230), (238, 206)], walkable: walkable).Shoot(step));
        Assert.DoesNotContain(1, new Range(gem, [Pierce], monsters, walkable: walkable).Shoot(step));
        Assert.DoesNotContain(1, new Range(gem, [], monsters, walkable: walkable).Shoot(step));
    }
}
