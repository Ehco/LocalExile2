using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The area's NPCs and other server objects (PORTING-POE2.md, wave 27): a click on an NPC walks the player
/// into reach (as an attack or a pickup), then opens its dialogue (S→C 0xa3); its options set quest flags and play
/// their talks (C→S 0xa1, 0xa4); a click on the waypoint walks there, activates it (S→C 0x5a), then opens the World
/// panel (S→C 0x98 kind 0).</summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>How near (in cells) the player stops from an NPC to talk: NPC.ot's object_size 5 plus a cell.</summary>
    public const int TalkReach = 6;

    private sealed record PendingTalk(uint Npc, (int X, int Y) From, (int X, int Y) Stop, double Start, double Arrive);

    private PendingTalk? _talk;

    // The NPC whose dialogue window is open (0 = none), whether one of its talks plays in it, and the flag that talk sets
    // once heard (Continue).
    private uint _talkingTo;
    private bool _inNpcTalk;

    // The open dialogue is a posting's or a glyph's text, started without the option list (DirectTalk): its end ends it.
    private bool _directTalk;
    private IReadOnlyList<string>? _finishFlag;

    // A voiced option whose script ends the chat (NpcTalk.TalksBeforeFinishing): its finish runs at the end of its talk.
    private (NpcTalk Talk, int Npc)? _finishAfterTalk;

    // A quest option's start flags, set only when its talk is accepted (0xa4 at the talk's end): set at the choice, the
    // quest was received at once and the client skipped its accept prompt (live 2026-11-29, Renly's Devourer quest).
    private IReadOnlyList<string> _acceptFlags = [];

    /// <summary>The NPC whose dialogue window is open (its entity id), 0 for none.</summary>
    public uint TalkingTo { get { lock (_lock) return _talkingTo; } }

    private int? ServerObjectIndex(uint objectId)
    {
        long i = (long)objectId - ServerObjectId(0);
        return i >= 0 && i < _objects.Length ? (int)i : null;
    }

    private bool IsNpc(uint objectId) => ServerObjectIndex(objectId) is int i && _objects[i].IsNpc;

    // The objects a click walks to and uses: NPCs, the waypoint, the checkpoints, the stash (wave 47) and the healing well.
    private bool IsUsable(uint objectId) => ServerObjectIndex(objectId) is int i && _objects[i].Present(_questFlags) &&
        (_objects[i].IsNpc || _objects[i].IsWaypoint || _objects[i].IsCheckpoint || _objects[i].IsStash || _objects[i].IsHealingWell
            || _objects[i].IsGuildStash && GuildStashUsable || IsSalvageBench(i) && _questFlags.Contains(World.Poe2Benches.ToolsUsed)
            || Poe2QuestObjects.IsUseObject(_objects[i].TypePath));

    private IReadOnlyList<byte[]> BeginTalk(uint id, UseSkillPoe2 use, double now)
    {
        CancelAttack(now);
        CancelPickup(now);
        CancelPortalWalk(now);
        var npc = _objects[ServerObjectIndex(id)!.Value];
        var from = Walk.Cell(now);
        double dx = npc.GridX - from.X, dy = npc.GridY - from.Y, distance = Math.Sqrt(dx * dx + dy * dy);
        double walk = Math.Max(0, distance - (Poe2LaterQuests.Reach(npc.TypePath) ?? TalkReach));
        var stop = walk <= 0 ? from : ((int)Math.Round(from.X + dx * walk / distance), (int)Math.Round(from.Y + dy * walk / distance));
        _talk = new(id, from, stop, now, now + walk / _walkSpeed);
        return [InstanceSkillsPoe2.ActionStarted(PlayerId, from.X, from.Y, npc.GridX, npc.GridY, use.SkillId, use.Flags, id)];
    }

    // A move drops the talk, the walk estimate where the approach has brought the player by now.
    private void CancelTalk(double now)
    {
        if (_talk is not { } t || now >= t.Arrive) return;
        double f = t.Arrive <= t.Start ? 1 : Math.Clamp((now - t.Start) / (t.Arrive - t.Start), 0, 1);
        if (t.Stop != t.From)
            Walk.Place((int)Math.Round(t.From.X + (t.Stop.X - t.From.X) * f), (int)Math.Round(t.From.Y + (t.Stop.Y - t.From.Y) * f), now);
        _talk = null;
    }

    private IEnumerable<byte[]> TalkTick(double now)
    {
        if (_talk is not { } t || now < t.Arrive) yield break;
        _talk = null;
        if (t.Stop != t.From) Walk.Place(t.Stop.X, t.Stop.Y, now);
        if (_objects[ServerObjectIndex(t.Npc)!.Value].IsWaypoint)
        {
            // As PoE1's server: the click activates the waypoint (the client plays it) before the panel opens.
            foreach (var m in ActivateWaypoint()) yield return m;
            yield return InstanceWaypointsPoe2.OpenUi(InstanceWaypointsPoe2.WorldPanelUi, t.Npc);
            yield break;
        }
        if (_objects[ServerObjectIndex(t.Npc)!.Value].IsCheckpoint)
        {
            // A click walks up, activates it and opens the area map for travel (InstanceSessionPoe2.Checkpoints.cs).
            int k = Array.IndexOf(_checkpoints, ServerObjectIndex(t.Npc)!.Value);
            if (k >= 0) foreach (var m in UseCheckpoint(k)) yield return m;
            yield break;
        }
        if (_objects[ServerObjectIndex(t.Npc)!.Value].IsHealingWell)
        {
            foreach (var m in UseHealingWell()) yield return m;   // InstanceSessionPoe2.Wells.cs
            yield break;
        }
        if (_objects[ServerObjectIndex(t.Npc)!.Value].IsStash)
        {
            yield return OpenStash(t.Npc);
            yield break;
        }
        if (_objects[ServerObjectIndex(t.Npc)!.Value].IsGuildStash)
        {
            foreach (var m in OpenGuildStash(t.Npc)) yield return m;   // wave 60
            yield break;
        }
        if (IsSalvageBench(ServerObjectIndex(t.Npc)!.Value))
        {
            if (OpenBench(t.Npc) is { } bench) yield return bench;   // wave 106
            yield break;
        }
        if (Poe2QuestObjects.IsUseObject(_objects[ServerObjectIndex(t.Npc)!.Value].TypePath))
        {
            foreach (var m in UseQuestObject(ServerObjectIndex(t.Npc)!.Value, now)) yield return m;   // wave 102
            yield break;
        }
        // A lore object with nothing this character may read (the Hunting Grounds' signpost, whose one text needs NEVER_SET;
        // the Abandoned Rhoa once read): an empty dialogue would open.
        if (_objects[ServerObjectIndex(t.Npc)!.Value].Talks.Values is var texts && Poe2LoreObjects.IsLore(texts) && !texts.Any(x => x.Available(_questFlags)))
            yield break;
        (_talkingTo, _inNpcTalk, _finishFlag, _finishAfterTalk, _directTalk) = (t.Npc, false, null, null, false);
        // The NPC's own "interaction start" client Function (S→C 0x2ba): Lachlann's bitterguy_interaction_start and
        // Shambrin's shambrin_interaction_start turn them to the player (talking 1, ControlZone 15) until the player
        // walks off (their ControlZone's on_exit). Poe2ClientFunctions.InteractionStart.
        if (Poe2ClientFunctions.InteractionStartOn && Poe2ClientFunctions.InteractionStart(_objects[ServerObjectIndex(t.Npc)!.Value].TypePath) is { } start)
            foreach (var m in CallClientFunction(t.Npc, start)) yield return m;
        byte? first = DirectTalk(ServerObjectIndex(t.Npc)!.Value);
        if (UnseenReward(ServerObjectIndex(t.Npc)!.Value) is { } reward && RewardComesFirst(ServerObjectIndex(t.Npc)!.Value, reward, first))
        {
            // The dialogue first: only 0xa3 tells the client whose it is (+0x84cc), and the reward window reads the NPC there.
            yield return InstanceNpcsPoe2.Talk(t.Npc);
            foreach (var m in ChooseTalk((byte)reward.Index)) yield return m;
            yield break;
        }
        if (first is byte text)
        {
            _directTalk = _objects[ServerObjectIndex(t.Npc)!.Value].Talks[text].Category == "Glyph";
            foreach (var m in ChooseTalk(text)) yield return m;
            yield break;
        }
        yield return InstanceNpcsPoe2.Talk(t.Npc);
    }

    // The talk a click starts at once, without the option list first (the client's dialogue 0x1424ff590 takes an option's
    // index with none open): the first voiced one still to be heard, i.e. with a QuestFlags1 flag the player lacks
    // (NpcTalk.Unheard). The client's search for it is 0x142207490 (build 1.0.1), and its "has a quest" marker
    // (0x1418ed0f0) is the same rule, so an NPC's Introduction left in the list kept the marker after its quest was
    // taken (live 2026-12-25, Una). After it the options are listed; a glyph's end ends the dialogue. One whose script
    // ends the chat (Finn leaves after his) comes after the others. Null for none, and for a glyph with several texts.
    private byte? DirectTalk(int i)
    {
        var unheard = _objects[i].Talks.Values.Where(t => t.Voiced && t.Available(_questFlags) && t.Unheard(_questFlags))
            .OrderBy(t => t.FinishesChat).ThenBy(t => t.Index).ToList();
        return unheard.Count == 0 || unheard.Count > 1 && unheard[0].Category == "Glyph" ? null : (byte)unheard[0].Index;
    }

    // The quest reward the NPC offers by itself: the first QuestReward option the player may take whose QuestFlags1 flag
    // ("...RewardSeen") is not set, so each is offered once; closed without a pick, it stays in the list. The client's
    // search 0x142207490 (build 1.0.1) skips only the category AtlasTalk, so a reward row is found as a talk is. PoE1's
    // official server does it: its Tarkleigh says his introduction and Continue brings the reward window, without an option
    // sent (LocalExile, Agents/docs/protocol/17-npcs.md, capture 20261105-222849). Null for none.
    private NpcTalk? UnseenReward(int i)
    {
        NpcTalk? first = null;
        foreach (var t in _objects[i].Talks.Values)
        {
            if (t.Category != "QuestReward" || first is not null && first.Index < t.Index || !t.Available(_questFlags)) continue;
            if (_quests.Offer(t.Offer) is not { Rewards.Count: > 0 } offer || offer.Taken is { } taken && _questFlags.Contains(taken)) continue;
            // Without the reward window the first item of the offer is given: only for the option the player picks himself.
            if (!RewardWindow && !offer.Direct) continue;
            foreach (string flag in t.Start ?? [])
                if (flag != NpcTalk.NeverSet && !_questFlags.Contains(flag)) first = t;
        }
        return first;
    }

    // Whether a click offers the reward before the talk it would start: the earlier row goes first, as in the client's
    // search, and a talk whose script ends the chat last (DirectTalk).
    private bool RewardComesFirst(int i, NpcTalk reward, byte? talk) =>
        talk is not byte index || reward.Index < index || _objects[i].Talks[index].FinishesChat;

    // C→S 0xa1: an option of the open dialogue, an NPCTalk row the client offered for the player's flags. As PoE1's
    // server answers 0x82: the option's start flags are set (0x2f9; the NPCs whose states they change are created again),
    // then BuyItems opens the buy window on the NPC's stock (0xdf, 0xde, 0xaf; InstanceSessionPoe2.Shops.cs), SellItems the
    // sell window (0xdf, 0xd9; InstanceSessionPoe2.Sale.cs), a FinishNPCChat script ends the dialogue (0xa3, object 0)
    // with the finish flag set too (a voiced one after its talk), and any other option plays its talk in the window (0xa3
    // with the index).
    /// <summary>Whether "Buy or Sell items" also opens the NPC sale (0xd9); off: it brought up the Disenchant panel.</summary>
    public bool SaleWithShop { get; set; }

    private IReadOnlyList<byte[]> ChooseTalk(byte option)
    {
        if (_talkingTo == 0 || ServerObjectIndex(_talkingTo) is not int i) return [];
        var sent = new List<byte[]>();
        if (_objects[i].Talks.GetValueOrDefault(option) is not { } talk)
        {
            // An option the table does not know (no server-objects.json): play it anyway.
            (_inNpcTalk, _finishFlag) = (true, null);
            sent.Add(InstanceNpcsPoe2.Talk(_talkingTo, option));
            return sent;
        }
        if (!talk.Available(_questFlags)) return [];
        _finishAfterTalk = null;
        // A QuestReward option gives its offer's quest item first (InstanceSessionPoe2.QuestItems.cs), then plays as any.
        // Every offer that is not a direct hand-over opens the reward window instead (RewardWindow; wave 102, and since 2026-12-01 one item too).
        var rewardWindow = talk.Category == "QuestReward" ? OpenRewardWindow(talk) : null;
        if (talk.Category == "QuestReward" && rewardWindow is null) sent.AddRange(GiveQuestReward(talk));
        bool quest = talk.Category == "Quests" && (!talk.FinishesChat || talk.TalksBeforeFinishing);
        _acceptFlags = quest ? [.. talk.StartFlags] : [];
        if (!quest) sent.AddRange(SetQuestFlags(talk.StartFlags));
        if (rewardWindow is not null)
        {
            (_inNpcTalk, _finishFlag) = (false, null);
            sent.AddRange(rewardWindow);
            // No window (taken already, or no item of it known): the options, for the client waits for an answer.
            if (rewardWindow.Count == 0) sent.Add(InstanceNpcsPoe2.Talk(_talkingTo));
            return sent;
        }
        if (talk.Category == "BuyItems")
        {
            // "Buy or Sell items": PoE2's one vendor window. The NPC sale (0xd9) with it showed the Disenchant panel over
            // it (live 2026-11-29, with and without the NPC's NPCs row), so it is left out unless SaleWithShop; how the
            // vendor window's own sell side is answered is still to capture.
            (_inNpcTalk, _finishFlag) = (false, null);
            sent.AddRange(OpenShop(i));
            if (SaleWithShop) sent.AddRange(OpenSale(i));
        }
        else if (talk.Category == "SellItems")
        {
            // "Disenchant Items" (NPCTalk's text for PoE2's SellItems; the client shows its Disenchant panel on 0xd9): the
            // sale paid in shards (ItemDisenchantValues, wave 71).
            (_inNpcTalk, _finishFlag) = (false, null);
            sent.AddRange(OpenSale(i, disenchant: true));
        }
        else if (talk.IdentifiesItems)
        {
            // "Identify Items" (the Hooded One; NPCTalkCategory IdentifyItems): its Script is triggerer.IdentifyItems()
            // and no FinishNPCChat, and the row has no NPCTextAudio, so there is no talk to play: the items are
            // identified and the window shows the options again, as PoE1's server answers the same row (0x84 0xff,
            // Agents/docs/protocol/17-npcs.md §3). The script's SendSoundEffect(IdentifyAll) is not sent (its PoE2
            // message is not known).
            (_inNpcTalk, _finishFlag) = (false, null);
            sent.AddRange(IdentifyItems());
            sent.Add(InstanceNpcsPoe2.Talk(_talkingTo));
            return sent;
        }
        else if (talk.TalksBeforeFinishing)
        {
            // A voiced option whose script ends the chat (Finn's "Ominous Altars", NPCTextAudio 7638): its talk plays
            // first; Continue at its end (0xa4) sets its flags and runs the script (FinishAfterTalk).
            (_inNpcTalk, _finishFlag, _finishAfterTalk) = (true, null, (talk, i));
            sent.Add(InstanceNpcsPoe2.Talk(_talkingTo, option));
            return sent;
        }
        else if (talk.FinishesChat)
        {
            sent.AddRange(FinishChat(talk, i));
            return sent;
        }
        else if (talk.Category == "QuestReward" && !talk.Voiced)
        {
            // A quest item handed over (Una's book, the Runed Spikes): the row has no text to play (the client logs "NPCTalk
            // resulted in 0-step empty conversation" for one), so the options are listed again.
            (_inNpcTalk, _finishFlag) = (false, null);
            sent.AddRange(SetQuestFlags(talk.FinishFlags));
            sent.AddRange(RunTalkScript(talk, i));
            sent.Add(InstanceNpcsPoe2.Talk(_talkingTo));
            return sent;
        }
        else
        {
            (_inNpcTalk, _finishFlag) = (true, talk.FinishFlags);
            sent.Add(InstanceNpcsPoe2.Talk(_talkingTo, option));
        }
        sent.AddRange(RunTalkScript(talk, i));
        return sent;
    }

    // triggerer.IdentifyItems(): every unidentified item of the main inventory that a Scroll of Wisdom would identify
    // (magic, rare or unique; Poe2Currency.Identify) becomes identified, each as a replacement (0xde); nothing is charged
    // (the script names no cost). The number identified is the script's items_ided.
    private List<byte[]> IdentifyItems()
    {
        var sent = new List<byte[]>();
        foreach (var entry in _mainInventory.Items.ToList())
            if (Poe2Currency.Identify(entry.Item) is { } identified && _mainInventory.Replace(entry.Id, identified) is { } change)
                sent.Add(change);
        if (sent.Count > 0) ItemsChanged();
        return sent;
    }

    // C→S 0xa4: Goodbye, Esc or Continue at the end of a talk. As PoE1's server answers 0x85: after a talk, its finish
    // flag is set and the NPC offers the quest's reward (UnseenReward) or the window goes back to the option list;
    // otherwise the dialogue ends (object id 0).
    private IReadOnlyList<byte[]> CloseTalk()
    {
        if (_talkingTo == 0 || !_inNpcTalk) return [.. EndDialogue()];
        var sent = new List<byte[]>();
        _inNpcTalk = false;
        if (_acceptFlags.Count > 0) sent.AddRange(SetQuestFlags(_acceptFlags));
        _acceptFlags = [];
        if (_finishAfterTalk is var (after, npc))
        {
            _finishAfterTalk = null;
            sent.AddRange(FinishChat(after, npc));
            return sent;
        }
        if (_finishFlag is { } finish) sent.AddRange(SetQuestFlags(finish));
        _finishFlag = null;
        if (_directTalk) sent.AddRange(EndDialogue());
        // The finishing speech's flag (Renly's "Devourer Slain": MudBurrowerQuestCompleted) opens the reward: offered at
        // once. The client's reward window hides the dialogue itself (0x14115da10) and keeps its NPC.
        else if (ServerObjectIndex(_talkingTo) is int i && UnseenReward(i) is { } reward) sent.AddRange(ChooseTalk((byte)reward.Index));
        else sent.Add(InstanceNpcsPoe2.Talk(_talkingTo));
        return sent;
    }

    // An option's triggerer.FinishNPCChat(): the dialogue ends (0xa3, object 0), its finish flags are set and the rest of
    // its script runs (the NPC's own SetStateTo: Finn's depart 1; EnableWaypoint, AreaTransitionTo, ForceInteractWithNPC,
    // SendOpenScreen).
    private List<byte[]> FinishChat(NpcTalk talk, int npc)
    {
        var sent = new List<byte[]>(EndDialogue());
        sent.AddRange(SetQuestFlags(talk.FinishFlags));
        sent.AddRange(RunTalkScript(talk, npc));     // wave 97: EnableWaypoint, AreaTransitionTo
        sent.AddRange(ForceInteract(talk));          // wave 97: ForceInteractWithNPC
        sent.AddRange(OpenScreen(talk));             // wave 102: SendOpenScreen
        return sent;
    }

    // Ends the dialogue (0xa3 with object id 0), with the buy window and an open sell window (its offer back in the
    // inventory, 0xda); the NPC talked to is then created again if its states changed meanwhile.
    private IEnumerable<byte[]> EndDialogue()
    {
        uint npc = _talkingTo;
        (_talkingTo, _inNpcTalk, _finishFlag, _acceptFlags, _finishAfterTalk, _directTalk) = (0, false, null, [], null, false);
        CloseShop();
        CloseRewardWindow();
        foreach (var m in CloseSale()) yield return m;
        yield return InstanceNpcsPoe2.Talk(0);
        // The NPC's "met" flag once its dialogue is closed (wave 97): Renly's moves him to the forge, so it waits for
        // the window to be gone.
        foreach (var m in MetNpc(npc)) yield return m;
        foreach (var m in RefreshStaleObjects()) yield return m;
    }
}
