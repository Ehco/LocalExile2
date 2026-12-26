using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// What the worn items and the passives give the skills themselves: levels of the socketed gems (a wand's "+1 to Level of
/// all Chaos Spell Skills"), "more Spell Damage" (the wands', foci's and staves' own mods) and cast speed. The client
/// reads a skill's level and cast time from its record only, so the values are taken once, the records are made with them,
/// and a change of the equipment or the tree makes the records again (<see cref="GearSkillsChanged"/>): the client's cast
/// and the server's stay the same. Conditional stats (while on low life, during a flask ...) are not counted.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    // The stats of the skills by Stats Id; null: not read yet.
    private Dictionary<string, int>? _gearSkills;

    private static readonly string[] CastSpeedStats = ["base_cast_speed_+%", "attack_and_cast_speed_+%"];

    // Each a "more" multiplier of its own.
    private static readonly string[] MoreSpellDamageStats =
        ["wand_mod_all_spell_damage_+%_final", "foci_mod_all_spell_damage_+%_final", "staff_mod_all_spell_damage_+%_final"];

    private const string GemLevelStat = "_skill_gem_level_+";

    private Dictionary<string, int> GearSkills => _gearSkills ??= ReadGearSkills();

    private Dictionary<string, int> ReadGearSkills()
    {
        ForgetCombatStats();
        var stats = CombatStatsLocked(observationTime).Where(s => s.Value != 0 && (s.Key.EndsWith(GemLevelStat, StringComparison.Ordinal)
            || CastSpeedStats.Contains(s.Key) || MoreSpellDamageStats.Contains(s.Key))).ToDictionary(s => s.Key, s => s.Value);
        ForgetCombatStats();   // while the session is being built more may come
        return stats;
    }

    /// <summary>Whether a "+N to Level of all … Skills" stat counts for a skill of these ActiveSkillTypes. False for a stat
    /// whose skills are not known by their types.</summary>
    public static bool RaisesLevelOf(string stat, Func<string, bool> isType)
    {
        if (!stat.EndsWith(GemLevelStat, StringComparison.Ordinal)) return false;
        string kind = stat[..^GemLevelStat.Length];
        if (kind.EndsWith("_spell", StringComparison.Ordinal)) return isType("Spell") && Kind(kind[..^"_spell".Length], elementOnly: true);
        return Kind(kind, elementOnly: false);

        bool Kind(string name, bool elementOnly) => name switch
        {
            "fire" => isType("Fire"), "cold" => isType("Cold"), "lightning" => isType("Lightning"), "chaos" => isType("Chaos"),
            "physical" => isType("Physical"),
            _ when elementOnly => false,
            "all" => true, "spell" => isType("Spell"), "attack" => isType("Attack"), "melee" => isType("Melee"),
            "projectile" => isType("Projectile"), "minion" => isType("Minion"), "mark" => isType("Mark"), "trap" => isType("ThrowsTrap"),
            _ => false,
        };
    }

    // The levels the items and passives add to a socketed skill gem, by its tags as the client counts them for the level it
    // shows (Poe2GemLevelStats), or by the skill's types without the tables. A sword's are EquippedLevel's own.
    private int GearLevels(Poe2Gems.Gem gem)
    {
        if (gem.Kind == Poe2Gems.SupportKind) return 0;
        var stats = Poe2GemLevelStats.Of(_gemTable.ClientTables);
        var tags = _gemTable.Tags(gem);
        int levels = 0;
        foreach (var (id, value) in GearSkills)
            if (id != SwordLevelStat && (stats.Raises(id, tags) ?? RaisesLevelByType(id, gem))) levels += value;
        return levels;
    }

    private const string SwordLevelStat = "sword" + GemLevelStat;

    private static bool RaisesLevelByType(string stat, Poe2Gems.Gem gem) => RaisesLevelOf(stat, type => gem.Effect.Is(type) || gem.Is(type));

    // The worn items' "+N to Level of all … Skills" with their client keys. The client adds these to the level it shows for
    // a gem itself ("+1 Level from Global Modifiers"), from the player's Stats: the gem item keeps its own level.
    private IEnumerable<(string Id, uint Key, int Value)> WornGemLevels()
    {
        var stats = Poe2GemLevelStats.Of(_gemTable.ClientTables);
        foreach (byte row in ActiveRows)
        {
            if (Equipment[row].Items.FirstOrDefault() is not { } worn
                || _itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is not { } type) continue;
            foreach (var (id, value) in Poe2ItemProperties.Stats(worn.Item, type, _modTable, Poe2Uniques.Current, _itemTypesByHash))
                if (stats.Key(id) is not 0 and var key) yield return (id, key, value);
        }
    }

    // For the sheet: the worn items' gem levels, and a 0 for each such stat in the player's Stats, so that one nothing gives
    // any more goes out as 0 (a passive's or another item's still adds to it).
    private IEnumerable<(string Id, uint Key, int Value)> GemLevelModifiers()
    {
        foreach (var worn in WornGemLevels()) yield return worn;
        var stats = Poe2GemLevelStats.Of(_gemTable.ClientTables);
        foreach (var (key, _) in _player.Stats ?? [])
            if (stats.IsKey(key)) yield return ("", key, 0);
    }

    // The increased cast speed, percent.
    private int GearCastSpeed => CastSpeedStats.Sum(s => GearSkills.GetValueOrDefault(s));

    // The factor of a spell's damage, and of the damage over time that takes spell damage modifiers.
    private double GearSpellMore => MoreSpellDamageStats.Aggregate(1.0, (all, s) => all * Math.Max(0, 1 + GearSkills.GetValueOrDefault(s) / 100.0));

    // The main hand's own spell (the wand's Chaos Bolt) with the mods: its base values are the type's
    // (Poe2StartingSkills.Granted), so a change of mods never compounds. Any other skill as it is.
    private GrantedSkillPoe2 WithGear(GrantedSkillPoe2 skill)
    {
        if (skill.Id != Poe2StartingSkills.WeaponGrantedSkillId || skill.Spell is null
            || MainHandInventory.Items.FirstOrDefault() is not { } weapon
            || _itemTypesByHash.GetValueOrDefault(weapon.Item.TypeHash) is not { } type
            || Poe2StartingSkills.Granted(type)?.Spell is not { } basic) return skill;
        var spell = Poe2Currency.WithWeaponMods(basic, weapon.Item, _modTable);
        int speed = GearCastSpeed;
        double more = GearSpellMore;
        int Scaled(int damage) => (int)Math.Round(damage * more, MidpointRounding.AwayFromZero);
        return skill with
        {
            Spell = spell with
            {
                MinimumDamage = Scaled(spell.MinimumDamage), MaximumDamage = Scaled(spell.MaximumDamage),
                AttackMs = speed == 0 ? spell.AttackMs : (int)Math.Round(spell.AttackMs / Math.Max(0.01, 1 + speed / 100.0), MidpointRounding.AwayFromZero),
            },
            Stats = speed == 0 && skill.Stats?.Any(s => s.Key == InstanceGemsPoe2.CombinedCastSpeedStat) != true ? skill.Stats
                : [.. (skill.Stats ?? []).Where(s => s.Key != InstanceGemsPoe2.CombinedCastSpeedStat),
                    .. speed == 0 ? [] : new[] { (InstanceGemsPoe2.CombinedCastSpeedStat, speed) }],
        };
    }

    // After a change of the equipment or the tree that left the hands as they were: the skills whose record is not the same
    // any more, in one Actor update (an added id that exists replaces that skill).
    private IReadOnlyList<byte[]> GearSkillsChanged()
    {
        var now = ReadGearSkills();
        if (_gearSkills is { } before && before.Count == now.Count && before.All(s => now.TryGetValue(s.Key, out int v) && v == s.Value)) return [];
        _gearSkills = now;
        var hand = InstanceGemsPoe2.HandOf(_player.Skills);
        var changed = new List<GrantedSkillPoe2>();
        var skills = (_player.Skills ?? []).Select(s =>
        {
            var made = s.Id >= InstanceGemsPoe2.FirstGemSkillId ? GemSkill(s.Id, hand) ?? s : WithGear(s);
            if (SameRecord(s, made)) return s;
            changed.Add(made);
            return made;
        }).ToList();
        if (changed.Count == 0) return [];
        _player = _player with { Skills = skills };
        _nextPersistentCheck = 0;   // a persistent skill's cost and minions follow its level
        return [InstanceGemsPoe2.ActorSkills(PlayerId, changed)];
    }
}
