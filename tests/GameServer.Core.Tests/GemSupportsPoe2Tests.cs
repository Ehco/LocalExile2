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
            [new Poe2Gems.Level(1, gepl, [gesspl], new Poe2Gems.Combat(0, 0, [new(0, 0)], 0, Support: values)),
             new Poe2Gems.Level(2, gepl, [gesspl], new Poe2Gems.Combat(0, 0, [new(0, 0)], 0, Support: values))]);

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

    static byte[] GridPickUp(uint inventory, uint item) =>
        Convert.FromHexString("002A00" + inventory.ToString("X8") + item.ToString("X8") + "000000");

    static byte[] GridPlace(uint inventory, uint x, uint y) =>
        Convert.FromHexString("002C00" + inventory.ToString("X8") + x.ToString("X8") + y.ToString("X8") + "00" + "0000");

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
        Assert.Equal(GameServer.Core.Protocol.Poe2Build.Is100 ? 7 : 0, socketed.Item.Sockets[1].Gem!.Payload()[^4]);
        Assert.Equal([Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4100, 1, 0, 1)], session.Gems);
        Assert.Equal(session.Gems, saved[^1]);
        var skill = InstanceGemsPoe2.Skill(RollingSlam, 1, 0, InstanceGemsPoe2.HandOf(WarriorSkills), [(Brutality, 1)])!;
        Assert.Equal(InstanceGemsPoe2.ActorSkills(Player, [skill]), put[^1]);

        var taken = session.Handle(Take(SkillSlots, socketed.Id, 1), 0);

        Assert.Equal(["00DE", "00DE", "02F9"], Ids(taken));
        Assert.Equal(Brutality.Hash, session.Held!.Item.TypeHash);
        Assert.Equal(0, session.Held.Item.Payload()[^4]);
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
    public void A_socket_the_server_cannot_fill_changes_nothing()
    {
        var session = InWorld(null, null, Brutality.Hash, RollingSlam.Hash);
        uint gem = session.SkillSlots.Single().Id;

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

    // A right-click (0x70) on a skill gem in the main inventory equips it into the first free skill slot: the gem item
    // leaves the bag (0xde), the skill slots get it (0xde), the Actor gets the skill (0x2f9) and the skill list is sent.
    [Fact]
    public void A_right_click_on_a_bag_skill_gem_equips_it_into_the_first_free_skill_slot()
    {
        var session = InWorld(null, [], RollingSlam.Hash);
        var bag = session.MainInventory.Single();

        var reply = session.Handle(Convert.FromHexString("007000" + MainInventory.ToString("X8") + bag.Id.ToString("X8")), 0);

        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(reply));
        Assert.Null(session.Held);
        Assert.Empty(session.MainInventory);
        var slot = session.SkillSlots.Single();
        Assert.Equal(0, slot.X);
        Assert.Equal(RollingSlam.Hash, slot.Item.TypeHash);
        Assert.Equal([Poe2Gems.Encode(589, 1, 0)], session.Gems);
        Assert.Contains(session.PlayerSkills, s => s.Id == InstanceGemsPoe2.FirstGemSkillId);
    }

    // Putting a held skill gem back into the skill slots: the gem panel's 0x39 click (socket field = skill slot, the
    // empty slot's item id 0), a grid place naming an inventory the server does not know (the panel's own id), and a
    // right-click (0x70) naming the gem from that unknown inventory.
    [Fact]
    public void A_held_skill_gem_goes_back_into_the_skill_slots_by_the_panel_click_an_unknown_grid_or_a_right_click()
    {
        var session = InWorld();
        uint gem = session.SkillSlots.Single().Id;
        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(session.Handle(GridPickUp(SkillSlots, gem), 0)));

        var put = session.Handle(Put(SkillSlots, 0, 2), 0);        // 0x39 click: item 0, socket 2 -> skill slot 2

        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(put));
        Assert.Equal(2, session.SkillSlots.Single().X);
        Assert.Equal([Poe2Gems.Encode(589, 1, 2)], session.Gems);
        Assert.Null(session.Held);

        // The same with a 0x2c grid place naming an inventory we do not know (the panel's own id).
        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(session.Handle(GridPickUp(SkillSlots, session.SkillSlots.Single().Id), 0)));
        var placed = session.Handle(GridPlace(255, 3, 0), 0);
        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(placed));
        Assert.Equal(3, session.SkillSlots.Single().X);
        Assert.Equal([Poe2Gems.Encode(589, 1, 3)], session.Gems);

        // And a right-click (0x70) naming the gem with that same unknown inventory takes it off.
        var right = session.Handle(Convert.FromHexString("007000" + "000000FF" + session.SkillSlots.Single().Id.ToString("X8")), 0);
        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(right));
        Assert.Equal(RollingSlam.Hash, session.Held!.Item.TypeHash);
        Assert.Empty(session.SkillSlots);

        // The 0x39 panel click naming the main inventory instead of the skill slots places the held gem as well.
        var putMain = session.Handle(Put(MainInventory, 0, 4), 0);
        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(putMain));
        Assert.Equal(4, session.SkillSlots.Single().X);
        Assert.Equal([Poe2Gems.Encode(589, 1, 4)], session.Gems);
    }

    // The skill panel's gem goes back to the inventory with its supports and its level, survives a save and a reload,
    // and goes back into a skill slot from the inventory with the same supports.
    [Fact]
    public void A_skill_gem_taken_from_the_skill_slots_keeps_its_supports_and_returns_with_them()
    {
        var session = InWorld(null, [Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4100, 2, 0, 1)]);
        uint gem = session.SkillSlots.Single().Id;

        var taken = session.Handle(GridPickUp(SkillSlots, gem), 0);

        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(taken));
        Assert.Empty(session.SkillSlots);
        Assert.Empty(session.Gems);
        Assert.Equal(RollingSlam.Hash, session.Held!.Item.TypeHash);
        Assert.Equal(Brutality.Hash, session.Held!.Item.Sockets[1].Gem!.TypeHash);
        Assert.Equal(2, session.Held!.Item.Sockets[1].Gem!.GemExperience);
        Assert.DoesNotContain(session.PlayerSkills, s => s.Id == InstanceGemsPoe2.FirstGemSkillId);

        session.Handle(GridPlace(MainInventory, 0, 0), 0);
        var saved = System.Text.Json.JsonSerializer.Serialize(session.SavedItems);
        Assert.Contains("GemSupports", saved);
        var next = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48),
            itemTypes: Types, gems: session.Gems, gemTable: Table,
            items: System.Text.Json.JsonSerializer.Deserialize<SavedItem[]>(saved));
        next.Handle(AreaGenerated, 0);
        var item = Assert.Single(next.MainInventory).Item;
        Assert.Equal(RollingSlam.Hash, item.TypeHash);
        Assert.Equal(Brutality.Hash, item.Sockets[1].Gem!.TypeHash);
        Assert.Equal(2, item.Sockets[1].Gem!.GemExperience);

        next.Handle(GridPickUp(MainInventory, next.MainInventory.Single().Id), 0);
        var back = next.Handle(GridPlace(SkillSlots, 0, 0), 0);

        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(back));
        Assert.Equal([Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4100, 2, 0, 1)], next.Gems);
        var skill = next.PlayerSkills.Single(s => s.Id == InstanceGemsPoe2.FirstGemSkillId);
        Assert.Equal(19917u, Assert.Single(skill.Supports!).EffectsPerLevelRow);
        Assert.Equal(Brutality.Hash, next.SkillSlots.Single().Item.Sockets[1].Gem!.TypeHash);
        Assert.Equal(2, next.SkillSlots.Single().Item.Sockets[1].Gem!.GemExperience);
    }

    // A support gem cannot go into a skill slot (it goes in a gem's socket), and a disconnected gem panel click
    // (0x38 / 0x39 naming the socketed gem with an empty cursor) takes the gem off the slot too.
    [Fact]
    public void A_support_is_refused_by_the_skill_slots_and_a_gem_panel_click_takes_the_gem_off()
    {
        var session = InWorld(null, [Poe2Gems.Encode(589, 1, 0)], Brutality.Hash);
        session.Handle(Hold(session, Brutality.Hash), 0);

        Assert.Empty(session.Handle(GridPlace(SkillSlots, 0, 0), 0));
        Assert.Equal(Brutality.Hash, session.Held!.Item.TypeHash);
        session.Handle(GridPlace(MainInventory, 0, 0), 0);

        uint gem = session.SkillSlots.Single().Id;
        var reply = session.Handle(Convert.FromHexString("003900" + SkillSlots.ToString("X8") + gem.ToString("X8") + "00000000" + "FF0000"), 0);

        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(reply));
        Assert.Empty(session.SkillSlots);
        Assert.Equal(RollingSlam.Hash, session.Held!.Item.TypeHash);
    }

    [Fact]
    public void A_panel_drag_can_return_the_exact_cursor_gem_after_a_bag_round_trip()
    {
        var session = InWorld();
        session.Handle(GridPickUp(SkillSlots, session.SkillSlots.Single().Id), 0);
        session.Handle(GridPlace(MainInventory, 2, 2), 0);
        session.Handle(Hold(session, RollingSlam.Hash), 0);
        var held = session.Held!;
        uint cursor = InstanceInventoriesPoe2.InventoryId(InstanceInventoriesPoe2.CursorRow);
        Assert.Empty(session.Handle(PanelDrag(RollingSlam.Hash, cursor, held.Id + 1, 3, 0), 0));
        Assert.Empty(session.Handle(PanelDrag(RollingSlam.Hash, cursor, held.Id, 15, 0), 0));
        Assert.Equal(held, session.Held);
        var reply = session.Handle(PanelDrag(RollingSlam.Hash, cursor, held.Id, 3, 0), 0);
        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(reply));
        Assert.Null(session.Held);
        Assert.Equal(3, Assert.Single(session.SkillSlots).X);
        Assert.Equal([Poe2Gems.Encode(589, 1, 3)], session.Gems);
    }

    [Fact]
    public void A_held_skill_can_swap_with_an_occupied_panel_item_without_losing_its_support()
    {
        var session = InWorld(null, [Poe2Gems.Encode(589, 1, 0), Poe2Gems.Encode(589, 1, 3)], Brutality.Hash);
        session.Handle(Hold(session, Brutality.Hash), 0);
        session.Handle(Put(SkillSlots, session.SkillSlots.Single(e => e.X == 0).Id, 1), 0);
        session.Handle(GridPickUp(SkillSlots, session.SkillSlots.Single(e => e.X == 0).Id), 0);
        uint cursor = InstanceInventoriesPoe2.InventoryId(InstanceInventoriesPoe2.CursorRow);
        Assert.NotEmpty(session.Handle(PanelDrag(RollingSlam.Hash, 3, 0, cursor, session.Held!.Id), 0));
        var equipped = Assert.Single(session.SkillSlots);
        Assert.Equal(3, equipped.X);
        Assert.Equal(Brutality.Hash, equipped.Item.Sockets[1].Gem!.TypeHash);
        Assert.Null(session.Held!.Item.Sockets[1].Gem);
        Assert.NotEmpty(session.Handle(GridPlace(SkillSlots, 0, 0), 0));
        Assert.Equal(2, session.SkillSlots.Count);
        Assert.Null(session.Held);
    }

    [Fact]
    public void A_bag_item_id_matching_another_panel_item_does_not_redirect_the_drop()
    {
        var session = InWorld(null, null, RollingSlam.Hash);
        uint bag = session.MainInventory.Single().Id;
        Assert.Equal(session.SkillSlots.Single().Id, bag);
        session.Handle(Hold(session, RollingSlam.Hash), 0);
        Assert.NotEmpty(session.Handle(Put(MainInventory, bag, 3), 0));
        Assert.Null(session.Held);
        Assert.Equal(new byte[] { 0, 3 }, session.SkillSlots.Select(e => e.X).Order());
    }

    static byte[] PanelDrag(uint key, uint a, uint b, uint c, uint d, byte e = 0xff, byte f = 0xff) =>
        [.. Convert.FromHexString("006100" + key.ToString("X8") + a.ToString("X8") + b.ToString("X8") + c.ToString("X8") + d.ToString("X8")), e, f];

    // C→S wire 0x6c (code 0x61, 25 bytes): the skill panel's drag from a gem item onto a slot or a socket. Split must
    // frame it (the 1.0 shift maps wire 0x6c to code 0x61) and the reader takes its fields.
    [Fact]
    public void A_gem_panel_drag_is_framed_and_read()
    {
        var m = PanelDrag(0x12345678, MainInventory, 7, 3, 0, 0xff, 0x02);
        Assert.Equal(25, m.Length);
        Assert.Equal(new InstanceGemsPoe2.GemPanelDrag(0x12345678, MainInventory, 7, 3, 0, 0xff, 0x02), InstanceGemsPoe2.ReadGemPanelDrag(m));

        var wire = m.ToArray();
        wire[1] = 0x6c;
        var messages = InstanceSessionPoe2.Split(wire, out int rest, Poe2WireIds.Client100);

        Assert.Equal(25, rest);
        Assert.Equal("0061001234567800000001000000070000000300000000FF02", Convert.ToHexString(Assert.Single(messages)));
    }

    // Dragging a skill gem from the main inventory onto an empty slot circle of the skill panel: the gem leaves the bag,
    // the slot takes it, the Actor gets the skill and the skill list follows.
    [Fact]
    public void A_panel_drag_puts_a_bag_skill_gem_into_its_target_slot()
    {
        var session = InWorld(null, [], RollingSlam.Hash);
        uint bag = session.MainInventory.Single().Id;

        var reply = session.Handle(PanelDrag(RollingSlam.Hash, MainInventory, bag, 3, 0), 0);

        Assert.Equal(["00DE", "00DE", "02F9", "0066"], Ids(reply));
        Assert.Empty(session.MainInventory);
        Assert.Null(session.Held);
        var slot = Assert.Single(session.SkillSlots);
        Assert.Equal(3, slot.X);
        Assert.Equal(RollingSlam.Hash, slot.Item.TypeHash);
        Assert.Equal([Poe2Gems.Encode(589, 1, 3)], session.Gems);
        Assert.Contains(session.PlayerSkills, s => s.Id == InstanceGemsPoe2.FirstGemSkillId + 3);
    }

    [Fact]
    public void Engraving_a_support_into_a_skill_uses_the_named_item_and_socket_and_saves_it()
    {
        var saved = new List<IReadOnlyCollection<int>>();
        var session = InWorld(saved, [Poe2Gems.Encode(589, 1, 4)], UncutSupport.Hash);
        uint source = session.MainInventory.Single().Id;
        uint host = session.SkillSlots.Single().Id;
        var request = PanelDrag(Brutality.Hash, MainInventory, source, SkillSlots, host, 0xff, 0);
        Assert.Equal(["00DE", "00DE", "02F9"], Ids(session.Handle(request, 0)));
        Assert.Empty(session.MainInventory);
        Assert.Null(session.Held);
        var renewed = Assert.Single(session.SkillSlots);
        Assert.NotEqual(host, renewed.Id);
        Assert.Equal(Brutality.Hash, renewed.Item.Sockets[0].Gem!.TypeHash);
        Assert.Equal([Poe2Gems.Encode(589, 1, 4), Poe2Gems.EncodeSupport(4100, 1, 4, 0)], saved[^1]);
        Assert.Empty(session.Handle(request, 0));
        Assert.Equal(Brutality.Hash, InWorld(null, saved[^1]).SkillSlots.Single().Item.Sockets[0].Gem!.TypeHash);
    }

    [Fact]
    public void Invalid_support_engraving_never_spends_the_uncut_or_redirects_to_a_free_socket()
    {
        var session = InWorld(null, [Poe2Gems.Encode(589, 1, 4), Poe2Gems.EncodeSupport(4100, 1, 4, 0)], UncutSupport.Hash);
        var source = session.MainInventory.Single();
        var host = session.SkillSlots.Single();
        foreach (var (key, target, socket) in new[] { (MagnifiedArea.Hash, 4u, 1), (MagnifiedArea.Hash, host.Id, 0),
            (MagnifiedArea.Hash, host.Id, 2), (Brutality.Hash, host.Id, 1), (RollingSlam.Hash, host.Id, 1) })
            Assert.Empty(session.Handle(PanelDrag(key, MainInventory, source.Id, SkillSlots, target, 0xff, (byte)socket), 0));
        Assert.Equal(source, session.MainInventory.Single());
        Assert.Equal(host, session.SkillSlots.Single());
        Assert.NotEmpty(session.Handle(PanelDrag(MagnifiedArea.Hash, MainInventory, source.Id, SkillSlots, host.Id, 0xff, 1), 0));
        Assert.Equal(MagnifiedArea.Hash, session.SkillSlots.Single().Item.Sockets[1].Gem!.TypeHash);
    }

    [Fact]
    public void Engraving_without_a_target_puts_the_support_in_the_bag()
    {
        var session = InWorld(null, null, UncutSupport.Hash);
        var request = PanelDrag(Brutality.Hash, MainInventory, session.MainInventory.Single().Id, 0, 0);
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(request, 0)));
        Assert.Equal(Brutality.Hash, session.MainInventory.Single().Item.TypeHash);
        Assert.Null(session.SkillSlots.Single().Item.Sockets[0].Gem);
    }

    // Dragging a support gem from the main inventory onto a socketed skill gem's socket: the support leaves the bag,
    // the socket takes it and the skill's record lists it.
    [Fact]
    public void A_panel_drag_puts_a_bag_support_gem_into_its_target_socket()
    {
        var session = InWorld(null, [Poe2Gems.Encode(589, 1, 0)], Brutality.Hash);
        uint bag = session.MainInventory.Single().Id;
        uint gem = session.SkillSlots.Single().Id;

        // The target names the skill gem's item id and the socket number, as the panel's 0x39 / 0x38 clicks do.
        var reply = session.Handle(PanelDrag(Brutality.Hash, MainInventory, bag, gem, 1), 0);

        Assert.Equal(["00DE", "00DE", "02F9"], Ids(reply));
        Assert.Empty(session.MainInventory);
        Assert.Equal(Brutality.Hash, session.SkillSlots.Single().Item.Sockets[1].Gem!.TypeHash);
        Assert.Equal([Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4100, 1, 0, 1)], session.Gems);
    }
}
