using GameServer.Core.Modding;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

/// <summary>Magic, rare and unique items from monsters and chests drop identified.</summary>
public sealed class IdentifiedDrops : Mod
{
    public override void OnDrops(IModSession session, List<Item> drops)
    {
        for (int i = 0; i < drops.Count; i++) drops[i] = Poe2Currency.Identify(drops[i]) ?? drops[i];
    }
}
