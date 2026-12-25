using GameServer.Core.Modding;
using GameServer.Core.World;

/// <summary>The sample mod: greets the player, answers /hello and doubles the gold monsters drop.</summary>
public sealed class HelloMod : Mod
{
    private int _kills;

    public override void OnEnter(IModSession session) => session.Say($"Hello {session.Character}! Type /hello.");

    public override bool OnCommand(IModSession session, string command, string arguments)
    {
        if (command != "hello") return false;
        session.Say($"{_kills} kills since the mod was loaded. You are at {session.Position} in {session.AreaId} with {session.Gold} gold.");
        return true;
    }

    public override void OnKill(IModSession session, ModKill kill)
    {
        _kills++;
        for (int i = 0; i < kill.Drops.Count; i++)
            if (session.TypeOf(kill.Drops[i]) == Poe2Items.GoldCoin)
                kill.Drops[i] = kill.Drops[i] with { StackSize = (ushort)Math.Min(ushort.MaxValue, kill.Drops[i].StackSize * 2) };
    }
}
