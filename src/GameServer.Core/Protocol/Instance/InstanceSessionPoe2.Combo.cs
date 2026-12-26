namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private sealed class Finisher(int required)
    {
        public readonly int Required = required;
        public int Count;
        public double Expires;
    }

    // Combo belongs to each supported skill, not to the character or the monster.
    private readonly Dictionary<uint, Finisher> _finishers = [];

    private void RefreshFinisher(byte slot)
    {
        uint id = InstanceGemsPoe2.FirstGemSkillId + slot;
        _finishers.Remove(id);
        int required = GemModifiers(id).ComboRequired;
        if (required > 0)
            _finishers[id] = new(required);
    }

    private void GainCombo(uint source, double now)
    {
        foreach (var (id, finisher) in _finishers)
        {
            if (source == id || AttackRefused(id)) continue;
            if (now >= finisher.Expires) finisher.Count = 0;
            finisher.Count = Math.Min(finisher.Count + 1, finisher.Required);
            finisher.Expires = now + 6;
        }
    }

    // The target, ground and held paths all check the same gate before mana or an action echo.
    private bool PayAttack(uint id, double now, out byte[][] sent)
    {
        if (!_finishers.TryGetValue(id, out var finisher)) return SpendMana(id, out sent);
        sent = [];
        if (now >= finisher.Expires || finisher.Count < finisher.Required || !SpendMana(id, out sent)) return false;
        finisher.Count = 0;
        return true;
    }
}
