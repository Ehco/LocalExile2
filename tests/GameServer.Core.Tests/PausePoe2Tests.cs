using System.Buffers.Binary;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The client's pause (C→S 0x1ff, the Esc menu): nothing of the game goes on during it and everything goes on after it
/// with the time it had left (live 2026-12-25: "pause dont stop dot tick and minion timers").</summary>
public class PausePoe2Tests
{
    const uint Contagion = InstanceGemsPoe2.FirstGemSkillId, Unearth = 0x0105;
    const double Step = 1 / 32.0;       // exact in binary, like the pauses: a paused run's times are the plain run's

    static readonly byte[] Pause = Convert.FromHexString("01FF0001"), Resume = Convert.FromHexString("01FF0000");

    // Plays the uses at their game times and ticks up to `until`; with a pause, `seconds` of real time pass at the game time `at`,
    // with ticks. Returns every message with its game time, but the pause's own answers.
    static List<(double At, string Message)> Play(InstanceSessionPoe2 s, (double At, byte[] Use)[] uses, double until,
        double at = double.NaN, double seconds = 0)
    {
        var sent = new List<(double, string)>();
        double passed = 0;
        void Add(double t, IEnumerable<byte[]> messages) => sent.AddRange(messages.Select(m => (t, Convert.ToHexString(m))));
        for (double t = Step; t <= until; t += Step)
        {
            foreach (var u in uses.Where(u => u.At == t))
            {
                Add(t, s.Handle(u.Use, t + passed));
                Add(t, s.Handle(InstanceCombatPoe2Tests.Release, t + passed));
            }
            Add(t, s.Tick(t + passed));
            if (t != at) continue;
            Assert.Equal([InstanceProtocolPoe2.PauseState(true)], s.Handle(Pause, t));
            for (double p = Step; p < seconds; p += Step)
            {
                Assert.Empty(s.Tick(t + p));
                Assert.Empty(s.DueTick(t + p));
                Assert.Null(s.PlayerDueAt(t + p));
            }
            Assert.Equal([InstanceProtocolPoe2.PauseState(false)], s.Handle(Resume, t + seconds));
            passed += seconds;
        }
        return sent;
    }

