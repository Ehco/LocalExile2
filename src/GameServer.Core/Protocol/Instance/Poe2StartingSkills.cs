using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The skills every new PoE2 character has (PORTING-POE2.md wave 21), from the 0.5.5e data:
/// <list type="bullet">
/// <item>Punch, the unarmed attack: GrantedEffects MeleeUnarmedPlayer (ActiveSkills player_melee_unarmed, action
/// Melee 0xb188), GEPL row 40 and GESSPL row 40 at level 1;</item>
/// <item>the dodge roll: Characters StartingSkill, GEPL row 899 (DodgeRollPlayer, action DodgeRoll 0xed4c), GESSPL
/// row 905. It is the same for every class. Its record carries its travel distance (the client's roll does not move
/// without it, InstanceSessionPoe2.Dodge.cs).</item>
/// </list>
/// The unarmed weapon is the class's: Characters WeaponSpeed (606 ms for every class), MinDamage, MaxDamage and
/// MaxAttackDistance. As in PoE1 the server sends final values in the player's and the attack's stats; the client
/// derives none of them (keys are Stats.datc64 row + 1).
/// A class with a starting weapon swings it with Default Attack (GrantedEffects MeleePlayer, ActiveSkills player_melee,
/// GEPL and GESSPL row 0), whose ActiveSkillWeaponRequirement 36 "Any Melee Weapon and Unarmed" takes the one hand mace:
/// the attack takes the weapon's values, and main_hand_weapon_type is the weapon's WieldableClasses row (0 unarmed, 5 one
/// hand mace), the index of the client's per-weapon tables at 0x142f65698-0x142f65737. With a weapon in hand the client
/// never sends Punch (an Unarmed skill), and the weapon's own basic attack (the Wooden Club's Mace Strike, GEPL and GESSPL
/// row 400, <see cref="Poe2Items.ItemType.Attack"/>) stays greyed out ("[Not enough mana]") although the club counts as
/// usable and the Actor's hand types are sent; Default Attack hit and killed zombies live (2026-11-04). PORTING-POE2.md
/// wave 26.
/// </summary>
public static class Poe2StartingSkills
{
    public const uint PunchEffectsPerLevelRow = 40, PunchStatSetsPerLevelRow = 40;
    public const uint DefaultAttackEffectsPerLevelRow = 0, DefaultAttackStatSetsPerLevelRow = 0;
    public static uint DodgeRollEffectsPerLevelRow => Poe2Build.Is100 ? 939u : 899u;
    public static uint DodgeRollStatSetsPerLevelRow => Poe2Build.Is100 ? 1025u : 905u;
    public const uint PunchId = ActorSkillsPoe2.FirstSkillId, DodgeRollId = ActorSkillsPoe2.FirstSkillId + 1;

    /// <summary>The weapon's own basic attack (Mace Strike for a mace: the item type's <see cref="Poe2Items.BasicAttack"/>),
    /// granted beside Default Attack with the same weapon values (wave 28).</summary>
    public const uint WeaponAttackId = ActorSkillsPoe2.FirstSkillId + 2;

    /// <summary>The skill the weapon grants by itself (a wand's Chaos Bolt), of weapon set I.</summary>
    public const uint WeaponGrantedSkillId = ActorSkillsPoe2.FirstSkillId + 3;

    /// <summary>The skill the off hand grants by itself (a shield's Raise Shield; InstanceSessionPoe2.RaiseShield.cs).</summary>
    public const uint OffHandGrantedSkillId = ActorSkillsPoe2.FirstSkillId + 4;

    /// <summary>How far a weapon's spell projectile reaches, in cells (ours: the data's range is per projectile type).</summary>
    public const int SpellProjectileRange = 60;

