namespace GameServer.Core.World;

/// <summary>
/// What the server does with the minion, curse, mark, offering, persistent and warcry skill gems (PORTING-POE2.md, wave
/// 57; InstanceSessionPoe2.MinionSkills.cs, .Curses.cs, .Buffs.cs), by GrantedEffects Id. The game data gives the
/// numbers (gems.json "stats", "reservation", "minionLevel" ...); which monster variety a skill summons is ours: the
/// stat set names only a display_minion_monster_type, whose table (DisplayMinionMonsterType) is empty on build 26744644,
/// so the variety is the MonsterVarieties row whose Id and Name match the skill (".../PlayerSummoned/...").
/// Unearth keeps its own path (InstanceSessionPoe2.Minions.cs).
/// </summary>
public static class Poe2SkillKinds
{
    public enum Kind
    {
        None,
        /// <summary>Raises a short-lived minion from a corpse (Raise Zombie).</summary>
        CorpseMinion,
        /// <summary>Persistent, reserves Spirit: its minions stay, and come back after minion_base_resummon_time_ms when
        /// they die; a use commands them (the skeletons, Summon Infernal Hound).</summary>
        PersistentMinion,
        /// <summary>Persistent: the player's fire spells summon short-lived Raging Spirits.</summary>
        RagingSpirits,
        /// <summary>Impales one of the player's skeletons for a minion (or player) buff (Bone, Pain, Soul Offering).</summary>
        Offering,
        /// <summary>A corpse explodes (Detonate Dead).</summary>
        DetonateDead,
        /// <summary>An area curse on the monsters after its delay (Vulnerability, Enfeeble, Temporal Chains ...).</summary>
        Curse,
        /// <summary>One target marked (Sniper's Mark, Freezing Mark ...).</summary>
        Mark,
        /// <summary>Persistent, reserves Spirit: a buff on the player while active (the heralds, Archmage, Blink ...).</summary>
        Persistent,
        /// <summary>A warcry round the player (Infernal Cry, Seismic Cry ...).</summary>
        Warcry,
        Totem,
        Reload,
    }

    /// <summary>Elements, as a hit's or a curse's flags.</summary>
    [Flags]
    public enum Element { None = 0, Physical = 1, Fire = 2, Cold = 4, Lightning = 8, Chaos = 16, Elemental = Fire | Cold | Lightning }

    /// <param name="Variety">The MonsterVarieties Id of the minion it summons.</param>
    /// <param name="Buff">The BuffDefinitions Id the client shows for it (on the monster for a curse or mark, on the
    /// player or the minions otherwise), when there is one.</param>
    /// <param name="Elements">A minion's hits' elements (a Skeletal Arsonist's fire bomb).</param>
    /// <param name="TotemTemplate">An allied construct, registered separately from the minion list.</param>
    public sealed record Info(Kind Kind, string? Variety = null, string? Buff = null, Element Elements = Element.Physical,
        string? TotemTemplate = null);

    const string Skeletons = "Metadata/Monsters/Skeletons/PlayerSummoned/";

    /// <summary>The variety Raging Spirits summons (MonsterVarieties row 30).</summary>
    public const string RagingSpirit = "Metadata/Monsters/RagingSpirit/RagingSpiritPlayerSummoned";

