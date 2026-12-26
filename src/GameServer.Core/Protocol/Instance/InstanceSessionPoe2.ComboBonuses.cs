using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // Culmination and Vruun's Inevitability can be used at zero stacks.
    // Garukhan's Resolve needs a minimum on the receiving skill before payment.
    private sealed class StrikeBonus(int cap)
    {
        public readonly int Cap = cap;
        public int Count;
        public double Expires;
    }

    private readonly Dictionary<uint, StrikeBonus> _strikeBonuses = [];

    private void RefreshStrikeBonus(byte slot)
    {
        uint id = InstanceGemsPoe2.FirstGemSkillId + slot;
        _strikeBonuses.Remove(id);
        var mods = GemModifiers(id);
        if (mods.ComboCap > 0 && (mods.BifurcateRequired > 0 || mods.ComboDamagePerStack != 0 || mods.ComboAreaPerStack != 0))
            _strikeBonuses[id] = new(mods.ComboCap);
    }

    private void BuildStrikeBonus(uint source, double now, int additional)
    {
        if (_strikeBonuses.Count == 0) return;
        int gained = additional > 0 && Roll(additional) ? 2 : 1;
        foreach (var (id, bonus) in _strikeBonuses)
        {
            if (source == id || AttackRefused(id)) continue;
            if (now >= bonus.Expires) bonus.Count = 0;
            bonus.Count = Math.Min(bonus.Count + gained, bonus.Cap);
            bonus.Expires = now + 6;
        }
    }

    private int SpendStrikeBonus(uint id, double now)
    {
        if (!_strikeBonuses.TryGetValue(id, out var bonus)) return 0;
        int stacks = now < bonus.Expires ? bonus.Count : 0;
        bonus.Count = 0;
        return stacks;
    }

    private void ApplyStrikeBonus(uint id, SkillModifiers mods, ref Poe2Gems.Combat? combat, double now)
    {
        if (mods.ComboCap <= 0) return;
        int spent = SpendStrikeBonus(id, now);
        if (spent <= 0) return;
        if (mods.ComboDamagePerStack != 0) mods.More.Add(new(spent * mods.ComboDamagePerStack));
        if (mods.ComboAreaPerStack == 0 || GemOf(id) is not { } gem) return;
        mods.AreaIncrease += spent * mods.ComboAreaPerStack;
        // Recalculate from the base radius so all area modifiers are rounded together.
        int level = InstanceGemsPoe2.SupportedLevel(gem.Gem, EquippedLevel(gem.Gem, gem.Level), mods);
        combat = InstanceGemsPoe2.Supported(gem.Gem.At(level)?.Combat, mods);
    }
}
