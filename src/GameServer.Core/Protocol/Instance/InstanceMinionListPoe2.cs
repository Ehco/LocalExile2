using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The player's list of its own minions, from which the client draws the minion frames: one icon per skill with the number
/// alive (PoE2 1.0.1, exe addresses of that build; PORTING-POE2.md "The number of active minions"). It is a part of the
/// Actor's update (S→C 0x2f9; reader <c>0x142546a10</c>, list <c>0x1425403c0</c>, applied by <c>0x142540740</c>). The
/// player's creation sends none, so the client's list starts empty.
/// </summary>
public static class InstanceMinionListPoe2
{
    /// <summary>The Actor update's flag for the list (0x04 is the skills', <see cref="InstanceGemsPoe2.ActorHasSkills"/>).</summary>
    public const byte HasMinions = 0x08;

    /// <summary>Two values before the list, which the client keeps at the manager's +8 and +0xc; this is what its constructor
    /// gives both. One is read for the skill_eternal_march_* stats, where this means none; no reader of the other was found.</summary>
    public const uint NoValue = 0x7fffffff;

    /// <summary>What a change does: a new entry, or the removal of the one with its id.</summary>
    public const byte Add = 0, Remove = 1;

    /// <summary>A change of the list. <paramref name="Id"/> is the minion's object and also the entry's own id (unique, not 0);
    /// <paramref name="Type"/> its MinionType row.</summary>
    public sealed record Change(uint Id, uint SkillId, uint Type, bool Removed = false);

    /// <summary>MinionType's rows on 1.0.1. The client looks a row up without a check, so no row past these is ever sent.</summary>
    public const int TypeCount = 122;

    /// <summary>The MinionType row of a minion's variety, as its skill's GrantedEffects row names it (Raging Spirits' names none:
    /// by the row's name); null for a variety no skill here summons, which stays out of the list.</summary>
    public static uint? TypeOf(string varietyId) =>
        varietyId == Poe2Monsters.UnearthMinion ? 72                    // SkeletalConstruct
        : varietyId == Poe2SkillKinds.RagingSpirit ? 19                 // RagingSpiritMinion
        : Poe2SkillKinds.IsSkeleton(varietyId) ? 9                      // SkeletonMinion
        : varietyId == Poe2SkillKinds.Of("RaiseZombiePlayer")?.Variety ? 7              // ZombieMinion
        : varietyId == Poe2SkillKinds.Of("SummonInfernalHoundPlayer")?.Variety ? 59     // InfernalFamiliar
        : null;

    /// <summary>The changes, in order: u8 flags, the two values, u16 count, and per change u32 object, u32 skill, u16 action
    /// (compared for one other skill only: 0), u32 MinionType row, u8 (1 plays an event on the minion when it is removed: 0),
    /// u32 entry, u8 what it does. All little-endian.</summary>
    public static byte[] Update(uint playerId, IReadOnlyList<Change> changes)
    {
        var w = new BlobWriter().U8(HasMinions).U32(NoValue).U32(NoValue).U16(checked((ushort)changes.Count));
        foreach (var c in changes)
            w.U32(c.Id).U32(c.SkillId).U16(0).U32(c.Type).U8(0).U32(c.Id).U8(c.Removed ? Remove : Add);
        return InstanceProgressionPoe2.ComponentUpdate(playerId, InstanceGemsPoe2.ActorComponent, w.ToArray());
    }
}
