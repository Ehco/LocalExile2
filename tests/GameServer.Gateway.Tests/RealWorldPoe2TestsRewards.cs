using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Gateway.Tests;

public sealed partial class RealWorldPoe2Tests
{
    /// <summary>Every quest reward option of the client's tables is offered by the NPC itself (InstanceSessionPoe2.UnseenReward):
    /// for a player with the option's flags who has heard the NPC's talks, a click opens the reward window or hands the
    /// quest item over, without the option being picked.</summary>
    [LocalWorldFact]
    public void Every_quest_reward_is_offered_without_picking_it()
    {
        using var manifest = OpenStage(out string stage);
        var notes = new List<string>();
        var types = Poe2ServerObjects.WithLater(Poe2ServerObjects.Load(Path.Combine(stage, Poe2ServerObjects.DefaultPath)),
            Poe2ServerObjects.LoadLater(Path.Combine(stage, Poe2ServerObjects.LaterPath)), liveLayoutsOnly: true, notes);
        var quests = Poe2Quests.Load(Path.Combine(stage, Poe2Quests.DefaultPath));
        var items = Poe2Items.Load(Path.Combine(stage, "data/poe2/item-types.json"));
        int offered = 0;
        var broken = new List<string>();
        foreach (var type in types.Values)
            foreach (var reward in type.Talks.Values.Where(t => t.Category == "QuestReward"))
            {
                // Without a flag of its own, or for an unused flag (the endgame's NEVER_SET rows), it stays an option.
                if ((reward.Start ?? []).All(f => f == NpcTalk.NeverSet) || (reward.Requires ?? []).Contains(NpcTalk.NeverSet)) continue;
                if (quests.Offer(reward.Offer) is not { Rewards.Count: > 0 } offer) { broken.Add($"{type.Id} {reward.Index}: no offer {reward.Offer}"); continue; }
                string[] own = [.. reward.Start!, .. reward.Excludes ?? [], offer.Taken ?? ""];
                var flags = type.Talks.Values.SelectMany(t => t.Start ?? []).Where(f => f != NpcTalk.NeverSet).Except(own).Union(reward.Requires ?? []).ToHashSet();
                var npc = Poe2ServerObjects.Of(type, 1333, 1544) with { SharedStates = null, StateDefaults = [], StateRules = [], AppearFlag = null, AwaitsSummon = false };
                var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 1330, GridY: 1544, Life: 58), walkSpeed: 10, itemTypes: items,
                    serverObjects: [npc], questFlags: flags, quests: quests) { RewardWindow = true };
                session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
                uint id = session.ServerObjectId(0);
                session.Handle(Convert.FromHexString("01A5002000C2660400FF08" + id.ToString("X8") + "000000D2000000C8"), 0);
                session.Handle(Convert.FromHexString("01AC00"), 0);
                var sent = session.Tick(1);
                // Farrow has two rows with the same flags and two offers (2 and 45): the first is the one offered.
                var same = type.Talks.Values.Where(t => t.Category == "QuestReward" && t.StartFlags.SequenceEqual(reward.StartFlags)).Select(t => quests.Offer(t.Offer)!.Row);
                bool window = same.Any(row => sent.Any(m => m.AsSpan().SequenceEqual(InstanceNpcsPoe2.QuestRewardWindow(InstanceNpcsPoe2.RewardInventoryId, (ushort)row))));
                if (window || session.MainInventory.Count > 0) offered++;
                else broken.Add($"{type.Id} {reward.Index} ({reward.Offer}): not offered");
            }
        output.WriteLine($"{offered} rewards offered, {broken.Count} not");
        Assert.True(broken.Count == 0, string.Join("\n", broken));
        Assert.True(offered > 60, $"{offered} rewards");
    }
}
