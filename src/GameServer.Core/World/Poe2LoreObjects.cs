using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The lore objects (postings, journals, carvings, books): every NPC type with an NPCTalk option of the category
/// "Glyph" (build 1.0.1: 164 types, Agents/docs/poe2-npcs.md "Lore objects"). A click plays the option's text. What this
/// adds is what the real server does around them and this one has no source for:
/// <list type="bullet">
/// <item><b>Gates.</b> Some stand next to an encounter and are made with a shared state 0 that takes away their label and
/// their minimap icon (<c>on_or_create_state_unlocked_0 = { DisableTargetable(); HideMinimapIcon(); }</c>: the five
/// Sanguar Codices, Yseld's Valediction, the Mining Ledger ...), and the encounter sets it to 1. Those encounters are not
/// served, so nothing would: they start open.</item>
/// <item><b>Transitions.</b> The Architect's diaries can be clicked only once transitioned: they start so. The glyph walls
/// (Act 2's Wayfarer's Stones, Varashta's Etchings ...) light up on their transition and stay lit: it follows the flag
/// reading them sets.</item>
/// </list>
/// A state that a quest flag moves (FaustusBoatGlyph's <c>reveal</c>) stays the flag's.
/// </summary>
public static class Poe2LoreObjects
{
    /// <summary>The shared states whose 0 makes a lore object unclickable (its .ot's DisableTargetable).</summary>
    public static readonly IReadOnlySet<string> Gates = new HashSet<string>(StringComparer.Ordinal) { "unlocked", "targetable", "conquerors" };

    // create_untransitioned = { DisableTargetable(); }.
    const string TransitionGated = "Metadata/NPC/League/Incursion/ArchitectDiaryGlyph";

    /// <summary>Whether the type is a lore object: one of its options is a text to read.</summary>
    public static bool IsLore(IEnumerable<NpcTalk>? talk) => (talk ?? []).Any(t => t.Category == "Glyph");

    /// <summary>The type's shared states with a lore object's gates open (no other type changes).</summary>
    public static IReadOnlyList<(string Name, int Default)> Open(Poe2ServerObjects.ObjectType type, IReadOnlyList<(string Name, int Default)> states) =>
        !IsLore(type.Talk) ? states
            : [.. states.Select(s => Gates.Contains(s.Name) && s.Default == 0 && !type.Rules.Any(r => r.State == s.Name) ? (s.Name, 1) : s)];

    /// <summary>Whether a lore object is created transitioned because it cannot be clicked otherwise.</summary>
    public static bool StartsTransitioned(Poe2ServerObjects.ObjectType type) =>
        IsLore(type.Talk) && type.Id.StartsWith(TransitionGated, StringComparison.OrdinalIgnoreCase);

    /// <summary>The flag that transitions a lore object with a Transitionable: the one its first option sets once read.
    /// Null for any other type.</summary>
    public static string? ReadFlag(Poe2ServerObjects.ObjectType type) =>
        IsLore(type.Talk) && type.Components.Contains("Transitionable") && !StartsTransitioned(type)
            ? type.Talk!.OrderBy(t => t.Index).SelectMany(t => t.FinishFlags).FirstOrDefault() : null;
}
