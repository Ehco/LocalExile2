using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The quest reward items (PORTING-POE2.md, wave 50): a QuestReward option whose offer holds one quest item
/// (Una's UnaLute: the Book of Specialisation) puts it in the main inventory, and a right-click on a quest item there
/// (C→S 0x70 with the main inventory) uses it: the item goes (0xde) and its "used" flag is set (QuestItems: UnaSkillBookUsed),
/// whose QuestStaticRewards row grants the passive points and stats through <see cref="SetQuestFlags"/>.</summary>
public sealed partial class InstanceSessionPoe2
{
    // A QuestReward option: the offer's single quest item into the main inventory, then the flags that close the offer
    // (the offer's QuestFlag: MillerRewardTaken; without one the option's excluded "...RewardTaken" flags:
    // UnaLuteQuestRewardTaken) and the item's held flag (UnaSkillBookHeld). Nothing for an offer of several items (the
    // reward window, a choice, is not done), an item that is not a quest item, or a full inventory (the option stays).
    private IEnumerable<byte[]> GiveQuestReward(NpcTalk talk)
    {
        if (_quests.Offer(talk.Offer) is not { Rewards: [var reward] } offer) yield break;
        if (!_itemTypes.TryGetValue(reward.Item, out var type)) yield break;
        // A quest item (Una's book) sets its held flag too; any other reward (the Miller's Uncut Skill Gem, the
        // MudBurrower's Uncut Support Gem) is a plain item: live 2026-11-29 the Miller's reward gave nothing.
        var quest = _quests.QuestItemOf(reward.Item);
        if (_mainInventory.Add(Poe2Items.Create(type, reward.Stack), type.Width, type.Height, type.MaxStack) is not { } added) yield break;
        yield return added;
        ItemsChanged();
        string[] taken = offer.Taken is { } flag ? [flag]
            : [.. (talk.Excludes ?? []).Where(f => f.EndsWith("RewardTaken", StringComparison.Ordinal))];
        foreach (var m in SetQuestFlags(quest is null ? taken : [.. taken, quest.Held])) yield return m;
    }

    // C→S 0x70 from the main inventory (the inventory panel's right-click, 0x140479ffd → 0x14211f5f0): a quest item with a
    // "used" flag the character does not have yet is consumed (0xde removal) and the flag set; the held flag goes with
    // the last item of its type. Anything else (a currency, an item already used, an unknown id) changes nothing.
    private IReadOnlyList<byte[]> UseItem(uint itemId)
    {
        if (_mainInventory.Find(itemId) is not { } entry || _itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { } type) return [];
        if (IsOmen(type)) return ToggleOmen(entry.Id);   // wave 72
        if (_quests.QuestItemOf(type.Id) is not { Used: { } used } quest || _questFlags.Contains(used)) return [];
        if (_mainInventory.Remove(entry.Id) is not { } removed) return [];
        ItemsChanged();
        if (!_mainInventory.Items.Any(e => e.Item.TypeHash == entry.Item.TypeHash)) _questFlags.Remove(quest.Held);
        return [removed, .. SetQuestFlags([used])];
    }
}
