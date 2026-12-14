using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The Act 2 and Act 3 quest triggers of wave 103 (the quest audit; <see cref="Poe2LaterQuests"/>): the quest bosses'
/// seen and kill flags, their quest item drops, the flags a hand-over implies, items handed over without a used flag,
/// the Act 3 forced dialogues and the caravan stops' flags. Only with Game_POE2_LATER_ACTS=1 (LaterActsTravel), as the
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
}
