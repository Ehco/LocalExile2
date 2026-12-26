namespace GameServer.Core.Protocol.Instance;

/// <summary>A skill the server grants a PoE2 Actor. Id is the instance's u32 (PoE1's was a u16); it shares the skill
/// manager with the type's basic actions, whose ids are ActionTypes HASH16 with bit 29 set
/// (<see cref="ActorSkillsPoe2.BasicActionId"/>); the server's ids start at <see cref="ActorSkillsPoe2.FirstSkillId"/>. Rows are GrantedEffectsPerLevel (0x74-byte rows) and
/// GrantedEffectStatSetsPerLevel (0xb9-byte rows) indices.</summary>
/// <param name="AdditionalStatSetRows">The GESSPL rows of the effect's AdditionalStatSets at the gem level (a slam's
/// first and second slam, wave 30): one more stat-set reference and one more (empty) stats list each.</param>
/// <param name="Spell">The server's numbers for a spell that hits (a weapon's Chaos Bolt): not sent, the client
/// works out its own.</param>
/// <param name="Minion">The granted effect has a MinionType (Unearth): its record carries a list of minion entries, which
/// the client reads even when it is empty (without it: "Buffer Underflow").</param>
/// <param name="Supports">The support gems socketed in the skill's gem (wave 46): each one's GEPL reference in the
/// record's supports list.</param>
/// <param name="CooldownMs">The record's third u32 (skill +0xe8 on build 26744644, PoE1's +0xc8): the base time of a
/// use, which the client's cooldown record takes (0x141e94d90) when the stats have virtual_total_cooldown_count (wave 83,
/// <see cref="SkillCooldownPoe2.RecordStats"/>); 0 keeps no cooldown on the client.</param>
/// <param name="SkillStats">More of the record's stats that are the skill's alone: written after <paramref name="Stats"/>
/// in the same list (a key already there is not repeated), but never copied into the owner's Stats component as a
/// monster's first record's <paramref name="Stats"/> are (MonsterObjectPoe2). A monster projectile skill's stat set
/// (<see cref="World.Poe2SkillRecordStats"/>).</param>
public sealed record GrantedSkillPoe2(uint Id, uint EffectsPerLevelRow, uint StatSetsPerLevelRow,
    IReadOnlyList<(uint Key, int Value)>? Stats = null, byte Source = 0, IReadOnlyList<uint>? AdditionalStatSetRows = null,
    bool Minion = false, AttackPoe2? Spell = null, IReadOnlyList<SkillSupportPoe2>? Supports = null, uint CooldownMs = 0,
    IReadOnlyList<(uint Key, int Value)>? SkillStats = null)
{
    // Per-part display overrides. Stats remains the supported weapon input to combat.
    internal IReadOnlyList<IReadOnlyDictionary<uint, int>>? DisplayParts { get; init; }

    internal IReadOnlyList<(uint Key, int Value)>? PartStats(int part)
    {
        if (DisplayParts is null || part >= DisplayParts.Count || DisplayParts[part].Count == 0)
            return part == 0 ? RecordStats : null;
        var values = DisplayParts[part];
        // The expanded panel looks up each stat by binary search. Sort after merging
        // overrides so that a late DPS or damage key is reachable on every tab.
        return (RecordStats ?? []).Where(s => !values.ContainsKey(s.Key))
            .Concat(values.Select(s => (s.Key, s.Value))).OrderBy(s => s.Key).ToArray();
    }

    /// <summary>The record's stats list: <see cref="Stats"/>, then each <see cref="SkillStats"/> entry whose key is not in
    /// it.</summary>
    public IReadOnlyList<(uint Key, int Value)>? RecordStats =>
        SkillStats is not { Count: > 0 } extra ? Stats
            : [.. Stats ?? [], .. extra.Where(e => Stats is null || !Stats.Any(s => s.Key == e.Key))];
}

/// <summary>A support of an Actor skill: the support gem level's GrantedEffectsPerLevel row and its
/// GrantedEffectStatSetsPerLevel rows (the effect's StatSet first, then its AdditionalStatSets, as for the skill).</summary>
public sealed record SkillSupportPoe2(uint EffectsPerLevelRow, IReadOnlyList<uint> StatSetRows);

/// <summary>
/// The Actor's skill list (PORTING-POE2.md wave 21). The Actor body (0x142147300) reads it on create through
/// 0x142149510 (r8 = 1), always, right after its flags byte f0 (blob byte 19 of the Actor); later updates read it only
/// when f0 bit 3 is set.
/// </summary>
public static class ActorSkillsPoe2
{
    /// <summary>The first id the server numbers its granted skills from. The type's basic actions cannot collide with
    /// it: their ids carry <see cref="BasicActionFlag"/>.</summary>
    public const uint FirstSkillId = 0x0102;