    static byte[] CastAt(int dx, int dy, uint skill = Contagion) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + dx.ToString("X8") + dy.ToString("X8"));

    // 40 chaos a second for 5 s.
    static readonly Poe2Gems.Gem ContagionGem = SpellsPoe2Tests.SpellGem("ContagionPlayer", ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"], 1000,
        [new("ContagionPlayer", [], new() { ["base_skill_effect_duration"] = 5000, ["active_skill_base_area_of_effect_radius"] = 17 },
            new() { ["base_chaos_damage_to_deal_per_minute"] = 60 * 40 })]);

    static InstanceSessionPoe2 Afflicted() => SpellsPoe2Tests.InWorld(ContagionGem, 1000, (240, 200));

    [Fact]
    public void Contagion_deals_nothing_during_a_pause_and_lasts_as_long_after_it()
    {
        var s = Afflicted();
        (double, byte[])[] cast = [(Step, CastAt(40, 0))];
        Play(s, cast, 3, at: 3, seconds: 60);
        int life = s.MonsterLife(0);
        Assert.InRange(life, 1, 999);
        Assert.Equal(40, s.MonsterSpellDot(0), 6);          // still on it, a minute later

        for (double t = 63; t < 70; t += Step) s.Tick(t);
        Assert.InRange(1000 - s.MonsterLife(0), 199, 200);  // 40 a second for its 5 s in all
        Assert.Equal(0, s.MonsterSpellDot(0));
    }

    [Fact]
    public void A_ground_does_not_hurt_the_player_during_a_pause()
    {
        var s = GroundEffectsPoe2Tests.Player();
        s.LayGround(new GroundSpecPoe2("CausticCloud", 1000, (200, 200), 10, 4, Hostile: true, PerSecond: 8, Key: "test"), 0);
        Play(s, [], 2, at: 2, seconds: 60);
        int life = s.PlayerLife;
        Assert.InRange(life, 83, 86);
        for (double t = 62; t < 66; t += Step) s.Tick(t);
        Assert.InRange(s.PlayerLife, 67, 70);               // 8 a second for its 4 s in all
    }

    // Contagion kills the monster at (215, 200) and Unearth raises a construct from it; the other monster stands in its reach.
    static InstanceSessionPoe2 Raising()
    {
        var table = new Poe2Gems([ContagionGem], []);
        int[] gems = [Poe2Gems.Encode(ContagionGem.Row, 1, 0)];
        static Poe2Monster Zombie(int x, uint life) => new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(x, 200, life, MonsterObjectPoe2.BaseComponents),
            new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, [], ObjectSize: 3));
        var crawler = new Poe2Monsters.Variety(Poe2Monsters.UnearthMinion, 1706, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 1000,
            MaximumAttackDistance: 6, MovementSpeed: 30, MaxAgroRange: 40);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 200,
                Skills: [.. InstanceGemsPoe2.Skills(table, gems), new(Unearth, 1, 1, Minion: true)]),
            monsters: [Zombie(215, 30), Zombie(240, 5000)], random: new Random(1), gems: gems, gemTable: table,
            minion: new Poe2Monster(crawler.Id, 1706, 2, new MonsterObjectPoe2(0, 0, 40, MonsterObjectPoe2.BaseComponents,
                Skills: [new(ActorSkillsPoe2.FirstSkillId, 21391, 26777)]), crawler, null, new Poe2Monsters.Attack(1, 1, 1000, 6, 21391, 26777)));
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return session;
    }

    static readonly (double, byte[])[] ContagionThenUnearth =
        [(Step, CastAt(15, 0)), (4, CastAt(15, 0, Unearth)), (7, CastAt(40, 0))];

    [Fact]
    public void A_minion_neither_ages_nor_acts_during_a_pause()
    {
        // 15 s from about 4.6 s.
        var s = Raising();
        Play(s, ContagionThenUnearth, 10, at: 10, seconds: 60);
        uint minion = Assert.Single(s.MinionIds);
        double died = 0;
        for (double t = 70; t < 100 && died == 0; t += Step)
        {
            s.Tick(t);
            if (!s.MinionIds.Contains(minion)) died = t - 60;
        }
        Assert.InRange(died, 4 + 15, 5 + 15 + 1);
    }

    [Theory]
    [InlineData(4.25)]      // Unearth's cast under way
    [InlineData(8)]         // the construct fights, Contagion runs, mana comes back
    [InlineData(18.5)]      // just before the construct's end
    public void A_pause_changes_nothing_but_the_time(double at)
    {
        var plain = Play(Raising(), ContagionThenUnearth, 24);
        var paused = Play(Raising(), ContagionThenUnearth, 24, at, seconds: 64);
        Assert.NotEmpty(plain);
        Assert.Equal(plain, paused);
    }

    [Fact]
    public void A_cooldown_does_not_recover_during_a_pause()
    {
        // The second use comes `wait` seconds of the game after the first, a minute's pause between them.
        static bool Casts(double wait)
        {
            var s = SpellsPoe2Tests.InWorld(ContagionGem with { Levels = [ContagionGem.Levels[0] with
                { Combat = ContagionGem.Levels[0].Combat! with { CooldownMs = 8000, Uses = 1 } }] }, 1000, (240, 200));
            var sent = Play(s, [(Step, CastAt(40, 0)), (wait, CastAt(40, 0))], wait, at: 3, seconds: 60);
            return sent.Count(m => m.Message.StartsWith("01C8")) == 2;
        }
        Assert.False(Casts(7));
        Assert.True(Casts(9));
    }

    [Fact]
    public void Pauses_add_up_and_a_second_request_is_no_second_pause()
    {
        var s = Afflicted();
        s.Handle(Resume, 0.5);                              // not paused: nothing to go on with
        s.Handle(CastAt(40, 0), 1);
        s.Handle(InstanceCombatPoe2Tests.Release, 1);
        double t = 1;
        for (; t < 3; t += Step) s.Tick(t);
        for (int n = 0; n < 3; n++)
        {
            s.Handle(Pause, t);
            s.Tick(t += 4);
            s.Handle(Pause, t);
            s.Tick(t += 4);
            s.Handle(Resume, t);
            for (int k = 0; k < 8; k++) s.Tick(t += Step);
        }
        Assert.Equal(40, s.MonsterSpellDot(0), 6);          // 3.75 s of the game since the cast, 24 s paused
        for (int k = 0; k < 128; k++) s.Tick(t += Step);
        Assert.InRange(1000 - s.MonsterLife(0), 199, 200);
    }

    [Fact]
    public void The_players_due_work_is_named_in_the_callers_time_after_a_pause()
    {
        (double, byte[])[] cast = [(Step, CastAt(40, 0))];
        var plain = Afflicted();
        Play(plain, cast, 0.25);                            // the release is still to come
        double due = Assert.NotNull(plain.PlayerDueAt(0.25));

        var paused = Afflicted();
        Play(paused, cast, 0.25, at: 0.25, seconds: 64);
        Assert.Equal(due + 64, paused.PlayerDueAt(0.25 + 64)!.Value, 9);
        paused.DueTick(due + 63.9);
        Assert.Equal(0, paused.MonsterSpellDot(0));
        paused.DueTick(due + 64.001);
        Assert.Equal(40, paused.MonsterSpellDot(0), 6);
    }
}
