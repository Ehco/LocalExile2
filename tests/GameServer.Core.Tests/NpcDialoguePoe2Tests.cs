using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Which options an NPC has and what they do (Agents/docs/poe2-npcs.md): the options' source (the NPCs row's own
/// NPCTalk rows, else its column _10 base, else none), NPCs Ids built from their Metadata .ot (the Tree of Souls'
/// kneeling Una), NEVER_SET never set, and the Hooded One's "Identify Items".</summary>
public class NpcDialoguePoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static string Write(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), $"server-objects-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        return path;
    }

    const string Npc = "\"components\":[\"Positioned\",\"Animated\",\"BaseEvents\",\"InteractionAction\",\"NPC\",\"MinimapIcon\"],\"model\":null,\"sharedStates\":[],\"questFlagStates\":[]";
    const string HoodedTalk = "\"talk\":[{\"index\":0,\"category\":\"Gossip\",\"requires\":[],\"excludes\":[],\"start\":[],\"finish\":\"HoodedOneSeedOfCorruptionGossipSeen\",\"script\":\"\"}]";

    [Fact]
    public void With_talk_sources_a_variant_has_its_base_rows_and_the_tree_hooded_one_has_none()
    {
        // server_objects.py's output: the camp Hooded One's own rows, AfterIronCount's from its _10 base, and the Grelwood's
        // Hooded One in the tree (NPCs row 300: no rows, no base) with none, though his Id starts with the camp one's.
        string path = Write($$"""
            [
             {"id":"Metadata/NPC/Four_Act1/HoodedMentor",{{Npc}},{{HoodedTalk}},"npcRow":279,"talkFrom":"Metadata/NPC/Four_Act1/HoodedMentor"},
             {"id":"Metadata/NPC/Four_Act1/HoodedMentorAfterIronCount",{{Npc}},{{HoodedTalk}},"npcRow":280,"talkFrom":"Metadata/NPC/Four_Act1/HoodedMentor"},
             {"id":"Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree",{{Npc}},"talk":[],"npcRow":300,"talkFrom":null}
            ]
            """);
        try
        {
            var types = Poe2ServerObjects.Load(path);
            Assert.True(Poe2ServerObjects.HasTalkSources([.. types.Values]));
            Assert.Single(types["Metadata/NPC/Four_Act1/HoodedMentorAfterIronCount"].Talks);
            Assert.Empty(types["Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree"].Talks);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void The_tree_una_row_of_quest_objects_loads_with_her_talk_timer_and_ot()
    {
        // quest_objects.py's row for the Una the Tree of Souls' summon point brings (NPCs row 286), cut to two options.
        string path = Write("""
            [
             {"id":"Metadata/NPC/Four_Act1/UnaTreeSummon","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon","Transitionable","StateMachine","Pathfinding","Stats"],"model":"Metadata/NPC/Four_Act1/UnaTreeSummon.ao","sharedStates":[["spawned",0],["walk",0],["visible",1],["usethespikes",0],["spikesused",0]],"questFlagStates":[["visible",0,"TreeOfSoulsReturnToUnaInClearfell"],["usethespikes",1,"TreeOfSoulsRedValeRunesForged"],["spikesused",1,"TreeOfSoulsRuneSpiked"],["walk",1,"TreeOfSoulsMentorReleased"]],"talk":[{"index":0,"category":"Gossip","requires":[],"excludes":["TreeOfSoulsMentorReleased"],"start":["UnaTreeIntroSeen"],"finish":"UnaTreeIntroSeen","script":""},{"index":1,"category":"Quests","requires":[],"excludes":["TreeOfSoulsRedValeAllRunesPickedUp","TreeOfSoulsRedValeRunesForged"],"start":["UnaTreeQuestGiveSeen"],"finish":"UnaTreeQuestGiveSeen","script":"triggerer.FinishNPCChat();"}],"npcRow":286,"sharedTimers":1,"ot":"Metadata/Monsters/NPC/UnaTreeSummon"}
            ]
            """);
        try
        {
            var una = Poe2QuestObjects.Load(path)[Poe2QuestObjects.UnaTree];
            Assert.Equal((1, 286, "Metadata/Monsters/NPC/UnaTreeSummon"), (una.SharedTimers, una.NpcRow, una.Ot));
            Assert.Equal(2, una.Talks.Count);
            var o = Poe2ServerObjects.Of(una, 1255, 539);
            // The summon point's ally: not there until its click (or an earlier entry's, Poe2QuestObjects.Prepare).
            Assert.True(o.AwaitsSummon);
            Assert.False(o.Present(new HashSet<string> { Poe2QuestObjects.UnaTreeSummoned }));
            Assert.Equal(["spikesused", "walk"], o.InPlaceParts);
            Assert.True(ServerObjectPoe2.CanSerialize(o.TypePath, o.Components));
            // Released: she walks to the kneeling Una (walk 1; her create_state_walk_1 hides her on a later entry).
            Assert.Equal(1, o.ForFlags(new HashSet<string> { "TreeOfSoulsMentorReleased" }).State("walk"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_file_without_talk_sources_keeps_the_name_prefix_rule_until_it_is_regenerated()
    {
        string path = Write($$"""
            [
             {"id":"Metadata/NPC/Four_Act1/HoodedMentor",{{Npc}},{{HoodedTalk}},"npcRow":279},
             {"id":"Metadata/NPC/Four_Act1/HoodedMentorAfterIronCount",{{Npc}},"talk":[],"npcRow":280}
            ]
            """);
        try
        {
            var types = Poe2ServerObjects.Load(path);
            Assert.False(Poe2ServerObjects.HasTalkSources([.. types.Values]));
            Assert.Single(types["Metadata/NPC/Four_Act1/HoodedMentorAfterIronCount"].Talks);
        }
        finally { File.Delete(path); }
    }

    // The Grelwood's kneeling Una, as server_objects.py writes her: the room places the NPCs Id, the components are
    // Metadata/Monsters/NPC/UnaTreeSummonKneeling.ot's ("ot").
    static readonly Poe2ServerObjects.ObjectType KneelingUna = JsonSerializer.Deserialize<Poe2ServerObjects.ObjectType>("""
        {"id":"Metadata/NPC/Four_Act1/UnaTreeSummonKneeling","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon","StateMachine","Pathfinding","Stats"],
         "model":"Metadata/NPC/Four_Act1/UnaTreeSummon.ao","sharedStates":[["visible",1],["spikesused",0]],
         "questFlagStates":[["visible",0,"TreeOfSoulsReturnToUnaInClearfell"],["spikesused",1,"TreeOfSoulsMentorReleased"]],
         "talk":[{"index":0,"category":"Gossip","requires":[],"excludes":["TreeOfSoulsMentorReleased"],"start":["UnaTreeIntroSeen"],"finish":"UnaTreeIntroSeen","script":""},
                 {"index":4,"category":"Quests","requires":["TreeOfSoulsMentorReleased"],"excludes":[],"start":["TreeOfSoulsReturnToUnaInClearfell"],"finish":"TreeOfSoulsReturnToUnaInClearfell","script":""}],
         "npcRow":287,"ot":"Metadata/Monsters/NPC/UnaTreeSummonKneeling","talkFrom":"Metadata/NPC/Four_Act1/UnaTreeSummonKneeling"}
        """, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    [Fact]
    public void The_kneeling_una_is_placed_and_shows_once_the_hooded_one_is_released()
    {
        var notes = new List<string>();
        var placed = Poe2ServerObjects.InArea(
            [new(KneelingUna.Id, "Metadata/NPC/Four_Act1/UnaTreeSummon.ao", "tree_of_souls.arm", 1286, 557, 2.11f)],
            new Dictionary<string, Poe2ServerObjects.ObjectType> { [KneelingUna.Id] = KneelingUna }, notes);

        var una = Assert.Single(placed);
        Assert.Empty(notes);
        Assert.Equal("Metadata/Monsters/NPC/UnaTreeSummonKneeling", KneelingUna.Ot);
        Assert.NotEmpty(una.Blob());
        // spikesused 0 hides her (on_or_create_state_spikesused_0: DisableTargetable); TreeOfSoulsMentorReleased shows
        // her, and TreeOfSoulsReturnToUnaInClearfell (her "The Wound") makes her invisible again.
        Assert.Equal([1, 0], una.ForFlags(new HashSet<string>()).SharedStates);
        Assert.Equal([1, 1], una.ForFlags(new HashSet<string> { "TreeOfSoulsMentorReleased" }).SharedStates);
        Assert.Equal([0, 1], una.ForFlags(new HashSet<string> { "TreeOfSoulsMentorReleased", "TreeOfSoulsReturnToUnaInClearfell" }).SharedStates);
        Assert.False(una.Talks[4].Available(new HashSet<string>()));
        Assert.True(una.Talks[4].Available(new HashSet<string> { "TreeOfSoulsMentorReleased" }));
        Assert.False(una.Talks[0].Available(new HashSet<string> { "TreeOfSoulsMentorReleased" }));
    }

    // The Cemetery's "Sorrowful Memoriam" (NPCs row 673), as server_objects.py now writes it from the generated G1_7
    // (`lg.ps1 poe2 objects`): before, the generated Act 1 areas' NPCs had no row and were dropped.
    static readonly Poe2ServerObjects.ObjectType LostSonGlyph = JsonSerializer.Deserialize<Poe2ServerObjects.ObjectType>("""
        {"id":"Metadata/NPC/Four_Act1/LostSonGlyph","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon"],
         "model":null,"sharedStates":[],"questFlagStates":[],"talk":[{"index":0,"category":"Gossip","requires":[],"excludes":[],"start":[],"finish":null,"script":""}],
         "npcRow":673,"ot":"Metadata/NPC/Info/StoryGlyphBase","talkFrom":"Metadata/NPC/Four_Act1/LostSonGlyph"}
        """, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    [Fact]
    public void A_story_glyph_of_a_generated_area_is_placed_and_reads_its_text()
    {
        var notes = new List<string>();
        var placed = Poe2ServerObjects.InArea([new(LostSonGlyph.Id, null, null, 1333, 1544, 0)],
            new Dictionary<string, Poe2ServerObjects.ObjectType> { [LostSonGlyph.Id] = LostSonGlyph }, notes);
        var glyph = Assert.Single(placed);
        Assert.Empty(notes);

        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 1330, GridY: 1544, Life: 58), walkSpeed: 10,
            serverObjects: [glyph]);
        session.Handle(AreaGenerated, 0);
        uint npc = session.ServerObjectId(0);
        session.Handle(Click(npc), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        Assert.Equal(npc, session.TalkingTo);

        // Its one option plays its text (NPCTextAudio) in the window; Continue goes back to the options.
        Assert.Equal([InstanceNpcsPoe2.Talk(npc, 0)], session.Handle(Option(0), 1));
        Assert.Equal([InstanceNpcsPoe2.Talk(npc)], session.Handle(Convert.FromHexString("00A400"), 2));
    }

    // The Clearfell postings (server-objects.json, NPCTalkCategory Glyph): one voiced text and the flag it sets.
    static ServerObjectPoe2 Posting(params NpcTalk[] talks) => new("Metadata/NPC/Four_Act1/ClearfellPosting1", 1333, 1544,
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon"]) { Talks = talks.ToDictionary(t => t.Index) };

    static InstanceSessionPoe2 AtPosting(params NpcTalk[] talks)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 1330, GridY: 1544, Life: 58), walkSpeed: 10, serverObjects: [Posting(talks)]);
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(session.ServerObjectId(0)), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        return session;
    }

    [Fact]
    public void A_posting_shows_its_text_at_once_and_closes_after_it()
    {
        var session = AtPosting(new NpcTalk(0, "Glyph", Sets: ["ReadClearfellPosting1"], Voiced: true));
        uint npc = session.ServerObjectId(0);

        var opened = session.Tick(1);
        Assert.Contains(opened, m => m.SequenceEqual(InstanceNpcsPoe2.Talk(npc, 0)));
        Assert.DoesNotContain(opened, m => m.SequenceEqual(InstanceNpcsPoe2.Talk(npc)));      // no list of one option

        var closed = session.Handle(Convert.FromHexString("00A400"), 2);
        Assert.Contains(closed, m => m.SequenceEqual(InstanceNpcsPoe2.Talk(0)));
        Assert.DoesNotContain(closed, m => m.SequenceEqual(InstanceNpcsPoe2.Talk(npc)));
        Assert.Equal(0u, session.TalkingTo);
    }

    [Fact]
    public void An_npcs_unheard_talk_starts_at_the_click_and_its_options_follow()
    {
        // Una (NPCTalk 94, 107, 115): her Introduction starts at the click. Left in the list it kept her marker up after
        // her quest was taken; heard once, the next talk with a flag missing starts, then only the list opens.
        NpcTalk[] una = [new(0, "Gossip", Start: ["UnaIntroduced"], Finish: "UnaIntroduced", Voiced: true),
            new(1, "Gossip", Finish: "UnaClearfellGossipSeen", Voiced: true),
            new(13, "Quests", Start: ["TreeOfSoulsQuestReceived"], Finish: "TreeOfSoulsQuestReceived", Voiced: true), new(21, "BuyItems")];
        var session = AtPosting(una);
        uint npc = session.ServerObjectId(0);
        double now = 1;
        foreach (var (index, flag) in new[] { (0, "UnaIntroduced"), (13, "TreeOfSoulsQuestReceived") })
        {
            var opened = session.Tick(now);
            Assert.Contains(InstanceNpcsPoe2.Talk(npc, (byte)index), opened);
            Assert.DoesNotContain(InstanceNpcsPoe2.Talk(npc), opened);
            Assert.Equal(index == 0, session.QuestFlags.Contains(flag));      // a quest is received at its accept
            Assert.Contains(InstanceNpcsPoe2.Talk(npc), session.Handle(Convert.FromHexString("00A400"), now + 1));     // Continue: the options
            Assert.Contains(flag, session.QuestFlags);
            Assert.Contains(InstanceNpcsPoe2.Talk(0), session.Handle(Convert.FromHexString("00A400"), now + 2));       // Goodbye
            session.Handle(Click(npc), now + 3);
            session.Handle(InstanceCombatPoe2Tests.Release, now + 3);
            now += 5;
        }
        Assert.Contains(InstanceNpcsPoe2.Talk(npc), session.Tick(now));
    }

    [Fact]
    public void A_glyph_with_two_texts_to_choose_from_keeps_its_list()
    {
        var session = AtPosting(new NpcTalk(0, "Glyph", Voiced: true), new NpcTalk(1, "Glyph", Voiced: true));
        Assert.Contains(session.Tick(1), m => m.SequenceEqual(InstanceNpcsPoe2.Talk(session.ServerObjectId(0))));
    }

    // The Grelwood's "Count's Sentencing" (NPCs row 307): a record of the tile GrimtangleTransitionDown_02.tmd, not a room
    // line, so no capture had it and nothing placed it before the tile NPCs (Poe2Level.TileNpcs, 2026-12-01).
    static readonly Poe2ServerObjects.ObjectType OldForestGlyph = JsonSerializer.Deserialize<Poe2ServerObjects.ObjectType>("""
        {"id":"Metadata/NPC/Four_Act1/OldForestGlyph1","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon"],
         "model":null,"sharedStates":[],"questFlagStates":[],"talk":[{"index":0,"category":"Gossip","requires":[],"excludes":[],"start":[],"finish":null,"script":""}],
         "npcRow":307,"ot":"Metadata/NPC/Info/StoryGlyphBase","talkFrom":"Metadata/NPC/Four_Act1/OldForestGlyph1"}
        """, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    [Fact]
    public void A_tiles_story_glyph_joins_the_areas_objects_once_and_reads_its_text()
    {
        Poe2Areas.PlacedObject[] rooms = [new("Metadata/MiscellaneousObjects/Waypoint", "w.ao", "r.arm", 10, 10, 0)];
        // A tile NPC's model is the one the client built for its .tmd record: "<mesh>;<.ao>" (TileObject.ClientModel);
        // its type (StoryGlyphBase) has none, and the record's .ao alone is no file.
        const string Notice = "Art/Models/Terrain/Woods/Tiles/GrimTangle/areatransitions/GrimtangleTransitionDown_02_notice.fmt;" +
            "Metadata/Terrain/Woods/GrimTangle/areatransitions/GrimtangleTransitionDown_02_notice.ao";
        Poe2Areas.PlacedObject tile = new(OldForestGlyph.Id, Notice, null, 1266, 598, 0.5f);

        var objects = Poe2Areas.WithTileNpcs(rooms, [tile, tile]);
        Assert.Equal([rooms[0], tile], objects);
        Assert.Equal(rooms, Poe2Areas.WithTileNpcs(rooms, []));
        Assert.Equal([rooms[0], tile], Poe2Areas.WithTileNpcs(objects, [tile]));   // already there: not again

        var notes = new List<string>();
        var glyph = Assert.Single(Poe2ServerObjects.InArea(objects,
            new Dictionary<string, Poe2ServerObjects.ObjectType> { [OldForestGlyph.Id] = OldForestGlyph }, notes));
        Assert.Empty(notes);
        Assert.Equal((OldForestGlyph.Id, 1266, 598), (glyph.TypePath, glyph.GridX, glyph.GridY));
        // Animated (after Positioned's 17 bytes): flags bit 0 and the name as a WStr32, which the client's Animated
        // reader (0x141db3d80) looks up in its resource cache (0x140bcfc00).
        Assert.Equal(Notice, glyph.Model);
        byte[] animated = [0x01, .. BitConverter.GetBytes((uint)Notice.Length), .. System.Text.Encoding.Unicode.GetBytes(Notice)];
        Assert.True(glyph.Blob().AsSpan().IndexOf(animated) >= 0);

        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 1263, GridY: 598, Life: 58), walkSpeed: 10,
            serverObjects: [glyph]);
        session.Handle(AreaGenerated, 0);
        uint npc = session.ServerObjectId(0);
        session.Handle(Click(npc), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        Assert.Equal(npc, session.TalkingTo);
        Assert.Equal([InstanceNpcsPoe2.Talk(npc, 0)], session.Handle(Option(0), 1));
    }

    [Fact]
    public void The_grim_tangle_una_is_created_under_her_npcs_id()
    {
        // NPCs row 288's Id; her .ot (Monsters/NPC/UnaGrimTangleSummon, the row's Metadata) names it in
        // PlayTextAudio( UnaNewAfterSinging, 'Metadata/NPC/Four_Act1/UnaGrimTangleSummon' ). The .ot path is no NPCs Id,
        // so the client had no options to offer under it.
        Assert.Equal("Metadata/NPC/Four_Act1/UnaGrimTangleSummon", Poe2QuestObjects.UnaGrimTangle);

        // An older quest-objects.json has her under the .ot path: loaded under the Id, with her options.
        string path = Write("""
            [
             {"id":"Metadata/Monsters/NPC/UnaGrimTangleSummon","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon","Transitionable","StateMachine"],"model":"Metadata/NPC/Four_Act1/UnaGrimTangleSummon.ao","sharedStates":[["spawned",0],["sing",0]],"questFlagStates":[["sing",1,"UnaGrimTangleOpenRoots"]],"talk":[{"index":2,"category":"Gossip","requires":["UnaHoodedOneInjuredGoToGrimTangle"],"excludes":[],"start":[],"finish":"UnaGrimTangleGossipSeen","script":""}],"npcRow":288}
            ]
            """);
        try
        {
            var una = Poe2QuestObjects.Load(path)[Poe2QuestObjects.UnaGrimTangle];
            Assert.Equal((Poe2QuestObjects.UnaGrimTangle, 288, Poe2QuestObjects.UnaGrimTangleOt), (una.Id, una.NpcRow, una.Ot));
            Assert.True(una.Talks[2].Available(new HashSet<string> { "UnaHoodedOneInjuredGoToGrimTangle" }));
            Assert.Equal(Poe2QuestObjects.UnaGrimTangle, Poe2ServerObjects.Of(una, 1, 1).TypePath);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    // The endgame hub's options (NPCTalk scripts) against the client's screen table (0x142f6a750, 84 entries).
    [InlineData("triggerer.SendOpenScreen( HideoutSelectionWindow, 0 ); triggerer.FinishNPCChat();", 0x1e, 0u)]   // Alva, Select Hideout
    [InlineData("triggerer.SendOpenScreen( HideoutSelectionWindow, 1 ); triggerer.FinishNPCChat();", 0x1e, 1u)]   // Select Guild Hideout
    [InlineData("triggerer.SendOpenScreen( AtlasPassiveTreeScreen, 1 );  triggerer.FinishNPCChat();", 0x0d, 1u)]  // Doryani, Refund Atlas Passives
    [InlineData("triggerer.SendOpenScreen( CharacterPassiveTreeScreen, 1 );\r\ntriggerer.FinishNPCChat();", 0x41, 1u)]
    public void An_option_screen_is_the_client_table_kind(string script, int kind, uint argument)
    {
        Assert.Equal(((byte)kind, argument), Poe2Screens.Parse(script));
    }

    [Fact]
    public void Never_set_is_never_set()
    {
        var glyph = new NpcTalk(0, "Gossip", Start: [NpcTalk.NeverSet]);
        Assert.Empty(glyph.StartFlags);
        Assert.Equal(["A", "B"], new NpcTalk(0, "Gossip", Start: ["A", NpcTalk.NeverSet], Script: "SetQuestFlag( B );").StartFlags);
    }

    // ---- Identify Items --------------------------------------------------------------------------------------------

    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        303032520, 1, 3, 1, 35395, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Quality", "Sockets"],
        ItemClass: 8, Stance: 2, Wieldable: 2, StartingClasses: [1], Tags: ["default", "wand", "onehand"]);
    static readonly Poe2ModTable.Mod SpellDamage = new("SpellDamageOnWeapon1", 45478, "SpellDamageOnWeapon1", Poe2ModTable.Prefix, 1, 0,
        ["SpellDamage"], [new Poe2ModTable.ModStat("spell_damage_+%", 25, 34)], [("wand", 1)]);
    const uint Main = 1;

    // The camp Hooded One's NPCTalk rows 287 (index 9) and 278 (index 0), as server-objects.json has them.
    static ServerObjectPoe2 HoodedOne(int x, int y) => new("Metadata/NPC/Four_Act1/HoodedMentor", x, y,
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "StateMachine"], SharedStates: [1, 0])
    {
        StateDefaults = [("visible", 1), ("hide", 0)],
        Talks = new Dictionary<int, NpcTalk>
        {
            [0] = new(0, "Gossip", Finish: "HoodedOneSeedOfCorruptionGossipSeen"),
            [9] = new(9, "IdentifyItems", Script: "triggerer.items_ided = triggerer.IdentifyItems();\r\nIf(triggerer.items_ided > 0, (){ SendSoundEffect(IdentifyAll, 0, false, triggerer); }, (){SendSoundEffect(IdentifyAllClick , 0, false, triggerer);});"),
        },
    };

    [Fact]
    public void Identify_items_identifies_the_inventory_and_goes_back_to_the_options()
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10,
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Wand.Id] = Wand }, weapon: Wand,
            items: [new SavedItem(Main, 0, 0, Wand.Hash, 1, Rarity: 1, Mods: [new(SpellDamage.Hash, [30])], Unidentified: true),
                    new SavedItem(Main, 2, 0, Wand.Hash, 1, Rarity: 1, Mods: [new(SpellDamage.Hash, [31])]),
                    new SavedItem(Main, 4, 0, Wand.Hash, 1)],
            onItems: saved.Add, mods: new Poe2ModTable([SpellDamage]), serverObjects: [HoodedOne(210, 200)]);
        session.Handle(AreaGenerated, 0);
        uint npc = session.ServerObjectId(0);
        session.Handle(Click(npc), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        Assert.Equal(npc, session.TalkingTo);

        var sent = session.Handle(Option(9), 1);

        // One replacement (the unidentified magic wand; the identified one and the normal one stay), then the options.
        Assert.Equal(["00DE", "00A3"], sent.Select(m => Convert.ToHexString(m, 0, 2)));
        Assert.Equal(InstanceNpcsPoe2.Talk(npc), sent[^1]);
        Assert.DoesNotContain(saved[^1], s => s.Unidentified);
        Assert.Equal(npc, session.TalkingTo);
        // Nothing left to identify: only the options again.
        Assert.Equal([InstanceNpcsPoe2.Talk(npc)], session.Handle(Option(9), 2));
    }
}