    /// <summary>The skill record's source byte for a skill of weapon set I: bits 7-6 the set (1 = I, 2 = II), bits 5-0 the
    /// hand record. The client's weapon check (0x141e89b60 / 0x141d82bc0) takes the hand types of that record (the
    /// Actor's +0x2c8 + 0x28 × record); a skill of set 0 gets the Actor's defaults (+0x924: Unarmed, none), which is
    /// what greyed the weapon's attack (Frida, 2026-11-04).</summary>
    public const byte WeaponSetOneSource = 0x40;

    public static uint MainHandMinimumPhysicalDamage => Poe2Build.Is100 ? Poe2Build.Stat(0x110u) : 0x10fu;
    public static uint MainHandMaximumPhysicalDamage => Poe2Build.Is100 ? Poe2Build.Stat(0x111u) : 0x110u;
    public static uint MainHandMinimumTotalDamage => Poe2Build.Is100 ? Poe2Build.Stat(0x290u) : 0x291u;
    public static uint MainHandMaximumTotalDamage => Poe2Build.Is100 ? Poe2Build.Stat(0x291u) : 0x292u;
    public const uint MainHandBaseWeaponAttackDurationMs = 0x138;

    /// <summary>main_hand_total_base_attack_duration_ms (Stats row 8058 + 1): the base the client's attack action times
    /// its animation from (0x141a4e260 reads it for an attack, vt+0x740, of the main hand, action +0x395; 0 there makes
    /// the client log "missing attack d…" and ask for 1.0 s). The weapon's own time is what the server's attack uses.</summary>
    public static uint MainHandTotalBaseAttackDurationMs => Poe2Build.Is100 ? Poe2Build.Stat(0x1f15u) : 0x1f7bu;
    public static uint HundredTimesAttacksPerSecond => Poe2Build.Is100 ? Poe2Build.Stat(0x2b2u) : 0x2b3u;
    public static uint HundredTimesDamagePerSecond => Poe2Build.Is100 ? Poe2Build.Stat(0x2b3u) : 0x2b4u;
    public static uint DisplayHundredTimesDamagePerSkillUse => Poe2Build.Is100 ? Poe2Build.Stat(0x7afu) : 0x7c1u;
    public static uint SkillUsesMainHand => Poe2Build.Is100 ? Poe2Build.Stat(0x1bbbu) : 0x1c0eu;
    public const uint MainHandBaseMaximumAttackDistance = 0x13c;
    public static uint MainHandMaximumAttackDistance => Poe2Build.Is100 ? Poe2Build.Stat(0x4c1u) : 0x4cdu;
    public const uint MainHandWeaponType = 0x3;

    public const int UnarmedAttackMs = 606, UnarmedAttackDistance = 8, UnarmedMinimumDamage = 2;

    /// <summary>Characters MaxDamage by row: 8 for the Marauder and the Warrior, 6 for the StrDex and StrInt classes,
    /// 5 for the others.</summary>
    public static int UnarmedMaximumDamage(Poe2Classes.Row row) => (row.Strength, row.Dexterity, row.Intelligence) switch
    {
        (15, _, _) => 8,
        (11, 11, _) or (11, _, 11) => 6,
        _ => 5,
    };

    /// <summary>The unarmed weapon's final stats: in the player's Stats and in the attack's.</summary>
    public static IReadOnlyList<(uint Key, int Value)> UnarmedStats(Poe2Classes.Row row) =>
        [.. WeaponStats(UnarmedMinimumDamage, UnarmedMaximumDamage(row), UnarmedAttackMs, UnarmedAttackDistance),
            (MainHandTotalBaseAttackDurationMs, UnarmedAttackMs)];

    /// <summary>The main hand's final stats: the weapon's when it has values, else unarmed; with a weapon in the off hand
    /// its timing and reach too (<see cref="OffHandStats"/>).</summary>
    public static IReadOnlyList<(uint Key, int Value)> MainHandStats(Poe2Classes.Row row, Poe2Items.ItemType? weapon,
        Poe2Items.ItemType? offHand = null) =>
        [
            .. weapon?.Weapon is { } v
                ? [.. WeaponStats(v.MinimumDamage, v.MaximumDamage, v.AttackMs, v.Range, v.DamageByType), (MainHandTotalBaseAttackDurationMs, v.AttackMs),
                    (MainHandWeaponType, weapon.Wieldable ?? 0)]
                : UnarmedStats(row),
            .. OffHandStats(offHand),
        ];

