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

    // Expected 1.0.1 defaults for a bare-handed player. Check the entire list including
    // unbound pad actions. Learning a gem later must leave existing bindings alone.
    internal const ulong PunchSlots = (1UL << 2) | (1UL << 14) | (1UL << 17);
    internal static byte[] UnarmedList(IEnumerable<uint> skills, bool moveBound = false)
    {
        var rows = skills.Select(id => (id, Poe2Build.Is101 && id == 0x102 ? PunchSlots : 0UL)).ToList();
        rows.Add((0x20002909u, moveBound || Poe2Build.Is101 ? 1UL : 0UL));
        if (Poe2Build.Is101)
        {
            for (uint row = 2; row <= 27; row++)
            {
                if (row == 12) continue; // Interact has its own message.
                ulong mask = row switch
                {
                    2 => 1UL << 21, 3 => 1UL << 23, 4 => 1UL << 19, 5 => 1UL << 22, 6 => 1UL << 24, _ => 0
                };
                rows.Add((0x80080000u | row << 8, mask));
            }
        }
        return InstanceProtocolPoe2.SkillList([.. rows.OrderBy(row => row.Item1)]);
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
    public void Existing_keyboard_bindings_survive_the_first_gamepad_login()
    {
        var saved = new List<int>();
        var session = Session(saved, [0x05000104]);
        var (slots, button) = Bar(session.Handle([0x00, 0x9a, 0, 0, 0, 0, 0, 0, 0, 0, 0], 0));
        Assert.Equal(0x104u, slots[5]);
        Assert.DoesNotContain(2, slots.Keys);
        Assert.Empty(saved);
        if (Poe2Build.Is101)
        {
            Assert.Equal((byte)7, button);
            Assert.Equal(0x104u, slots[14]);
            Assert.Empty(session.Handle([0x00, 0x5d, 0, 24], 1));
            Assert.Empty(session.Handle([0x00, 0x5c, 0, 37, 0, 0, 1, 4], 2));
            Assert.Empty(saved);
            Assert.Single(session.Handle([0x00, 0x5d, 0, 6], 3));
            var restored = Bar(Session([], saved).EnterWorld());
            Assert.Equal((byte)6, restored.Interact);
            Assert.Equal(slots, restored.Slots);
        }
        else
        {
            Assert.Null(button);
            Assert.Single(slots);
            Assert.Empty(session.Handle([0x00, 0x5d, 0, 6], 1));
            Assert.Empty(saved);
        }
    }

    [Fact]
    public void A_keyboard_edit_preserves_the_saved_pad_action_across_profiles()
    {
        var saved = new List<int>();
        var session = Session(saved, [0x13fd0004, 0x3f000007]);
        session.Handle([0x00, 0x9a, 0, 0, 0, 0, 0, 0, 0, 0, 0], 0);
        Assert.Single(session.Handle([0x00, 0x5c, 0, 5, 0, 0, 1, 4], 1));
        Assert.Equal([0x05000104, 0x13fd0004, 0x3f000007], saved);
        var (slots, interact) = Bar(Session([], saved).EnterWorld());
        Assert.Equal(0x104u, slots[5]);
        Assert.Equal(Poe2Build.Is101, slots.ContainsKey(19));
        Assert.Equal(Poe2Build.Is101 ? (byte)7 : (byte?)null, interact);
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
