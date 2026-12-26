using System.Buffers.Binary;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// PoE2's gem window (PORTING-POE2.md, wave 30, written without a live test): an uncut gem is cut into a skill gem
/// that sits in a skill slot and grants its skill. C→S 0x5f cuts a gem, 0x60 cuts it into a chosen slot; the skill
/// reaches the client as an Actor component update with the whole skill list and a 0x66 merge.
/// </summary>
public static class InstanceGemsPoe2
{
    public const ushort CutGemId = 0x5f, CutGemIntoSlotId = 0x60;
    public const int CutGemLength = 15, CutGemIntoSlotLength = 20;

    /// <summary>A cut request: <paramref name="Key"/> names the chosen gem (<see cref="Poe2Gems.Resolve"/>), the uncut
    /// gem is <paramref name="ItemId"/> in <paramref name="InventoryId"/>; <paramref name="Target"/> is the slot asked
    /// for with 0x60, null with 0x5f.</summary>
    public sealed record CutGem(uint Key, uint InventoryId, uint ItemId, uint? Target);

    /// <summary>
    /// C→S 0x5f (15 bytes; builder 0x140a4ca20 at 0x140a4d1f1, vtable 0x1434e5198, writer 0x141f388f0 "2 1 4 4 4"): u8
    /// route, u32 BE the selected entry's +0x8c (the gem), u32 BE the uncut gem's inventory (the window's +0x424, an
    /// inventory id looked up with 0x141cf1b70), u32 BE its item (+0x428). C→S 0x60 (20 bytes; 0x142113800, writer
    /// 0x141f39f80 "2 1 4 4 4 4 1"): u8 route, u32 BE inventory, u32 BE item, u32 BE the target, u32 BE the gem, u8.
    /// The field order is the builders' store order, not seen on the wire yet. Null for any other message.
    /// </summary>
    public static CutGem? ReadCutGem(ReadOnlySpan<byte> m)
    {
        if (m.Length == CutGemLength && m[0] == 0 && m[1] == CutGemId)
            return new(U32(m[3..]), U32(m[7..]), U32(m[11..]), null);
        if (m.Length == CutGemIntoSlotLength && m[0] == 0 && m[1] == CutGemIntoSlotId)
            return new(U32(m[15..]), U32(m[3..]), U32(m[7..]), U32(m[11..]));
        return null;
    }

    static uint U32(ReadOnlySpan<byte> m) => BinaryPrimitives.ReadUInt32BigEndian(m);

    // C→S wire 0x6c (code 0x61 on the 1.0 shift): the skill gem panel's drag from a gem item onto a skill slot or a
    // support socket. 25 bytes (writer "2 1 4 4 4 4 4 1 1", 1.0 builder 0x1424f8c80): u8 route, u32 BE the gem's type
    // key (the +0x8c field the gem window's 0x5f / 0x60 also send), u32 BE the dragged gem's inventory, u32 BE its
    // item, two u32 BE naming the target (a skill slot item / slot number and a socket number, the builder fills them
    // from the panel's target entry) and two u8 (0xff when an optional is absent). The exact meaning of the target
    // pair is resolved against the session's state (InstanceSessionPoe2.Gems.cs).
    public const ushort GemPanelDragId = 0x61;
    public const int GemPanelDragLength = 25;

    /// <summary>The fields of a C→S 0x61 gem panel drag: <paramref name="Key"/> the gem's key, <paramref name="A"/> /
    /// <paramref name="B"/> the dragged gem's inventory and item, <paramref name="C"/> / <paramref name="D"/> the
    /// target, <paramref name="E"/> / <paramref name="F"/> the optional bytes.</summary>
    public sealed record GemPanelDrag(uint Key, uint A, uint B, uint C, uint D, byte E, byte F);

    public static GemPanelDrag? ReadGemPanelDrag(ReadOnlySpan<byte> m) =>
        m.Length == GemPanelDragLength && m[0] == 0 && m[1] == GemPanelDragId
            ? new(U32(m[3..]), U32(m[7..]), U32(m[11..]), U32(m[15..]), U32(m[19..]), m[23], m[24]) : null;

