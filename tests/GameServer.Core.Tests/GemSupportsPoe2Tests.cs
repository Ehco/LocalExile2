using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2's support gems and the skills' mana cost (PORTING-POE2.md, wave 46; the sockets were tried live on 1.0): the socket
/// panel's 0x38 / 0x39, the supports in the skill record, the server's cost and hit changes, the save.</summary>
public class GemSupportsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;
    const uint MainInventory = 1, SkillSlots = 63;

    // Rolling Slam at level 1 (gems.json): 14 mana, the two slams at 75 % and 150 %, radii 14 and 18.
    static readonly Poe2Gems.Gem RollingSlam = new("Metadata/Items/Gems/SkillGemRollingSlam", 589, "Rolling Slam", 984173153, 440, 204, 1,
        Poe2Gems.SkillKind, 1, 100, 0, 0, new Poe2Gems.Effect(175, "RollingSlamPlayer", 840600159, "rolling_slam", "Rolling Slam"),
        [new Poe2Gems.Level(1, 6113, [7797, 7837, 7877], new Poe2Gems.Combat(1000, 20, [new(-2500, 14), new(5000, 18)], 14))]);

    // Brutality I (GEPL 19917, GESSPL 25133): CostMultiplier 120, 25 % more physical damage. Magnified Area I: 130, 35 %
    // increased area.
    static readonly Poe2Gems.Gem Brutality = Support("Metadata/Items/Gems/SupportGemBrutality", 4100, "Brutality I", 0x51A2B3C4, 19917, 25133,
        new Poe2Gems.Support(120, 25, 0, 0));
    static readonly Poe2Gems.Gem MagnifiedArea = Support("Metadata/Items/Gems/SupportGemMagnifiedArea", 4169, "Magnified Area I", 0x61A2B3C5, 19740, 25036,
        new Poe2Gems.Support(130, 0, 35, 0));
    static readonly Poe2Gems.Uncut UncutSupport = new("Metadata/Items/Gems/SupportGemUncut1", 4922, "Uncut Support Gem (Level 1)", 1820712777, 1, Poe2Gems.SupportKind);

    static Poe2Gems.Gem Support(string id, int row, string name, uint hash, uint gepl, uint gesspl, Poe2Gems.Support values) =>
        new(id, row, name, hash, row - 3000, row - 3200, 1, Poe2Gems.SupportKind, 1, 100, 0, 0, new Poe2Gems.Effect(row - 3500, name, hash + 1, null, null),
            [new Poe2Gems.Level(1, gepl, [gesspl], new Poe2Gems.Combat(0, 0, [new(0, 0)], 0, Support: values))]);

    static readonly Poe2Gems Table = new([RollingSlam, Brutality, MagnifiedArea], [UncutSupport]);

    static Poe2Items.ItemType TypeOf(Poe2Gems.Gem g, params string[] components) => new(g.Id, g.Row, g.Name, g.Hash, 1, 1, 1, 9450, components);
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new Dictionary<string, Poe2Items.ItemType>
    {
        [RollingSlam.Id] = TypeOf(RollingSlam, "Base", "SkillGem", "Quality", "Sockets"),
        [Brutality.Id] = TypeOf(Brutality, "Base", "SkillGem", "Quality"),
        [MagnifiedArea.Id] = TypeOf(MagnifiedArea, "Base", "SkillGem", "Quality"),
        [UncutSupport.Id] = new(UncutSupport.Id, UncutSupport.Row, UncutSupport.Name, UncutSupport.Hash, 1, 1, 1, 16301, ["Base", "Usable", "Stack"], 10),
    };

    // A Warrior with Rolling Slam in slot 0 and the given items in the main inventory.
    static InstanceSessionPoe2 InWorld(List<IReadOnlyCollection<int>>? saved = null, IEnumerable<int>? gems = null, params uint[] inventory)
    {
        gems ??= [Poe2Gems.Encode(589, 1, 0)];
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6,
            Skills: [.. WarriorSkills, .. InstanceGemsPoe2.Skills(Table, gems)]);
        var session = new InstanceSessionPoe2(player, itemTypes: Types, gems: gems, onGems: saved is null ? null : saved.Add, gemTable: Table,
            items: [.. inventory.Select((hash, i) => new SavedItem(MainInventory, (byte)i, 0, hash, 1))]);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] Hold(InstanceSessionPoe2 s, uint hash) =>
        Convert.FromHexString("002A00" + MainInventory.ToString("X8") + s.MainInventory.Single(e => e.Item.TypeHash == hash).Id.ToString("X8") + "000000");

    static byte[] Put(uint inventory, uint item, uint socket) =>
        Convert.FromHexString(GameServer.Core.Protocol.Poe2Build.Is100 ? "003900" + inventory.ToString("X8") + item.ToString("X8") + socket.ToString("X8") + "FF0000" : "003800" + inventory.ToString("X8") + item.ToString("X8") + socket.ToString("X8") + "00FF0000");

    static byte[] Take(uint inventory, uint item, uint socket) =>
        Convert.FromHexString(GameServer.Core.Protocol.Poe2Build.Is100 ? "003800" + inventory.ToString("X8") + item.ToString("X8") + socket.ToString("X8") + "00FF0000" : "003900" + inventory.ToString("X8") + item.ToString("X8") + socket.ToString("X8") + "FF0000");

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    [Fact]
    public void The_socket_clicks_are_read()
    {
        Assert.Equal(new InstanceGemsPoe2.SocketClick(true, 63, 5, 1), InstanceGemsPoe2.ReadSocketClick(Put(63, 5, 1)));
        Assert.Equal(new InstanceGemsPoe2.SocketClick(false, 63, 5, 0), InstanceGemsPoe2.ReadSocketClick(Take(63, 5, 0)));
        Assert.Null(InstanceGemsPoe2.ReadSocketClick(Convert.FromHexString("005F00000002490000000100000001")));
    }

    [Fact]
    public void A_supported_skill_record_lists_its_supports_and_its_mana_cost()
    {
        var skill = InstanceGemsPoe2.Skill(RollingSlam, 1, 0, supports: [(Brutality, 1)])!;

        var w = new BlobWriter();
        ActorSkillsPoe2.WriteRecord(w, skill);

        // 14 × 120 % = 16.8, shown as 17 (mana_cost), base_mana_cost the gem's 14.
        var expected = new BlobWriter().U32(skill.Id).U8(0).U8(0).U32(6113).U8(0).U32(7797).U8(0).U32(7837).U8(0).U32(7877)
            .U8(0).U8(1).U8(0).U32(19917).U8(0).U32(25133).U32(0)
            .U32(0).U32(0).U32(0).U8(0)
            .Stats([(InstanceGemsPoe2.BaseManaCostStat, 14), (InstanceGemsPoe2.ManaCostStat, 17)]).Stats(null).Stats(null).U8(0);
        Assert.Equal(expected.ToArray(), w.ToArray());
        Assert.Equal([(InstanceGemsPoe2.BaseManaCostStat, 14), (InstanceGemsPoe2.ManaCostStat, 14)], InstanceGemsPoe2.Skill(RollingSlam, 1, 0)!.Stats);
    }

    [Fact]
    public void Supports_change_the_cost_the_damage_and_the_area()
    {
        var combat = RollingSlam.Levels[0].Combat;

        var brutal = InstanceGemsPoe2.Supported(combat, [Brutality.Levels[0].Combat!.Support!])!;
        var both = InstanceGemsPoe2.Supported(combat, [Brutality.Levels[0].Combat!.Support!, MagnifiedArea.Levels[0].Combat!.Support!])!;

        Assert.Equal(17, brutal.Mana);
        // wave 46 follow-up: the hits keep the gem's 75 % and 150 %; the 25 % more is in the record's damage stats, which the hits
        // read (below).
        Assert.Equal(combat!.Hits, brutal.Hits);
        Assert.Equal(22, both.Mana);                                                           // 14 × 1.2 × 1.3 = 21.84
        Assert.Equal([16, 21], both.Hits.Select(h => h.Radius));                               // × √1.35
        Assert.Same(combat, InstanceGemsPoe2.Supported(combat, []));

        // The Warrior's unarmed 2–8: × 1.25 = 2.5–10, 3–10 in the record (and so in the server's hit and the tooltip).
        var skill = InstanceGemsPoe2.Skill(RollingSlam, 1, 0, InstanceGemsPoe2.HandOf(WarriorSkills), [(Brutality, 1)])!;
        var attack = AttackPoe2.Of(skill)!;
        Assert.Equal((3, 10), (attack.MinimumDamage, attack.MaximumDamage));
    }

    [Fact]
    public void A_held_support_goes_into_a_socket_and_comes_out_again()
    {
        var saved = new List<IReadOnlyCollection<int>>();
        var session = InWorld(saved, null, Brutality.Hash);
        session.Handle(Hold(session, Brutality.Hash), 0);
        uint gem = session.SkillSlots.Single().Id;

        var put = session.Handle(Put(SkillSlots, gem, 1), 0);

        Assert.Equal(["00DE", "00DE", "02F9"], Ids(put));
        Assert.Null(session.Held);
        var socketed = session.SkillSlots.Single();
        Assert.Equal(0, socketed.X);
        Assert.Equal(InstanceGemsPoe2.SupportSocketCount, socketed.Item.Sockets.Count);
        Assert.Null(socketed.Item.Sockets[0].Gem);
        Assert.Equal(Brutality.Hash, socketed.Item.Sockets[1].Gem!.TypeHash);
        Assert.Equal([Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4100, 1, 0, 1)], session.Gems);
        Assert.Equal(session.Gems, saved[^1]);
        var skill = InstanceGemsPoe2.Skill(RollingSlam, 1, 0, InstanceGemsPoe2.HandOf(WarriorSkills), [(Brutality, 1)])!;
        Assert.Equal(InstanceGemsPoe2.ActorSkills(Player, [skill]), put[^1]);

        var taken = session.Handle(Take(SkillSlots, socketed.Id, 1), 0);

        Assert.Equal(["00DE", "00DE", "02F9"], Ids(taken));
        Assert.Equal(Brutality.Hash, session.Held!.Item.TypeHash);
        Assert.Null(session.SkillSlots.Single().Item.Sockets[1].Gem);
        Assert.Equal([Poe2Gems.Encode(589, 1, 0)], session.Gems);
    }

    [Fact]
    public void Support_sockets_are_sent_with_the_code_the_client_puts_support_gems_in()
    {
        // The Sockets component: count << 2 | link groups << 5, then code << 1 | has gem for each socket. The 1.0 client puts a
        // support gem only in code 1 (build 27491293, tried live); 0.5.5 had PoE1's white, 4.
        byte empty = (byte)(GameServer.Core.Protocol.Poe2Build.Is100 ? 1 << 1 : 4 << 1);
        var session = InWorld(null, null, Brutality.Hash);
        byte[] none = [2 << 2 | 2 << 5, empty, empty, 1, 1];
        Assert.NotEqual(-1, session.SkillSlots.Single().Item.Wire().AsSpan().IndexOf(none));

        session.Handle(Hold(session, Brutality.Hash), 0);
        session.Handle(Put(SkillSlots, session.SkillSlots.Single().Id, 0), 0);

        var socketed = session.SkillSlots.Single().Item;
        byte[] one = [2 << 2 | 2 << 5, (byte)(empty | 1), .. socketed.Sockets[0].Gem!.Payload(), empty, 1, 1];
        Assert.NotEqual(-1, socketed.Wire().AsSpan().IndexOf(one));
    }

    [Fact]
    public void A_support_keeps_its_level_when_saved_outside_the_socket()
    {
        var first = InWorld(gems: [Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4100, 2, 0, 1)]);
        first.Handle(Take(SkillSlots, Assert.Single(first.SkillSlots).Id, 1), 0);
        Assert.Equal(2, first.Held!.Item.GemExperience);

        var saved = System.Text.Json.JsonSerializer.Serialize(first.SavedItems);
        var next = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48),
            itemTypes: Types, gems: first.Gems, gemTable: Table,
            items: System.Text.Json.JsonSerializer.Deserialize<SavedItem[]>(saved));
        next.Handle(AreaGenerated, 0);
        var item = Assert.Single(next.MainInventory).Item;
        Assert.Equal(Brutality.Hash, item.TypeHash);
        Assert.Equal(2, item.GemExperience);
    }

    [Fact]
    public void A_support_keeps_its_quality_and_corruption_in_a_socket_and_through_a_save()
    {
        var saved = new List<IReadOnlyCollection<int>>();
        int[] skill = [Poe2Gems.Encode(589, 1, 0)];
        InstanceSessionPoe2 Enter(IEnumerable<int> gems, params SavedItem[] items)
        {
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6,
                Skills: [.. WarriorSkills, .. InstanceGemsPoe2.Skills(Table, gems)]), itemTypes: Types, gems: gems, onGems: saved.Add,
                gemTable: Table, items: items);
            session.Handle(AreaGenerated, 0);
            return session;
        }
        static void Same(Item? item, byte quality, bool corrupted)
        {
            Assert.Equal(quality, item!.Quality);
            Assert.Equal(corrupted, item.Corrupted);
        }
        var first = Enter(skill, new SavedItem(MainInventory, 0, 0, Brutality.Hash, 1, Craft: new SavedCraft(Quality: 15, Corrupted: true)),
            new SavedItem(MainInventory, 1, 0, MagnifiedArea.Hash, 1));
        first.Handle(Hold(first, Brutality.Hash), 0);
        first.Handle(Put(SkillSlots, first.SkillSlots.Single().Id, 1), 0);
        first.Handle(Hold(first, MagnifiedArea.Hash), 0);
        first.Handle(Put(SkillSlots, first.SkillSlots.Single().Id, 0), 0);
        Same(first.SkillSlots.Single().Item.Sockets[1].Gem, 15, true);
        Same(first.SkillSlots.Single().Item.Sockets[0].Gem, 0, false);

        // The account store sorts the list (AccountService.SetGems).
        int[] stored = [.. saved[^1].Distinct().Order()];
        var next = Enter(stored);
        Same(next.SkillSlots.Single().Item.Sockets[1].Gem, 15, true);
        Same(next.SkillSlots.Single().Item.Sockets[0].Gem, 0, false);
        Assert.Equal(stored, next.Gems.Order());

        next.Handle(Take(SkillSlots, next.SkillSlots.Single().Id, 1), 0);
        Same(next.Held!.Item, 15, true);
        Assert.Equal([skill[0], Poe2Gems.EncodeSupport(4169, 1, 0, 0)], next.Gems);

        // Nothing stays behind for the next support in that socket.
        var other = Enter(next.Gems, new SavedItem(MainInventory, 0, 0, Brutality.Hash, 1));
        other.Handle(Hold(other, Brutality.Hash), 0);
        other.Handle(Put(SkillSlots, other.SkillSlots.Single().Id, 1), 0);
        Same(other.SkillSlots.Single().Item.Sockets[1].Gem, 0, false);
    }

    [Fact]
    public void A_support_state_entry_stays_out_of_the_supports_and_needs_its_support()
    {
        int skill = Poe2Gems.Encode(589, 1, 0), support = Poe2Gems.EncodeSupport(4100, 1, 0, 1);
        int state = Poe2Gems.EncodeSupportState(20, true, 0, 1), last = Poe2Gems.EncodeSupportState(7, false, 14, 1);

        Assert.True(Poe2Gems.IsSupportState(state));
        Assert.False(Poe2Gems.IsSupportState(support));
        Assert.False(Poe2Gems.IsSupportState(skill));
        Assert.Equal((20, true, 0, 1), Poe2Gems.DecodeSupportState(state));
        Assert.Equal((7, false, 14, 1), Poe2Gems.DecodeSupportState(last));
        // An older server reads both as supports: their skill slot is past the last one, so it drops them.
        Assert.All([state, last], v => Assert.True(Poe2Gems.IsSupport(v) && Poe2Gems.DecodeSupport(v).Slot >= InstanceGemsPoe2.SkillSlotCount));

        Assert.Equal([0], InstanceGemsPoe2.SavedSupports(Table, [skill, support, state, last]).Keys);
        Assert.Equal([skill, support], InWorld(null, [skill, support]).Gems);             // a save from before
        Assert.Equal([skill, support, state], InWorld(null, [skill, support, state, last]).Gems);
        Assert.Equal([skill], InWorld(null, [skill, state]).Gems);                         // no support in that socket
    }

    [Fact]
    public void A_socket_the_server_cannot_fill_changes_nothing()
    {
        var session = InWorld(null, null, Brutality.Hash, RollingSlam.Hash);
        uint gem = session.SkillSlots.Single().Id;

        Assert.Empty(session.Handle(Put(SkillSlots, gem, 0), 0));                      // nothing held
        session.Handle(Hold(session, RollingSlam.Hash), 0);
        Assert.Empty(session.Handle(Put(SkillSlots, gem, 0), 0));                      // a skill gem is not a support
        Assert.Empty(session.Handle(Take(SkillSlots, gem, 0), 0));                     // an empty socket
        Assert.Equal(RollingSlam.Hash, session.Held!.Item.TypeHash);
        Assert.Equal([Poe2Gems.Encode(589, 1, 0)], session.Gems);

        var twice = InWorld(null, [Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4100, 1, 0, 0)], Brutality.Hash);
        twice.Handle(Hold(twice, Brutality.Hash), 0);
        uint supported = twice.SkillSlots.Single().Id;
        Assert.Empty(twice.Handle(Put(SkillSlots, supported, 1), 0));                  // the same support once per gem
        Assert.Empty(twice.Handle(Put(SkillSlots, supported, 0), 0));                  // a full socket
        Assert.Empty(twice.Handle(Put(SkillSlots, supported, (uint)InstanceGemsPoe2.SupportSocketCount), 0));
        Assert.NotNull(twice.Held);
    }

    [Fact]
    public void Saved_supports_come_back_in_their_sockets_and_the_record()
    {
        int[] gems = [Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4169, 1, 0, 1), Poe2Gems.EncodeSupport(4100, 1, 4, 0)];

        var session = InWorld(null, gems);

        Assert.Equal((4169, 1, 0, 1), Poe2Gems.DecodeSupport(gems[1]));
        Assert.Equal(MagnifiedArea.Hash, session.SkillSlots.Single().Item.Sockets[1].Gem!.TypeHash);
        Assert.Equal(gems[..2], session.Gems);   // a support of an empty slot is dropped
        var skill = Assert.Single(InstanceGemsPoe2.Skills(Table, gems));
        var support = Assert.Single(skill.Supports!);
        Assert.Equal(19740u, support.EffectsPerLevelRow);
        Assert.Equal([25036u], support.StatSetRows);
        Assert.Equal((InstanceGemsPoe2.ManaCostStat, 18), skill.Stats![^1]);   // 14 × 1.3 = 18.2
    }

    [Fact]
    public void An_uncut_support_gem_is_cut_into_the_inventory()
    {
        var session = InWorld(null, null, UncutSupport.Hash);
        uint uncut = session.MainInventory.Single().Id;

        var reply = session.Handle(Convert.FromHexString("005F00" + ((uint)Brutality.Row).ToString("X8") + MainInventory.ToString("X8") + uncut.ToString("X8")), 0);

        Assert.Equal(["00DE", "00DE"], Ids(reply));
        Assert.Equal(Brutality.Hash, session.MainInventory.Single().Item.TypeHash);
        Assert.Equal([Poe2Gems.Encode(589, 1, 0)], session.Gems);
    }

    [Fact]
    public void The_support_values_load_from_the_gem_file()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gems-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"skills":[
             {"id":"Metadata/Items/Gems/SupportGemBrutality","row":4100,"name":"Brutality I","hash":1,"kind":"support","effect":{"row":1,"id":"SupportBrutalityPlayer","hash":2},"levels":[[1,19917,[25133],{"attackMs":0,"reach":0,"hits":[[0,0]],"support":{"costMultiplier":120,"more":25,"area":0,"cost":0}}]]}
            ],"uncut":[]}
            """);
        try
        {
            Assert.Equal(new Poe2Gems.Support(120, 25, 0, 0), Poe2Gems.Load(path).FindRow(4100)!.Levels[0].Combat!.Support);
        }
        finally { File.Delete(path); }
    }
}
