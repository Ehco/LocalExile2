namespace GameServer.Core.World;

/// <summary>
/// What a skill gem asks of the character that uses it, worked out as the client does (read from build 27491293, no
/// live run; Agents/docs/poe2-gem-requirements.md): a character level for the gem's level, and from that level and the
/// SkillGems row's percent an amount of each attribute.
/// </summary>
public static class Poe2GemRequirements
{
    /// <summary>The character level and the attributes needed.</summary>
    public readonly record struct Needs(int Level, int Strength, int Dexterity, int Intelligence);

    /// <summary>The attribute a gem needs (0x14290c070): (percent / 100)^0.9 × ((level − 3) × 1.7 + 5), rounded, plus 4;
    /// 7 or less is none. In floats, as there: (18 − 3) × 1.7 + 5 is exactly a half.</summary>
    /// <param name="requiredLevel">The character level the gem needs, not the gem's own level.</param>
    /// <param name="percent">The row's Strength-, Dexterity- or IntelligenceRequirementPercent.</param>
    public static int Attribute(int requiredLevel, int percent)
    {
        if (percent <= 0) return 0;
        float needed = MathF.Pow(percent / 100f, 0.9f) * ((requiredLevel - 3) * 1.7f + 5f);
        int whole = Round(needed) + 4;
        return whole <= 7 ? 0 : whole;
    }

    /// <summary>What the gem needs at a level, with the character's global_item_attribute_requirements_+% on the
    /// attributes (0x1429186a0); null when gems.json does not say (one written before "requiredLevels").</summary>
    public static Needs? Of(Poe2Gems.Gem gem, int gemLevel, int attributePercent = 0)
    {
        if (gem.RequiredLevel(gemLevel) is not { } level) return null;
        int Need(int percent) => Math.Max(0, Round(Attribute(level, percent) * ((attributePercent + 100) / 100f)));
        return new(level, Need(gem.Strength), Need(gem.Dexterity), Need(gem.Intelligence));
    }

    // 0x14065fcc0: the floor of the value plus a half.
    static int Round(float value) => (int)MathF.Floor(value + 0.5f);
}
