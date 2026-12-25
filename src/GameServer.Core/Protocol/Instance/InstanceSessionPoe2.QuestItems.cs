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
        // Wave 97: an offer of several items (TheOutcast's Ruby, Sapphire and Topaz Charms) is a choice in the game's
        // reward window, whose PoE2 message is not found yet: the first in RewardOrder is given rather than nothing.
        if (_quests.Offer(talk.Offer) is not { Rewards: [var reward, ..] } offer) yield break;
        if (offer.Taken is { } done && _questFlags.Contains(done)) yield break;
        if (RewardItem(reward) is not var (type, item)) yield break;
        // A quest item (Una's book) sets its held flag too; any other reward (the Miller's Uncut Skill Gem, the
        // MudBurrower's Uncut Support Gem) is a plain item: live 2026-11-29 the Miller's reward gave nothing.
        var quest = _quests.QuestItemOf(type.Id);
        if (_mainInventory.Add(item, type.Width, type.Height, type.MaxStack) is not { } added) yield break;
        yield return added;
        ItemsChanged();
        // The offer's gold (QuestRewardOffers _14: Treacherous Ground's 100, poe2db "100 Gold, Uncut Support Gem").
        if (offer.Gold > 0)
        {
            _gold = (uint)Math.Min(uint.MaxValue, (ulong)_gold + (ulong)offer.Gold);
            yield return GoldMessage();
            ProgressChanged();
        }
        string[] taken = offer.Taken is { } flag ? [flag]
            : [.. (talk.Excludes ?? []).Where(f => f.EndsWith("RewardTaken", StringComparison.Ordinal))];
        foreach (var m in SetQuestFlags(quest is null ? taken : [.. taken, quest.Held])) yield return m;
    }

    // The item a QuestRewards row gives. The untiered "Uncut Skill Gem" / "Uncut Support Gem" with a RewardLevel is the
    // tiered uncut gem that item level reaches (wave 97; Poe2Drops.UncutFor, as a drop): poe2db lists Treacherous
    // Ground's as "Uncut Support Gem (iLv4)" and The Trail of Corruption's as "Uncut Skill Gem Level 5 (iLv15)". The
    // untiered item cut nothing (its tier 0 is below every gem's). Other items: the type at its stack and item level.
    private (Poe2Items.ItemType Type, Item Item)? RewardItem((string Item, int Level, int Stack) reward)
    {
        if (!_itemTypes.TryGetValue(reward.Item, out var type)) return null;
        if (_gemTable.UncutGems.FirstOrDefault(u => u.Id == reward.Item) is { Tier: 0 } untiered
            && Poe2Drops.UncutFor(new Poe2DropTables(_itemTypes, _gemTable), untiered.Kind, Math.Max(1, reward.Level)) is { } tiered
            && _itemTypes.TryGetValue(tiered.Id, out var tieredType))
            type = tieredType;
        var item = type.Flask is not null ? Poe2Items.CreateFlask(type) : Poe2Items.Create(type, reward.Stack);   // a charm too
        return (type, reward.Level > 1 ? item with { ItemLevel = (byte)Math.Clamp(reward.Level, 1, 100) } : item);
    }

    // C→S 0x70 from the main inventory (the inventory panel's right-click, 0x140479ffd → 0x14211f5f0): a quest item with a
    // "used" flag the character does not have yet is consumed (0xde removal) and the flag set; the held flag goes with
    // the last item of its type. Only an item whose QuestItems row has a Script is used this way (the client builds just
    // those with the Usable component); the others' "used" flag is their hand-in's, so a right-click on one Runed Artifact
    // must not forge all three. Anything else (a currency, an item already used, an unknown id) changes nothing.
    private IReadOnlyList<byte[]> UseItem(uint itemId)
    {
        if (_mainInventory.Find(itemId) is not { } entry || _itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { } type) return [];
        if (IsOmen(type)) return ToggleOmen(entry.Id);   // wave 72
        if (_quests.QuestItemOf(type.Id) is not { Used: { } used, Script.Length: > 0 } quest || _questFlags.Contains(used)) return [];
        if (_mainInventory.Remove(entry.Id) is not { } removed) return [];
        ItemsChanged();
        if (!_mainInventory.Items.Any(e => e.Item.TypeHash == entry.Item.TypeHash)) _questFlags.Remove(quest.Held);
        // One of a choice (a Venom Draught, a tattoo, a Karui lesson) sets its own flag too, which has the chosen stats.
        return [removed, .. SetQuestFlags(quest.Choice is { } choice ? [used, choice] : [used])];
    }
}
