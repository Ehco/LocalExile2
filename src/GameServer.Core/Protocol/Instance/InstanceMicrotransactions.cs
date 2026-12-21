using System.Buffers.Binary;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;
public static class InstanceMicrotransactions
{
    /// <summary>
    /// One owned microtransaction, in wire order. <paramref name="MtxTypeHash"/> lands at +0x04 and is the key the
    /// panel's row build resolves in the UI context's catalogue (<c>0x142222170</c>, a <c>MtxTypes</c> HASH32): a value
    /// that is not in it leaves a null and the row layout faults (live 2026-10-22). <paramref name="Id"/> is the
    /// record's own id at +0x00, the key the model upserts and removes by, so it has to be unique per record.
    /// <paramref name="Qword"/> lands at +0x10 (carried into the row's display item) and
    /// <paramref name="Flags8"/>/<paramref name="Flags9"/> at +0x08/+0x09 (unknown).
    /// </summary>
    public sealed record Record(uint MtxTypeHash, uint Id, string Name = "", string Description = "",
        ulong Qword = 0, byte Flags8 = 0, byte Flags9 = 0);

    /// <summary>The flags byte of a message: bit 0 → +0x70, bit 1 → +0x71, bit 2 → +0x72. A fresh object has 1.</summary>
    public const byte DefaultFlags = 1;
    public const byte Records = 0;
    public const byte StoreOwned = 1;
    public const byte StoreSecond = 3;
    [Flags]
    public enum Lists : byte
    {
        /// <summary>0x1f4 with <see cref="InstanceMicrotransactions.Records"/>.</summary>
        Records = 1,
        /// <summary>0x1f4 with <see cref="InstanceMicrotransactions.StoreOwned"/>.</summary>
        StoreOwned = 2,
        /// <summary>0x1f5 without the guild bit.</summary>
        Hideouts = 4,
        /// <summary>0x1f4 with <see cref="InstanceMicrotransactions.StoreSecond"/>.</summary>
        GuildStore = 8,
        /// <summary>0x1f5 with the guild bit.</summary>
        GuildHideouts = 0x10,
    }
}
