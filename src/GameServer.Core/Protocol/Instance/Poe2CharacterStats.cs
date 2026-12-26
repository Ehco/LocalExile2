using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// A PoE2 character's base life, mana and attributes, before passives, items and buffs, sent as the player's Stats
/// (<see cref="PlayerObjectPoe2.Stats"/>). The client derives none of them: without these stats its character panel
/// shows 28 life and 34 mana with zero attributes at level 1, and with the attributes alone still 28 and 34 (live
/// 2026-11-04). It shows the maximum life, maximum mana and attributes sent.
/// <list type="bullet">
/// <item>life = Characters BaseMaxLife (16, every class) + Character.ot life_per_level (12) × level + 2 per strength;</item>
/// <item>mana = BaseMaxMana (30) + mana_per_level (4) × level + 2 per intelligence;</item>
/// <item>attributes = the class row's base (<see cref="Poe2Classes.Row"/>); Character.ot gives none per level.</item>
/// </list>
/// The per-attribute bonuses are the client's own attribute tooltips (0.5.5e). Dexterity's +8 accuracy per point is not
/// sent: the accuracy stat key is not mapped.
/// </summary>
public static class Poe2CharacterStats
{
    // Client stat keys: PoE2 Stats.datc64 row + 1 (checked live against the character panel).
    public static uint MaximumLife => Poe2Build.Is100 ? Poe2Build.Stat(0xf0u) : 0xefu;
    public static uint MaximumMana => Poe2Build.Is100 ? Poe2Build.Stat(0xf1u) : 0xf0u;
    public static uint MaximumEnergyShield => Poe2Build.Is100 ? Poe2Build.Stat(0xf2u) : 0xf1u;
    public static uint Strength => Poe2Build.Is100 ? Poe2Build.Stat(0x232u) : 0x233u;
    public static uint Intelligence => Poe2Build.Is100 ? Poe2Build.Stat(0x235u) : 0x236u;
    public static uint Dexterity => Poe2Build.Is100 ? Poe2Build.Stat(0x238u) : 0x239u;

    /// <summary>What the client checks attribute requirements against (Stats.datc64 virtual_{strength,dexterity,
    /// intelligence}_for_requirements, and the _for_gem_requirements ones for gems and the gem tooltip's red number):
    /// the checker 0x141e0b1f0 reads them from the player's Stats and does not compute them. Without them a gem showed
    /// "9 Intelligence required (Current Intelligence: 26)" (the current is stat 0x236, cached by 0x141ddfb10; live
    /// 2026-11-29). The official values are max(attribute, omniscience_for_attribute_requirements), the gem ones the same
    /// unless gem_requirements_can_be_satisfied_by_highest_attribute: here the attribute, and with that passive the
    /// highest one for all three gem ones (<see cref="Sheet.ForGems"/>).</summary>
    public static uint StrengthForRequirements => Poe2Build.Is100 ? Poe2Build.Stat(0x3782u) : 0x3876u;
    public static uint DexterityForRequirements => Poe2Build.Is100 ? Poe2Build.Stat(0x3783u) : 0x3877u;
    public static uint IntelligenceForRequirements => Poe2Build.Is100 ? Poe2Build.Stat(0x3784u) : 0x3878u;
    public static uint StrengthForGemRequirements => Poe2Build.Is100 ? Poe2Build.Stat(0x4c22u) : 0x4d41u;
    public static uint DexterityForGemRequirements => Poe2Build.Is100 ? Poe2Build.Stat(0x4c23u) : 0x4d42u;
    public static uint IntelligenceForGemRequirements => Poe2Build.Is100 ? Poe2Build.Stat(0x4c24u) : 0x4d43u;

    /// <summary>The final armour and evasion rating (Stats.datc64 rows 234 "armour" and 275 "evasion_rating" on Steam
    /// build 26744644, both virtual): as for life, the server sends the total (the worn pieces' base values, wave 39); not
    /// checked against the character panel yet.</summary>
    public static uint Armour => Poe2Build.Is100 ? Poe2Build.Stat(0xecu) : 0xebu;
    public static uint EvasionRating => Poe2Build.Is100 ? Poe2Build.Stat(0x115u) : 0x114u;

    /// <summary>The walk speed the client uses: movement_velocity_+permyriad (a virtual stat: the final increase, 1/100
    /// of a percent). Its speed functions (0x141dda6c0 and five more) read it with virtual_action_speed_+% and
    /// movement_velocity_cap; base_movement_velocity_+% alone left the client at 36 cells/s (live 2026-11-29).</summary>
    public static uint MovementVelocityPermyriad => Poe2Build.Is100 ? Poe2Build.Stat(0xedu) : 0xecu;

