using System.Buffers.Binary;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using static GameServer.Core.Protocol.Instance.InstanceSessionPoe2;

namespace GameServer.Core.Tests;

public class GamepadSkillBarPoe2Tests
{
    static readonly GrantedSkillPoe2[] Skills = [new(Poe2StartingSkills.PunchId, 0, 0), new(Poe2StartingSkills.WeaponAttackId, 440, 400)];

    static InstanceSessionPoe2 Session(List<int> saved, IEnumerable<int>? bar = null) =>
        new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, Skills: Skills), skillSlots: bar,
            onSkillSlots: slots => { saved.Clear(); saved.AddRange(slots); }) { WaitForClient = false };

    static ushort Id(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m);

    // The skill on each slot of the last skill list sent, and the interact button.
    static (Dictionary<int, uint> Slots, byte? Interact) Bar(IEnumerable<byte[]> messages)
    {
        var slots = new Dictionary<int, uint>();
        byte? interact = null;
        foreach (var m in messages)
        {
            if (Id(m) == SetInteractButtonId) interact = m[3];
            if (Id(m) != InstanceProtocolPoe2.SkillListId) continue;
            for (int i = 0, at = 5; i < m[4]; i++, at += 64)
                for (int slot = 0; slot < 40; slot++)
                    if ((m[at + 5 + slot / 8] >> slot % 8 & 1) != 0) slots[slot] = BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(at));
        }
        return (slots, interact);
    }

    [Fact]
    public void A_new_character_can_attack_dodge_and_interact_with_a_gamepad()
    {
        var (slots, interact) = Bar(Session([]).EnterWorld());
        if (!Poe2Build.Is101) { Assert.Empty(slots); Assert.Null(interact); return; }
        Assert.Equal(Poe2StartingSkills.WeaponAttackId, slots[2]);
        Assert.Equal(Poe2StartingSkills.WeaponAttackId, slots[FirstPadSlot + (int)PadButton.X]);
        Assert.Equal(0x80080400u, slots[FirstPadSlot + (int)PadButton.B]);
        Assert.Equal((byte)PadButton.A, interact);
    }

    [Fact]
    public void A_changed_bar_is_saved_and_comes_back()
    {
        if (!Poe2Build.Is101) return;
        var saved = new List<int>();
        var session = Session(saved);
        session.EnterWorld();
        session.Handle([0x00, 0x9a, 0, 0, 0, 0, 0, 0, 0, 0, 0], 0);
        Assert.Equal([0x00, 0x6a, 0, 5], Assert.Single(session.Handle([0x00, 0x5d, 0, 5], 0)));
        Assert.NotEmpty(session.Handle([0x00, 0x5c, 0, 20, 0x80, 0x08, 0x05, 0x00], 0));   // the map on A
        var (slots, interact) = Bar(Session([], saved).EnterWorld());
        Assert.Equal(PadActionId(PadAction.ToggleMap), slots[20]);
        Assert.Equal(InstanceSessionPoe2.ClickMoveSkill, slots[0]);
        Assert.Equal((byte)5, interact);
    }
}
