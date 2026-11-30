using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The animation clock with clips extracted from Steam build 26744644 (data/poe2/animation-clips.json, written by
/// scripts/re/poe2/animation_clips.py; the numbers below are that file's) and the client's rules (Poe2AnimationClock).</summary>
public class Poe2AnimationClockTests
{
    // Excerpt of data/poe2/animation-clips.json (build 26744644).
    const string Json = """
    {"build":"26744644","animations":{"Melee":[1,false],"Snipe":[63,false],"SpellAreaOfEffect":[37,false],"TakeHit":[5,false]},
     "rigs":{
      "Metadata/Monsters/Hags/Hag1.ao":{"amd":"x","clips":{
        "attack_01":{"length":1500,"events":{"contact":[697]},"patterns":[{"shape":"Cone","direction":"Left","rotation":-0.471,"angle":3.124,"length":0,"width":0,"xScale":1,"offset":[0,0],"localOffset":[0,0],"keys":[[0.425,0],[0.497,1]]}]},
        "spellcast_01":{"length":2666,"events":{"contact":[0]}}}},
      "Metadata/Monsters/Urchins/UrchinSlingOveralls.ao":{"amd":"x","clips":{
        "projectile_01":{"length":1733,"events":{"contact":[896]}}}},
      "Metadata/Monsters/Werewolves/WerewolfProwler.ao":{"amd":"x","clips":{
        "attack_01":{"length":1500,"events":{"contact":[697]},"trail":[631,729]},
        "attack_02":{"length":1500,"events":{"contact":[758]},"trail":[728,818]}}},
      "Metadata/Monsters/FungusZombie/FungusZombieMassPhysics.ao":{"amd":"x","clips":{
        "attack_01":{"length":1366,"trail":[716,824],"patterns":[{"shape":"Cone","direction":"Left","rotation":-0.471,"angle":2.478,"length":0,"width":0,"xScale":1,"offset":[0,0],"localOffset":[0,0],"keys":[[0.514,0],[0.615,1]]}]},
        "attack_02":{"length":1366,"trail":[711,806],"patterns":[{"shape":"Cone","direction":"Right","rotation":0.471,"angle":2.217,"length":0,"width":0,"xScale":1,"offset":[0,0],"localOffset":[0,0],"keys":[[0.536,0],[0.62,1]]}]}}},
      "Metadata/Monsters/Zombies/CourtGuards/CourtGuardZombie01.ao":{"amd":"x","clips":{
        "attack_01":{"length":2500,"trail":[521,611],"patterns":[{"shape":"Circle","direction":"Left","rotation":-0.17453299462795258,"angle":2.862339973449707,"length":98.266,"width":0,"xScale":0.771,"offset":[0,0],"localOffset":[13,0],"keys":[[0.2185789942741394,0],[0.2349729984998703,0.5471699833869934],[0.2677600085735321,1]]}]},
        "attack_02":{"length":2500,"trail":[583,700],"patterns":[{"shape":"Circle","direction":"Right","rotation":-0.26179900765419006,"angle":3.036870002746582,"length":92,"width":0,"xScale":0.87,"offset":[0,0],"localOffset":[-14,0],"keys":[[0.22950799763202667,0],[0.2677600085735321,1]]}]}}}},
     "varieties":{
      "Metadata/Monsters/Hags/UrchinHag1":{"aos":["Metadata/Monsters/Hags/Hag1.ao"],"slowToIdle":false,"usesAnimationLength":true,
        "acts":{"Melee":{"pool":[{"clip":"attack_01"}]},"SpellAreaOfEffect":{"pool":[{"clip":"spellcast_01"}]}}},
      "Metadata/Monsters/Urchins/SlingUrchin1":{"aos":["Metadata/Monsters/Urchins/UrchinSlingOveralls.ao"],"slowToIdle":false,"usesAnimationLength":true,
        "skills":{"1732":"Snipe"},"acts":{"Snipe":{"pool":[{"clip":"projectile_01"}]}}},
      "Metadata/Monsters/Werewolves/WerewolfProwler1":{"aos":["Metadata/Monsters/Werewolves/WerewolfProwler.ao"],"slowToIdle":false,"usesAnimationLength":true,
        "acts":{"Melee":{"pool":[{"clip":"attack_01"},{"clip":"attack_02"}]}}},
      "Metadata/Monsters/FungusZombie/FungusZombieLarge":{"aos":["Metadata/Monsters/FungusZombie/FungusZombieMassPhysics.ao"],"slowToIdle":false,"usesAnimationLength":true,
        "acts":{"Melee":{"pool":[{"clip":"attack_01"},{"clip":"attack_02"}]}}},
      "Metadata/Monsters/Zombies/CourtGuardZombieAxe":{"aos":["Metadata/Monsters/Zombies/CourtGuards/CourtGuardZombie01.ao"],"slowToIdle":false,"usesAnimationLength":true,
        "acts":{"Melee":{"pool":[{"clip":"attack_01"},{"clip":"attack_02"}]}}}}}
    """;

    static readonly Poe2AnimationClips Clips = Poe2AnimationClips.Parse(Json);

    static Poe2AnimationClips.SwingTiming Timed(string variety, string key, bool melee = true, (double, double)? target = null)
    {
        var t = target ?? (0, 6);
        var (timing, gap) = Clips.Swing(variety, key, 0xffff, null, t, t, 1, melee);
        Assert.True(timing is not null, gap);
        return timing!;
    }

    // The generator 0x1421b71f0 / 0x1404eeb30 is PoE1's 0x141e9fa80 family instruction for instruction: the same vectors
    // as tests/GameServer.Gateway.Tests/AnimationVariantSelectorTests.cs.
    [Theory]
    [InlineData(0u, 3762700985u, 711479187u, 552704151u)]
    [InlineData(65535u, 2495494237u, 3990337031u, 162047813u)]
    public void Random_matches_the_native_vectors(uint seed, uint first, uint second, uint third)
    {
        var r = new Poe2AnimationClock.Random(seed);
        Assert.Equal(first, r.NextUInt());
        Assert.Equal(second, r.NextUInt());
        Assert.Equal(third, r.NextUInt());
    }

    [Theory]
    [InlineData(4097u, 3)]
    [InlineData(4098u, 1)]
    [InlineData(4099u, 1)]
    [InlineData(4100u, 3)]
    public void Reservoir_matches_the_native_captures(uint seed, int selected) =>
        Assert.Equal(selected, Poe2AnimationClock.Select(seed, [(1, true), (1, true), (1, true), (1, true)]));

    [Fact]
    public void A_skipped_entry_takes_no_draw()
    {
        // min/max_duration filters (0x141e64630): a skipped entry neither adds weight nor draws.
        Assert.Equal(Poe2AnimationClock.Select(4097, [(1, true), (1, true)]) + 1,
            Poe2AnimationClock.Select(4097, [(1, false), (1, true), (1, true)]));
    }

    [Fact]
    public void Event_clock_follows_the_actor_rules()
    {
        // Linear: a 1500 ms clip in 1.5 s plays its 697 ms contact at 0.697 s; in 1.2 s at 0.5576 s.
        Assert.Equal(0.697, Poe2AnimationClock.EventSeconds(1500, 697, 1.5, false)!.Value, 9);
        Assert.Equal(0.5576, Poe2AnimationClock.EventSeconds(1500, 697, 1.2, false)!.Value, 9);
        // Slower than natural: clamped (slow_animations_go_to_idle) it plays at natural speed, else stretched.
        Assert.Equal(1.099, Poe2AnimationClock.EventSeconds(1766, 1099, 2.4, true)!.Value, 9);
        Assert.Equal(1.099 * 2.4 / 1.766, Poe2AnimationClock.EventSeconds(1766, 1099, 2.4, false)!.Value, 9);
        // Slow span (0x141b8d9b0): L 1, span 0.2..0.4, T 2: P = min(8·0.2, 2 − 1 + 0.2) = 1.2, outside rate 0.8/0.8.
        Assert.Equal(0.1, Poe2AnimationClock.EventSeconds(1000, 100, 2, false, 200, 400)!.Value, 9);
        Assert.Equal(0.2 + 1.2, Poe2AnimationClock.EventSeconds(1000, 400, 2, false, 200, 400)!.Value, 9);
        // max_slow_time caps the span instead of 8·E: P = 0.5, the 0.2 s before it at 0.8 / (2 − 0.5).
        Assert.Equal(0.2 * 1.5 / 0.8 + 0.5, Poe2AnimationClock.EventSeconds(1000, 400, 2, false, 200, 400, maxSlowSeconds: 0.5)!.Value, 9);
    }

    [Fact]
    public void Contact_events_time_the_measured_swings()
    {
        // Live 2026-11-30 (scripts/re/frida/poe2-hit-timing.js, logs/hit-timing-session1): UrchinHag1's melee contact
        // fired 697-698 ms into the action, SlingUrchin1's Snipe 885-903 ms, WerewolfProwler1's melee 689-694 ms.
        Assert.Equal(0.697, Timed("Metadata/Monsters/Hags/UrchinHag1", "Melee").ContactSeconds, 9);
        Assert.Equal(1.5, Timed("Metadata/Monsters/Hags/UrchinHag1", "Melee").DurationSeconds, 9);
        Assert.Equal(0.896, Timed("Metadata/Monsters/Urchins/SlingUrchin1", "Snipe", melee: false).ContactSeconds, 9);
        Assert.Equal(1.733, Timed("Metadata/Monsters/Urchins/SlingUrchin1", "Snipe", melee: false).DurationSeconds, 9);
        Assert.Equal(0, Timed("Metadata/Monsters/Hags/UrchinHag1", "SpellAreaOfEffect", melee: false).ContactSeconds, 9);
        // The seed 0xffff (the server's 0x1c8 sequence) picks attack_01 of the werewolf's pair (contact 697).
        var wolf = Timed("Metadata/Monsters/Werewolves/WerewolfProwler1", "Melee");
        Assert.Equal(("attack_01", 0.697), (wolf.Clip, wolf.ContactSeconds));
        Assert.Equal("Snipe", Clips.KeyOf("Metadata/Monsters/Urchins/SlingUrchin1", 1732));
    }

    [Fact]
    public void A_circle_sweep_times_a_rotting_guard()
    {
        // attack_01 (Left, rotation −10°, 164°, local_offset 13 units): the centre moves trunc(13·0.092) = 1 cell aside,
        // the target 6 cells ahead lies at 0.5033 of the sweep, 0.2337 of the clip: 584 ms (its trail 521..611 ms).
        var guard = Timed("Metadata/Monsters/Zombies/CourtGuardZombieAxe", "Melee");
        Assert.Equal(("attack_01", "sweep"), (guard.Clip, guard.Source));
        Assert.Equal(0.584, guard.ContactSeconds, 3);
        Assert.Equal(2.5, guard.DurationSeconds, 9);
        var pattern = Clips.ClipOf("Metadata/Monsters/Zombies/CourtGuards/CourtGuardZombie01.ao", "attack_01")!.Patterns![0];
        Assert.Equal(0.5033, Poe2AnimationClock.SweepProgress(pattern, (0, 6), (0, 6))!.Value, 4);
        // A target behind the swing is never covered.
        Assert.Null(Poe2AnimationClock.SweepProgress(pattern, (0, 6), (0, -6)));
    }

    [Fact]
    public void Unported_patterns_are_gaps()
    {
        var (timing, gap) = Clips.Swing("Metadata/Monsters/FungusZombie/FungusZombieLarge", "Melee", 0xffff, null, (0, 6), (0, 6), 1, true);
        Assert.Null(timing);
        Assert.Contains("Cone/Left", gap);
        Assert.Null(Clips.Swing("Metadata/Monsters/Nobody", "Melee", 0xffff, null, (0, 6), (0, 6), 1, true).Timing);
    }

    [Fact]
    public void Coverage_counts_the_gaps()
    {
        var (n, sweep, contact, gaps) = Clips.MeleeCoverage();
        Assert.Equal((4, 1, 2), (n, sweep, contact));
        Assert.Equal(1, gaps.Values.Sum());
    }

    [Fact]
    public void Action_clock_retimes_a_swing()
    {
        var clock = new ActionClock(10, 1);
        Assert.Equal(10.697, clock.Deadline(0.697), 9);
        clock.SetRate(10.3, 0.5);          // chilled at 0.3 s: the rest at half speed
        Assert.Equal(10.3 + 0.397 / 0.5, clock.Deadline(0.697), 9);
        clock.SetRate(10.5, 0);            // frozen
        Assert.Equal(double.PositiveInfinity, clock.Deadline(0.697));
        clock.SetRate(11.5, 1);
        clock.Shift(2);                    // a pause
        Assert.Equal(13.5 + 0.697 - 0.4, clock.Deadline(0.697), 9);
    }
}