    /// <summary>The final resistances the character panel shows (0x1407c6ec9 and 0x1407c0ad0 on 1.0.1):
    /// (element)_damage_resistance_% and, beside it, uncapped_(element)_damage_resistance_%, both virtual. As for life,
    /// the server sends the result: base_cold_damage_resistance_% alone leaves the panel as it was. 0.5.5's keys are not
    /// known: none are sent. In the order fire, cold, lightning, chaos.</summary>
    static readonly (string Name, uint Key, uint Uncapped)[] Resistances = !Poe2Build.Is100 ? [] :
    [
        ("fire", Poe2Build.Stat(0x12cu), Poe2Build.Stat(0x7dfu)), ("cold", Poe2Build.Stat(0x12bu), Poe2Build.Stat(0x7e0u)),
        ("lightning", Poe2Build.Stat(0x12du), Poe2Build.Stat(0x7e1u)), ("chaos", Poe2Build.Stat(0x12eu), Poe2Build.Stat(0x7e2u)),
    ];

    /// <summary>Every key of the resistances: an update sends 0 for one no longer there.</summary>
    public static IEnumerable<uint> ResistanceKeys => Resistances.SelectMany(r => new[] { r.Key, r.Uncapped });

    // The final resistances of these summed stats, as InstanceSessionPoe2.PlayerResistance counts a hit (without what
    // comes and goes: a charm, a curse); one that is 0 is left out, null for none.
    static List<(uint Key, int Value)>? FinalResistances(Dictionary<string, int> sums, int penalty)
    {
        var result = new List<(uint Key, int Value)>();
        foreach (var (name, key, uncappedKey) in Resistances)
        {
            bool elemental = name != "chaos";
            int uncapped = sums.GetValueOrDefault($"base_{name}_damage_resistance_%")
                + (elemental ? sums.GetValueOrDefault("base_resist_all_elements_%") + penalty : 0);
            int maximum = Poe2CombatRules.BaseMaxResistance + sums.GetValueOrDefault($"base_maximum_{name}_damage_resistance_%")
                + sums.GetValueOrDefault("additional_maximum_all_resistances_%")
                + (elemental ? sums.GetValueOrDefault("additional_maximum_all_elemental_resistances_%") : 0);
            int capped = Poe2CombatRules.CappedResistance(uncapped, maximum);
            if (capped != 0) result.Add((key, capped));
            if (uncapped != 0) result.Add((uncappedKey, uncapped));
        }
        return result.Count == 0 ? null : result;
    }

    public const int BaseLife = 16, BaseMana = 30, LifePerLevel = 12, ManaPerLevel = 4;
    public const int LifePerStrength = 2, ManaPerIntelligence = 2;

    /// <param name="Extra">The other stats the modifiers add (passives: damage %, armour % ...), summed by client
    /// key and sent as they are.</param>
    /// <param name="MovementPercent">The walk speed's increase (base_movement_velocity_+% summed), sent as the final
    /// <see cref="MovementVelocityPermyriad"/>; the server's walk estimate goes as much faster.</param>
    /// <param name="Resistances">The final resistances by client key (see <see cref="ResistanceKeys"/>).</param>
    /// <param name="GemsTakeHighest">gem_requirements_can_be_satisfied_by_highest_attribute (Adaptive Capability).</param>
    public sealed record Sheet(int MaximumLife, int MaximumMana, int Strength, int Dexterity, int Intelligence,
        IReadOnlyList<(uint Key, int Value)>? Extra = null, int MovementPercent = 0, int MaximumEnergyShield = 0, bool GemsTakeHighest = false,
        IReadOnlyList<(uint Key, int Value)>? Resistances = null)
    {
        /// <summary>The attributes a gem's requirements are checked against, here and by the client.</summary>
        public (int Strength, int Dexterity, int Intelligence) ForGems
        {
            get
            {
                int highest = Math.Max(Strength, Math.Max(Dexterity, Intelligence));
                return GemsTakeHighest ? (highest, highest, highest) : (Strength, Dexterity, Intelligence);
            }
        }

        /// <summary>The (key, value) pairs of the player's Stats component.</summary>
        public IReadOnlyList<(uint Key, int Value)> Stats =>
        [
            (Poe2CharacterStats.MaximumLife, MaximumLife), (Poe2CharacterStats.MaximumMana, MaximumMana),
            (Poe2CharacterStats.Strength, Strength), (Poe2CharacterStats.Dexterity, Dexterity),
            (Poe2CharacterStats.Intelligence, Intelligence),
            (StrengthForRequirements, Strength), (DexterityForRequirements, Dexterity),
            (IntelligenceForRequirements, Intelligence),
            (StrengthForGemRequirements, ForGems.Strength), (DexterityForGemRequirements, ForGems.Dexterity),
            (IntelligenceForGemRequirements, ForGems.Intelligence),
            .. Extra ?? [],
            .. MovementPercent != 0 ? new[] { (MovementVelocityPermyriad, MovementPercent * 100) } : [],
            // As life: the client shows the maximum sent; base_maximum_energy_shield alone left the HUD at 0/0 (live
            // 2026-11-29, a +10 energy shield passive).
            .. MaximumEnergyShield != 0 ? new[] { (Poe2CharacterStats.MaximumEnergyShield, MaximumEnergyShield) } : [],
            .. Resistances ?? [],
        ];
    }