    /// <summary>
    /// The off hand's attack timing and reach, for a weapon in the off hand (a dual-wielded pair; a shield or a focus has
    /// no weapon values and gives none): off_hand_base_weapon_attack_duration_ms, off_hand_total_base_attack_duration_ms
    /// and off_hand_maximum_attack_distance (<see cref="Poe2AttackTime"/>). An attack both hands can use and whose clip key
    /// names no hand is timed by the off hand when its sequence is odd (0x141a4ef50; the player's 0x1c8 carries 0xffff),
    /// and without these stats the client found a 0 base and asked for 1.0 s. The off hand's damage is not sent (the
    /// server's hits are the main hand's).
    /// </summary>
    public static IReadOnlyList<(uint Key, int Value)> OffHandStats(Poe2Items.ItemType? offHand) =>
        offHand?.Weapon is { } o
            ? [(Poe2AttackTime.OffHandBaseWeaponAttackDurationStat, o.AttackMs), (Poe2AttackTime.OffHandTotalBaseAttackDurationStat, o.AttackMs),
                (Poe2AttackTime.OffHandMaximumAttackDistanceStat, o.Range)]
            : [];

    /// <summary>The off hand's stat keys (<see cref="OffHandStats"/>): an equipment change sends each, 0 when gone.</summary>
    public static readonly uint[] OffHandKeys =
        [Poe2AttackTime.OffHandBaseWeaponAttackDurationStat, Poe2AttackTime.OffHandTotalBaseAttackDurationStat, Poe2AttackTime.OffHandMaximumAttackDistanceStat];

    /// <summary>An attack's final stats as a main hand's: damage, attack time (ms) and reach (cells). Monsters' attacks
    /// carry them too.</summary>
    public static IReadOnlyList<(uint Key, int Value)> WeaponStats(int min, int max, int attackMs, int range,
        Poe2ItemProperties.WeaponStats? damage = null)
    {
        int aps100 = 100_000 / attackMs, average100 = (min + max) * 50;
        List<(uint Key, int Value)> stats =
        [
            (MainHandMinimumPhysicalDamage, damage?.PhysicalMinimum ?? min), (MainHandMaximumPhysicalDamage, damage?.PhysicalMaximum ?? max),
            (MainHandMinimumTotalDamage, min), (MainHandMaximumTotalDamage, max),
            (MainHandBaseWeaponAttackDurationMs, attackMs),
            (HundredTimesAttacksPerSecond, aps100), (HundredTimesDamagePerSecond, average100 * aps100 / 100),
            (DisplayHundredTimesDamagePerSkillUse, average100), (SkillUsesMainHand, 1),
            (MainHandBaseMaximumAttackDistance, range), (MainHandMaximumAttackDistance, range),
        ];
        if (damage is not null)
        {
            Add(DamageType.Fire, damage.FireMinimum, damage.FireMaximum);
            Add(DamageType.Cold, damage.ColdMinimum, damage.ColdMaximum);
            Add(DamageType.Lightning, damage.LightningMinimum, damage.LightningMaximum);
            Add(DamageType.Chaos, damage.ChaosMinimum, damage.ChaosMaximum);
        }
        return stats;

        void Add(DamageType type, int low, int high)
        {
            if (low == 0 && high == 0) return;
            var keys = InstanceGemsPoe2.DamageKeys[type];
            stats.Add((keys.Min, low));
            stats.Add((keys.Max, high));
        }
    }

