using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

// Magic and rare monsters (PORTING-POE2.md, wave 49). Their life, attack, walk and experience are already in the
// monster (Poe2MonsterRarity.With); their item quantity and rarity go into the drop's context (DropLoot, wave 67).
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The rarity of the i-th monster.</summary>
    public MonsterRarity MonsterRarityOf(int i) { lock (_lock) return _monsters[i].Rolled?.Rarity ?? MonsterRarity.Normal; }
}