    /// <summary>A click on a socket of an item (wave 46): the item <paramref name="ItemId"/> in <paramref
    /// name="InventoryId"/> and its zero-based <paramref name="Socket"/>. Place moves the held item into the socket.</summary>
    public sealed record SocketClick(bool Place, uint InventoryId, uint ItemId, uint Socket, byte InherentSkill = byte.MaxValue);

    /// <summary>
    /// The socket panel's messages on build 26744644 (static, 2026-11-29). The socket element (0x140a8aca0 /
    /// 0x140a8aed0, the gem panel 0x140aa4f73) keeps its item's inventory at +0x318, the socket index at +0x31c (checked
    /// below 6), a second index at +0x328 (−1 normally) and gets the item id from 0x140a88d40.
    /// C→S 0x39 (18 bytes; builders 0x1421230c0 and, with +0x328 set, 0x1421232d0; vtable 0x1434fc8e8): u8
    /// route, u32 BE inventory, u32 BE item, u32 BE socket, u8 the second index (0xff without), u16.
    /// C→S 0x38 (19 bytes; 0x1421231c0 / 0x142123350; vtable 0x1434fbf10): u8 route, u32 BE inventory, u32 BE
    /// item, u32 BE socket, u8 (the panel's 0x142e9db68 key state bit 15, or 0), u8 the second index (0xff), u16.
    /// They have the length and id of wave 31's grid pick up and place, which this build sends as 0x2a / 0x2c; the
    /// session takes them as socket clicks on skill gems and Bejewelled equipment. On 1.0 build 27491293 a Ruby
    /// placed into Echo sent wire 0x3e (code 0x39), removal sent wire 0x3d (code 0x38). Preserve the archived
    /// profile's convention and leave non-socket grid handlers alone.
    /// </summary>
    public static SocketClick? ReadSocketClick(ReadOnlySpan<byte> m)
    {
        if (m.Length == InstanceItemsPoe2.PlaceLength && m[0] == 0 && m[1] == InstanceItemsPoe2.PlaceId)
            return new(!Poe2Build.Is100, U32(m[3..]), U32(m[7..]), U32(m[11..]), m[^3]);
        if (m.Length == InstanceItemsPoe2.PickUpLength && m[0] == 0 && m[1] == InstanceItemsPoe2.PickUpId)
            return new(Poe2Build.Is100, U32(m[3..]), U32(m[7..]), U32(m[11..]), m[^3]);
        return null;
    }

    /// <summary>The support sockets a cut skill gem has (PoE2 gems start with two; Jeweller's Orbs, not modelled, add
    /// up to five). Their code is <see cref="Poe2Items.SupportSocketColour"/>.</summary>
    public const int SupportSocketCount = 2;

    /// <summary>Stats key of <c>mana_cost</c> (Stats row 10945 + 1, virtual) and <c>base_mana_cost</c> (10946 + 1) on
    /// build 26744644. The skill's cost getter 0x141e953b0 reads the skill's stats (+0x170, the record's stats list over
    /// its source) through 0x141e958c0: mana_cost, life_cost 0x3333, es_cost 0x3659, rage_cost 0x3356 ... into the
    /// cost the skill bar and tooltip show and check; the GEPL row's CostAmounts are not read there.</summary>
    public static uint ManaCostStat => Poe2Build.Is100 ? Poe2Build.Stat(0x29fau) : 0x2ac2u;
    public static uint BaseManaCostStat => Poe2Build.Is100 ? Poe2Build.Stat(0x29fbu) : 0x2ac3u;

    /// <summary>A gem level's combat values with its supports applied (server side): the mana cost times each
    /// support's CostMultiplier and cost final, each area radius times the square root of 1 + the area increases (area
    /// is a surface), the action time times the speed factor. The supports' damage is in the skill record's stats (<see
    /// cref="SupportedStats"/>), which the server's hits read (<see cref="AttackPoe2.Of"/>), so the hits' multipliers stay
    /// the gem's (wave 46 follow-up; wave 46 multiplied them here).</summary>
    public static Poe2Gems.Combat? Supported(Poe2Gems.Combat? combat, IEnumerable<Poe2Gems.Support> supports) =>
        Supported(combat, SupportsPoe2.Modifiers(supports));

