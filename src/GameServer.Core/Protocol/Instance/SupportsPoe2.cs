using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>A set of damage types, for the supports' "more damage of a type" stats.</summary>
[Flags]
public enum DamageTypeSet
{
    None = 0, Physical = 1, Fire = 2, Cold = 4, Lightning = 8, Chaos = 16,
    Elemental = Fire | Cold | Lightning, All = Physical | Elemental | Chaos,
}

/// <summary>What a "more damage" stat is limited to, from its name: a kind of skill (attack, spell, melee, projectile,
/// area) and hits or damage over time. A support's scope applies when the supported skill has all of its kinds.</summary>
[Flags]
public enum HitScopePoe2 { Any = 0, Attack = 1, Spell = 2, Melee = 4, Projectile = 8, Area = 16, Hit = 32, DamageOverTime = 64 }

/// <summary>The flag of a damage type.</summary>
public static class DamageTypeSets
{
    public static DamageTypeSet Flag(DamageType t) => t switch
    {
        DamageType.Physical => DamageTypeSet.Physical, DamageType.Fire => DamageTypeSet.Fire, DamageType.Cold => DamageTypeSet.Cold,
        DamageType.Lightning => DamageTypeSet.Lightning, _ => DamageTypeSet.Chaos,
    };
}

/// <summary>The ailments the supports change (PoE2's: World.Ailment is PoE1's damage over time).</summary>
public enum AilmentPoe2 { Ignite, Shock, Freeze, Chill, Bleed, Poison, Electrocute }

/// <summary>Damage split by type (<see cref="DamageType"/> order).</summary>
public readonly record struct DamagePoe2(double Physical, double Fire, double Cold, double Lightning, double Chaos)
{
    public double Total => Physical + Fire + Cold + Lightning + Chaos;

    public double this[DamageType t] => t switch
    {
        DamageType.Physical => Physical, DamageType.Fire => Fire, DamageType.Cold => Cold, DamageType.Lightning => Lightning, _ => Chaos,
    };

    public static DamagePoe2 Of(DamageType t, double value) => From(type => type == t ? value : 0);

    public static DamagePoe2 From(Func<DamageType, double> value) =>
        new(value(DamageType.Physical), value(DamageType.Fire), value(DamageType.Cold), value(DamageType.Lightning), value(DamageType.Chaos));

    public static readonly DamageType[] Types = [DamageType.Physical, DamageType.Fire, DamageType.Cold, DamageType.Lightning, DamageType.Chaos];
}

/// <summary>A support's "more" or "less" damage: <paramref name="Percent"/> (−35 less) on the damage of <paramref
/// name="Types"/> of skills in <paramref name="Scope"/>; with a <paramref name="Condition"/> only when the hit meets it
/// (<see cref="SupportsPoe2.Conditions"/>, or the stat's own name for the conditions the server does not know).</summary>
public sealed record DamageMore(int Percent, DamageTypeSet Types = DamageTypeSet.All, HitScopePoe2 Scope = HitScopePoe2.Any, string? Condition = null);

/// <summary>
/// The combined effect of the supports socketed in a skill gem (PORTING-POE2.md, wave 46 follow-up), as the server applies it.
/// Built by <see cref="SupportsPoe2.Modifiers"/> from the supports' stats (supports.json) or, without them, from gems.json's
/// <see cref="Poe2Gems.Support"/> values. Increases add up, "more" multiply (PoE's rules); percents are whole numbers.
/// The skills' code reads what it needs: the damage of a hit (<see cref="Apply"/>), the action time, the area, the
/// projectiles, the duration, the cooldown, the ailments, culling, leech, the minions.
/// </summary>
public sealed class SkillModifiers
{
    /// <summary>The supports applied, and the ones refused as incompatible (their rows).</summary>
    public List<int> Applied { get; } = [];
    public List<int> Refused { get; } = [];

    /// <summary>The skill's types (ActiveSkillTypes and the supports' added ones); empty when not known.</summary>
    public HashSet<string> SkillTypes { get; } = [];

    // Cost: the GEPL CostMultipliers (percent) times the supports' cost finals.
    public double CostMultiplier { get; set; } = 1;

    // Damage.
    public List<DamageMore> More { get; } = [];
    public Dictionary<(DamageType From, DamageType To), int> Conversion { get; } = [];
    /// <summary>Gained as extra damage: from a type (null: all the damage) to a type, in percent.</summary>
    public Dictionary<(DamageType? From, DamageType To), int> Gain { get; } = [];
    public DamageTypeSet NoDamage { get; set; }

    // Speed: attack and cast speed increases, skill speed and attack / cast speed "more".
    public int AttackSpeedIncrease { get; set; }
    internal int AdditionalShieldCost { get; set; }
    internal bool GainAsCold { get; set; }
    internal int ExtraBolts { get; set; }
    internal double ReloadSpeed { get; set; } = 1;
    internal double TotemLife { get; set; } = 1;
    internal int TotemSpeedPerSecond { get; set; }
    internal int TotemSpeedCap { get; set; }
    internal int LifeFlaskPercent, ManaFlaskPercent, BleedPerCharge, LightningPerCharge;
    internal int PactPercent, PactDamage;
    internal bool PaidUseEffect => SacrificeLife > 0 || PoolLoss > 0 || RageLossPerFive > 0 || CorpseLimit > 0 || PactPercent > 0 || LifeFlaskPercent > 0 || ManaFlaskPercent > 0;
    internal bool PhysicalPins, CannotPin;
    internal double HitStunMore = 1;
    internal double PinBuildup = 1, PinDuration = 1;
    internal int PinBreak, PinPhysicalTaken, PinCritical, PinAggravate;
    internal int WeaknessOnFull, BonusCriticalDamage, RefreshIgniteOnCritical;
    internal bool AggravateHeavy;
    private double _ammoCount = 1;
    internal int AmmoCount(int basic) => Math.Max(1, (int)Math.Round((basic + AdditionalProjectiles) * _ammoCount, MidpointRounding.AwayFromZero));
    internal void MultiplyAmmoCount(double factor) => _ammoCount *= Math.Max(0, factor);
    internal int RageOnMelee, RageOnBleeding, RageSpeed, RageCost, RageBonus, RageSkip;
    internal bool Reprieve;
    internal int MaimChance, Corrosion, FireGainVsIgnite;
    internal int IceBite, IceBiteMs, IceBiteUnique, Innervate, InnervateMs;
    internal int Fury, FuryMs, StunningMagic, StunningMagicMs;
    internal int Thrill, ThrillMs, ThrillShock;
    internal int LivingLimit, FieryDeathChance;
    internal bool FrozenSpite;
    public int FrostGroundRadius { get; set; }
    public int FrostGroundMs { get; set; }
    public bool ConsumesFreeze { get; set; }
    public bool ChillOnConsume { get; set; }
    internal int IgniteSpreadRadius;
    internal bool ArmourExplosion, ArmourImplosion;
    internal int SecondaryLevel;
    internal AttackPoe2? SecondaryWeapon;
    internal int ImpaleCount, ExtraExtract;
    internal bool NoExtract;
    internal int CurrentChance;
    internal bool ShockDrenched;
    internal int PlaguePct;
    internal int PlagueCap;
    internal int MomentumUnits;
    internal int MomentumMore;
    internal int OpenWound;
    internal int CadenceSpeed;
    internal int CadenceCap;
    internal int CadenceLock;
    internal int Gouge;
    internal int Crystals;
    internal int ExtraCrystals;
    internal int BuildOnly;
    internal int NovaShots;
    internal int TerrainChain;
    internal int ImpactRadius;
    internal int ForgeNormal;
    internal int ForgeRare;
    internal int ForgeUnique;
    internal int ForgeDelay;
    internal int VampiricMs;
    internal int ImpalingBlade;
    internal int Eruption;
    internal int VoltRate;
    internal int VoltGain;
    internal int VoltCap;
    internal int VoltChain;
    internal int ArcaneMs;
    internal int ArcaneThreshold;
    internal int SealedSkill;
    internal int SealDamage;
    internal int SealInterval;
    internal int SealCap;
    internal int SealRepeats;
    internal double DistanceAtUse;
    internal int WavesLeft, WaveLevel;
    public int CastSpeedIncrease { get; set; }
    public double AttackSpeedMore { get; set; } = 1;
    public double CastSpeedMore { get; set; } = 1;

    // Projectiles.
    internal int ComboCap, ComboDamagePerStack, ComboAreaPerStack;
    internal int ConserveAmmo, MoveBeforeReuse, CastSpeedPerRecentSpell;
    internal int BreakVulnerability, BreakOnDisable, FreezeBreak, ConsumeMaim, FrenzyBreak;
    internal int BarrierMs, ImmobilisedCrit, RageCrit, RageLoss, CritPerSecond;
    internal int CritLimit, BonusPerSecond, BonusLimit, PowerCrit, FrenzySpeed;
    internal int InvertResistance, PoisonSpeedPerRage, SiphonShield, SpendThreshold, RefundRage;
    internal int RuthlessCount, RuthlessStun, FullLifeBleed, SteadyDamage, FirstSpeed;
    internal int FirstDamage, SecondSpeed, SecondDamage, FrozenIgnite, ExtraFreezeIgnite;
    internal int ChargedBreak, AftershockChance, AftershockPerQuarter, ChannelDamage, ChannelCap;
    internal double ChannelStun = 1, ChannelAilment = 1;
    internal bool BreakElements, Devastate, BreakCold, CannotMaim, Inevitable;
    internal bool ReflectShock, ElementalManaLeech, NoFear, BurnFreeze;
    internal double LightThreshold = 1, HeavyThreshold = 1, CriticalBonusMore = 1, BlindBonusMore = 1, BlindCritMore = 1;
    internal bool ManaFlare, ManaBurst, BoneShrapnel, BloodNova, Thunder, AncestralDouble;
    internal int AncestralMs, AncestralUses, ManaEfficiency, StunFromPoise, EmpoweredAccuracy, EmpoweredDiscount;
    internal int CullBonus, PoiseDamage;
    internal bool Ballistics, Overload;
    internal List<(uint Key, int Value)>? SupportRecord;
    internal int StaticChance, RiftRadius, RiftThreshold, ChainMore, AvoidNearby;
    internal int PillarCount, PillarLimit, ExtraPillars, PillarsUsed;
    internal bool GroundingRod, Stormchain;
    internal int QuillHits, RageGainPercent, RageLossPerFive, RageSpeedPerFive, PoolLoss;
    internal int CritCap, ShatterMs, CommiserateMore, BifurcateRequired;
    internal bool Bifurcate, TransferAilment;
    internal bool CallSpirit, AlwaysSpirit;
    internal int SpiritMs, RequiredBlocks, ExtraCombo, SacrificeLife, RepeatKill;
    internal int Incision, PushRange, DazeBreakMs, StillMs, StillDamage;
    internal int StillMax, IncisionBonus, BleedMove, BleedSpeed, ParryBreak;
    internal int SpendParry, SelfDazeMs, DazeCryMs, EasyTarget, FreezeBlood;
    internal int ChunkChance, WindChunkChance, WindStacks, BladeGain, BladeMs;
    internal int BladeCap, SliceFrenzy, ActionEvasion, ActionArmour, Rally;
    internal int LifeRecoup, ManaRecoup, Barbs, DoubleBarbs, DeathRecoup;
    internal int EmpoweredVolatility, CriticalVolatility;
    internal bool WindWave, Push, DazeBreak, SpendDaze, NoDaze;
    internal bool NoParry, DazeSpellCrit, DazeFull, DazeCry, BoneSpire;
    internal bool KeepBlood, FrozenVortex, Pummel;
    internal double PushMore = 1;
    internal int BlazingFire, BlazingMs;
    internal int Stormfire, JoltsPerSecond, LightningTakenPerJolt;
    internal int GroundDuration, GroundGrowth, GroundGrowthLimit;
    internal double GroundSeconds(double seconds) => seconds * Math.Max(0, 1 + GroundDuration / 100d);
    internal double GroundRadius(double after) => 1 + Math.Clamp(GroundGrowth * after, 0, Math.Max(0, GroundGrowthLimit)) / 100d;
    internal double DetonationTime { get; set; } = 1;
    internal double FuseSeconds(int ms) => Math.Max(0, ms) * DetonationTime / 1000d;
    public int AdditionalProjectiles { get; set; }
    public int PierceChance { get; set; }
    public int Chains { get; set; }
    public bool Fork { get; set; }
    public int ProjectileSpeedIncrease { get; set; }
    public double ProjectileSpeedMore { get; set; } = 1;

