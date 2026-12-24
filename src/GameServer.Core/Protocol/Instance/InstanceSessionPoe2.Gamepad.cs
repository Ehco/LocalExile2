using System.Buffers.Binary;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The skill bar a character starts with, and the gamepad's part of it (decoded statically on client 1.0.1, built
/// 2026-12-23). The bar has 37 slots: 0-12 are the keyboard's use_bound_skill1-13, 13-36 the gamepad's
/// use_gamepad_bound_skill1-24 (0x1401dd400), its twelve buttons (<see cref="PadButton"/>, table 0x14404d170) in the
/// primary and then in the secondary set. The other things a button can do (drink a flask, dodge ...: rows of
/// GamepadButtonBindAction) are entries of the same skill list, with the ids <see cref="PadActionId"/> makes; the
/// client only binds ids the list has (0x142536cf0). Interact is the exception: its button is a field of its own,
/// asked for with C→S 0x5d and set with S→C 0x6a. A client without any of this cannot attack, dodge or talk with a gamepad.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>A gamepad button's place in each of the two sets.</summary>
    public enum PadButton : byte { RB, RT, LB, LT, X, Y, B, A, Left, Up, Right, Down }

    /// <summary>GamepadButtonBindAction rows + 1.</summary>
    public enum PadAction : byte { LifeFlask = 2, ManaFlask = 3, DodgeRoll = 4, ToggleMap = 5, TownPortal = 6, Interact = 12, Last = 27 }

    public const byte FirstPadSlot = 13, PadSlotCount = 24;

    // Whether the last skill used came from a gamepad: the use's u8 after the flags is the button (live 2026-12-24 on 1.0.1:
    // 1 for RT, 5 for Y), 0xff with a mouse and for the dodge roll and the interaction.
    private bool _gamepadUse;

    private void NoteGamepad(ReadOnlySpan<byte> message)
    {
        if (InstanceSkillsPoe2.ReadUseSkill(message, out _) is { SkillId: not Poe2StartingSkills.DodgeRollId and < 0x20000000 } use)
            _gamepadUse = use.Sequence < PadSlotCount;
    }

    // The 0x1c8 flags of an action at the ground. A gamepad has no cursor: it aims 30 to 80 cells away along the stick, and
    // the client ran there before it attacked (live 2026-12-24: 66 cells at walking speed, the stick turning all the
    // while). Its own rule for a gamepad is to stand without an enemy as the target (0x141c21450,
    // console_enable_chase_without_target_enemy), in a mode of the Player component (+0x44f, 2 or 3) not sent here.
    private ushort GroundFlags(ushort flags) => _gamepadUse ? (ushort)(flags | InstanceSkillsPoe2.InPlaceFlag) : flags;

    /// <summary>C→S 0x5d (wire 0x68, built at 0x140338ce4): u8 route, u8 the button to interact with (0-23). The client
    /// waits for the answer <see cref="SetInteractButtonId"/>.</summary>
    public const ushort BindInteractId = 0x5d;

    /// <summary>S→C 0x6a (wire 0x75; the local player's case at 0x1424ffce4 stores the byte at +0x7cb0): u8 route, u8 button.</summary>
    public const ushort SetInteractButtonId = 0x6a;

    /// <summary>The skill list id of a gamepad action, as the client makes it (0x14250c930).</summary>
    public static uint PadActionId(PadAction action) => 0x80080000u | (uint)action << 8;

    // UseBoundSkill (1) is a slot with a skill, and Interact has its own field.
    // A keyboard edit on an older profile must preserve any controller bindings in the save.
    private static readonly uint[] SavedPadActionIds =
        [.. Enumerable.Range(2, (int)PadAction.Last - 1).Where(a => a != (int)PadAction.Interact).Select(a => PadActionId((PadAction)a))];
    private static readonly uint[] PadActionIds = Poe2Build.Is101 ? SavedPadActionIds : [];

    // Saved like the other slots (slot << 24 | 24 bits): an action under a code of its own, the interact button in a slot
    // the bar does not have.
    private const uint SavedPadAction = 0xfd0000;
    private const byte SavedInteractSlot = 0x3f;

    private byte? _interactButton;

    private static uint SavedSkill(uint id) =>
        id == ClickMoveSkill ? SavedMove : SavedPadActionIds.Contains(id) ? SavedPadAction | id >> 8 & 0xff : id;

    private static uint RestoredSkill(uint saved) =>
        saved == SavedMove ? ClickMoveSkill : (saved & 0xffff00) == SavedPadAction ? PadActionId((PadAction)(saved & 0xff)) : saved;

    private void SaveSkillBar() => _onSkillSlots?.Invoke([.. _slots.Select(s => (int)((uint)s.Key << 24 | SavedSkill(s.Value)))
        .Concat(_interactButton is { } button ? [SavedInteractSlot << 24 | button] : []).Order()]);

    private static byte PadSlot(PadButton button) => (byte)(FirstPadSlot + (byte)button);

    // Ours: a character without a saved bar gets its attack, first gem skill, dodge roll and flasks on buttons.
    private void DefaultSkillBar()
    {
        if (!Poe2Build.Is101 || _interactButton is not null) return;
        _interactButton = (byte)PadButton.A;
        if (_slots.Keys.Any(slot => slot >= FirstPadSlot)) return;
        var skills = (_player.Skills ?? []).Select(s => s.Id).ToHashSet();
        uint attack = skills.Contains(Poe2StartingSkills.WeaponAttackId) ? Poe2StartingSkills.WeaponAttackId : Poe2StartingSkills.PunchId;
        uint gem = skills.Where(id => id >= InstanceGemsPoe2.FirstGemSkillId).Order().FirstOrDefault();
        void Bind(byte slot, uint id) { if (id != 0) _slots[slot] = id; }
        // Left mouse button, right mouse button and Q.
        if (_slots.Count == 0)
        {
            Bind(0, ClickMoveSkill);
            Bind(2, attack);
            Bind(3, gem);
        }
        Bind(PadSlot(PadButton.X), attack);
        Bind(PadSlot(PadButton.RT), attack);
        Bind(PadSlot(PadButton.Y), gem);
        Bind(PadSlot(PadButton.B), PadActionId(PadAction.DodgeRoll));
        Bind(PadSlot(PadButton.Left), PadActionId(PadAction.LifeFlask));
        Bind(PadSlot(PadButton.Right), PadActionId(PadAction.ManaFlask));
        Bind(PadSlot(PadButton.Up), PadActionId(PadAction.ToggleMap));
        Bind(PadSlot(PadButton.Down), PadActionId(PadAction.TownPortal));
    }

    // The whole bar, on entering.
    private IEnumerable<byte[]> SkillBarMessages()
    {
        DefaultSkillBar();
        yield return FullSkillList(SkillIds);
        if (Poe2Build.Is101 && _interactButton is { } button) yield return SetInteractButton(button);
    }

    public static byte[] SetInteractButton(byte button) =>
        new LoginWriter().U16(SetInteractButtonId).U8(0).U8(button).ToArray();

    /// <summary>The button of a C→S <see cref="BindInteractId"/>; null for any other message.</summary>
    public static byte? ReadBindInteract(ReadOnlySpan<byte> m) =>
        m.Length >= 4 && BinaryPrimitives.ReadUInt16BigEndian(m) == BindInteractId && m[3] < PadSlotCount ? m[3] : null;

    private IReadOnlyList<byte[]> BindInteract(byte button)
    {
        _interactButton = button;
        SaveSkillBar();
        return [SetInteractButton(button)];
    }
}