    /// <summary>
    /// Bit 29 of a basic action's skill id (PORTING-POE2.md "Town portal", "Basic actions"). The ClientActor constructor
    /// <c>0x142156ad0</c> passes the Actor type's <c>+0x120</c> list (the .ot's <c>basic_action</c> names as ActionTypes
    /// HASH16, pushed by the .ot parser <c>0x141e49e50</c>) to <c>0x142198dc0</c>, which builds one skill per entry
    /// with the constructor <c>0x141e93930</c>: id (u32 <c>+0x40</c>) = HASH16 with bit 29 set (<c>bts r15d, 0x1d</c> at
    /// <c>0x142198f68</c>), action (u16 <c>+0x44</c>) = HASH16. Not PoE1's <c>&amp; 0x3fff</c>. The 0x1c8 case of the Actor
    /// handler (<c>0x14215953e</c>) binary-searches the skill manager's <c>+0x148</c> list for the message's u32 skill id
    /// and drops the message when no skill has it, so a basic action plays only under this id. Live: the client's own
    /// Interaction is C→S 0x1a5 skill <c>0x2000C266</c> (Interaction HASH16 49766).
    /// </summary>
    public const uint BasicActionFlag = 0x20000000;

    /// <summary>The Actor skill id of the basic action with ActionTypes HASH16 <paramref name="hash16"/>.</summary>
    public static uint BasicActionId(ushort hash16) => BasicActionFlag | hash16;

    /// <summary>The list (0x14218a9d0, PoE1's 0x142197b10):
    /// u8 n × skill record (0x14218b130 → 0x142188d50);
    /// u8 m × (u32 row of a 0x152-byte table, u32, u32) — PoE1's soul budgets;
    /// u8 c × u8 (into u32s at +0x190), new in PoE2;
    /// u32 k × (u32 skill id, u32 c × (u32, u32, u32, u32)) — cooldowns.</summary>
    public static void WriteList(BlobWriter w, IReadOnlyList<GrantedSkillPoe2> skills)
    {
        w.U8(checked((byte)skills.Count));
        foreach (var s in skills) WriteRecord(w, s);
        w.U8(0).U8(0).U32(0);
    }

    /// <summary>One record (0x142188d50):
    /// <code>
    /// u32 skill id                                       → +0x40
    /// u8  stats source: 0 = the Actor's stats, else the sub-stats whose +0xd8 is it (a weapon set?)
    /// GEPL reference (0x142684090): u8, u32 GEPL row, stat-set reference (0x142683db0: u8 a, [u8 if a], u32 GESSPL
    ///     row), one more stat-set reference per GrantedEffects AdditionalStatSets entry (GE +0xb8)
    /// u8  flags: bit0 → u32 parent object id, u32; bit4 → the stats come from the parent skill
    /// u8  n supports × (GEPL reference, u32)             (build 26744644, reader 0x1421991a0: each a 0x78-byte element of
    ///     the skill's +0x158 list, read by the same GEPL reference reader 0x142696040 as the skill's, so a support
    ///     with additional stat sets sends one more stat-set reference each; the u32 lands at the element's +0x58,
    ///     meaning unknown, 0 sent)
    /// u32, u32, u32, u8                                  → skill +0xe0, +0xe4, +0xe8 (cooldown ms), +0xec (16 bytes copied
    ///     by the skill constructor 0x141e92eb0; PoE1's +0xc0 … +0xcc). +0xe0 is also part of the cooldown record's key
    ///     (0x141e98f40 compares it with the record's +4), sent 0
    /// compact stats list (count × (compact key, compact value)): the skill's own stats
    /// one stats list per additional stat set
    /// only when GrantedEffects MinionType (GE +0x10d) is set: u8 count × minion entries (sent empty)
    /// u8 x, then a stats list when x ≠ 0
    /// </code></summary>
    public static void WriteRecord(BlobWriter w, GrantedSkillPoe2 s)
    {
        w.U32(s.Id).U8(s.Source)
         .U8(0).U32(s.EffectsPerLevelRow)
         .U8(0).U32(s.StatSetsPerLevelRow);
        foreach (uint row in s.AdditionalStatSetRows ?? []) w.U8(0).U32(row);
        w.U8(0)              // flags
         .U8(checked((byte)(s.Supports?.Count ?? 0)));
        foreach (var support in s.Supports ?? [])
        {
            w.U8(0).U32(support.EffectsPerLevelRow);
            foreach (uint row in support.StatSetRows) w.U8(0).U32(row);
            w.U32(0);
        }
        w.U32(0).U32(0).U32(s.CooldownMs).U8(0)
         .Stats(s.PartStats(0));
        for (int part = 1; part <= (s.AdditionalStatSetRows?.Count ?? 0); part++) w.Stats(s.PartStats(part));
        if (s.Minion) w.U8(0);   // no minion entries: the server summons none
        w.U8(0);
    }
}