    // Area.
    public int AreaIncrease { get; set; }
    public double AreaMore { get; set; } = 1;

    // Duration and cooldown.
    public int DurationIncrease { get; set; }
    public double DurationMore { get; set; } = 1;
    public int CooldownRecoveryIncrease { get; set; }
    public double CooldownRecoveryMore { get; set; } = 1;
    public int LimitAdded { get; set; }
    /// <summary>A cooldown the supports give the skill, in ms (Hourglass 10 s, Expanse 8 s); 0 none. Not enforced by the
    /// server yet: the skill's code checks it.</summary>
    public int AddedCooldownMs { get; set; }

    // Ailments: base chance added (percent), chance more, effect and duration increase / more, never.
    public Dictionary<AilmentPoe2, int> AilmentChance { get; } = [];
    public Dictionary<AilmentPoe2, double> AilmentChanceMore { get; } = [];
    public Dictionary<AilmentPoe2, int> AilmentEffectIncrease { get; } = [];
    public Dictionary<AilmentPoe2, double> AilmentEffectMore { get; } = [];
    public Dictionary<AilmentPoe2, int> AilmentDurationIncrease { get; } = [];
    public Dictionary<AilmentPoe2, double> AilmentDurationMore { get; } = [];
    public HashSet<AilmentPoe2> NeverInflicts { get; } = [];
    public int AdditionalPoisonStacks { get; set; }
    public bool ChaosCanFreeze { get; set; }
    public bool ChaosCanIgnite { get; set; }
    public bool ChaosCanShock { get; set; }
    public bool LightningCanElectrocute { get; set; }
    public double FreezeBuildupMore { get; set; } = 1;
    public int ChillOnFreezeRadius { get; set; }
    public int ShockNearbyChance { get; set; }
    public int ShockNearbyRadius { get; set; }
    public bool BleedChanceToPoison { get; set; }
    public bool PoisonChanceToBleed { get; set; }
    public double PoisonAgainstBleeding { get; set; } = 1;
    public double BleedAgainstPoison { get; set; } = 1;

    // Critical hits and accuracy.
    public double CriticalChanceMore { get; set; } = 1;
    public int CriticalChanceIncrease { get; set; }
    public bool CannotCrit { get; set; }
    public bool CannotMissFullLife { get; set; }
    internal bool LuckyWhenSurrounded { get; set; }
    internal bool FreeManaWhenSurrounded { get; set; }
    internal bool KeepLifeLeech { get; set; }
    internal int MoreWithCharge { get; set; }
    internal int CorpseRange { get; set; }
    internal int CorpseLimit { get; set; }
    internal int WitherPerThreshold { get; set; }
    internal int WitherDurationMs { get; set; }
    internal bool BlindFullLife { get; set; }
    internal bool CannotBlind { get; set; }
    internal int BlindEffect { get; set; }
    internal int ExposeOnIgniteMs { get; set; }
    internal int ExposeOnShockMs { get; set; }
    internal int ExposeOnFreezeMs { get; set; }
    internal int ExposeAllOnHitMs { get; set; }
    internal int ExposureEffect { get; set; }
    internal int SlowPotency { get; set; }
    internal double SlowMultiplier => Math.Max(0, 1 + SlowPotency / 100.0);
    internal double ArmourBreakMore { get; set; } = 1;
    internal bool CannotBreakArmour { get; set; }
    internal int ChaosBreak { get; set; }
    internal bool WitherRollOver { get; set; }
    internal int ChaosAfterCorpse { get; set; }
    internal int ChaosPerCorpse { get; set; }
    public double AccuracyMore { get; set; } = 1;
    /// <summary>The accuracy multiplier against monsters within two metres of the player (Overreach: 80 % less).</summary>
    public double CloseAccuracyMore { get; set; } = 1;

    // Culling, recovery and leech.
    /// <summary>Culling Strike: against rare and unique enemies only (Culling Strike I), or all (Murderous Intent's empowered).</summary>
    public bool CullsRareOrUnique { get; set; }
    public bool CullsAll { get; set; }
    public int LifeOnCullPercent { get; set; }
    public int ManaOnCullPercent { get; set; }
    /// <summary>Leech of the physical attack damage, in 1/10000 (Life Leech I: 1200, 12 %).</summary>
    public int LifeLeechPermyriad { get; set; }
    public int ManaLeechPermyriad { get; set; }

    // Minions.
    public double MinionDamageMore { get; set; } = 1;
    public double MinionDamageTakenMore { get; set; } = 1;
    public double MinionLifeMore { get; set; } = 1;
    public int MinionLevelAdded { get; set; }

    // Only the active persistent slot grants these values. Keep them out of the gem's own hit bonuses.
    internal readonly record struct Persistent(int LifePerMinute, int ManaRate, int Accuracy, int LifeFlasks, int LifeOnKill, int Mystic = 0, int Linger = 0, int Dire = 0, int Puppeteer = 0,
        int Thorns = 0, int MysticEffect = 0, int MinionWhileMissing = 0, int FreezeSelf = 0, int IgniteSelf = 0, int ShockSelf = 0,
        int Seraph = 0, int DeclarationMs = 0, int AtmosphereMs = 0);
    internal Persistent WhileActive { get; set; }
    internal int ReservedSpirit { get; set; }
    public int SkillLevelAdded { get; set; }
    internal int OtherSupports { get; init; }
    public int ElementalPenetration { get; set; }
    public bool IgnoreFireResistance { get; set; }
    public bool DoubleCooldownUses { get; set; }
    public int AdditionalUsesIfNotInstant { get; set; }
    public int LifeCostPercent { get; set; }
    public double LifeCostMore { get; set; } = 1;
    internal int PhysicalPerTwentyLife { get; set; }
    internal int RestoreLifePerCooldownSecond { get; set; }

    // Change only this use's modifier set. The weapon record cannot know a final life cost.
    internal void GainFromLifeCost(int scaledCost)
    {
        if (PhysicalPerTwentyLife <= 0 || scaledCost <= 0) return;
        int added = Math.Min(40, Payment(scaledCost).Life / 20 * PhysicalPerTwentyLife);
        if (added <= 0) return;
        (DamageType?, DamageType) key = (null, DamageType.Physical);
        Gain[key] = Gain.GetValueOrDefault(key) + added;
    }

    // Split the already scaled cost once. Round only the transferred share, never both pools separately.
    public (int Mana, int Life) Payment(int cost)
    {
        int transferred = (int)Math.Round(cost * (Math.Clamp(LifeCostPercent, 0, 100) / 100.0), MidpointRounding.AwayFromZero);
        int mana = cost - transferred;
        if (ManaEfficiency != 0) mana = (int)Math.Round(mana * 100d / Math.Max(1, 100 + ManaEfficiency), MidpointRounding.AwayFromZero);
        return (mana, (int)Math.Round(transferred * LifeCostMore, MidpointRounding.AwayFromZero));
    }

    /// <summary>The supports' stats the server does not apply (yet), by name, for the notes and the logs.</summary>
    public HashSet<string> Unapplied { get; } = [];

    /// <summary>Every stat of the applied supports, summed by name (supports.json), for the skills' own code to read a
    /// stat this class does not model (curse_effect_+%, the buffs a support grants ...).</summary>
    public Dictionary<string, int> Stats { get; } = [];

    /// <summary>A stat of the applied supports, summed (0 without it).</summary>
    public int Stat(string name) => Stats.GetValueOrDefault(name);

    /// <summary>Whether no support changed anything.</summary>
    public bool IsEmpty => Applied.Count == 0;

    /// <summary>A mana (or other) cost with the supports: base × the cost multipliers, rounded half away from zero.</summary>
    public int Cost(int baseCost) => (int)Math.Round(baseCost * CostMultiplier, MidpointRounding.AwayFromZero);

    /// <summary>The factor of the skill's action time (attack or cast): 1 / ((1 + increases) × more).</summary>
    public double ActionTimeMultiplier(bool attack) => attack
        ? 1 / (Math.Max(0.01, 1 + AttackSpeedIncrease / 100.0) * AttackSpeedMore)
        : 1 / (Math.Max(0.01, 1 + CastSpeedIncrease / 100.0) * CastSpeedMore);

    /// <summary>The factor of an area's radius: the area is a surface, so √((1 + increases) × more).</summary>
    public double RadiusMultiplier => Math.Sqrt(Math.Max(0, 1 + AreaIncrease / 100.0) * AreaMore);

    public double DurationMultiplier => Math.Max(0, 1 + DurationIncrease / 100.0) * DurationMore;

    /// <summary>The factor of a cooldown: 1 / ((1 + recovery increases) × more).</summary>
    public double CooldownMultiplier => 1 / (Math.Max(0.01, 1 + CooldownRecoveryIncrease / 100.0) * CooldownRecoveryMore);

    public double ProjectileSpeedMultiplier => Math.Max(0, 1 + ProjectileSpeedIncrease / 100.0) * ProjectileSpeedMore;

    /// <summary>An ailment's chance on a hit with the supports: (base + the added chance) × the chance more, in percent.</summary>
    public double AilmentChanceOf(AilmentPoe2 a, double basePercent = 0) =>
        NeverInflicts.Contains(a) ? 0 : (basePercent + AilmentChance.GetValueOrDefault(a)) * AilmentChanceMore.GetValueOrDefault(a, 1);

    public double AilmentEffectOf(AilmentPoe2 a) =>
        Math.Max(0, 1 + AilmentEffectIncrease.GetValueOrDefault(a) / 100.0) * AilmentEffectMore.GetValueOrDefault(a, 1);

    public double AilmentDurationOf(AilmentPoe2 a) =>
        Math.Max(0, 1 + AilmentDurationIncrease.GetValueOrDefault(a) / 100.0) * AilmentDurationMore.GetValueOrDefault(a, 1);

    /// <summary>Whether Culling Strike kills a monster of a rarity (0 normal, 1 magic, 2 rare, 3 unique) at this share of
    /// its life: PoE2's thresholds are 30 % normal, 20 % magic, 10 % rare, 5 % unique.</summary>
    public bool Culls(int rarity, double lifeFraction, int increase = 0)
    {
        if (!CullsAll && !(CullsRareOrUnique && rarity >= 2)) return false;
        double threshold = rarity switch { 0 => 0.30, 1 => 0.20, 2 => 0.10, _ => 0.05 };
        return lifeFraction > 0 && lifeFraction <= threshold * (1 + increase / 100d);
    }

