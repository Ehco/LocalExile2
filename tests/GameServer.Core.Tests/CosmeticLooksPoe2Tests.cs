using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The worn cosmetics drawn (PORTING-POE2.md, wave 94; static, not seen live, Game_POE2_MTX_DRAW=1): skins and
/// attachments in the model's records, weapon effects, the cosmetic-only visual slots, the character screen's preview,
/// the cosmetics' stats and the pets.</summary>
public class CosmeticLooksPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    // MicrotransactionSlot rows as mtx_looks.py writes them (Id, name, _7 visual slot, _11 group).
    static readonly Poe2CosmeticLooks.Slot WeaponSkin = new(1, "Weapon Skin", 0, 1, false);
    static readonly Poe2CosmeticLooks.Slot WeaponEffect = new(2, "Weapon Effect", 0, 2, true);
    static readonly Poe2CosmeticLooks.Slot HelmetAttachment = new(8, "Helmet Attachment", 20, 5, false);
    static readonly Poe2CosmeticLooks.Slot BodySkin = new(9, "Body Armour Skin", 6, 6, false);
    static readonly Poe2CosmeticLooks.Slot BackAttachment = new(10, "Back Attachment", 7, 7, false);
    static readonly Poe2CosmeticLooks.Slot Footprints = new(13, "Footprints", 19, 10, false);
    static readonly Poe2CosmeticLooks.Slot Pet1 = new(18, "Pet", null, 15, false);
    static readonly Poe2CosmeticLooks.Slot Pet2 = new(19, "Pet", null, 15, false);
    static readonly Poe2CosmeticLooks.Slot SkillEffect = new(55, "Skill Gem Effect", null, 28, false);

    static readonly Poe2CosmeticLooks.PetType Otter = new(477, "Metadata/Pet/OtterPet/WhiteOtter",
        ["Positioned", "Stats", "Pathfinding", "Buffs", "Life", "Animated", "Actor", "PetAi", "Functions", "StateMachine", "InteractionAction"],
        "Metadata/Pet/OtterPet/WhiteOtter.ao", [("Interactable", 0)]);
    static readonly Poe2CosmeticLooks.PetType Kiwi = new(0, "Metadata/Pet/Kiwi/Basic",
        ["Positioned", "Stats", "Pathfinding", "Buffs", "Life", "Animated", "Actor", "PetAi", "Functions"], "Metadata/Pet/Kiwi/Basic.ao", []);
    static readonly Poe2CosmeticLooks.PetType Bracketed = Kiwi with { Type = "Metadata/Pet/Odd/One", Components = [.. Kiwi.Components, "Brackets"] };

    const uint ArmourSkin = 0x11111111, MaceSkin = 0x22222222, Flames = 0x33333333, Wings = 0x44444444, Horns = 725186138,
        Steps = 0x55555555, OtterHash = 1386726148, KiwiHash = 0x66666666, OddHash = 0x77777777, Fireball = 0x88888888;

    static readonly Poe2CosmeticLooks Table = new(
        [WeaponSkin, WeaponEffect, HelmetAttachment, BodySkin, BackAttachment, Footprints, Pet1, Pet2, SkillEffect],
        [
            new(ArmourSkin, 0x0a01, 0, [6], []),
            new(MaceSkin, 0x0b02, 0, [1], []),
            new(Flames, 0, 0x0c03, [2], []),
            new(Wings, 0x0d04, 0, [7], [(5001, 1)]),
            new(Horns, 0x0e05, 0, [5], []),
            new(Steps, 0, 0x0f06, [10], [(4000, 3)]),
            new(Fireball, 0, 0, [28], [(4100, 7)]),
            new(OtterHash, 0, 0, [], [], Otter),
            new(KiwiHash, 0, 0, [], [], Kiwi),
            new(OddHash, 0, 0, [], [], Bracketed),
        ]);

    static readonly VisibleItem Mace = new(0, 52869, 0xff, 13);
    static readonly VisibleItem Cuirass = new(6, 45422, 0xff, 25);

    [Fact]
    public void A_skin_goes_in_the_items_first_reference_and_a_weapon_effect_in_its_second()
    {
        var dressed = Table.Dress([Mace, Cuirass], [(9, ArmourSkin), (1, MaceSkin), (2, Flames)]);

        Assert.Equal(Cuirass with { SkinVisual = 0x0a01, SkinHash = ArmourSkin }, dressed.Single(v => v.Slot == 6));
        Assert.Equal(Mace with { SkinVisual = 0x0b02, SkinHash = MaceSkin, EffectVisual = 0x0c03, EffectHash = Flames },
            dressed.Single(v => v.Slot == 0));
        Assert.Equal(2, dressed.Count);
    }

    [Fact]
    public void A_cosmetic_only_slot_gets_a_record_of_its_own_and_a_skin_needs_an_item()
    {
        // Wings on the back (visual slot 7), horns on the helmet (20); a body skin with no body armour draws nothing.
        var dressed = Table.Dress([Mace], [(10, Wings), (8, Horns), (9, ArmourSkin)]);

        Assert.Equal([0, 7, 20], dressed.Select(v => (int)v.Slot));
        Assert.Equal(new VisibleItem(7, 0x0d04) { SkinVisual = 0x0d04, SkinHash = Wings }, dressed[1]);
        Assert.Equal(Mace, dressed[0]);
        Assert.Equal(new HashSet<byte> { 7, 20 }, Table.CosmeticSlotsFilled([(10, Wings), (8, Horns), (9, ArmourSkin)]));
    }

    [Fact]
    public void A_cosmetic_in_a_slot_it_does_not_fit_or_unknown_draws_nothing()
    {
        // The armour skin's group (6) is not the back attachment's (7); an unknown hash, an unknown slot.
        var dressed = Table.Dress([Mace, Cuirass], [(10, ArmourSkin), (9, 0x12345678), (60, ArmourSkin), (2, MaceSkin)]);

        Assert.Equal([Mace, Cuirass], dressed);
    }

    [Fact]
    public void An_update_empties_the_cosmetic_only_slots_no_longer_worn()
    {
        var dressed = Table.Dress([Mace], [(8, Horns)], emptied: [7, 20, 6]);

        // Slot 7 empty (the wings came off), 20 still the horns; 6 is an item's slot, not emptied here.
        Assert.Equal([0, 7, 20], dressed.Select(v => (int)v.Slot));
        Assert.Equal(VisibleItem.Empty(7), dressed[1]);
        Assert.Equal(0x0e05, dressed[2].SkinVisual);
    }

    [Fact]
    public void The_record_carries_the_skin_and_the_effect_as_the_client_reads_them()
    {
        var w = new BlobWriter();
        CharacterPreviewPoe2.Record(w, Mace with { SkinVisual = 0x0b02, SkinHash = MaceSkin, EffectVisual = 0x0c03, EffectHash = Flames });

        // Type, (u16 ItemVisualIdentity, u32 MTXTypeGameSpecific HASH32, u8) skin, (u16 ItemVisualEffect, u32, u8) effect,
        // stance, the item's own art, three u8s (0x1426d6940 â†’ 0x1426d6520 / 0x1426d66f0).
        Assert.Equal("0D" + "020B" + "22222222" + "00" + "030C" + "33333333" + "00" + "FF" + "85CE" + "000000",
            Convert.ToHexString(w.ToArray()));
    }

    [Fact]
    public void The_stats_are_summed_without_a_skill_effects()
    {
        Assert.Equal([(4000u, 3), (5001u, 1)], Table.Stats([(13, Steps), (10, Wings), (55, Fireball)]));
        Assert.Empty(Table.Stats([(55, Fireball)]));
    }

    [Fact]
    public void The_pets_are_the_pet_slots_with_a_known_type()
    {
        Assert.Equal([((byte)18, Otter), ((byte)19, Kiwi)], Table.Pets([(19, KiwiHash), (18, OtterHash), (9, ArmourSkin)]));
        Assert.Empty(Table.Pets([(9, OtterHash)]));
    }

    [Fact]
    public void A_pets_blob_ends_with_PetAi_naming_its_owner()
    {
        Assert.True(PetObjectPoe2.CanSerialize(Kiwi.Components));
        Assert.True(PetObjectPoe2.CanSerialize(Otter.Components));
        Assert.False(PetObjectPoe2.CanSerialize(Bracketed.Components));
        Assert.False(PetObjectPoe2.CanSerialize(Kiwi.Components, sharedTimers: 1));
        Assert.False(PetObjectPoe2.CanSerialize(["Positioned", "Stats"]));   // no PetAi: not a pet

        var kiwi = new PetObjectPoe2(10, 20, 0x0102, Kiwi.Components).Blob();
        // ... Actor, PetAi (u32 owner, u32 0), Functions (nothing), the tasks byte.
        Assert.Equal("02010000" + "00000000" + "00", Convert.ToHexString(kiwi[^9..]));
        Assert.Equal(0x02, kiwi[0]);
        Assert.Equal(10, BinaryPrimitives.ReadInt32LittleEndian(kiwi.AsSpan(2)));

        // The otter adds its StateMachine (one state, no timers) and InteractionAction after PetAi.
        var otter = new PetObjectPoe2(10, 20, 0x0102, Otter.Components, SharedStates: [0]).Blob();
        Assert.Equal("02010000" + "00000000" + "0100" + "0002" + "00" + "00", Convert.ToHexString(otter[^14..]));
    }

    [Fact]
    public void The_preview_is_dressed_only_when_drawing_is_on()
    {
        IReadOnlyList<VisibleItem> preview = [Mace, Cuirass];
        SavedCosmeticPoe2[] worn = [new(9, ArmourSkin), new(10, Wings)];
        bool was = Poe2CosmeticLooks.Enabled;
        try
        {
            Poe2CosmeticLooks.Enabled = false;
            Assert.Same(preview, Poe2CosmeticLooks.DressPreview(preview, worn));
            var dressed = Poe2CosmeticLooks.DressPreview(preview, worn, Table);
            Assert.Equal(ArmourSkin, dressed.Single(v => v.Slot == 6).SkinHash);
            // Wings in visual slot 7 of the 31: the blob still has every slot, 7 filled.
            Assert.Equal(Wings, dressed.Single(v => v.Slot == 7).SkinHash);
            Assert.NotEmpty(CharacterPreviewPoe2.Blob(dressed));
            Assert.Same(preview, Poe2CosmeticLooks.DressPreview(preview, null, Table));
        }
        finally { Poe2CosmeticLooks.Enabled = was; }
    }

    [Fact]
    public void The_table_loads_from_its_json()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mtx-looks-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"slots": [
             {"id":9,"name":"Body Armour Skin","model":6,"group":6,"weaponEffect":false},
             {"id":18,"name":"Pet","model":null,"group":15,"weaponEffect":false}
            ],
            "looks": [
             {"hash":286331153,"visual":2561,"effect":0,"groups":[6],"stats":[[4000,3]]},
             {"hash":1386726148,"visual":0,"effect":0,"groups":[],"stats":[],"pet":{"row":477,"type":"Metadata/Pet/OtterPet/WhiteOtter","components":["Positioned","PetAi"],"model":"Metadata/Pet/OtterPet/WhiteOtter.ao","sharedStates":[["Interactable",0]],"sharedTimers":0}}
            ]}
            """);
        try
        {
            var table = Poe2CosmeticLooks.Load(path);
            Assert.Equal(2, table.Count);
            Assert.Equal(new Poe2CosmeticLooks.Slot(9, "Body Armour Skin", 6, 6, false), table.SlotOf(9));
            Assert.Null(table.SlotOf(18)!.Model);
            var skin = table.Of(ArmourSkin)!;
            Assert.Equal((ushort)2561, skin.Visual);
            Assert.Equal([(4000u, 3)], skin.Stats);
            var pet = table.Of(OtterHash)!.Pet!;
            Assert.Equal(("Metadata/Pet/OtterPet/WhiteOtter", 477), (pet.Type, pet.Row));
            Assert.Equal([("Interactable", 0)], pet.SharedStates);
            Assert.Same(Poe2CosmeticLooks.Empty, Poe2CosmeticLooks.Load(path + ".missing"));
        }
        finally { File.Delete(path); }
    }

    // A session in the world with the club in hand (the Gateway's starting weapon), owning and wearing the cosmetics.
    static readonly Poe2Items.ItemType WoodenClub = new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1",
        2040, "Wooden Club", 1886603766, 2, 3, 1, 52869,
        ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Weapon", "Quality", "Sockets"],
        ItemClass: 12, Weapon: new(6, 10, 690, 13, 500), StartingClasses: [6], Attack: new(400, 400), Wieldable: 5, ClassName: "One Hand Mace");

    static readonly Poe2Microtransactions Shop = new([
        new("ClubSkin", 10, MaceSkin, ""), new("Flames", 11, Flames, ""), new("Wings", 12, Wings, ""),
        new("Steps", 13, Steps, ""), new("BanditOtterPet", 6215, OtterHash, ""), new("Kiwi", 14, KiwiHash, ""),
        new("Odd", 15, OddHash, "")]);

    static (InstanceSessionPoe2 Session, IReadOnlyList<byte[]> Entered) Enter(IEnumerable<SavedCosmeticPoe2> worn, bool draw = true, double walkSpeed = DirectionWalk.DefaultSpeed)
    {
        var classRow = Poe2Classes.Of(CharacterClass.Warrior);
        var player = new PlayerObjectPoe2(200, 200, 58, ClassRow: classRow.Index,
            Skills: Poe2StartingSkills.For(classRow, WoodenClub), Visible: [Poe2Items.Visible(WoodenClub)]);
        var session = new InstanceSessionPoe2(player, itemTypes: new Dictionary<string, Poe2Items.ItemType> { [WoodenClub.Id] = WoodenClub },
            weapon: WoodenClub, walkSpeed: walkSpeed) { SendEquipmentLook = true, SendHandLooks = true };
        session.SetUpShop(0, [MaceSkin, Flames, Wings, Steps, OtterHash, KiwiHash, OddHash], Shop, null);
        session.SetUpCosmetics(worn, null);
        if (draw) session.CosmeticLooks = Table;
        return (session, session.Handle(AreaGenerated, 0));
    }

    static ushort Id(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m);

    static bool IsLook(byte[] m) => Id(m) == 0x2f9 && m[14] == InstanceEquipmentPoe2.InventoriesComponent;

    // The Inventories update's records: (visual slot, skin u16, skin hash, effect u16, effect hash, art), art 0 for empty.
    static List<(byte Slot, ushort Skin, uint SkinHash, ushort Effect, uint EffectHash, ushort Art)> Looks(byte[] m)
    {
        int at = m[13] < 0x80 ? 15 : 16;
        var list = new List<(byte, ushort, uint, ushort, uint, ushort)>();
        int n = m[at++];
        for (int i = 0; i < n; i++)
        {
            byte slot = m[at++], type = m[at++];
            if (type == 0) { list.Add((slot, 0, 0, 0, 0, 0)); continue; }
            ushort skin = BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(at)); uint skinHash = BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(at + 2));
            ushort effect = BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(at + 7)); uint effectHash = BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(at + 9));
            ushort art = BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(at + 15));
            list.Add((slot, skin, skinHash, effect, effectHash, art));
            at += 20;
        }
        return list;
    }

    static byte[] Pick(byte slot, uint record) =>
        new LoginWriter().U16(InstanceShopPoe2.PickCosmeticId).U8(0).U8(slot).U32(record).U8(0).ToArray();

    [Fact]
    public void Entering_draws_the_worn_skin_effect_and_attachment_on_the_model()
    {
        var (_, entered) = Enter([new(1, MaceSkin), new(2, Flames), new(10, Wings)]);

        var looks = Looks(entered.Last(IsLook));
        Assert.Contains(((byte)0, (ushort)0x0b02, MaceSkin, (ushort)0x0c03, Flames, (ushort)52869), looks);
        Assert.Contains(((byte)7, (ushort)0x0d04, Wings, (ushort)0, 0u, (ushort)0x0d04), looks);
        // After the worn table, which the client needs first for its own slots.
        Assert.True(entered.ToList().FindIndex(m => Id(m) == InstanceShopPoe2.WornId) < entered.ToList().FindLastIndex(IsLook));
        // The wings' stat in the player's stats.
        Assert.Contains(entered, m => Id(m) == InstanceCombatPoe2.StatsUpdateId);
    }

    [Fact]
    public void Without_the_table_entering_draws_nothing_more()
    {
        var (_, drawn) = Enter([new(1, MaceSkin), new(18, OtterHash)]);
        var (_, plain) = Enter([new(1, MaceSkin), new(18, OtterHash)], draw: false);

        Assert.DoesNotContain(plain, m => Id(m) == 0x2f7 && m.Length > 17 && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(13)) == InstanceEntities.ObjectTypeHash(Otter.Type));
        Assert.Contains(drawn, m => Id(m) == 0x2f7 && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(13)) == InstanceEntities.ObjectTypeHash(Otter.Type));
        Assert.True(drawn.Count > plain.Count);
        Assert.DoesNotContain(plain, m => IsLook(m) && Looks(m).Any(l => l.SkinHash != 0));
    }

    [Fact]
    public void A_worn_pet_is_created_beside_the_player_and_owned_by_it()
    {
        var (session, entered) = Enter([new(18, OtterHash), new(19, OddHash)]);

        // The odd pet's Brackets cannot be written: only the otter.
        var (id, slot, type) = Assert.Single(session.Pets);
        Assert.Equal(((byte)18, Otter.Type), (slot, type));
        var create = entered.Single(m => Id(m) == 0x2f7 && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == id);
        Assert.Equal(InstanceProtocolPoe2.CreateObject(id, InstanceEntities.ObjectTypeHash(Otter.Type),
            new PetObjectPoe2(200 + InstanceSessionPoe2.PetDistance, 200 + InstanceSessionPoe2.PetDistance / 2, session.PlayerId,
                Otter.Components, SharedStates: [0]).Blob()), create);
    }

    [Fact]
    public void A_pet_follows_a_faster_player_at_the_speed_the_client_walks_it()
    {
        // Live 2026-12-01 (Game_POE2_MOVE_SPEED=100, the player at 74 cells/s): the estimate ran at 74 × 1.15 = 85.1 while
        // the client walked the pet at Pet.ot's base_speed 37, so the gap grew until a 0x64 came 46 cells or more from the
        // client's pet and the client hard-set it (a teleport). The estimate now walks at the client's 37.
        var (session, _) = Enter([new(18, KiwiHash)], walkSpeed: 2 * DirectionWalk.DefaultSpeed);
        var moves = new List<string>();
        session.MonsterTrace = moves.Add;
        uint pet = Assert.Single(session.Pets).Id;
        var w = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
        InstanceProtocol.CompactInt(w, 180); InstanceProtocol.CompactInt(w, 0);
        InstanceProtocol.CompactInt(w, 0); InstanceProtocol.CompactInt(w, 0);
        session.Handle(w.U8(0).ToArray(), 10);
        for (double t = 10; t < 13; t += 1 / 30.0) session.Tick(t);

        var petMoves = moves.Where(m => m.StartsWith($"move {pet} ")).ToList();
        Assert.Contains(petMoves, m => !m.Contains(" 0,0 at "));
        Assert.All(petMoves, m => Assert.EndsWith($"speed {PetObjectPoe2.Speed}", m[..m.LastIndexOf(" in ")]));
    }

    [Fact]
    public void A_pet_left_46_cells_behind_is_put_beside_its_owner_and_follows_again()
    {
        var (session, _) = Enter([new(18, KiwiHash)], walkSpeed: 2 * DirectionWalk.DefaultSpeed);
        uint pet = Assert.Single(session.Pets).Id;
        var w = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
        InstanceProtocol.CompactInt(w, 180); InstanceProtocol.CompactInt(w, 0);
        InstanceProtocol.CompactInt(w, 0); InstanceProtocol.CompactInt(w, 0);
        session.Handle(w.U8(0).ToArray(), 10);
        var sent = new List<(double T, byte[] M)>();
        for (double t = 10; t < 14; t += 1 / 30.0) sent.AddRange(session.Tick(t).Select(m => (t, m)));

        var forPet = sent.Where(s => BinaryPrimitives.ReadUInt16BigEndian(s.M) is InstanceMovementPoe2.DirectionMoveEchoId or InstanceMovementPoe2.TeleportId
            && BinaryPrimitives.ReadUInt32BigEndian(s.M.AsSpan(2)) == pet).ToList();
        var teleports = forPet.Where(s => BinaryPrimitives.ReadUInt16BigEndian(s.M) == InstanceMovementPoe2.TeleportId).ToList();
        Assert.NotEmpty(teleports);
        foreach (var (t, m) in teleports)
        {
            // Beside the player (its spot), never 46 cells off: the player walks +x from (200, 200) at 74 cells/s.
            int x = (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(13)), y = (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(17));
            Assert.Equal(200 + InstanceSessionPoe2.PetDistance / 2, y);
            Assert.InRange(x - 200 - 2 * DirectionWalk.DefaultSpeed * (t - 10), InstanceSessionPoe2.PetDistance - 2, InstanceSessionPoe2.PetDistance + 2);
            // The walk was stopped right before it, then the pet follows again.
            int i = forPet.FindIndex(s => s.M == m);
            Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(pet, 0, 0, 0, 0)[..13], forPet[i - 1].M[..13]);
            Assert.Equal(0, forPet[i - 1].M[13] | forPet[i - 1].M[14]);
        }
        Assert.Contains(forPet, s => s.T > teleports[0].T && BinaryPrimitives.ReadUInt16BigEndian(s.M) == InstanceMovementPoe2.DirectionMoveEchoId
            && (s.M[13] | s.M[14]) != 0);
        // No shaking: at most the stop and the teleport in a frame, and at least a second between teleports.
        Assert.All(forPet.GroupBy(s => s.T), g => Assert.True(g.Count() <= 2));
        for (int i = 1; i < teleports.Count; i++) Assert.True(teleports[i].T - teleports[i - 1].T > 1);
    }

    [Fact]
    public void Picking_a_pet_replaces_the_old_one_and_a_skin_is_drawn_at_once()
    {
        var (session, _) = Enter([new(18, KiwiHash)]);
        uint kiwi = Assert.Single(session.Pets).Id;

        var picked = session.Handle(Pick(18, 6216), 1);

        Assert.Equal(InstanceShopPoe2.WornId, Id(picked[0]));
        Assert.Contains(InstanceProtocolPoe2.RemoveObject(kiwi), picked);
        Assert.Equal(Otter.Type, Assert.Single(session.Pets).Type);

        // A skin: the look again with it, no pet touched.
        var skin = session.Handle(Pick(1, 11), 2);
        Assert.Contains(Looks(skin.Single(IsLook)), l => l.Slot == 0 && l.SkinHash == MaceSkin);
        Assert.DoesNotContain(skin, m => Id(m) is 0x2f7 or 0x2fa);

        // Taken off: the club's own art again; emptied the pet slot removes the otter.
        var off = session.Handle(Pick(1, 0), 3);
        Assert.Contains(Looks(off.Single(IsLook)), l => l.Slot == 0 && l.SkinHash == 0 && l.Skin == 52869);
        uint otter = session.Pets[0].Id;
        Assert.Contains(InstanceProtocolPoe2.RemoveObject(otter), session.Handle(Pick(18, 0), 4));
        Assert.Empty(session.Pets);
    }

    [Fact]
    public void Taking_an_attachment_off_empties_its_slot_and_its_stat()
    {
        var (session, _) = Enter([new(10, Wings)]);

        var off = session.Handle(Pick(10, 0), 1);

        Assert.Contains(Looks(off.Single(IsLook)), l => l.Slot == 7 && l.Art == 0);
        Assert.Contains(off, m => Id(m) == InstanceCombatPoe2.StatsUpdateId);
    }
}