    static readonly Dictionary<string, Info> ById = new(StringComparer.Ordinal)
    {
        ["ShockwaveTotemPlayer"] = new(Kind.Totem, TotemTemplate: "Metadata/Monsters/Totems/ShockwaveTotem"),
        ["SiegeBallistaPlayer"] = new(Kind.Totem, TotemTemplate: "Metadata/Monsters/Totems/UpwardBallista"),
        ["ArtilleryBallistaPlayer"] = new(Kind.Totem, TotemTemplate: "Metadata/Monsters/Totems/UpwardBallista"),
        ["DarkEffigyPlayer"] = new(Kind.Totem, TotemTemplate: "Metadata/Monsters/Totems/DarkEffigyTotem_", Elements: Element.Chaos),
        ["EmergencyReloadPlayer"] = new(Kind.Reload),
        ["RaiseZombiePlayer"] = new(Kind.CorpseMinion, "Metadata/Monsters/Zombies/PlayerSummoned/PlayerSummonedZombie_"),
        ["SummonSkeletalWarriorsPlayer"] = new(Kind.PersistentMinion, Skeletons + "SkeletonWarriorPlayerSummoned"),
        ["SummonSkeletalReaversPlayer"] = new(Kind.PersistentMinion, Skeletons + "SkeletonReaverPlayerSummoned"),
        ["SummonSkeletalBrutesPlayer"] = new(Kind.PersistentMinion, Skeletons + "SkeletonBrutePlayerSummoned_"),
        ["SummonSkeletalSnipersPlayer"] = new(Kind.PersistentMinion, Skeletons + "SkeletonArcherPlayerSummoned"),
        ["SummonSkeletalFrostMagesPlayer"] = new(Kind.PersistentMinion, Skeletons + "SkeletonFrostMagePlayerSummoned", Elements: Element.Cold),
        ["SummonSkeletalStormMagesPlayer"] = new(Kind.PersistentMinion, Skeletons + "SkeletonStormMagePlayerSummoned_", Elements: Element.Lightning),
        ["SummonSkeletalArsonistsPlayer"] = new(Kind.PersistentMinion, Skeletons + "SkeletonArsonistPlayerSummoned", Elements: Element.Fire),
        ["SummonSkeletalClericsPlayer"] = new(Kind.PersistentMinion, Skeletons + "SkeletonClericPlayerSummoned_"),
        ["SummonInfernalHoundPlayer"] = new(Kind.PersistentMinion, "Metadata/Monsters/Hellhound/HellhoundPlayerSummoned"),
        ["RagingSpiritsPlayer"] = new(Kind.RagingSpirits, RagingSpirit, Elements: Element.Fire),
        ["BoneOfferingPlayer"] = new(Kind.Offering, Buff: "offering_defensive"),
        ["PainOfferingPlayer"] = new(Kind.Offering, Buff: "pain_offering_buff"),
        ["SoulOfferingPlayer"] = new(Kind.Offering, Buff: "soul_offering"),
        ["DetonateDeadPlayer"] = new(Kind.DetonateDead, Elements: Element.Fire),
        ["VulnerabilityPlayer"] = new(Kind.Curse, Buff: "curse_vulnerability"),
        ["EnfeeblePlayer"] = new(Kind.Curse, Buff: "curse_enfeeble"),
        ["DespairPlayer"] = new(Kind.Curse, Buff: "curse_chaos_weakness"),
        ["TemporalChainsPlayer"] = new(Kind.Curse, Buff: "curse_temporal_chains"),
        ["ElementalWeaknessPlayer"] = new(Kind.Curse, Buff: "curse_elemental_weakness"),
        ["ConductivityPlayer"] = new(Kind.Curse, Buff: "curse_lightning_weakness"),
        ["FlammabilityPlayer"] = new(Kind.Curse, Buff: "curse_fire_weakness"),
        ["HypothermiaPlayer"] = new(Kind.Curse, Buff: "curse_cold_weakness"),
        ["SnipersMarkPlayer"] = new(Kind.Mark, Buff: "snipers_mark"),
        ["FreezingMarkPlayer"] = new(Kind.Mark, Buff: "freezing_mark"),
        ["VoltaicMarkPlayer"] = new(Kind.Mark, Buff: "voltaic_mark"),
        ["BloodhoundsMarkPlayer"] = new(Kind.Mark, Buff: "mark_tracker"),
        ["HeraldOfAshPlayer"] = new(Kind.Persistent, Buff: "herald_of_ash", Elements: Element.Fire),
        ["HeraldOfIcePlayer"] = new(Kind.Persistent, Buff: "herald_of_ice"),
        ["HeraldOfThunderPlayer"] = new(Kind.Persistent, Buff: "herald_of_thunder"),
        ["HeraldOfPlaguePlayer"] = new(Kind.Persistent, Buff: "herald_of_agony"),
        ["HeraldOfBloodPlayer"] = new(Kind.Persistent, Buff: "herald_of_blood"),
        ["ArchmagePlayer"] = new(Kind.Persistent, Buff: "archmage_reservation"),
        ["BlinkReservationPlayer"] = new(Kind.Persistent, Buff: "blink_reservation"),
        ["GhostDancePlayer"] = new(Kind.Persistent, Buff: "ghost_dance"),
        ["InfernalCryPlayer"] = new(Kind.Warcry, Buff: "infernal_cry", Elements: Element.Fire),
        ["SeismicCryPlayer"] = new(Kind.Warcry),
        ["WolfArcticHowlPlayer"] = new(Kind.Warcry, Elements: Element.Cold),
        ["IntimidatePlayer"] = new(Kind.Warcry),
        ["WhispersOfTheDamnedPlayer"] = new(Kind.Warcry, Elements: Element.Chaos),
        ["FortifyingCryPlayer"] = new(Kind.Warcry),
        ["AncestralCryPlayer"] = new(Kind.Warcry),
    };

