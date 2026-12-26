using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Contagion's purple wisps, from the monster that died to each one it spreads to (PoE2 1.0.1, exe addresses of that build;
/// PORTING-POE2.md "Contagion's wisps"). They are the effect pack ContagionSpread, played on the new victim; its particles
/// start at the object named by one of the victim's GEAL variables. The client starts neither by itself. And the burst on the
/// enemy a cast afflicts, which the client plays by itself, on an enemy of its own choice.
/// </summary>
public static class InstanceContagionPoe2
{
    /// <summary>S→C <b>0x322</b> on 1.0.1 (the code's 0x2fe): an object's GEAL variables. The factory <c>0x142586090</c> gives
    /// 0x31d, 0x320, 0x321 and 0x322 one class; the handler <c>0x142531fb0</c> sends only 0x322 to the variables' reader
    /// <c>0x1421ae3f0</c>.</summary>
    public const ushort ObjectVariablesId = 0x2fe;

    /// <summary>S→C <b>0x323</b> on 1.0.1 (the code's 0x2ff): starts a GameObjectTasks task on an object (handler case
    /// <c>0x1425336c0</c>, the object's task list <c>0x1421bf860</c>).</summary>
    public const ushort StartTaskId = 0x2ff;

    /// <summary>The variable the particles' <c>contagionSpreadSourcePosition</c> is read from (<c>0x1419402a0</c>): an object,
    /// whose <c>root</c> bone they start at. Only its hash is in the client.</summary>
    public const uint SourceVariable = 0xc79154f7;

    /// <summary>GameObjectTasks AddEffectPack (HASH16) and MiscEffectPacks ContagionSpread (row 784, contagion_Spread.epk, 2 s).</summary>
    public const ushort AddEffectPackTask = 0x2d87, SpreadPack = 784;

    /// <summary>Tells the client which object the victim's wisps come from: u8 1 variable, then u32 LE its hash, u8 0, u8 1 value,
    /// u8 type 1 (objects), u32 LE the object.</summary>
    public static byte[] Source(uint victim, uint from)
    {
        var w = Header(ObjectVariablesId, victim);
        InstanceProtocol.CompactUInt(w, 12);
        return w.U8(1).Bytes(BitConverter.GetBytes(SourceVariable)).U8(0).U8(1).U8(1).Bytes(BitConverter.GetBytes(from)).ToArray();
    }

    /// <summary>Plays ContagionSpread on the victim, after <see cref="Source"/>: u16 task, u16 length (not a compact one), then
    /// the task's own reader <c>0x141b28f70</c>: u8 flags (1: a pack follows; 2, 4, 8: a duration, an elapsed time and a delay as f32,
    /// not sent: the row's duration), u32 LE the row + 1.</summary>
    public static byte[] Play(uint victim) => Pack(victim, SpreadPack);

    /// <summary>MiscEffectPacks ContagionApply (row 783, contagion_Apply.epk, 1 s): the burst on the enemy the cast afflicts.</summary>
    public const ushort ApplyPack = 783;

    /// <summary>Plays ContagionApply on the enemy a cast has afflicted, in place of the client's own (<see cref="NoClientPick"/>).</summary>
    public static byte[] Apply(uint victim) => Pack(victim, ApplyPack);

    /// <summary>contagion_number_of_additional_targets on 1.0.1 (Stats row 19382 + 1).</summary>
    public const uint AdditionalTargetsStat = 0x4bb7;

    /// <summary>
    /// Stops the client from drawing ContagionApply on an enemy of its own choice. Its Contagion action (contact event,
    /// <c>0x141e444d0</c>) does not read the object the 0x1c8 names: of the enemies within 20 cells of the 0x1c8's cell it takes
    /// the first 1 + this stat, those without the caster's Contagion first, then the most Essence Drains, the lowest life in
    /// percent, and a random number. The server's 0x1eb is there just before that event, so the afflicted enemy came last.
    /// At -1 it takes none. The stat goes to the player: a skill's lookup (<c>0x142b77100</c>) falls back on its owner's
    /// stats, and a stat in the skill's own record may show in its tooltip ("targets -1 additional Enemies").
    /// </summary>
    public static IEnumerable<byte[]> NoClientPick(uint player) => InstanceCombatPoe2.PlayerStatsUpdate(player, [(AdditionalTargetsStat, -1)]);

    private static byte[] Pack(uint victim, ushort row) => Header(StartTaskId, victim)
        .U16(AddEffectPackTask).U16(5).U8(1).Bytes(BitConverter.GetBytes(row + 1)).ToArray();

    private static LoginWriter Header(ushort id, uint target) => new LoginWriter().U16(id).U32(target).U32(0).U8(0).U16(0);
}