    /// <inheritdoc cref="Supported(Poe2Gems.Combat?, IEnumerable{Poe2Gems.Support})"/>
    public static Poe2Gems.Combat? Supported(Poe2Gems.Combat? combat, SkillModifiers m, bool attack = true)
    {
        if (combat is null) return null;
        double radius = m.RadiusMultiplier, time = m.ActionTimeMultiplier(attack);
        if (m.CostMultiplier == 1 && radius == 1 && time == 1) return combat;
        return combat with
        {
            Mana = m.Cost(combat.Mana),
            ManaPerMinute = m.Cost(combat.ManaPerMinute),
            Hits = [.. (combat.Hits.Count > 0 ? combat.Hits : [new Poe2Gems.Hit(0, 0)]).Select(h => h with
            {
                Radius = (int)Math.Round(h.Radius * radius, MidpointRounding.AwayFromZero),
            })],
            ActionTimeMultiplier = combat.ActionTimeMultiplier * time,
        };
    }

    /// <summary>
    /// A main hand's final stats (<see cref="Poe2StartingSkills.WeaponStats"/>) for a skill with its supports, as the
    /// skill record carries them: the client's skill tooltip shows the record's stats and derives none of them (the
    /// PoE1 server sends final values too), and the server's hits read the same stats, so the tooltip and the hits
    /// agree. The weapon's damage by type goes through <see cref="SkillModifiers.Apply"/> (conversion, gain, the types
    /// the supports remove, each type's "more" for the skill's scope); the elemental and chaos parts get their own
    /// min / max stats, the totals are the sum; attacks per second and damage per second take the attack speed. The base
    /// attack duration stays the weapon's. Unchanged without supports.
    /// </summary>
    public static IReadOnlyList<(uint Key, int Value)>? SupportedStats(IReadOnlyList<(uint Key, int Value)>? stats, SkillModifiers m)
    {
        if (stats is null || m.IsEmpty) return stats;
        var d = stats.ToDictionary(s => s.Key, s => s.Value);
        if (!d.ContainsKey(Poe2StartingSkills.MainHandMinimumPhysicalDamage)
            || !d.ContainsKey(Poe2StartingSkills.MainHandMaximumPhysicalDamage)) return stats;
        var low = m.Apply(DamagePoe2.From(t => d.GetValueOrDefault(DamageKeys[t].Min)));
        var high = m.Apply(DamagePoe2.From(t => d.GetValueOrDefault(DamageKeys[t].Max)));
        var set = new Dictionary<uint, int>();
        int totalMin = 0, totalMax = 0;
        foreach (var t in DamagePoe2.Types)
        {
            int a = Round(low[t]), b = Math.Max(a, Round(high[t]));
            totalMin += a; totalMax += b;
            var (minKey, maxKey) = DamageKeys[t];
            // A support may remove an element already present on the weapon.
            if (a != 0 || b != 0 || d.ContainsKey(minKey) || d.ContainsKey(maxKey)) { set[minKey] = a; set[maxKey] = b; }
        }
        set[Poe2StartingSkills.MainHandMinimumTotalDamage] = totalMin;
        set[Poe2StartingSkills.MainHandMaximumTotalDamage] = totalMax;
        int average100 = (totalMin + totalMax) * 50;
        if (d.TryGetValue(Poe2StartingSkills.HundredTimesAttacksPerSecond, out int aps))
        {
            int supported = Round(aps / m.ActionTimeMultiplier(attack: true));
            set[Poe2StartingSkills.HundredTimesAttacksPerSecond] = supported;
            set[Poe2StartingSkills.HundredTimesDamagePerSecond] = average100 * supported / 100;
        }
        if (d.ContainsKey(Poe2StartingSkills.DisplayHundredTimesDamagePerSkillUse))
            set[Poe2StartingSkills.DisplayHundredTimesDamagePerSkillUse] = average100;
        var result = stats.Select(s => set.Remove(s.Key, out int v) ? (s.Key, v) : s).ToList();
        result.AddRange(set.Select(s => (s.Key, s.Value)));
        return result;
    }

