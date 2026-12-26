using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // Every currently socketed clip has its own expiry and loses the bonus on ordinary reload.
    private readonly Dictionary<uint, (int Row, double Until, int Damage)> _empoweredClips = [];

    private IReadOnlyList<byte[]> EmergencyReload(uint id, Poe2Gems.Gem gem, int level, byte[] echo, double now)
    {
        var stats = SkillCooldownPoe2.SkillStats(gem, level);
        if (_player.Skills?.FirstOrDefault(s => s.Id == id) is not { } skill
            || !AttacksPoe2.WeaponAllows(gem, AttackPoe2.WieldableOf(skill))
            || !stats.TryGetValue("base_osm_duration", out int ms) || ms <= 0
            || !stats.TryGetValue("emergency_reload_damage_+%_final", out int damage)) return [];
        var clips = new List<(uint Id, int Row, int Count)>();
        foreach (var slot in _gems.Keys)
        {
            uint ammo = InstanceGemsPoe2.FirstGemSkillId + slot;
            if (GemAttackOf(ammo) is not { Combat.Shot: { } shot } g || AttackRefused(ammo)
                || AttacksPoe2.ShapeOf(g.Gem, g.Combat) != AttackShapePoe2.Ammo) continue;
            clips.Add((ammo, g.Gem.Row, Math.Max(1, shot.Bolts + GemModifiers(ammo).ExtraBolts)));
        }
        if (clips.Count == 0 || !PayNativeUse(id, now, out var paid)) return [];
        CancelAttack(now);
        double until = now + ms * GemModifiers(id).DurationMultiplier / 1000;
        foreach (var clip in clips)
        {
            if (_reloadedAt.Remove(clip.Id, out var at) && at == _attackFreeAt && at > now) _attackFreeAt = now;
            _bolts[clip.Id] = clip.Count;
            _empoweredClips[clip.Id] = (clip.Row, until, damage);
        }
        return [echo, .. paid];
    }
}