    /// <summary>The class's sheet at a level; a level below 1 counts as 1.</summary>
    public static Sheet For(Poe2Classes.Row row, int level) => For(row, level, null);

    // The modifier stats the sheet folds into its own numbers (the passive tree's, wave 28); every other goes out raw.
    const string BaseStrength = "base_strength", BaseDexterity = "base_dexterity", BaseIntelligence = "base_intelligence",
        AllAttributes = "additional_all_attributes", BaseLifeStat = "base_maximum_life", LifePercent = "maximum_life_+%",
        BaseManaStat = "base_maximum_mana", ManaPercent = "maximum_mana_+%", AttributeText = "display_passive_attribute_text",
        MovementPercentStat = "base_movement_velocity_+%", BaseEnergyShieldStat = "base_maximum_energy_shield",
        EnergyShieldPercent = "maximum_energy_shield_+%", GemsHighest = "gem_requirements_can_be_satisfied_by_highest_attribute";

    /// <summary>The class's sheet at a level with <paramref name="modifiers"/> (Stats Id, client key, value) added:
    /// the attribute flats, the flat and percent life and mana (life = (base + per level + 2 × strength + flats) ×
    /// (100 + %) / 100, mana likewise with intelligence), the final resistances with the area's
    /// <paramref name="resistancePenalty"/>, and every other stat summed by key in <see cref="Sheet.Extra"/>.</summary>
    public static Sheet For(Poe2Classes.Row row, int level, IEnumerable<(string Id, uint Key, int Value)>? modifiers, int resistancePenalty = 0)
    {
        level = Math.Max(1, level);
        var sums = new Dictionary<string, int>();
        var extra = new Dictionary<uint, int>();
        bool gemsTakeHighest = false;
        foreach (var (given, key, value) in modifiers ?? [])
        {
            // The quest rewards' attributes (a tattoo's additional_dexterity) are the sheet's flats, as an item's.
            string id = given switch
            {
                "additional_strength" => BaseStrength, "additional_dexterity" => BaseDexterity,
                "additional_intelligence" => BaseIntelligence, "base_all_attributes" => AllAttributes, _ => given,
            };
            gemsTakeHighest |= id == GemsHighest && value != 0;   // sent as it is too, as any other
            if (id is BaseStrength or BaseDexterity or BaseIntelligence or AllAttributes or BaseLifeStat or LifePercent or BaseManaStat
                or ManaPercent or MovementPercentStat or BaseEnergyShieldStat or EnergyShieldPercent)
                sums[id] = sums.GetValueOrDefault(id) + value;
            else if (id != AttributeText)
            {
                // A resistance counts in the final ones; a worn item's comes without a key (Poe2Currency.SheetStats).
                sums[id] = sums.GetValueOrDefault(id) + value;
                if (key != 0) extra[key] = extra.GetValueOrDefault(key) + value;
            }
        }
        int all = sums.GetValueOrDefault(AllAttributes);
        int strength = row.Strength + sums.GetValueOrDefault(BaseStrength) + all;
        int dexterity = row.Dexterity + sums.GetValueOrDefault(BaseDexterity) + all;
        int intelligence = row.Intelligence + sums.GetValueOrDefault(BaseIntelligence) + all;
        int life = (BaseLife + LifePerLevel * level + LifePerStrength * strength + sums.GetValueOrDefault(BaseLifeStat))
            * (100 + sums.GetValueOrDefault(LifePercent)) / 100;
        int mana = (BaseMana + ManaPerLevel * level + ManaPerIntelligence * intelligence + sums.GetValueOrDefault(BaseManaStat))
            * (100 + sums.GetValueOrDefault(ManaPercent)) / 100;
        int energyShield = Math.Max(0, sums.GetValueOrDefault(BaseEnergyShieldStat) * (100 + sums.GetValueOrDefault(EnergyShieldPercent)) / 100);
        return new Sheet(life, mana, strength, dexterity, intelligence, extra.Count == 0 ? null : [.. extra.Select(e => (e.Key, e.Value))],
            Math.Max(-90, sums.GetValueOrDefault(MovementPercentStat)), energyShield, gemsTakeHighest,
            FinalResistances(sums, resistancePenalty));
    }
}
