using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The skill gem a shield carries in its Mods component (PORTING-POE2.md, "Raise Shield"). The client's skill panel
/// (SkillGemPanel, 0x140bfae10 on 1.0.1) does not list the Actor's skills: for each worn item it makes a row per skill gem
/// nested in the item's Mods, so without one Raise Shield has no row. The shield's display implicit says which shields
/// grant it. The gem is written with the item and not kept in it: every shield has it, saved ones too.
/// </summary>
internal static class Poe2Shields
{
    // ShieldImplicitDisplayRaiseShield1 (Mods HASH16), and Metadata/Items/Gem/SkillGemShieldBlock with its art.
    internal const ushort RaiseShieldImplicitHash = 50721;
    private const ushort RaiseShieldVisualIdentity = 44893;

    /// <summary>The nested Raise Shield gem of a shield that grants it, else null. Level 1 (experience 0) and no support
    /// sockets: the server supports neither more levels nor supports on it yet.</summary>
    internal static Item? RaiseShieldGem(Item item)
    {
        if (!Poe2Build.Is101) return null;
        foreach (var mod in item.Mods)
            if (mod.Section == ModSection.Implicit && mod.Hash == RaiseShieldImplicitHash)
                return new Item(InstanceSessionPoe2.RaiseShieldGemHash, ["Base", "SkillGem", "Quality", "Sockets"], RaiseShieldVisualIdentity);
        return null;
    }
}
