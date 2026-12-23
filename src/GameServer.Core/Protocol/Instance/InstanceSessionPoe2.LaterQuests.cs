using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The Act 2 and Act 3 quest triggers of wave 103 (the quest audit; <see cref="Poe2LaterQuests"/>): the quest bosses'
/// seen and kill flags, their quest item drops, the flags a hand-over implies, items handed over without a used flag,
/// the Act 3 forced dialogues, the caravan stops' flags and the Water Goddess' burning. Only with Game_POE2_LATER_ACTS=1 (LaterActsTravel), as the
/// areas they belong to.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether the Act 2/3 quest triggers run: with the later acts (Game_POE2_LATER_ACTS=1).</summary>
    private bool LaterActsQuests => LaterActsTravel;

    private IEnumerable<string> LaterBossSeenFlags(int monster) =>
        LaterActsQuests ? Poe2LaterQuests.SeenFlags(_monsters[monster].VarietyId) : [];

    private IEnumerable<string> LaterBossKillFlags(int monster) =>
        LaterActsQuests ? Poe2LaterQuests.KillFlags(_monsters[monster].VarietyId) : [];

    // An Act 2/3 boss's quest item, once (as Act 1's, Poe2Drops.BossQuestItem).
    private Item? LaterBossQuestItem(string varietyId) =>
        LaterActsQuests && Poe2LaterQuests.BossQuestItems.TryGetValue(varietyId, out var id) && _itemTypes.TryGetValue(id, out var type)
            && !HadQuestItem(id) && !Poe2LaterQuests.HandedOver.Any(h => h.Value == id && _questFlags.Contains(h.Key)) ? Poe2Items.Create(type) : null;

    // The flags being set with the ones they imply (Zarka's ZarkaA2RubyReceived uses the Flame Ruby ...).
    private IEnumerable<string> WithLaterImplied(IEnumerable<string> flags) =>
        LaterActsQuests ? Poe2LaterQuests.WithImplied(flags) : flags;

    // Quest items a dialogue flag takes although their used flag is not that flag (the Hammer of Kamasa to Oswald).
    private List<byte[]> HandOverLaterItems(IReadOnlyList<string> added)
    {
        var sent = new List<byte[]>();
        if (!LaterActsQuests) return sent;
        foreach (string flag in added)
        {
            if (!Poe2LaterQuests.HandedOver.TryGetValue(flag, out var itemId) || !_itemTypes.TryGetValue(itemId, out var type)) continue;
            foreach (var entry in _mainInventory.Items.Where(e => e.Item.TypeHash == type.Hash).ToList())
                if (_mainInventory.Remove(entry.Id) is { } removed) sent.Add(removed);
            if (_quests.QuestItemOf(itemId) is { } quest) _questFlags.Remove(quest.Held);
        }
        if (sent.Count > 0) ItemsChanged();
        return sent;
    }

    // The Act 3 ForceInteractWithNPC globals (alva_chamber, doryani_chamber), by the NPC type name they name.
    private string? LaterForcedNpc(string? script) =>
        LaterActsQuests ? Poe2QuestTriggers.ForcedGlobal(script) is { } global ? Poe2LaterQuests.ForcedNpcTypes.GetValueOrDefault(global) : null : null;

    // A caravan stop with a quest flag (CaravanStops +0x28: InSandstormTown, InQuarry) sets it when the caravan goes
    // there: the flag says where the caravan stands ("You have returned to the Sandstorm. Use the Horn of the Vastiri"),
    // and nothing else sets it.
    private IEnumerable<byte[]> CaravanStopFlags(int stop) =>
        Poe2Travel.Current?.At(stop) is { QuestFlag: { } flag } ? SetQuestFlags([flag]) : [];

    // When the Essence of Water may fall: at once on a later entry, burn_01's length after the click that lit her.
    private double _essenceAt;
    private bool _essenceFell;

    // "Ignite the Goddess" (Poe2LaterQuests.GoddessBurn), once, after her plea: it goes, and the flag burns her.
    private IEnumerable<byte[]> IgniteGoddess(int i, double now)
    {
        var use = Poe2QuestObjects.Uses[Poe2LaterQuests.GoddessBurn];
        if (!LaterActsQuests || !use.Requires.All(_questFlags.Contains) || use.Excludes.Any(_questFlags.Contains)) yield break;
        _essenceAt = now + Poe2LaterQuests.GoddessBurnMs / 1000.0;
        yield return InstanceProtocolPoe2.RemoveObject(ServerObjectId(i));
        foreach (var m in SetQuestFlags(use.Sets)) yield return m;
    }

    // The Essence of Water, once she has burned and the player is by her. One left on the ground is gone with the area,
    // so a later entry drops it again until the character has had it (DropQuestItemAt).
    private IEnumerable<byte[]> EssenceTick(double now)
    {
        if (!LaterActsQuests || _essenceFell || now < _essenceAt || !_questFlags.Contains(Poe2LaterQuests.GoddessBurned)) yield break;
        if (Array.Find(_objects, o => Poe2LaterQuests.Goddesses.Contains(o.TypePath, StringComparer.OrdinalIgnoreCase)) is not { } goddess
            || !_itemTypes.ContainsKey(Poe2LaterQuests.Essence)) yield break;
        var player = Walk.Cell(now);
        double dx = player.X - goddess.GridX, dy = player.Y - goddess.GridY, distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance > Poe2LaterQuests.EssenceRadius) yield break;
        _essenceFell = true;
        // She stands on an altar: the first walkable cell from her towards the player, else the player's own.
        var cell = player;
        for (int step = 0; step < distance; step++)
        {
            int x = goddess.GridX + (int)Math.Round(dx * step / distance), y = goddess.GridY + (int)Math.Round(dy * step / distance);
            if (!WalkableCell(x, y)) continue;
            cell = (x, y);
            break;
        }
        foreach (var m in DropQuestItemAt(cell.X, cell.Y, Poe2LaterQuests.Essence)) yield return m;
        foreach (var m in SetQuestFlags([Poe2LaterQuests.EssenceDropped])) yield return m;
    }
}
