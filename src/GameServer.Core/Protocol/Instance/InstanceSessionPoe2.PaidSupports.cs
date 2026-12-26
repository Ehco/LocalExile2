using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // Operate on the individual cast, never during preview, preparation, or projectile hits.
    private List<byte[]> PaidSupportEffects(SkillModifiers m, (int X, int Y) from, double now)
    {
        var sent = new List<byte[]>();
        if (m.SacrificeLife > 0 || m.PoolLoss > 0 || m.RageLossPerFive > 0)
        {
            int Loss(int pool, int percent) => (int)(pool * Math.Clamp(percent, 0, 100) / 100d);
            int life = Loss(_playerLife, m.PoolLoss + m.SacrificeLife + RageAt(now) / 5 * m.RageLossPerFive);
            int mana = Loss(_playerMana, m.PoolLoss);
            int shield = Loss(_playerEnergyShield, m.PoolLoss);
            if (_playerLife > 0) _playerLife = Math.Max(1, _playerLife - life);
            _playerMana -= mana;
            _playerEnergyShield -= shield;
            CheckLowMana(_playerMana + mana, now);
            if (life > 0) sent.Add(InstanceCombatPoe2.LifeUpdate(PlayerId, _playerLife));
            if (mana > 0) sent.Add(InstanceCombatPoe2.LifeUpdate(PlayerId, _playerMana, InstanceCombatPoe2.ManaPool));
            if (shield > 0) sent.Add(InstanceCombatPoe2.LifeUpdate(PlayerId, _playerEnergyShield, InstanceCombatPoe2.EnergyShieldPool));
        }
        if (m.CorpseLimit > 0) sent.AddRange(ConsumeSupportCorpses(m, from, now));
        if (m.PactPercent > 0 && m.PactDamage > 0)
        {
            int cost = (int)Math.Ceiling(_maximumLife * (m.PactPercent / 100.0));
            // Approximate "nearby" with the existing corpse interaction radius.
            var donor = _minions.Where(p => p.Device is null && !p.Untargetable && p.Expires > now && p.Life >= cost)
                .Select(p => (Pet: p, Range: Distance(from, MinionCell(p, now))))
                .Where(p => p.Range <= CorpsePickCells)
                .OrderBy(p => p.Range).ThenBy(p => p.Pet.Id).Select(p => p.Pet).FirstOrDefault();
            if (cost > 0 && donor is not null)
            {
                donor.Life -= cost;
                if (donor.Life == 0) sent.AddRange(Unsummon(_minions.IndexOf(donor), now));
                else sent.Add(InstanceCombatPoe2.LifeUpdate(donor.Id, donor.Life));
                m.More.Add(new(m.PactDamage));
            }
        }
        if (m.LifeFlaskPercent > 0 && m.BleedPerCharge > 0)
        {
            int used = DrainCharges(Poe2FlaskRules.Kind.Life, m.LifeFlaskPercent, sent);
            if (used > 0) m.AilmentEffectMore[AilmentPoe2.Bleed] = m.AilmentEffectMore.GetValueOrDefault(AilmentPoe2.Bleed, 1)
                * (1 + used * m.BleedPerCharge / 100.0);
        }
        if (m.ManaFlaskPercent > 0 && m.LightningPerCharge > 0)
        {
            int used = DrainCharges(Poe2FlaskRules.Kind.Mana, m.ManaFlaskPercent, sent);
            var key = ((DamageType?)null, DamageType.Lightning);
            if (used > 0) m.Gain[key] = m.Gain.GetValueOrDefault(key) + used * m.LightningPerCharge;
        }
        return sent;
    }

    // Whole charges only. A partial flask grants only what it actually loses. This is not
    // drinking the flask: no healing, recovery buff, or charm activation.
    private int DrainCharges(Poe2FlaskRules.Kind kind, int percent, List<byte[]> sent)
    {
        foreach (var entry in _flasks.Items)
        {
            if (_itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { Flask: { } flask } type
                || Poe2FlaskRules.KindOf(flask) != kind) continue;
            int max = FlaskMaxCharges(entry, type, flask);
            int used = Math.Min(entry.Item.Charges, max * percent / 100);
            if (used <= 0 || _flasks.Replace(entry.Id, entry.Item with { Charges = entry.Item.Charges - used }) is not { } change) return 0;
            sent.Add(change);
            return used;
        }
        return 0;
    }
}
