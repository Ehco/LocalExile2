namespace GameServer.Core.World;

/// <summary>
/// The client Functions the server calls (S→C 0x2ba, <see cref="Protocol.Instance.InstanceGealPoe2.CallFunction"/>):
/// Functions in an object's <c>client { Functions { } }</c> section that no client script calls, so the server's
/// <c>CallOnClient</c> runs them. Build 26744644; Agents/docs/poe2-npcs.md ("Barks", "Open").
/// <para>What the data gives is the Function, its object and what it needs (an <c>arg1</c>, a variable). When the real
/// server calls each one is in its server scripts, which are not shipped: Count Geonor's encounters are named after the
/// server-only markers <c>CountFirstSighting</c> / <c>CountSecondSighting</c> / <c>CountThirdSighting</c> (Transitionable
/// and ControlZone, placed in Ogham Manor's <c>hole_upper.arm</c> (251, 156), <c>hole_mid.arm</c> (233, 170) and
/// <c>boss_entry.arm</c> (47, 145)), whose zone radius a server script sets (GEAL <c>SetControlZoneRadius</c>); his
/// <c>listen_to_countess</c> "is called by the final miner that dies" (his .ot), the boss room's
/// <c>BaronMinerPleb_</c> / <c>BaronMinerPlebThrower1/2</c>, which are not served; nothing places the Countess; Delwyn's
/// lines belong to his hunt (the Delwyn* quest flags), which is not served. So nothing calls them on its own yet: the
/// <c>/geal</c> chat command calls one on the nearest object that has it (InstanceSessionPoe2.Geal.cs).</para>
/// </summary>
public static class Poe2ClientFunctions
{
    /// <summary>What the call passes as <c>arg1</c>.</summary>
    public enum Argument { None, Player }

    /// <summary>A client Function of the objects of <paramref name="Owner"/> (a monster variety Id or a server object's
    /// type path). <paramref name="Rolled"/>: GEAL variables the Function reads, set first (S→C 0x304) to a value
    /// rolled uniformly in [Min, Max].</summary>
    public sealed record Function(string Owner, string Name, Argument Arg, IReadOnlyList<(string Variable, int Min, int Max)> Rolled);

    /// <summary>Count Geonor (MonsterVarieties 1542 <c>Metadata/Monsters/Baron/BaronBossHumanForm</c>), whose Functions are
    /// <c>BaronHumanForm.ot</c>'s "Pre fight anims/dialogue": <c>first_encounter</c> plays <c>sit_talk_01</c>,
    /// TriggerBracket( pre_fight_encounter_dialogue, this.pre_fight_dialogue_1 ) and ManorSeenCountBelow;
    /// <c>second_encounter</c> the same with <c>pre_fight_dialogue_2</c>; the bracket's entries 1–3 play
    /// Count_DigYouFools2/3/4. The .ot's note: "the dialogue assignment in the barons ots needs its random rolls updated
    /// from 1-3 to 1-4", so the server rolls each variable in 1–3. <c>third_encounter</c> plays
    /// <c>sit_command_once_01</c> and Count_YesMore; <c>listen_to_countess</c> <c>sit_listen_01</c>.</summary>
    public const string Geonor = "Metadata/Monsters/Baron/BaronBossHumanForm";

    /// <summary>The Countess in Ogham Manor (NPCs 302): her client Function <c>interloper</c> plays
    /// <c>baron_sit_dialogue_01</c> and CountessA1OpenerHim (9530) or …OpenerHer (9531) by the local player's
    /// <c>IsMalePlayer()</c>. (Her <c>fade_out</c> takes an <c>arg1</c> object the files do not name.)</summary>
    public const string Countess = "Metadata/Terrain/Gallows/Act1/1_15/Objects/Countess";

    /// <summary>Delwyn (NPCs 693, <c>TormentNPC.ot</c>): each line Function plays only on the client whose local player is
    /// <c>arg1</c> (<c>If( player == arg1, … )</c>), the first encounter's by the player's ascendancy name
    /// (Huntress, Ranger, Druid, else the _Random group); <c>PlayerDeathAudio</c> takes no argument.</summary>
    public const string Delwyn = "Metadata/Monsters/NPC/Torment/TormentNPC";

    public static readonly IReadOnlyList<Function> All =
    [
        new(Geonor, "first_encounter", Argument.None, [("pre_fight_dialogue_1", 1, 3)]),
        new(Geonor, "second_encounter", Argument.None, [("pre_fight_dialogue_2", 1, 3)]),
        new(Geonor, "third_encounter", Argument.None, []),
        new(Geonor, "listen_to_countess", Argument.None, []),
        new(Countess, "interloper", Argument.None, []),
        new(Delwyn, "PlayFirstEncounterLineStory", Argument.Player, []),
        new(Delwyn, "PlaySubsequentEncounterLineStory", Argument.Player, []),
        new(Delwyn, "PlayFirstEncounterLineMaps", Argument.Player, []),
        new(Delwyn, "PlaySubsequentEncounterLineMaps", Argument.Player, []),
        new(Delwyn, "PlayFirstKillLine", Argument.Player, []),
        new(Delwyn, "PlaySubsequentKillLine", Argument.Player, []),
        new(Delwyn, "PlayFightAudio", Argument.Player, []),
        new(Delwyn, "PlayerDeathAudio", Argument.None, []),
    ];

    /// <summary>The Function <paramref name="name"/> of the objects of <paramref name="owner"/>, or null (names as the
    /// .ot spells them; owners case-insensitive).</summary>
    public static Function? Of(string owner, string name) =>
        All.FirstOrDefault(f => f.Name == name && string.Equals(f.Owner, owner, StringComparison.OrdinalIgnoreCase));
}