    static int Round(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

    /// <summary>The main hand's min / max damage stat keys by type (Stats row + 1, builds 26744644 and 27491293).</summary>
    public static readonly IReadOnlyDictionary<DamageType, (uint Min, uint Max)> DamageKeys = new Dictionary<DamageType, (uint, uint)>
    {
        [DamageType.Physical] = (Poe2StartingSkills.MainHandMinimumPhysicalDamage, Poe2StartingSkills.MainHandMaximumPhysicalDamage),
        [DamageType.Fire] = Poe2Build.Is100 ? (0x104u, 0x105u) : (0x103u, 0x104u),
        [DamageType.Cold] = Poe2Build.Is100 ? (0x100u, 0x101u) : (0xffu, 0x100u),
        [DamageType.Lightning] = Poe2Build.Is100 ? (0x108u, 0x109u) : (0x107u, 0x108u),
        [DamageType.Chaos] = Poe2Build.Is100 ? (0x10cu, 0x10du) : (0x10bu, 0x10cu),
    };

    /// <summary>The Actor's index in the PoE2 player's component order (Positioned 0, Stats 1, Pathfinding 2, Buffs 3,
    /// Life 4, Animated 5, Player 6, PlayerClass 7, Inventories 8, Actor 9; <see cref="PlayerObjectPoe2.Blob"/>).</summary>
    public const byte ActorComponent = 9;   // PlayerClass is 7 and Inventories 8 (InstanceEquipmentPoe2.InventoriesComponent)

    /// <summary>On build 27491293 the Actor update reader (0x142532410) selects the skill delta
    /// (0x142576980) with 0x04. The archived 0x08 selects a minion list on 1.0, misreading skill
    /// stats as MinionType rows when a weapon comes off. Creation always reads the full list.</summary>
    public static byte ActorHasSkills => Poe2Build.Is100 ? (byte)0x04 : (byte)0x08;

    /// <summary>
    /// S→C 0x2f9 to the Actor component: the flags byte with <see cref="ActorHasSkills"/>, then the skill change. On build
    /// 26744644 (Actor reader 0x142158e80, f0 bit 3 → change reader 0x14219bbd0): u8 added count, u8 removed count, the
    /// added skills' records (0x14219b580 → 0x1421991a0, the create list's records; an added id that exists replaces that
    /// skill), the removed skills' u32 ids, little-endian (0x14219b930; removals run after the additions), then u8 m ×
    /// (u32 row, u32), u8 n × (u32 row, u32, u32) and u8 flag (non-zero: u8 count × u8), all sent empty. With two
    /// trailing bytes (0.5.5e's layout) every update was one short: "Buffer Underflow" on a weapon swap, live 2026-11-29.
    /// Sending the whole list again as the create list crashed the client too (live 2026-11-05).
    /// </summary>
    public static byte[] ActorSkills(uint playerId, IReadOnlyList<GrantedSkillPoe2> added, IReadOnlyList<uint>? removed = null)
    {
        var w = new BlobWriter().U8(ActorHasSkills).U8(checked((byte)added.Count)).U8(checked((byte)(removed?.Count ?? 0)));
        foreach (var s in added) ActorSkillsPoe2.WriteRecord(w, ClientSkill(s));
        foreach (uint id in removed ?? []) w.U32(ClientSkillId(id));
        w.U8(0).U8(0).U8(0);
        return InstanceProgressionPoe2.ComponentUpdate(playerId, ActorComponent, w.ToArray());
    }

    /// <summary>Inventories row 62 "SkillSlots1" (InventoryType 41, 15 × 1), where PoE2 keeps the socketed skill gems.</summary>
    public const byte SkillSlotsRow = 62, SkillSlotCount = 15;

    // Stats.dat 1.0, row + 1. Keep the counter on the individual skill record.
    internal static uint ComboRequiredStat => Poe2Build.Stat(19180);
    internal static uint ComboCurrentStat => Poe2Build.Stat(20045);
    internal static uint ComboStackingStat => Poe2Build.Stat(20046);

    public static uint SkillSlotsInventoryId => InstanceInventoriesPoe2.InventoryId(SkillSlotsRow);

    /// <summary>The first skill id of the socketed gems: slot n's gem has <see cref="FirstGemSkillId"/> + n, after the
    /// starting skills (<see cref="Poe2StartingSkills"/>).</summary>
    public const uint FirstGemSkillId = ActorSkillsPoe2.FirstSkillId + 0x10;

    // The panel resolves SkillSlots1 (inventory row 62) by grid X, not item id.
    // Keep the compact server ids in combat and the existing 24-bit saved bar.
    private const uint PanelBase = 0x86000000;
    internal static uint ClientSkillId(uint id)
    {
        uint slot = unchecked(id - FirstGemSkillId);
        return Poe2Build.Is100 && slot < SkillSlotCount ? PanelBase | (slot << 16) : id;
    }

    internal static uint ServerSkillId(uint id)
    {
        uint slot = (id >> 16) & 0xff;
        return Poe2Build.Is100 && (id & 0xff00ffff) == PanelBase && slot < SkillSlotCount
            ? FirstGemSkillId + slot : id;
    }

    internal static GrantedSkillPoe2 ClientSkill(GrantedSkillPoe2 skill)
    {
        uint id = ClientSkillId(skill.Id);
        return id == skill.Id ? skill : skill with { Id = id };
    }

    /// <summary>The weapon a gem's skill is used with: the main hand's final stats (<see
    /// cref="Poe2StartingSkills.MainHandStats"/>) and the skill record's source byte (<see
    /// cref="Poe2StartingSkills.WeaponSetOneSource"/> with a weapon in hand, 0 unarmed).</summary>
    public sealed record Hand(IReadOnlyList<(uint Key, int Value)>? Stats, byte Source);

    /// <summary>
    /// The Actor skill of a gem at a level in a slot, or null for a gem without rows. It carries the main hand's values
    /// and source byte as the weapon's own attack does (wave 26 follow-up): with source 0 the client judged Rolling
    /// Slam with the Actor's default hands (unarmed) and greyed it as "[Not enough mana]" at full mana (live
    /// 2026-11-05); the server's hit takes the same values (<see cref="AttackPoe2.Of"/>).
    /// </summary>
    /// <remarks>Wave 46: the supports socketed in the gem go in the record's supports list, and the skill's mana cost
    /// (the level's CostAmounts with the supports' multipliers, <see cref="Supported"/>) in its stats as <see
    /// cref="ManaCostStat"/> and <see cref="BaseManaCostStat"/>, which the skill bar and tooltip show.</remarks>
    /// <remarks>wave 46 follow-up: only the supports that can support the gem's skill (<see cref="SupportsPoe2.Compatible"/>) go
    /// in the record and count; their damage and speed are in the hand's stats (<see cref="SupportedStats"/>).</remarks>
    /// <remarks>Wave 83: a skill with a cooldown (<see cref="SkillCooldownPoe2.Of"/>: GEPL Cooldown and StoredUses with
    /// the supports and <paramref name="playerRecoveryPercent"/>) carries its base time in the record (<see
    /// cref="GrantedSkillPoe2.CooldownMs"/>) and its uses and recovery in the stats (<see
    /// cref="SkillCooldownPoe2.RecordStats"/>), so the client keeps the cooldown and the skill bar greys and sweeps;
    /// off with <see cref="CooldownsOnSkillBar"/>.</remarks>
    public static GrantedSkillPoe2? Skill(Poe2Gems.Gem gem, int level, int slot, Hand? hand = null,
        IReadOnlyList<(Poe2Gems.Gem Gem, int Level)>? supports = null, int playerRecoveryPercent = 0)
    {
        if (gem.At(level) is not { } rows || rows.StatSetRows.Count == 0) return null;
        var compatible = SupportsPoe2.Compatible(gem, supports ?? []);
        var modifiers = SupportsPoe2.Modifiers(gem, compatible);
        var refs = compatible.Select(s => s.Gem.At(s.Level)).Where(r => r is { StatSetRows.Count: > 0 })
            .Select(r => new SkillSupportPoe2(r!.EffectsPerLevelRow, r.StatSetRows)).ToList();
        int mana = Supported(rows.Combat, modifiers)?.Mana ?? 0;
        var handStats = SupportedStats(hand?.Stats, modifiers);
        IReadOnlyList<(uint Key, int Value)>? stats = mana > 0
            ? [.. (handStats ?? []).Where(s => s.Key != ManaCostStat && s.Key != BaseManaCostStat), (BaseManaCostStat, rows.Combat?.Mana ?? 0), (ManaCostStat, mana)]
            : handStats;
        var cooldown = CooldownsOnSkillBar
            ? SkillCooldownPoe2.Of(rows.Combat, modifiers, playerRecoveryPercent, SkillCooldownPoe2.SkillStats(gem, level))
            : SkillCooldownPoe2.None;
        if (cooldown.HasCooldown)
            stats = [.. (stats ?? []).Where(s => s.Key != SkillCooldownPoe2.BaseCooldownCountStat && s.Key != SkillCooldownPoe2.TotalCooldownCountStat
                && s.Key != SkillCooldownPoe2.CooldownSpeedStat), .. cooldown.RecordStats()];
        if (CastTimeStats(gem.Effect, Supported(rows.Combat, modifiers), modifiers) is { Count: > 0 } cast)
            stats = [.. (stats ?? []).Where(s => !cast.Any(c => c.Key == s.Key)), .. cast];
        if (AttackTimeStats(gem.Effect, Supported(rows.Combat, modifiers), stats) is { Count: > 0 } speed)
            stats = [.. (stats ?? []).Where(s => !speed.Any(c => c.Key == s.Key)), .. speed];
        // A projectile skill's count, release and fan, which the client reads from the record only (Poe2ProjectileCount):
        // without them its volley fired the innate one projectile while the server flew the gem's and supports' count.
        var projectile = World.Poe2SkillRecordStats.PlayerProjectileStats(SkillCooldownPoe2.SkillStats(gem, level),
            gem.Effect.Sets is [var set, ..] ? set.Flags : null, gem.Effect.Types, modifiers.AdditionalProjectiles);
        if (Poe2Build.Is100 && modifiers.ComboRequired > 0)
            projectile = [.. projectile, (ComboRequiredStat, modifiers.ComboRequired), (ComboStackingStat, 1), (ComboCurrentStat, 0)];
        var skill = new GrantedSkillPoe2(FirstGemSkillId + (uint)slot, rows.EffectsPerLevelRow, rows.StatSetRows[0], stats, hand?.Source ?? 0,
            AdditionalStatSetRows: rows.StatSetRows.Count > 1 ? [.. rows.StatSetRows.Skip(1)] : null, Minion: gem.Effect.Minion,
            Supports: refs.Count > 0 ? refs : null, CooldownMs: (uint)Math.Max(0, cooldown.BaseMs),
            SkillStats: projectile.Count > 0 ? projectile : null);
        return Poe2Build.Is100 && rows.Combat is { Sets.Count: > 0 } combat
            ? InstanceSessionPoe2.WithDisplayParts(skill, gem, Supported(combat, modifiers, gem.Effect.Is("Attack"))!, modifiers)
            : skill;
    }

    /// <summary>virtual_base_spell_cast_time_ms, combined_cast_speed_+% and combined_cast_speed_+%_final (Stats rows
    /// 8677, 7344, 7345 + 1), build 26744644.</summary>
    public static uint VirtualBaseSpellCastTimeMsStat => Poe2Build.Is100 ? Poe2Build.Stat(0x217du) : 0x21e6u;
    public static uint CombinedCastSpeedStat => Poe2Build.Is100 ? Poe2Build.Stat(0x1c58u) : 0x1cb1u;
    public static uint CombinedCastSpeedFinalStat => Poe2Build.Is100 ? Poe2Build.Stat(0x1c59u) : 0x1cb2u;

    /// <summary>
    /// The stats a spell's record carries for the client to time its cast (PORTING-POE2.md, "Hit timing from animation
    /// data", "The player", *The requested duration*). The generic action's request 0x141a48000 asks the animation for
    /// duration = base × vt+0x6f0 + vt+0x730. For a spell (action vt+0x738: the action's kind, vt+0x10, is 1) the base
    /// 0x141a4e260 is the skill's virtual_base_spell_cast_time_ms / 1000 (0x141a4e4e9), and when that is 0 the client logs
    /// "Skill {} missing attack d…" (0x143425000) and takes 1.0 s; vt+0x6f0 (0x141a4e8e0) is
    /// 1 / max(0.01, (1 + combined_cast_speed_+% / 100) × (1 + combined_cast_speed_+%_final / 100) × the action speed);
    /// vt+0x730 (0x141a4eb90) adds total_cast_time_+_ms. Without these stats every spell asked for 1.0 s: live
    /// (logs/combat-client-20261201b) Spark (CastTime 700), Unearth (950) and Contagion (1000) all played their
    /// 1000 ms `_01` clip with the contact at clip 0.425 s about 395 ms in, while the server timed Spark's `_02` (750 ms,
    /// contact 386 ms) at 0.7 s: release 360 ms. The values are the server's own (<see
    /// cref="InstanceSessionPoe2.BaseCastMs"/>, <see cref="SkillModifiers.CastSpeedIncrease"/> / <see
    /// cref="SkillModifiers.CastSpeedMore"/>), so the client's cast and the server's agree. Empty for a non-spell.
    /// </summary>
    public static IReadOnlyList<(uint Key, int Value)> CastTimeStats(Poe2Gems.Effect effect, Poe2Gems.Combat? combat, SkillModifiers m)
    {
        if (!effect.Is("Spell") || effect.Is("Attack")) return [];
        int ms = InstanceSessionPoe2.BaseCastMs(effect, combat);
        if (ms <= 0) return [];
        var stats = new List<(uint Key, int Value)> { (VirtualBaseSpellCastTimeMsStat, ms) };
        if (m.CastSpeedIncrease != 0) stats.Add((CombinedCastSpeedStat, m.CastSpeedIncrease));
        // The client takes one final factor; the supports' "more" multipliers are their product (an integer percent,
        // rounded: the server's own factor is the unrounded product, which differs by under 0.5 %).
        int final = (int)Math.Round((m.CastSpeedMore - 1) * 100, MidpointRounding.AwayFromZero);
        if (final != 0) stats.Add((CombinedCastSpeedFinalStat, final));
        return stats;
    }

    /// <summary>
    /// The stats an attack's record carries for the client to time its swing (<see cref="Poe2AttackTime"/>; PORTING-POE2.md,
    /// "The player", *The attack duration*): the hand's base duration is already in the hand's stats
    /// (main_hand_total_base_attack_duration_ms, and off_hand_total_base_attack_duration_ms with a weapon in the off hand,
    /// <see cref="Poe2StartingSkills.OffHandStats"/>); the speed is main_hand_attack_speed_+% (and off_hand_attack_speed_+%
    /// when the off hand's base is there), the gem's AttackSpeedMultiplier and its supports' attack speed folded into one
    /// whole percent (<see cref="AttacksPoe2.SpeedPercent"/>), which the server times the attack with too. Before, the
    /// record carried no speed: a gem attack asked the client for its weapon's time (Boneshatter's −40 % ignored).
    /// total_attack_time_+_ms is a constant stat of the gem's stat set, which the client reads itself. Empty for a
    /// non-attack and for an attack at its weapon's speed.
    /// </summary>
    public static IReadOnlyList<(uint Key, int Value)> AttackTimeStats(Poe2Gems.Effect effect, Poe2Gems.Combat? combat,
        IReadOnlyList<(uint Key, int Value)>? handStats)
    {
        if (!effect.Is("Attack") || AttacksPoe2.SpeedPercent(combat) is not (not 0 and var pct)) return [];
        bool offHand = handStats?.Any(s => s.Key == Poe2AttackTime.OffHandTotalBaseAttackDurationStat) == true;
        return offHand
            ? [(Poe2AttackTime.MainHandAttackSpeedStat, pct), (Poe2AttackTime.OffHandAttackSpeedStat, pct)]
            : [(Poe2AttackTime.MainHandAttackSpeedStat, pct)];
    }

    /// <summary>Whether the gem skills' records carry their cooldowns (wave 83): on unless <c>Game_POE2_COOLDOWN_BAR=0</c>.
    /// Off, the client keeps no cooldown and shows none (as before wave 83); the server refuses early uses either way.</summary>
    public static bool CooldownsOnSkillBar { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_COOLDOWN_BAR") != "0";

    /// <summary>The server's values of the supports socketed in a gem (<see cref="Poe2Gems.Support"/>).</summary>
    public static IEnumerable<Poe2Gems.Support> SupportValues(IEnumerable<(Poe2Gems.Gem Gem, int Level)>? supports) =>
        (supports ?? []).Select(s => s.Gem.At(s.Level)?.Combat?.Support).Where(s => s is not null)!;

    /// <summary>A gem's level combat values with the supports that can support it (wave 46 follow-up): <see cref="Supported(
    /// Poe2Gems.Combat?, SkillModifiers, bool)"/> of <see cref="SupportsPoe2.Modifiers"/>; spells take the cast speed.</summary>
    public static Poe2Gems.Combat? SupportedCombat(Poe2Gems.Gem gem, int level, IEnumerable<(Poe2Gems.Gem Gem, int Level)>? supports)
    {
        var m = SupportsPoe2.Modifiers(gem, supports);
        return Supported(gem.At(level)?.Combat, m, attack: !m.SkillTypes.Contains("Spell") || m.SkillTypes.Contains("Attack"));
    }

    /// <summary>The Actor skills of a character's saved gems (<see cref="Poe2Gems.Encode"/>), with the supports saved in
    /// the same list (<see cref="Poe2Gems.EncodeSupport"/>), for its player object.</summary>
    public static IReadOnlyList<GrantedSkillPoe2> Skills(Poe2Gems table, IEnumerable<int> gems, Hand? hand = null)
    {
        var list = gems.ToList();
        var supports = SavedSupports(table, list);
        return
        [
            .. list.Where(v => !Poe2Gems.IsSupport(v)).Select(Poe2Gems.Decode)
                .Select(g => table.FindRow(g.Row) is { } gem
                    ? Skill(gem, Math.Max(1, g.Level), g.Slot, hand, supports.TryGetValue(g.Slot, out var s) ? [.. s.Values] : null)
                    : null)
                .Where(s => s is not null)!,
        ];
    }

    /// <summary>The saved supports by skill slot, then socket: support gems of the table only, sockets below <see
    /// cref="SupportSocketCount"/>, the first of a socket kept.</summary>
    public static Dictionary<int, SortedDictionary<int, (Poe2Gems.Gem Gem, int Level)>> SavedSupports(Poe2Gems table, IEnumerable<int> gems)
    {
        var bySlot = new Dictionary<int, SortedDictionary<int, (Poe2Gems.Gem Gem, int Level)>>();
        foreach (var (row, level, slot, socket) in gems.Where(Poe2Gems.IsSupport).Select(Poe2Gems.DecodeSupport))
        {
            if (table.FindRow(row) is not { Kind: Poe2Gems.SupportKind } gem || socket >= SupportSocketCount) continue;
            var sockets = bySlot.TryGetValue(slot, out var found) ? found : bySlot[slot] = [];
            sockets.TryAdd(socket, (gem, Math.Max(1, level)));
        }
        return bySlot;
    }

    /// <summary>The hand of a character's starting skills (<see cref="Poe2StartingSkills.For"/>): the attack's stats,
    /// and the weapon set I source when the weapon's own attack is there or the hand holds a weapon (its stats carry a
    /// main_hand_weapon_type: a bow before item-types.json had Bow Shot, K2; with source 0 the client judged Lightning
    /// Arrow with the default, unarmed hands and greyed it).</summary>
    public static Hand HandOf(IReadOnlyList<GrantedSkillPoe2>? skills)
    {
        var stats = skills?.FirstOrDefault(s => s.Id == Poe2StartingSkills.PunchId)?.Stats;
        bool weapon = skills?.Any(s => s.Id == Poe2StartingSkills.WeaponAttackId) == true
            || stats?.Any(s => s.Key == Poe2StartingSkills.MainHandWeaponType && s.Value > 0) == true;
        return new(stats, weapon ? Poe2StartingSkills.WeaponSetOneSource : (byte)0);
    }
}