    /// <summary>The scope of the supported skill, from its types (unknown: <see cref="HitScopePoe2.Any"/>, so only the
    /// supports' unscoped "more" apply).</summary>
    public HitScopePoe2 SkillScope =>
        (SkillTypes.Contains("Attack") ? HitScopePoe2.Attack : 0) | (SkillTypes.Contains("Spell") ? HitScopePoe2.Spell : 0)
        | (SkillTypes.Contains("Melee") ? HitScopePoe2.Melee : 0) | (SkillTypes.Contains("Projectile") ? HitScopePoe2.Projectile : 0)
        | (SkillTypes.Contains("Area") ? HitScopePoe2.Area : 0);

    /// <summary>The "more" factor for damage of a type, for a hit (or damage over time), with the conditions the hit
    /// meets (<see cref="SupportsPoe2.Conditions"/>).</summary>
    public double MoreFor(DamageType type, bool overTime = false, IReadOnlySet<string>? conditions = null)
    {
        var scope = SkillScope | (overTime ? HitScopePoe2.DamageOverTime : HitScopePoe2.Hit);
        double m = 1;
        foreach (var more in More)
        {
            if ((more.Types & DamageTypeSets.Flag(type)) == 0) continue;
            if ((more.Scope & scope) != more.Scope) continue;
            if (more.Condition is { } c && conditions?.Contains(c) != true) continue;
            m *= Math.Max(0, 1 + more.Percent / 100.0);
        }
        return m;
    }

    /// <summary>A hit's damage with the supports: conversion, then the gained damage (of the converted values), the
    /// types the supports remove, then each type's "more". <paramref name="conditions"/>: what the hit meets.</summary>
    public DamagePoe2 Apply(DamagePoe2 damage, bool overTime = false, IReadOnlySet<string>? conditions = null) =>
        ApplyObserved(damage, overTime, conditions, null);

    internal DamagePoe2 ApplyObserved(DamagePoe2 damage, bool overTime, IReadOnlySet<string>? conditions, Action<string, DamagePoe2>? observe)
    {
        // Fixed-size scratch storage. Read a complete phase before adding its outputs so that
        // conversions never feed another conversion, and gained damage never gains again.
        Span<double> parts = stackalloc double[5];
        foreach (var type in DamagePoe2.Types) parts[(int)type] = damage[type];
        Span<double> added = stackalloc double[5];
        if (Conversion.Count != 0)
        {
            added.Clear();
            foreach (var from in DamagePoe2.Types)
            {
                double total = 0;
                foreach (var pair in Conversion)
                    if (pair.Key.From == from) total += pair.Value;
                if (total <= 0) continue;
                double scale = total > 100 ? 100 / total : 1;
                foreach (var pair in Conversion)
                    if (pair.Key.From == from) added[(int)pair.Key.To] += parts[(int)from] * pair.Value * scale / 100;
                parts[(int)from] *= 1 - Math.Min(100, total) / 100;
            }
            foreach (var type in DamagePoe2.Types) parts[(int)type] += added[(int)type];
        }
        observe?.Invoke("converted", Snapshot(parts));
        bool burning = FireGainVsIgnite != 0 && conditions?.Contains(SupportsPoe2.Conditions.TargetIgnited) == true;
        if (Gain.Count != 0 || burning)
        {
            added.Clear();
            double all = Snapshot(parts).Total;
            if (burning) added[(int)(GainAsCold ? DamageType.Cold : DamageType.Fire)] += all * FireGainVsIgnite / 100;
            foreach (var ((from, to), percent) in Gain)
                added[(int)(GainAsCold ? DamageType.Cold : to)] += (from is { } f ? parts[(int)f] : all) * percent / 100;
            foreach (var type in DamagePoe2.Types) parts[(int)type] += added[(int)type];
        }
        observe?.Invoke("gained", Snapshot(parts));
        foreach (var type in DamagePoe2.Types)
        {
            if ((NoDamage & DamageTypeSets.Flag(type)) != 0) parts[(int)type] = 0;
            else if (parts[(int)type] != 0 && More.Count != 0) parts[(int)type] *= MoreFor(type, overTime, conditions);
        }
        var result = Snapshot(parts);
        observe?.Invoke("final", result);
        return result;
    }

    private static DamagePoe2 Snapshot(ReadOnlySpan<double> parts) =>
        new(parts[(int)DamageType.Physical], parts[(int)DamageType.Fire], parts[(int)DamageType.Cold],
            parts[(int)DamageType.Lightning], parts[(int)DamageType.Chaos]);

    /// <summary>The damage factor of a skill whose damage is all of one type (a weapon's physical attack, a lightning
    /// spell): <see cref="Apply"/> of 1.</summary>
    public double DamageMultiplier(DamageType type, bool overTime = false, IReadOnlySet<string>? conditions = null) =>
        Apply(DamagePoe2.Of(type, 1), overTime, conditions).Total;
}

/// <summary>
/// PoE2's support gems on the server (PORTING-POE2.md, wave 46 follow-up): which skill a support can support (GrantedEffects
/// AllowedActiveSkillTypes / ExcludedActiveSkillTypes over the skill's ActiveSkillTypes and the other supports'
/// AddedActiveSkillTypes, as Path of Building evaluates them: postfix, a type pushes whether the skill has it, AND / OR /
/// NOT combine, any true left on the stack passes; the minion types count too unless IgnoreMinionTypes), and the
/// combined <see cref="SkillModifiers"/> of a gem's supports from their stats.
/// </summary>
public static class SupportsPoe2
{
    /// <summary>The hit conditions the server knows, as the conditional "more" stats name them.</summary>
    public static class Conditions
    {
        public const string TargetLowLife = "target_low_life", TargetFullLife = "target_full_life", UserLowLife = "user_low_life";
        public const string TargetFrozen = "target_frozen", TargetBleeding = "target_bleeding", TargetPoisoned = "target_poisoned";
        public const string TargetBlinded = "target_blinded", TargetIgnited = "target_ignited", PiercedEnemy = "pierced_enemy";
        public const string ForkedProjectile = "forked_projectile", ChainedHit = "chained_hit";
    }

    /// <summary>A postfix type expression over the skill's types (and its minions' types when given).</summary>
    public static bool Matches(IReadOnlyList<string> expression, IReadOnlySet<string> types, IReadOnlySet<string>? minionTypes = null)
    {
        var stack = new List<bool>();
        foreach (string t in expression)
        {
            switch (t)
            {
                case "OR" when stack.Count >= 2: { bool b = stack[^1]; stack.RemoveAt(stack.Count - 1); stack[^1] = stack[^1] || b; break; }
                case "AND" when stack.Count >= 2: { bool b = stack[^1]; stack.RemoveAt(stack.Count - 1); stack[^1] = stack[^1] && b; break; }
                case "NOT" when stack.Count >= 1: stack[^1] = !stack[^1]; break;
                case "OR" or "AND" or "NOT": break;
                default: stack.Add(types.Contains(t) || minionTypes?.Contains(t) == true); break;
            }
        }
        return stack.Any(b => b);
    }

    /// <summary>Whether a support can support a skill of these types: the allowed expression passes (an empty one always
    /// does) and the excluded one does not (an empty one never excludes).</summary>
    public static bool CanSupport(Poe2Supports.Support support, IReadOnlySet<string> types, IReadOnlySet<string>? minionTypes)
    {
        var all = support.Added.Count == 0 ? types : new HashSet<string>([.. types, .. support.Added]);
        if (support.Excluded.Count > 0 && Matches(support.Excluded, all)) return false;
        return support.Allowed.Count == 0 || Matches(support.Allowed, all, support.IgnoreMinionTypes ? null : minionTypes);
    }

    /// <summary>The supports of a skill gem that apply to it, in socket order: each one the skill (with the added types of
    /// the supports applied so far, repeated until no more join) can take, checked again against the final types. With
    /// no data for the skill or a support (an older supports.json, tests), that support is taken.</summary>
    public static IReadOnlyList<(Poe2Gems.Gem Gem, int Level)> Compatible(Poe2Gems.Gem skill, IEnumerable<(Poe2Gems.Gem Gem, int Level)> supports)
        => Resolve(skill, supports).Accepted;