    /// <summary>The attack (Punch unarmed, Default Attack with a weapon) with the main hand's values, the dodge roll, and
    /// with a weapon its own basic attack (<see cref="WeaponAttackId"/>), for the player's Actor.</summary>
    public static IReadOnlyList<GrantedSkillPoe2> For(Poe2Classes.Row row, Poe2Items.ItemType? weapon = null, Poe2Items.ItemType? offHand = null,
        Poe2Gems? gems = null) =>
    [
        weapon?.Weapon is null
            ? new(PunchId, PunchEffectsPerLevelRow, PunchStatSetsPerLevelRow, MainHandStats(row, weapon, offHand))
            : new(PunchId, DefaultAttackEffectsPerLevelRow, DefaultAttackStatSetsPerLevelRow, MainHandStats(row, weapon, offHand)),
        new(DodgeRollId, DodgeRollEffectsPerLevelRow, DodgeRollStatSetsPerLevelRow, InstanceSessionPoe2.DodgeRollRecordStats),
        .. weapon is { Weapon: not null, Attack: { } attack }
            ? new GrantedSkillPoe2[] { new(WeaponAttackId, attack.EffectsPerLevelRow, attack.StatSetsPerLevelRow, MainHandStats(row, weapon, offHand), WeaponSetOneSource,
                AdditionalStatSetRows: ExtraStatSets(gems, attack.EffectsPerLevelRow, attack.StatSetsPerLevelRow)) }
            : [],
        .. Granted(weapon, gems) is { } granted ? new[] { granted } : [],
    ];

    /// <summary>
    /// The GESSPL rows of the effect's AdditionalStatSets (StatSet2 …) at the given GEPL row, from the gem table
    /// (gems.json "levels": [level, GEPL row, [StatSet1 row, AdditionalStatSets rows…]]): null when the effect has none.
    /// The 1.0 client's GEPL reference parser (0x142b4b4e0) reads one more stat-set reference from the wire per entry of
    /// the GrantedEffects row's AdditionalStatSets (+0xb9) after the first, so a record without them misaligns the rest of
    /// the skill record: the 2H sword's Sword Slash (effect Melee2HSwordPlayer, GEPL row 280, sets 240, 881, 921, 961)
    /// crashed the client on equip and on load at 0x142b4b370 (a garbage GESSPL row read as null).
    /// </summary>
    public static IReadOnlyList<uint>? ExtraStatSets(Poe2Gems? gems, uint effectsPerLevelRow, uint statSetsPerLevelRow)
    {
        if (gems is null) return null;
        foreach (var gem in gems.Gems)
            foreach (var level in gem.Levels)
                if (level.EffectsPerLevelRow == effectsPerLevelRow && level.StatSetRows.Count > 1 && level.StatSetRows[0] == statSetsPerLevelRow)
                    return [.. level.StatSetRows.Skip(1)];
        return null;
    }

    /// <summary>The skill a weapon grants by itself at level 1 (the Withered Wand's Chaos Bolt), of weapon set I, with
    /// its spell damage and cast time for the server's hits; null for a weapon without one. Its record carries the cast
    /// time as virtual_base_spell_cast_time_ms (<see cref="InstanceGemsPoe2.CastTimeStats"/>): without it the client
    /// asked for 1.0 s (Chaos Bolt's contact at clip 0.5 s about 495 ms in, logs/hit-timing-session1).</summary>
    public static GrantedSkillPoe2? Granted(Poe2Items.ItemType? weapon, Poe2Gems? gems = null) =>
        weapon?.Grants is { Levels: [var first, ..] } g
            ? new(WeaponGrantedSkillId, (uint)first[1], (uint)first[2],
                Stats: g.CastMs > 0 ? [(InstanceGemsPoe2.VirtualBaseSpellCastTimeMsStat, g.CastMs)] : null, Source: WeaponSetOneSource,
                AdditionalStatSetRows: ExtraStatSets(gems, (uint)first[1], (uint)first[2]),
                Spell: new AttackPoe2(first[3], Math.Max(first[3], first[4]), g.CastMs > 0 ? g.CastMs : 1000, SpellProjectileRange,
                    Projectile: true))
            : null;
}