    /// <summary>The server's handling of a granted effect, or null for the skills it does not handle here.</summary>
    public static Info? Of(string effectId) => ById.GetValueOrDefault(effectId);

    /// <summary>The varieties of every minion skill here, for the generator's list (monster_varieties.py MINIONS).</summary>
    public static IEnumerable<string> Varieties => ById.Values.Select(i => i.Variety).OfType<string>().Distinct();

    /// <summary>The elements a gem's tags name (GemTags 0 fire, 1 cold, 2 lightning, 3 chaos, 30 physical); physical when
    /// none.</summary>
    public static Element ElementsOfTags(IEnumerable<int> tags)
    {
        var e = Element.None;
        foreach (int t in tags)
            e |= t switch { 0 => Element.Fire, 1 => Element.Cold, 2 => Element.Lightning, 3 => Element.Chaos, 30 => Element.Physical, _ => Element.None };
        return e == Element.None ? Element.Physical : e;
    }

    /// <summary>GemTags rows the server reads.</summary>
    public const int FireTag = 0, SpellTag = 4, SlamTag = 35;

    /// <summary>1.0.1 has these two one row later: its row 8 is melee, and all 304 gems with the skill type Attack have 14,
    /// all 63 with Minion 9 (none has 13 or 8 for it). The earlier numbers are build 26744644's.</summary>
    public static int MinionTag => Protocol.Poe2Build.Is101 ? 9 : 8;
    public static int AttackTag => Protocol.Poe2Build.Is101 ? 14 : 13;

    /// <summary>A Skeleton minion (the offerings impale one).</summary>
    public static bool IsSkeleton(string varietyId) => varietyId.StartsWith(Skeletons, StringComparison.Ordinal);

    /// <summary>A Skeletal Cleric heals minions instead of attacking (its first effect is add_buff_to_target).</summary>
    public static bool IsHealer(string varietyId) => varietyId == Skeletons + "SkeletonClericPlayerSummoned_";

    /// <summary>KeywordPopups Power (1.0.1). Non-unique monsters use the average base power of one
    /// until the variety data exposes its own base value.</summary>
    public static int Power(Protocol.Instance.MonsterRarity rarity) => rarity switch
    {
        Protocol.Instance.MonsterRarity.Magic => 2,
        Protocol.Instance.MonsterRarity.Rare => 5,
        Protocol.Instance.MonsterRarity.Unique => Protocol.Poe2Build.Is101 ? 20 : 10,
        _ => 1,
    };
}