    static (List<(Poe2Gems.Gem Gem, int Level)> Accepted, List<(Poe2Gems.Gem Gem, int Level)> Refused, HashSet<string> Types)
        Resolve(Poe2Gems.Gem skill, IEnumerable<(Poe2Gems.Gem Gem, int Level)> supports)
    {
        var list = supports.ToList();
        // The skill's types: supports.json's, else gems.json's effect types (K0's gems.py; no minion types there).
        var types = new HashSet<string>(skill.SkillData?.Types ?? skill.Effect.Types ?? []);
        var minions = new HashSet<string>(skill.SkillData?.MinionTypes ?? []);
        if (skill.SkillData is { CannotBeSupported: true }) return ([], list, types);
        if (skill.SkillData is null && skill.Effect.Types is not { Count: > 0 }) return (list, [], types);
        var accepted = new HashSet<int>();
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (accepted.Contains(i)) continue;
                if (list[i].Gem.SupportData is { } data && !CanSupport(data, types, minions)) continue;
                accepted.Add(i);
                types.UnionWith(list[i].Gem.SupportData?.Added ?? []);
                changed = true;
            }
        }
        var final = accepted.Where(i => list[i].Gem.SupportData is not { } d || CanSupport(d, types, minions)).ToHashSet();
        return ([.. list.Where((_, i) => final.Contains(i))], [.. list.Where((_, i) => !final.Contains(i))], types);
    }

    /// <summary>The combined modifiers of the supports socketed in a skill gem: the incompatible ones refused (<see
    /// cref="Compatible"/>), each other one's level stats (supports.json) or, without them, its gems.json values.</summary>
    public static SkillModifiers Modifiers(Poe2Gems.Gem skill, IEnumerable<(Poe2Gems.Gem Gem, int Level)>? supports)
    {
        var (accepted, refused, types) = Resolve(skill, supports ?? []);
        var m = new SkillModifiers { OtherSupports = Math.Max(0, accepted.Count - 1) };
        m.SkillTypes.UnionWith(types);
        m.Refused.AddRange(refused.Select(r => r.Gem.Row));
        foreach (var (gem, level) in accepted)
        {
            if (gem.SupportData?.At(level) is { } data)
            {
                m.CostMultiplier *= data.CostMultiplier / 100.0;
                foreach (var (stat, value) in data.Stats)
                {
                    m.Stats[stat] = m.Stats.GetValueOrDefault(stat) + value;
                    if (stat is PinArt or TerrainArt or OverloadRange or MobilityPenalty or DeliberationPenalty) continue;
                    // The bifurcation support has a minimum but grants no Combo Finisher damage.
                    if (stat == "support_combo_finisher_required_number_of_combo_stacks"
                        && data.Stats.GetValueOrDefault("attacks_roll_crits_twice") > 0)
                    {
                        m.BifurcateRequired = Math.Max(m.BifurcateRequired, value);
                        m.ComboCap = Math.Max(m.ComboCap, value);
                        continue;
                    }
                    ApplyStat(m, stat, value);
                }
            }
            else if (gem.At(level)?.Combat?.Support is { } legacy) ApplyLegacy(m, legacy);
            else continue;
            m.ReservedSpirit += Math.Max(0, gem.At(level)?.Combat?.Reservation ?? 0);
            m.Applied.Add(gem.Row);
        }
        if (m.Ballistics && m.ProjectileSpeedIncrease != 0)
            m.More.Add(new(m.ProjectileSpeedIncrease, Scope: HitScopePoe2.Projectile));
        if (m.Applied.Count > 0) ResolveRecordStats(m, skill.RecordKeys);
        if (m.LivingLimit > 0 && m.Applied.Contains(4917)) m.LivingLimit = 8;
        return m;
    }

    private const string PinArt = "support_pin_spell_pinned_art_variation";
    private const string TerrainArt = "terrain_arrow_attachment_chance_reduction_+%";
    private const string OverloadRange = "active_skill_show_overload_range";
    private const string MobilityPenalty = "support_mobility_movement_speed_penalty_+%_final_while_performing_action";
    private const string DeliberationPenalty = "support_deliberation_movement_speed_penalty_+%_final_while_performing_action";

    // Resolve presentation after all modifiers. Missing build keys stay in diagnostics.
    private static void ResolveRecordStats(SkillModifiers m, IReadOnlyDictionary<string, int>? keys)
    {
        bool Emit(string output, int value)
        {
            int key = keys?.GetValueOrDefault(output) ?? 0;
            if (key is <= 0 or > ushort.MaxValue) return false;
            if (value != 0) (m.SupportRecord ??= []).Add(((uint)key, value));
            return true;
        }

        if (m.Stats.TryGetValue(PinArt, out int pin) && (!m.PhysicalPins || !Emit("virtual_pinned_art_variation", pin)))
            m.Unapplied.Add(PinArt);
        if (m.Stats.TryGetValue(TerrainArt, out int terrain) && !Emit(TerrainArt, terrain))
            m.Unapplied.Add(TerrainArt);
        if (m.Stats.TryGetValue(OverloadRange, out int marked) && (!m.Overload || !Emit(OverloadRange, marked)))
            m.Unapplied.Add(OverloadRange);
        if (!m.Stats.ContainsKey(MobilityPenalty) && !m.Stats.ContainsKey(DeliberationPenalty)) return;
        int combined = (int)Math.Round((100 + m.Stat(MobilityPenalty)) * (100 + m.Stat(DeliberationPenalty)) / 100d - 100,
            MidpointRounding.AwayFromZero);
        if (Emit("virtual_movement_speed_penalty_+%_final_while_performing_action", combined)) return;
        if (m.Stats.ContainsKey(MobilityPenalty)) m.Unapplied.Add(MobilityPenalty);
        if (m.Stats.ContainsKey(DeliberationPenalty)) m.Unapplied.Add(DeliberationPenalty);
    }

    /// <summary>The modifiers of gems.json's support values alone (no supports.json, no compatibility).</summary>
    public static SkillModifiers Modifiers(IEnumerable<Poe2Gems.Support> supports)
    {
        var m = new SkillModifiers();
        foreach (var s in supports) { ApplyLegacy(m, s); m.Applied.Add(0); }
        return m;
    }

    static void ApplyLegacy(SkillModifiers m, Poe2Gems.Support s)
    {
        m.CostMultiplier *= s.CostMultiplier / 100.0 * (100 + s.CostFinal) / 100.0;
        if (s.MoreDamage != 0) m.More.Add(new(s.MoreDamage));
        m.AreaIncrease += s.AreaIncrease;
    }

    static readonly (string Token, DamageTypeSet Types)[] TypeTokens =
    [
        ("non_chaos", DamageTypeSet.Physical | DamageTypeSet.Elemental),
        ("cold_and_lightning", DamageTypeSet.Cold | DamageTypeSet.Lightning), ("fire_and_lightning", DamageTypeSet.Fire | DamageTypeSet.Lightning),
        ("cold_and_fire", DamageTypeSet.Cold | DamageTypeSet.Fire), ("elemental", DamageTypeSet.Elemental),
        ("physical", DamageTypeSet.Physical), ("fire", DamageTypeSet.Fire), ("cold", DamageTypeSet.Cold),
        ("lightning", DamageTypeSet.Lightning), ("chaos", DamageTypeSet.Chaos),
    ];

    static readonly (string Token, string Condition)[] ConditionTokens =
    [
        ("vs_enemies_on_low_life", Conditions.TargetLowLife), ("while_on_low_life", Conditions.UserLowLife),
        ("against_full_life", Conditions.TargetFullLife), ("vs_enemies_on_full_life", Conditions.TargetFullLife),
        ("vs_frozen", Conditions.TargetFrozen), ("vs_bleeding", Conditions.TargetBleeding), ("vs_poisoned", Conditions.TargetPoisoned),
        ("vs_blinded", Conditions.TargetBlinded), ("vs_ignited", Conditions.TargetIgnited), ("if_pierced_enemy", Conditions.PiercedEnemy),
        ("forked_projectile", Conditions.ForkedProjectile), ("after_chaining", Conditions.ChainedHit),
    ];

    // Words that make a "damage_+%_final" stat conditional (the server applies it only when the hit says so).
    static readonly string[] ConditionalWords =
    [
        "_vs_", "_while_", "_if_", "_per_", "_from_", "_when_", "_with_", "_against_", "consume", "randomise", "repeat_use",
        "_each_", "recently", "detonation", "fuse", "perfect_timing", "combo", "enraged", "channelling", "offering",
        "command", "aftershock", "fissure", "hazard", "totem", "grenade", "shotgun", "spectral", "heralds", "echoing_cry",
        "momnetum", "momentum", "no_fear", "deliberation", "mobility", "minion_pact",
    ];

    static readonly Dictionary<string, AilmentPoe2> AilmentWords = new()
    {
        ["ignite"] = AilmentPoe2.Ignite, ["ignition"] = AilmentPoe2.Ignite, ["shock"] = AilmentPoe2.Shock, ["conduction"] = AilmentPoe2.Shock,
        ["freeze"] = AilmentPoe2.Freeze, ["chill"] = AilmentPoe2.Chill, ["bleed"] = AilmentPoe2.Bleed, ["poison"] = AilmentPoe2.Poison,
        ["electrocute"] = AilmentPoe2.Electrocute,
    };

    static AilmentPoe2? AilmentIn(string name)
    {
        foreach (var (word, a) in AilmentWords) if (name.Contains(word)) return a;
        return null;
    }

    static DamageType? TypeNamed(string s) => s switch
    {
        "physical" => DamageType.Physical, "fire" => DamageType.Fire, "cold" => DamageType.Cold,
        "lightning" => DamageType.Lightning, "chaos" => DamageType.Chaos, _ => null,
    };

    /// <summary>One support stat into the modifiers; the ones not known go to <see cref="SkillModifiers.Unapplied"/>.</summary>
    public static void ApplyStat(SkillModifiers m, string stat, int value)
    {
        double more = 1 + value / 100.0;
        switch (stat)
        {
            case "base_skill_gain_es_cost_%_of_mana_cost": m.AdditionalShieldCost += value; return;
            case "all_damage_gained_as_cold_instead": m.GainAsCold |= value != 0; return;
            case "support_demolisher_physical_damage_taken_+%_on_fully_armour_breaking_up_to_20%": m.BreakVulnerability += value; return;
            case "fully_broken_armour_and_sundered_armour_you_inflict_also_applies_to_cold_and_lightning_damage": m.BreakElements |= value != 0; return;
            case "support_break_%_armour_on_freeze_or_electrocute": m.BreakOnDisable += value; return;
            case "fully_break_enemies_armour_on_heavy_stun": m.Devastate |= value != 0; return;
            case "fully_broken_armour_and_sundered_armour_you_inflict_also_applies_to_cold_damage": m.BreakCold |= value != 0; return;
            case "freeze_applies_%_physical_damage_taken_as_armour_break": m.FreezeBreak += value; return;
            case "cannot_inflict_maim": m.CannotMaim |= value != 0; return;
            case "consume_maim_on_hit_to_break_%_armour": m.ConsumeMaim += value; return;
            case "skill_consume_frenzy_charge_to_armour_break_for_%_of_physical_damage": m.FrenzyBreak += value; return;
            case "support_unbreakable_light_stun_threshold_+%_final_while_performing_action": m.LightThreshold *= more; return;
            case "support_stability_heavy_stun_threshold_+%_final_while_performing_action": m.HeavyThreshold *= more; return;
            case "support_no_energy_shield_recharge_delay_for_duration_ms_on_stunned": m.BarrierMs += value; return;
            case "support_pinpoint_critical_strike_multiplier_+%_final": m.CriticalBonusMore *= more; return;
            case "critical_strike_chance_+%_vs_immobilised_enemies": m.ImmobilisedCrit += value; return;
            case "support_unseen_critical_damage_multiplier_+%_final_vs_blinded_enemies": m.BlindBonusMore *= more; return;
            case "support_unseen_critical_strike_chance_+%_final_vs_blinded_enemies": m.BlindCritMore *= more; return;
            case "critical_strike_chance_+%_per_5_rage": m.RageCrit += value; return;
            case "lose_%_of_maximum_rage_on_dealing_critical_strike": m.RageLoss += value; return;
            case "supported_by_inevitable_criticals": m.Inevitable |= value != 0; return;
            case "support_inevitable_criticals_critical_strike_chance_+%_per_second": m.CritPerSecond += value; return;
            case "support_inevitable_criticals_critical_strike_chance_+%_cap": m.CritLimit += value; return;
            case "support_inevitable_criticals_critical_strike_multiplier_+%_final_per_second": m.BonusPerSecond += value; return;
            case "support_inevitable_criticals_critical_strike_multiplier_+%_final_cap": m.BonusLimit += value; return;
            case "skill_cannot_generate_power_charges": return; // ChargeSources.CannotGenerate reads the original stat bag.
            case "skill_consume_power_charge_to_gain_critical_strike_chance_+%_final": m.PowerCrit += value; return;
            case "support_crit_cooldown_crit_chance_+%_final": m.CriticalChanceMore *= more; return;
            case "skill_cannot_generate_frenzy_charges": return; // ChargeSources.CannotGenerate reads the original stat bag.
            case "skill_consume_frenzy_charge_to_gain_skill_speed_+%_final": m.FrenzySpeed += value; return;
            case "empowered_skills_treat_enemy_resistances_as_negated_on_elemental_damage_hit_%_chance": m.InvertResistance += value; return;
            case "faster_poison_%_per_current_rage": m.PoisonSpeedPerRage += value; return;
            case "shocks_reflected_to_self": m.ReflectShock |= value != 0; return;
            case "support_recover_%_maximum_energy_shield_killing_shocked_enemies": m.SiphonShield += value; return;
            case "mana_leech_from_elemental_instead": m.ElementalManaLeech |= value != 0; return;
            case "support_relentless_rage_spending_X_rage_grants_rage_on_next_skill_use": m.SpendThreshold += value; return;
            case "support_relentless_rage_gain_X_rage_on_skill_use_if_enough_was_spent": m.RefundRage += value; return;
            case "support_ruthless_big_hit_max_count": m.RuthlessCount += value; return;
            case "support_ruthless_big_hit_stun_damage_+%_final": m.RuthlessStun += value; return;
            case "bleed_chance_+%_vs_full_life_enemy": m.FullLifeBleed += value; return;
            case "skill_using_no_fear": m.NoFear |= value != 0; return;
            case "support_no_fear_damage_+%_final_per_second_up_to_30%": m.SteadyDamage += value; return;
            case "support_rigwald_attack_speed_+%_in_weapon_set_one": m.FirstSpeed += value; return;
            case "support_rigwald_damage_+%_final_in_weapon_set_one": m.FirstDamage += value; return;
            case "support_rigwald_attack_speed_+%_in_weapon_set_two": m.SecondSpeed += value; return;
            case "support_rigwald_damage_+%_final_in_weapon_set_two": m.SecondDamage += value; return;
            case "consume_all_freeze_on_ignite": m.BurnFreeze |= value != 0; return;
            case "ignite_effect_+%_final_against_frozen_enemies": m.FrozenIgnite += value; return;
            case "support_frostfire_ignite_effect_+%_final_per_freeze_consumption": m.ExtraFreezeIgnite += value; return;
            case "slam_aftershock_chance_%": m.AftershockChance += value; return;
            case "chance_to_aftershock_+%_per_250_ms_attack_time": m.AftershockPerQuarter += value; return;
            case "support_chanelling_damage_+%_final_per_second_channelling": m.ChannelDamage += value; return;
            case "support_channelling_damage_cap": m.ChannelCap += value; return;
            case "support_steadfast_stun_threshold_+%_final_while_channelling": m.ChannelStun *= more; return;
            case "support_steadfast_ailment_threshold_+%_final_while_channelling": m.ChannelAilment *= more; return;
            case "trigger_bone_shrapnel_explosion_on_killing_pinned_enemy": m.BoneShrapnel |= value != 0; return;
            case "support_electrocute_lineage_triggers_explosion": m.Thunder |= value != 0; return;
            case "support_trigger_mana_flare_on_crit": m.ManaFlare |= value != 0; return;
            case "support_trigger_mana_flare_on_cast_if_on_full_mana_and_mana_cost": m.ManaBurst |= value != 0; return;
            case "support_trigger_blood_nova_on_attack_hit": m.BloodNova |= value != 0; return;
            case "support_hit_damage_stun_multiplier_+%_final_from_current_poise": m.StunFromPoise += value; return;
            case "support_ancestral_slam_big_hit_max_count": m.AncestralUses += value; return;
            case "ancestral_slam_interval_duration": m.AncestralMs = Math.Max(m.AncestralMs, value); return;
            case "double_ancestral_boost_effect": m.AncestralDouble |= value != 0; return;
            case "base_mana_cost_efficiency_+%": m.ManaEfficiency += value; return;
            case "support_discount_skill_cost_+%_final_if_empowered": m.EmpoweredDiscount += value; return;
            case "support_discount_accuracy_rating_+%_final_if_empowered": m.EmpoweredAccuracy += value; return;
            case "support_culling_strike_threshold_+%_on_cull_for_seconds_from_code": m.CullBonus += value; return;
            case "support_max_attack_damage_+%_final_if_current_poise_is_nonzero": m.PoiseDamage += value; return;
            case "projectile_speed_additive_modifiers_also_apply_to_projectile_damage": m.Ballistics |= value != 0; return;
            case "active_skill_can_overload": m.Overload |= value != 0; return;
            case "grounding_shocks_chance_%_to_create_orb_on_shocking_enemy": m.StaticChance += value; return;
            case "grounding_rod_create_rod_on_electrocuting_enemy": m.GroundingRod |= value != 0; return;
            case "try_consuming_shock_or_electrocute_to_trigger_shocking_rift_in_radius_on_hit": m.RiftRadius = value; return;
            case "consume_shock_or_electrocute_of_X_enemies_to_trigger_shocking_rift": m.RiftThreshold = value; return;
            case "support_dominus_grasp_chain_count_+%_final": m.ChainMore += value; return;
            case "always_chain_from_shocked_enemies": m.Stormchain |= value != 0; return;
            case "enemies_within_x_units_avoid_your_projectiles": m.AvoidNearby = value; return;
            case "flame_pillar_support_maximum_pillars_per_skill_use": m.PillarLimit = value; return;
            case "pillar_of_flame_consume_ignite_to_create_X_pillars": m.PillarCount = value; return;
            case "pillar_of_flame_X_additional_pillars_on_consuming_aggravated_ignite": m.ExtraPillars = value; return;
            case "trigger_spiked_gauntlets_for_X_hits_after_thorns_trigger": m.QuillHits = value; return;
            case "support_medveds_felling_gain_x%_of_maximum_rage_on_melee_hit": m.RageGainPercent += value; return;
            case "support_medveds_felling_lose_x%_of_life_per_5_rage_on_skill_use": m.RageLossPerFive += value; return;
            case "support_medveds_felling_attack_speed_+%_per_5_rage": m.RageSpeedPerFive += value; return;
            case "lose_%_of_life_es_and_mana_when_skill_is_used": m.PoolLoss += value; return;
            case "attacks_roll_crits_twice": m.Bifurcate |= value != 0; return;
            case "maximum_critical_strike_chance_is_%_from_support_garukhans_resolve": m.CritCap = value; return;
            case "supported_skill_grants_shatter_fang_to_you_and_allies_in_presence_for_base_X_ms_on_freeze": m.ShatterMs = value; return;
            case "remove_ailment_when_applying_relevant_ailment": m.TransferAilment |= value != 0; return;
            case "support_ailment_effect_+%_final_while_afflicted_by_relevant_ailment": m.CommiserateMore = value; return;
            case "support_seraphs_heart_enemy_hits_%_chance_to_treat_all_resistances_as_90%": m.WhileActive = m.WhileActive with { Seraph = m.WhileActive.Seraph + value }; return;
            case "support_mothers_declaration_intimidate_enemies_when_they_enter_your_presence_base_duration_ms": m.WhileActive = m.WhileActive with { DeclarationMs = value }; return;
            case "support_atmospheric_mana_spells_usable_without_mana_cost_for_X_ms_on_reaching_low_mana": m.WhileActive = m.WhileActive with { AtmosphereMs = value }; return;
            case "strikes_are_ancestrally_boosted": m.AlwaysSpirit |= value != 0; return;
            case "ancestral_aid_required_count_of_recent_blocks": m.RequiredBlocks = value; return;
            case "support_ancestral_call_strike_is_ancestral_boosted": m.CallSpirit |= value != 0; return;
            case "ancestral_call_spirit_strike_interval_ms": m.SpiritMs = value; return;
            case "additional_combo_gain_chance_%": m.ExtraCombo += value; return;
            case "sacrifice_%_life_on_skill_use": m.SacrificeLife += value; return;
            case "on_kill_effect_occur_twice_chance_%_vs_bleeding_enemies": m.RepeatKill += value; return;
            case "support_knockback_wave_on_stunned": m.WindWave |= value != 0; return;
            case "apply_X_incision_on_hit": m.Incision += value; return;
            case "global_knockback": m.Push |= value != 0; return;
            case "generic_knockback_distance_limit": m.PushRange += value; return;
            case "support_arms_length_knockback_distance_+%_final": m.PushMore *= more; return;
            case "support_apply_daze_on_armour_break": m.DazeBreak |= value != 0; return;
            case "support_daze_break_duration_ms": m.DazeBreakMs += value; return;
            case "consume_enemy_daze_to_always_hit": m.SpendDaze |= value != 0; return;
            case "cannot_daze": m.NoDaze |= value != 0; return;
            case "skill_cannot_be_used_unless_stationary_for_X_ms": m.StillMs += value; return;
            case "support_unmoving_damage_+%_final_per_250_ms_stationary": m.StillDamage += value; return;
            case "support_unmoving_damage_multiplier_cap": m.StillMax += value; return;
            case "support_incision_bleeding_effect_+%_final_per_incision_consumed_recently_up_to_30%": m.IncisionBonus += value; return;
            case "bleeding_monsters_movement_velocity_+%": m.BleedMove += value; return;
            case "bleeding_monsters_attack_speed_+%": m.BleedSpeed += value; return;
            case "armour_break_physical_damage_%_dealt_as_armour_break_vs_parried_enemies": m.ParryBreak += value; return;
            case "base_cannot_apply_parried": m.NoParry |= value != 0; return;
            case "consume_parry_debuff_on_hit_to_gain_X_frenzy_charges": m.SpendParry += value; return;
            case "support_overextend_critical_strike_multiplier_+%_final": m.CriticalBonusMore *= more; return;
            case "daze_self_on_critical_hit_for_X_ms": m.SelfDazeMs += value; return;
            case "spell_daze_on_critical_hit_dealing_physical_damage": m.DazeSpellCrit |= value != 0; return;
            case "daze_on_hit_vs_enemies_at_full_life": m.DazeFull |= value != 0; return;
            case "support_apply_daze_on_warcry": m.DazeCry |= value != 0; return;
            case "support_dazed_cry_duration_ms": m.DazeCryMs += value; return;
            case "apply_attack_projectile_weakness_%_on_knockback": m.EasyTarget += value; return;
            case "support_bone_spire_trigger_on_hit": m.BoneSpire |= value != 0; return;
            case "hits_cannot_consume_corrupted_blood": m.KeepBlood |= value != 0; return;
            case "consume_freeze_on_hit_to_inflict_corrupted_blood_%_damage_dealt": m.FreezeBlood += value; return;
            case "trigger_frozen_vortex_on_shattering_enemy": m.FrozenVortex |= value != 0; return;
            case "support_trigger_pummel_on_heavy_stun": m.Pummel |= value != 0; return;
            case "support_%_chance_trigger_flesh_chunks_on_slice": m.ChunkChance += value; return;
            case "support_%_chance_trigger_flesh_chunks_on_windblade_stack_hit": m.WindChunkChance += value; return;
            case "apply_x_wind_blade_stacks_on_hit": m.WindStacks += value; return;
            case "sharpened_blades_gain_%_of_damage_as_physical_on_slicing": m.BladeGain += value; return;
            case "sharpened_blades_duration_ms": m.BladeMs += value; return;
            case "sharpened_blades_max_stacks": m.BladeCap += value; return;
            case "support_gain_X_frenzy_charges_on_dismembering_killing_blow": m.SliceFrenzy += value; return;
            case "evasion_+%_while_performing_action_per_250_ms_attack_time": m.ActionEvasion += value; return;
            case "armour_+%_while_performing_action_per_250_ms_attack_time": m.ActionArmour += value; return;
            case "skill_cannot_generate_endurance_charges": return; // ChargeSources reads this restriction from Stats.
            case "consume_endurance_charges_on_use_to_recover_%_maximum_life_per_charge": m.Rally += value; return;
            case "damage_taken_%_recouped_as_life_while_performing_attack_per_250_ms_attack_time": m.LifeRecoup += value; return;
            case "damage_taken_%_recouped_as_mana_while_performing_spell_per_250_ms_cast_time": m.ManaRecoup += value; return;
            case "support_thorns_spirit_cost_thorns_damage_+%": m.WhileActive = m.WhileActive with { Thorns = m.WhileActive.Thorns + value }; return;
            case "skill_mysticism_effect_+%": m.WhileActive = m.WhileActive with { MysticEffect = m.WhileActive.MysticEffect + value }; return;
            case "support_minion_damage_spirit_cost_minion_damage_+%_while_missing_mana": m.WhileActive = m.WhileActive with { MinionWhileMissing = m.WhileActive.MinionWhileMissing + value }; return;
            case "support_freeze_protection_spirit_cost_freeze_duration_on_self_+%_final": m.WhileActive = m.WhileActive with { FreezeSelf = m.WhileActive.FreezeSelf + value }; return;
            case "support_ignite_protection_spirit_cost_ignite_duration_on_self_+%_final": m.WhileActive = m.WhileActive with { IgniteSelf = m.WhileActive.IgniteSelf + value }; return;
            case "support_shock_protection_spirit_cost_shock_duration_on_self_+%_final": m.WhileActive = m.WhileActive with { ShockSelf = m.WhileActive.ShockSelf + value }; return;
            case "deal_thorns_damage_on_hit_for_X_hits_after_thorns_trigger": m.Barbs += value; return;
            case "deal_thorns_damage_twice_on_hit_for_X_hits_after_thorns_trigger": m.DoubleBarbs += value; return;
            case "recoup_mana_%_on_minion_death": m.DeathRecoup += value; return;
            case "gain_X_volatility_on_empowered_skill_use": m.EmpoweredVolatility += value; return;
            case "instability_on_critical_%_chance": m.CriticalVolatility += value; return;
            case "skill_maximum_number_of_combo_stacks": m.ComboCap = Math.Max(m.ComboCap, value); return;
            case "support_culmination_damage_+%_final_per_combo_stack": m.ComboDamagePerStack += value; return;
            case "area_of_effect_+%_per_combo_stack": m.ComboAreaPerStack += value; return;
            case "support_blazing_crits_base_duration_ms": m.BlazingMs = Math.Max(m.BlazingMs, value); return;
            case "support_blazing_crits_gain_%_fire_damage_with_attacks_on_critical_hit": m.BlazingFire += value; return;
            case "support_cast_speed_+%_per_num_unique_spells_cast_in_last_8_seconds": m.CastSpeedPerRecentSpell += value; return;
            case "skill_unusable_until_moved_X_distance": m.MoveBeforeReuse = Math.Max(m.MoveBeforeReuse, value); return;
            case "ground_effect_duration_+%": m.GroundDuration += value; return;
            case "support_ground_effect_radius_+%_final_per_second": m.GroundGrowth += value; return;
            case "support_ground_effect_radius_+%_final_per_second_max": m.GroundGrowthLimit += value; return;
            case "support_short_fuse_damage_+%_final": m.More.Add(new(value)); return;
            case "support_fast_forward_detonation_time_+%_final": m.DetonationTime *= Math.Max(0, more); return;
            case "crossbow_attack_%_chance_to_not_consume_ammo": m.ConserveAmmo += value; return;
            case "support_ammo_conservation_crossbow_reload_speed_+%_final": m.ReloadSpeed *= Math.Max(0, more); return;
            case "support_double_barrel_number_of_crossbow_bolts_+": m.ExtraBolts += value; return;
            case "support_double_barrel_crossbow_reload_speed_-%_final": m.ReloadSpeed *= 1 - value / 100.0; return;
            case "support_auto_shotgun_reload_speed_+%_final": m.ReloadSpeed *= more; return;
            case "support_auto_shotgun_attack_speed_+%_final": m.AttackSpeedMore *= more; return;
            case "summon_totem_cast_speed_+%": m.CastSpeedIncrease += value; return;
            case "support_totem_life_+%_final": m.TotemLife *= more; return;
            case "totem_duration_+%": m.DurationIncrease += value; return;
            case "totem_skill_skill_speed_+%_per_second_of_totem_current_lifetime_up_to_cap": m.TotemSpeedPerSecond += value; return;
            case "totem_skill_skill_speed_+%_from_totem_current_lifetime_cap": m.TotemSpeedCap += value; return;
            case "consume_%_of_maximum_life_flask_charges_on_skill_use": m.LifeFlaskPercent += value; return;
            case "consume_%_of_maximum_mana_flask_charges_on_skill_use": m.ManaFlaskPercent += value; return;
            case "support_concoct_bleed_effect_+%_final_per_life_flask_charge_consumed": m.BleedPerCharge += value; return;
            case "gain_%_damage_as_lighting_per_mana_flask_charge_consumed": m.LightningPerCharge += value; return;
            case "support_minion_pact_user_life_%_removed_from_nearby_minion": m.PactPercent += value; return;
            case "support_minion_pact_damage_+%_final": m.PactDamage += value; return;
            // KillRewards looks up these two keys in the killing skill's stat bag.
            case "gain_X_flask_and_charm_charges_on_kill":
            case "gain_X_flask_and_charm_charges_after_4_seconds_after_on_kill": return;
            case "support_pin_physical_damage_can_pin": m.PhysicalPins |= value != 0; return;
            case "support_pin_buildup_pin_instead_of_stun": if (value != 0) m.HitStunMore = 0; return;
            case "cannot_pin": m.CannotPin |= value != 0; return;
            case "support_pin_pin_buildup_+%_final": m.PinBuildup *= more; return;
            case "support_pin_pin_duration_+%_final":
            case "support_pinned_pin_duration_+%_final": m.PinDuration *= more; return;
            case "pinned_enemies_take_X_armour_break_when_hit": m.PinBreak += value; return;
            case "pinned_enemies_have_physical_damage_taken_+%": m.PinPhysicalTaken += value; return;
            case "pinned_enemies_have_enemy_critical_strike_chance_+%_against_self": m.PinCritical += value; return;
            case "aggravate_bleeding_on_pin_chance_%": m.PinAggravate += value; return;
            case "apply_X_stacks_of_critical_weakness_on_hit_vs_enemies_on_full_life": m.WeaknessOnFull += value; return;
            case "base_critical_strike_multiplier_+": m.BonusCriticalDamage += value; return;
            case "refresh_ignite_duration_on_critical_strike_chance_%": m.RefreshIgniteOnCritical += value; return;
            case "support_rupture_aggravate_bleeding_on_hitting_heavy_stunned_enemy": m.AggravateHeavy |= value != 0; return;
            case "support_auto_shotgun_projectile_count_+%_final": m.MultiplyAmmoCount(more); return;
            case "gain_x_rage_on_melee_hit": m.RageOnMelee += value; return;
            case "gain_x_rage_on_hit_bleeding_enemy": m.RageOnBleeding += value; return;
            case "support_rage_attack_speed_+%_while_not_at_maximum_rage": m.RageSpeed += value; return;
            case "support_rageforged_consumes_X_rage_to_enrage_skill_use": m.RageCost += value; return;
            case "support_rageforged_enraged_damage_+%_final": m.RageBonus += value; return;
            case "rage_skip_consume_chance_%": m.RageSkip += value; return;
            case "skill_triggers_reprieve_on_skill_use": m.Reprieve |= value != 0; return;
            case "maim_on_hit_%": m.MaimChance += value; return;
            case "armour_break_for_%_of_poison_damage_over_poison_duration": m.Corrosion += value; return;
            case "non_skill_base_all_damage_%_to_gain_as_fire_with_attacks_vs_burning_enemies": m.FireGainVsIgnite += value; return;
            case "support_ice_bite_buff_grant_%_added_cold_attack_damage": m.IceBite = Math.Max(m.IceBite, value); return;
            case "support_ice_bite_base_buff_duration": m.IceBiteMs = Math.Max(m.IceBiteMs, value); return;
            case "support_ice_bite_vs_unique_buff_duration_+%_final": m.IceBiteUnique = Math.Max(m.IceBiteUnique, value); return;
            case "support_innervate_buff_grant_%_added_lightning_attack_damage": m.Innervate = Math.Max(m.Innervate, value); return;
            case "support_innervate_buff_base_duration_ms": m.InnervateMs = Math.Max(m.InnervateMs, value); return;
            case "support_fury_buff_grant_%_added_physical_damage": m.Fury = Math.Max(m.Fury, value); return;
            case "support_fury_base_buff_duration": m.FuryMs = Math.Max(m.FuryMs, value); return;
            case "support_fury_hit_damage_stun_multiplier_+%_final": m.HitStunMore *= Math.Max(0, more); return;
            case "support_stunning_magic_grant_spell_damage_+%_final_buff_on_heavy_stunning": m.StunningMagic = Math.Max(m.StunningMagic, value); return;
            case "support_stunning_magic_buff_duration_ms": m.StunningMagicMs = Math.Max(m.StunningMagicMs, value); return;
            case "support_thrill_of_the_kill_buff_grant_%_added_lightning_damage": m.Thrill = Math.Max(m.Thrill, value); return;
            case "support_thrill_of_the_kill_buff_base_duration_ms": m.ThrillMs = Math.Max(m.ThrillMs, value); return;
            case "support_thrill_of_the_kill_buff_shock_chance_+%": m.ThrillShock = Math.Max(m.ThrillShock, value); return;
            case "supported_skill_triggers_living_lightning_on_dealing_lightning_damage": if (value > 0) m.LivingLimit = 5; return;
            case "chance_to_trigger_fiery_death_on_ignited_enemy_death_%": m.FieryDeathChance += value; return;
            case "trigger_ballistic_ice_chunks_on_killing_frozen_enemy": m.FrozenSpite |= value != 0; return;
            case "chilling_ice_freezing_area_base_radius": m.FrostGroundRadius = value; return;
            case "chilling_ice_create_chilled_ground_on_freeze_base_duration_ms": m.FrostGroundMs = value; return;
            case "support_active_skill_consume_enemy_freeze_to_gain_damage_+%_final":
                m.ConsumesFreeze = true;
                m.More.Add(new(value, Scope: HitScopePoe2.Hit, Condition: Conditions.TargetFrozen)); return;
            case "support_active_skill_consume_enemy_freeze_to_apply_chill": m.ChillOnConsume = value > 0; return;
            case "support_ignite_proliferation_radius": m.IgniteSpreadRadius = Math.Max(m.IgniteSpreadRadius, value); return;
            case "support_armour_explosion": m.ArmourExplosion |= value > 0; return;
            case "consume_enemy_fully_broken_armour_to_trigger_armour_implosion":
                m.ArmourImplosion |= value > 0; return;
            case "inflict_impale_X_times_on_hit": m.ImpaleCount += Math.Max(0, value); return;
            case "extract_up_to_X_additional_impale_stacks_on_hit": m.ExtraExtract += Math.Max(0, value); return;
            case "cannot_extract_impale": m.NoExtract |= value != 0; return;
            case "support_%_chance_to_trigger_deadly_current_on_shock_or_electrocute": m.CurrentChance += value; return;
            case "always_shock_wet_enemies": m.ShockDrenched |= value > 0; return;
            case "support_bursting_plague_store_%_poison_applied_magnitude_towards_burst": m.PlaguePct += value; return;
            case "support_bursting_plague_max_value_%_of_max_life": m.PlagueCap += value; return;
            case "support_momentum_distance_travelled_to_gain_momentum": m.MomentumUnits += value; return;
            case "support_momnetum_damage_+%_final_with_momentum": m.MomentumMore += value; return;
            case "support_physical_damage_taken_while_bleeding_+%": m.OpenWound += value; return;
            case "support_measured_speed_attack_speed_+%_final_per_stack": m.CadenceSpeed += value; return;
            case "support_measured_speed_maximum_stacks": m.CadenceCap += value; return;
            case "support_measured_speed_disabled_ms": m.CadenceLock += value; return;
            case "support_%_chance_trigger_flesh_chunks_on_applying_bleed": m.Gouge += value; return;
            case "trigger_haemocrystals_on_hit_vs_bleeding_enemy": m.Crystals += value; return;
            case "haemocrystals_X_additional_crystals_on_consuming_aggravated_bleed": m.ExtraCrystals += value; return;
            case "cannot_cause_stun_but_allow_stun_buildup": m.BuildOnly += value; return;
            case "projectiles_nova": m.NovaShots += value; return;
            case "projectile_chance_to_chain_1_extra_time_from_terrain_%": m.TerrainChain += value; return;
            case "support_impact_shockwave_base_non_slam_aftershock_on_heavy_stun_radius": m.ImpactRadius += value; return;
            case "support_stunforged_gain_X_forged_in_flame_on_striking_anvil_enemy": m.ForgeNormal += value; return;
            case "support_stunforged_gain_X_forged_in_flame_on_striking_rare_anvil_enemy": m.ForgeRare += value; return;
            case "support_stunforged_gain_X_forged_in_flame_on_striking_unique_anvil_enemy": m.ForgeUnique += value; return;
            case "support_stunforged_forged_in_flame_base_gain_cooldown_ms": m.ForgeDelay += value; return;
            case "support_vampiric_strikes_empower_after_x_ms": m.VampiricMs += value; return;
            case "support_%_chance_to_trigger_forward_sword_on_attack_hit": m.ImpalingBlade += value; return;
            case "support_volcanic_eruption_%_chance_to_trigger_vs_ignited_enemies": m.Eruption += value; return;
            case "support_static_charge_charge_gain_per_metre": m.VoltRate += value; return;
            case "support_static_charge_%_damage_gained_as_lightning_per_10_charge": m.VoltGain += value; return;
            case "support_static_charge_maximum_charge": m.VoltCap += value; return;
            case "support_static_charge_X_chains_per_40_charge": m.VoltChain += value; return;
            case "support_arcane_surge_base_duration_ms": m.ArcaneMs += value; return;
            case "support_arcane_surge_gain_buff_on_%_of_maximum_mana_use_threshold": m.ArcaneThreshold += value; return;
            case "base_skill_is_sealed_skill": m.SealedSkill += value; return;
            case "support_spell_rapid_fire_repeat_use_damage_+%_final": m.SealDamage += value; return;
            case "support_%_of_total_cast_time_as_base_skill_seal_gain_interval": m.SealInterval += value; return;
            case "base_maximum_seals_for_skill": m.SealCap += value; return;
            case "skill_rapid_fire_repeats_per_broken_seal": m.SealRepeats += value; return;
            case "support_brink_hit_damage_stun_multiplier_+%_final": m.HitStunMore *= Math.Max(0, more); return;
            case "you_have_mysticism_while_on_full_energy_shield": m.WhileActive = m.WhileActive with { Mystic = value }; return;
            case "skill_mysticism_lingers_x_ms": m.WhileActive = m.WhileActive with { Linger = value }; return;
            case "support_attack_damage_spirit_cost_attack_damage_+%_on_low_life": m.WhileActive = m.WhileActive with { Dire = value }; return;
            case "support_puppet_master_surpassing_chance_%_to_gain_1_puppeteer_stack_when_one_of_your_minions_is_revived": m.WhileActive = m.WhileActive with { Puppeteer = value }; return;
            case "support_vitality_life_regeneration_rate_per_minute_%":
                m.WhileActive = m.WhileActive with { LifePerMinute = m.WhileActive.LifePerMinute + value }; return;
            case "support_clarity_mana_regeneration_rate_+%":
                m.WhileActive = m.WhileActive with { ManaRate = m.WhileActive.ManaRate + value }; return;
            case "support_precision_accuracy_rating_+%":
                m.WhileActive = m.WhileActive with { Accuracy = m.WhileActive.Accuracy + value }; return;
            case "support_herbalism_life_recovery_+%_from_life_flasks":
                m.WhileActive = m.WhileActive with { LifeFlasks = m.WhileActive.LifeFlasks + value }; return;
            case "support_cannibalism_recover_%_maximum_life_on_kill":
                m.WhileActive = m.WhileActive with { LifeOnKill = m.WhileActive.LifeOnKill + value }; return;
            // Cost.
            case var s when s.StartsWith("support_") && s.EndsWith("cost_+%_final") && !s.Contains("spirit") && !s.Contains("life_cost"):
                m.CostMultiplier *= more; return;
            // Speed.
            case "base_penetrate_elemental_resistances_%": m.ElementalPenetration += value; return;
            case "hits_ignore_enemy_fire_resistance": m.IgnoreFireResistance |= value != 0; return;
            case "restore_%_life_on_skill_use_per_1000_ms_cooldown": m.RestoreLifePerCooldownSecond += value; return;
            case "gain_%_of_damage_as_physical_per_20_life_cost_up_to_40_%": m.PhysicalPerTwentyLife += value; return;
            case "base_skill_cost_life_instead_of_mana_%": m.LifeCostPercent += value; return;
            case "blood_magic_skill_life_cost_+%_final": m.LifeCostMore *= Math.Max(0, more); return;
            case "attack_speed_+%": m.AttackSpeedIncrease += value; return;
            case "base_cast_speed_+%": m.CastSpeedIncrease += value; return;
            case var s when s.StartsWith("support_") && s.EndsWith("_skill_speed_+%_final") && !Conditional(s):
                m.AttackSpeedMore *= more; m.CastSpeedMore *= more; return;
            case var s when s.StartsWith("support_") && s.EndsWith("attack_speed_+%_final") && !Conditional(s) && !s.Contains("non_final"):
                m.AttackSpeedMore *= more; return;
            case var s when s.StartsWith("support_") && s.EndsWith("cast_speed_+%_final") && !Conditional(s):
                m.CastSpeedMore *= more; return;
            // Projectiles.
            case "number_of_additional_projectiles": m.AdditionalProjectiles += value; return;
            case "base_chance_to_pierce_%": m.PierceChance += value; return;
            case "always_pierce": m.PierceChance = Math.Max(m.PierceChance, 100); return;
            case "number_of_chains": m.Chains += value; return;
            case "projectiles_fork": m.Fork = value != 0; return;
            case var s when s.EndsWith("projectile_speed_+%_final"): m.ProjectileSpeedMore *= more; return;
            case "base_projectile_speed_+%" or "projectile_speed_+%": m.ProjectileSpeedIncrease += value; return;
            // Area.
            case "base_skill_area_of_effect_+%": m.AreaIncrease += value; return;
            case var s when s.StartsWith("support_") && s.EndsWith("area_of_effect_+%_final") && !Conditional(s) && !s.Contains("minion"):
                m.AreaMore *= more; return;
            // Duration, cooldown, limit.
            case "skill_effect_duration_+%" or "base_skill_effect_duration_+%": m.DurationIncrease += value; return;
            case var s when s.StartsWith("support_") && s.EndsWith("skill_effect_duration_+%_final") && !Conditional(s):
                m.DurationMore *= more; return;
            case var s when s.StartsWith("support_") && s.EndsWith("skill_effect_and_damaging_ailment_duration_+%_final"):
                m.DurationMore *= more;
                foreach (var a in new[] { AilmentPoe2.Ignite, AilmentPoe2.Bleed, AilmentPoe2.Poison }) MulAilment(m.AilmentDurationMore, a, more);
                return;
            case "base_cooldown_speed_+%" or "support_cooldown_reduction_cooldown_recovery_+%": m.CooldownRecoveryIncrease += value; return;
            case "support_double_number_of_cooldown_uses": m.DoubleCooldownUses |= value != 0; return;
            case "added_cooldown_count_if_not_instant": m.AdditionalUsesIfNotInstant += value; return;
            case "base_cooldown_speed_+%_final": m.CooldownRecoveryMore *= more; return;
            case "base_limit_+": m.LimitAdded += value; return;
            case "support_hourglass_display_cooldown_time_ms": m.AddedCooldownMs = Math.Max(m.AddedCooldownMs, value); return;
            // Ailments.
            case "base_chaos_damage_can_ignite": m.ChaosCanIgnite |= value != 0; return;
            case "chaos_damage_can_freeze": m.ChaosCanFreeze |= value != 0; return;
            case "chaos_damage_can_shock": m.ChaosCanShock |= value != 0; return;
            case "support_stormfire_targets_shocked_by_this_take_%_of_damage_from_ignite_as_lightning_damage":
                m.Stormfire += value; return;
            case "active_skill_electrocute_duration_+%_final":
                MulAilment(m.AilmentDurationMore, AilmentPoe2.Electrocute, Math.Max(0, more)); return;
            case "targets_electrocuted_by_you_gain_1_jolt_per_second": m.JoltsPerSecond += value; return;
            case "jolt_lightning_damage_taken_+%_per_stack": m.LightningTakenPerJolt += value; return;
            case "base_lightning_damage_can_electrocute": m.LightningCanElectrocute |= value != 0; return;
            case "support_hypothermia_hit_damage_freeze_multiplier_+%_final":
                m.FreezeBuildupMore *= Math.Max(0, more); return;
            case "base_freezing_enemy_chills_enemies_in_radius": m.ChillOnFreezeRadius = Math.Max(m.ChillOnFreezeRadius, value); return;
            case "support_%_chance_to_shock_nearby_enemy_on_shock": m.ShockNearbyChance += value; return;
            case "shock_nearby_enemy_base_area_of_effect_radius": m.ShockNearbyRadius = Math.Max(m.ShockNearbyRadius, value); return;
            case "base_bleed_chance_is_poison_chance_instead": m.BleedChanceToPoison |= value != 0; return;
            case "base_poison_chance_is_bleed_chance_instead": m.PoisonChanceToBleed |= value != 0; return;
            case "mixed_maladies_poison_effect_+%_final_vs_bleeding": m.PoisonAgainstBleeding *= Math.Max(0, more); return;
            case "mixed_maladies_bleed_effect_+%_final_vs_poisoned": m.BleedAgainstPoison *= Math.Max(0, more); return;
            case "base_bleed_duration_+%": Add(m.AilmentDurationIncrease, AilmentPoe2.Bleed, value); return;
            case "base_chance_to_inflict_bleeding_%": Add(m.AilmentChance, AilmentPoe2.Bleed, value); return;
            case "base_chance_to_poison_on_hit_%": Add(m.AilmentChance, AilmentPoe2.Poison, value); return;
            case "base_chance_to_ignite_%" or "base_chance_to_freeze_%" or "base_chance_to_shock_%":
                Add(m.AilmentChance, AilmentIn(stat)!.Value, value); return;
            case "number_of_additional_poison_stacks": m.AdditionalPoisonStacks += value; return;
            case "never_ignite": m.NeverInflicts.Add(AilmentPoe2.Ignite); return;
            case "never_shock": m.NeverInflicts.Add(AilmentPoe2.Shock); return;
            case "never_freeze": m.NeverInflicts.Add(AilmentPoe2.Freeze); return;
            case "cannot_cause_bleeding": m.NeverInflicts.Add(AilmentPoe2.Bleed); return;
            case "cannot_inflict_elemental_ailments" or "active_skill_never_freeze_shock_ignite":
                m.NeverInflicts.UnionWith([AilmentPoe2.Ignite, AilmentPoe2.Shock, AilmentPoe2.Freeze, AilmentPoe2.Chill, AilmentPoe2.Electrocute]); return;
            case var s when s.StartsWith("support_") && s.Contains("chance_to_") && s.EndsWith("_+%_final") && !Conditional(s) && AilmentIn(s) is { } a:
                MulAilment(m.AilmentChanceMore, a, more); return;
            case var s when s.StartsWith("support_ailment_cooldown_ailment_chance_+%_final"):
                foreach (var a in Enum.GetValues<AilmentPoe2>()) MulAilment(m.AilmentChanceMore, a, more);
                return;
            case "ignite_duration_+%" or "shock_duration_+%" or "freeze_duration_+%" or "chill_duration_+%" or "bleeding_duration_+%" or "poison_duration_+%":
                Add(m.AilmentDurationIncrease, AilmentIn(stat)!.Value, value); return;
            case var s when s.StartsWith("support_") && s.EndsWith("duration_+%_final") && !Conditional(s) && !s.Contains("on_self") && AilmentIn(s) is { } a:
                MulAilment(m.AilmentDurationMore, a, more); return;
            case "shock_effect_+%" or "chill_effect_+%" or "ignite_effect_+%":
                Add(m.AilmentEffectIncrease, AilmentIn(stat)!.Value, value); return;
            case var s when s.StartsWith("support_") && s.EndsWith("_effect_+%_final") && !Conditional(s) && AilmentIn(s) is { } a:
                MulAilment(m.AilmentEffectMore, a, more); return;
            // Critical hits, accuracy.
            case "global_cannot_crit": m.CannotCrit |= value != 0; return;
            case "cannot_miss_against_full_life_enemies": m.CannotMissFullLife |= value != 0; return;
            case var s when s.StartsWith("support_") && s.EndsWith("critical_strike_chance_+%_final") && !Conditional(s):
                m.CriticalChanceMore *= more; return;
            case "critical_strike_chance_+%" or "base_critical_strike_chance_+%": m.CriticalChanceIncrease += value; return;
            case "support_reach_accuracy_within_2m_+%_final": m.CloseAccuracyMore *= more; return;
            case var s when s.StartsWith("support_") && s.Contains("accura") && s.EndsWith("_+%_final") && !Conditional(s):
                m.AccuracyMore *= more; return;
            case "attack_damage_is_lucky_if_surrounded": m.LuckyWhenSurrounded |= value != 0; return;
            case "skills_are_usable_without_mana_cost_while_surrounded": m.FreeManaWhenSurrounded |= value != 0; return;
            case "life_leech_from_source_not_removed_at_full_life": m.KeepLifeLeech |= value != 0; return;
            case "support_charge_inhibitor_damage_+%_final_if_you_have_charge": m.MoreWithCharge += value; return;
            case "withered_on_hit_chance_%_for_every_100%_target_ailment_threshold_dealt_as_chaos_damage":
                m.WitherPerThreshold += value; return;
            case "inflict_exposure_for_x_ms_on_ignite": m.ExposeOnIgniteMs = Math.Max(m.ExposeOnIgniteMs, value); return;
            case "inflict_exposure_for_x_ms_on_shock": m.ExposeOnShockMs = Math.Max(m.ExposeOnShockMs, value); return;
            case "support_apply_exposure_for_X_ms_on_freeze": m.ExposeOnFreezeMs = Math.Max(m.ExposeOnFreezeMs, value); return;
            case "all_exposure_on_hit_for_duration_ms": m.ExposeAllOnHitMs = Math.Max(m.ExposeAllOnHitMs, value); return;
            case "blind_on_hit_vs_enemies_on_full_life": m.BlindFullLife |= value != 0; return;
            case "cannot_inflict_blind": m.CannotBlind |= value != 0; return;
            case "blind_effect_+%": m.BlindEffect += value; return;
            case "exposure_effect_+%": m.ExposureEffect += value; return;
            case "base_debuff_slow_magnitude_+%": m.SlowPotency += value; return;
            case "support_withered_base_duration_ms": m.WitherDurationMs = Math.Max(m.WitherDurationMs, value); return;
            case "wither_on_hit_chance_rollovercapped": m.WitherRollOver |= value != 0; return;
            case "skill_consume_corpse_within_X_units_on_use": m.CorpseRange = Math.Max(m.CorpseRange, value); return;
            case "skill_consume_up_to_X_corpses_on_use": m.CorpseLimit += value; return;
            case "support_chaos_damage_+%_final_if_corpse_consumed_on_use": m.ChaosAfterCorpse += value; return;
            case "support_chaos_damage_+%_final_per_corpse_consumed_on_use": m.ChaosPerCorpse += value; return;
            case "support_increased_armour_break_armour_break_amount_+%_final": m.ArmourBreakMore *= Math.Max(0, more); return;
            case "cannot_break_armour": m.CannotBreakArmour |= value != 0; return;
            case "chaos_damage_%_dealt_as_armour_break": m.ChaosBreak += value; return;
            // These values go via Stats to SkillChargesPoe2.ConsumedBy, OnMonsterHeavyStunned and
            // Poe2FlaskRules.ChargeGainFactor respectively. Do not multiply the rewards here too.
            case "charge_skip_consume_chance_%":
            case "chance_%_to_double_effect_of_removing_charges":
            case "chance_to_gain_1_more_charge_%":
            case "chance_to_gain_1_more_random_charge_%":
            case "cannot_consume_power_frenzy_endurance_charges":
            case "surpassing_chance_x%_to_gain_endurance_charge_per_monster_power_on_heavy_stun":
            case "surpassing_chance_%_to_gain_endurance_charge_per_monster_power_on_full_armour_break":
            case "support_life_flask_charges_gained_+%_final_from_killing_blow":
            case "support_mana_flask_charges_gained_+%_final_from_killing_blow":
            case "support_charm_charges_gained_+%_final_from_killing_blow": return;
            // Culling, recovery, leech.
            case "support_culling_strike_vs_rare_or_unique_enemy" or "culling_strike_vs_rare_or_unique_enemy":
                m.CullsRareOrUnique |= value != 0; return;
            case "support_empowered_culling_strike" or "culling_strike": m.CullsAll = true; return;
            case "recover_%_maximum_life_on_cull": m.LifeOnCullPercent += value; return;
            case "recover_%_maximum_mana_on_cull": m.ManaOnCullPercent += value; return;
            case "base_life_leech_from_physical_attack_damage_permyriad": m.LifeLeechPermyriad += value; return;
            case "base_mana_leech_from_physical_attack_damage_permyriad": m.ManaLeechPermyriad += value; return;
            // Minions.
            case var s when s.Contains("minion") && s.EndsWith("minion_damage_taken_+%_final"): m.MinionDamageTakenMore *= more; return;
            case var s when s.Contains("minion") && s.EndsWith("minion_damage_+%_final") && !Conditional(s): m.MinionDamageMore *= more; return;
            case var s when s.EndsWith("minion_life_+%_final") && !Conditional(s): m.MinionLifeMore *= more; return;
            // The skill types on each support already limited it to the matching element in Resolve.
            case "supported_fire_skill_gem_level_+" or "supported_cold_skill_gem_level_+" or "supported_lightning_skill_gem_level_+"
                or "supported_chaos_skill_gem_level_+" or "supported_physical_skill_gem_level_+" or "supported_active_skill_gem_level_+":
                m.SkillLevelAdded += value; return;
            case "supported_active_skill_gem_level_+_if_no_other_supports":
                if (m.OtherSupports == 0) m.SkillLevelAdded += value;
                return;
            case "supported_active_skill_gem_level_+_if_one_other_support":
                if (m.OtherSupports == 1) m.SkillLevelAdded += value;
                return;
            case "supported_active_skill_gem_level_+_if_two_other_supports":
                if (m.OtherSupports == 2) m.SkillLevelAdded += value;
                return;
            case "supported_minion_skill_gem_level_+": m.MinionLevelAdded += value; return;
            // No damage of a type.
            case "deal_no_elemental_damage": m.NoDamage |= DamageTypeSet.Elemental; return;
            case "base_deal_no_chaos_damage": m.NoDamage |= DamageTypeSet.Chaos; return;
            case "deal_no_physical_damage" or "base_deal_no_physical_damage": m.NoDamage |= DamageTypeSet.Physical; return;
        }
        // Damage gained as extra: non_skill_base_all_damage_%_to_gain_as_fire, ..._physical_damage_%_to_gain_as_x.
        if (GainOrConvert(stat, "_to_gain_as_") is (var from, var to))
        {
            var key = (from, to);
            m.Gain[key] = m.Gain.GetValueOrDefault(key) + value;
            return;
        }
        if (GainOrConvert(stat, "_to_convert_to_") is ({ } source, var target))
        {
            var key = (source, target);
            m.Conversion[key] = m.Conversion.GetValueOrDefault(key) + value;
            return;
        }
        // More / less damage: "<head>damage[_<mid>]_+%_final[_<tail>]".
        if (MoreDamage.Match(stat) is { Success: true } match && !NotDamageMore.Any(stat.Contains))
        {
            string head = match.Groups["head"].Value, mid = match.Groups["mid"].Value;
            var scope = ScopeOf(head) | (mid.StartsWith("_over_time") ? HitScopePoe2.DamageOverTime : 0);
            m.More.Add(new(value, TypesOf(head), scope, ConditionOf(stat)));
            return;
        }
        m.Unapplied.Add(stat);
    }

    static readonly System.Text.RegularExpressions.Regex MoreDamage =
        new(@"^(?<head>.*?)damage(?<mid>_.*?)?_\+%_final(?<tail>.*)$", System.Text.RegularExpressions.RegexOptions.Compiled);

    // "damage_+%_final" stats that are not a more / less of the skill's damage (stun and freeze build-up, critical
    // damage, the minions' damage and damage taken, armour break).
    static readonly string[] NotDamageMore = ["multiplier", "critical", "minion", "taken", "armour_break"];

    static void Add(Dictionary<AilmentPoe2, int> d, AilmentPoe2 a, int v) => d[a] = d.GetValueOrDefault(a) + v;
    static void MulAilment(Dictionary<AilmentPoe2, double> d, AilmentPoe2 a, double f) => d[a] = d.GetValueOrDefault(a, 1) * f;

    static bool Conditional(string stat) => ConditionalWords.Any(stat.Contains) || !stat.EndsWith("_final");

    // "<..>_<from>_damage_%_to_gain_as_<to>" or "<..>_all_damage_..." (from null): the damage types, or null. A
    // conditional gain (..._to_gain_as_fire_with_attacks_vs_burning_enemies) names no type at its end: null.
    static (DamageType? From, DamageType To)? GainOrConvert(string stat, string marker)
    {
        int at = stat.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0 || TypeNamed(stat[(at + marker.Length)..]) is not { } to) return null;
        string head = stat[..at];
        if (!head.EndsWith("_damage_%")) return null;
        string before = head[..^"_damage_%".Length];
        string last = before[(before.LastIndexOf('_') + 1)..];
        if (last == "all") return (null, to);
        return TypeNamed(last) is { } from ? (from, to) : null;
    }

    static DamageTypeSet TypesOf(string head)
    {
        foreach (var (token, types) in TypeTokens)
            if (head.Contains(token + "_")) return types;
        return DamageTypeSet.All;
    }

    static HitScopePoe2 ScopeOf(string head)
    {
        var scope = HitScopePoe2.Any;
        if (head.EndsWith("attack_") || head.Contains("_attack_skills_")) scope |= HitScopePoe2.Attack;
        if (head.EndsWith("spell_")) scope |= HitScopePoe2.Spell;
        if (head.Contains("melee_")) scope |= HitScopePoe2.Melee;
        if (head.EndsWith("projectile_")) scope |= HitScopePoe2.Projectile;
        if (head.EndsWith("area_")) scope |= HitScopePoe2.Area;
        if (head.EndsWith("hit_")) scope |= HitScopePoe2.Hit;
        if (head.EndsWith("over_time_") || head.Contains("_over_time_")) scope |= HitScopePoe2.DamageOverTime;
        return scope;
    }

    static string? ConditionOf(string stat)
    {
        foreach (var (token, condition) in ConditionTokens) if (stat.Contains(token)) return condition;
        return Conditional(stat) ? stat : null;
    }
}
