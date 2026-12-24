using System.Buffers.Binary;
using GameServer.Core.Accounts;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Guilds for a single-player server (PORTING-POE2.md, wave 60; <see cref="InstanceGuildPoe2"/> has the messages). The
/// account has at most one guild, whose only member and leader is the account. Off unless <see cref="SetUpGuild"/> turns
/// it on (the Gateway's <c>Game_POE2_GUILDS=1</c>). Creating, renaming, the status message, rejoining and the guild
/// stash were seen live on 1.0; leaving and guild points were not.
/// <list type="bullet">
/// <item>The guild: created from the Guild panel (C→S 0x160, the name; the tag defaults to the name's first letters) or
/// with <c>/myguild create</c>; renamed (0x16e), its status message set (0x16d); left (0x165 with the player's own
/// account), which disbands it. The client gets the whole guild (0x168) on entering and after a create, the details
/// (0x16c) after a change, 0x169 when it is left.</item>
/// <item>The guild stash: the camp's GuildStash object opens it (S→C 0x98 kind 2) on the guild's tabs, inventories of
/// manager 2 (ids 0x900 + tab), created the first time it opens (0xdf, 0xde) and listed with S→C 0x14e kind 1. Items
/// move with the grid's own moves and Ctrl + click (kind 1), and are saved with the inventory in one "set_items".</item>
/// <item>Guild points: <see cref="IGuildPoints"/> for the shop; <c>/myguild points</c> adds them.</item>
/// </list>
/// </summary>
public sealed partial class InstanceSessionPoe2 : IGuildPoints
{
    private bool _guildsOn;
    private string _guildAccount = "";
    private SavedGuild? _guild;
    private byte _leaderType = InstanceGuildPoe2.LeaderType;
    private readonly List<Poe2Inventory> _guildTabs = [];
    private readonly List<byte[]> _guildChanges = [];
    private List<SavedItem> _guildOverflow = [];
    private IReadOnlyList<SavedItem> _savedGuildStash = [];
    private bool _guildTabsSent;
    private Action<SavedGuild?>? _onGuild;
    private Action<IReadOnlyList<SavedItem>, IReadOnlyList<SavedItem>?, IReadOnlyList<SavedItem>>? _onGuildStashMove;

    /// <summary>Gets one line per guild event, for the Gateway's log.</summary>
    public Action<string>? GuildLog { get; set; }

    /// <summary>
    /// Gives the session the account's guild and guild stash. <paramref name="enabled"/> off (the default without this
    /// call): nothing guild-related is sent, the GuildStash object does nothing and guild purchases are refused as before.
    /// <paramref name="account"/> is the account's name, the guild's one member (the client finds its own entry by it).
    /// <paramref name="onGuild"/> gets the whole guild (null: left) after each change; <paramref name="onGuildStashMove"/>
    /// the inventory, the personal stash when it changed too (else null) and the whole guild stash after a move that
    /// changed the guild stash. Call after the constructor (the item types are needed to restore the guild stash).
    /// </summary>
    public void SetUpGuild(bool enabled, string? account, SavedGuild? guild, IEnumerable<SavedItem>? guildStash,
        Action<SavedGuild?>? onGuild, Action<IReadOnlyList<SavedItem>, IReadOnlyList<SavedItem>?, IReadOnlyList<SavedItem>>? onGuildStashMove,
        byte leaderType = InstanceGuildPoe2.LeaderType)
    {
        lock (_lock)
        {
            (_guildsOn, _guildAccount, _guild, _leaderType) = (enabled, account ?? "", guild is null ? null : Clamped(guild), leaderType);
            (_onGuild, _onGuildStashMove) = (onGuild, onGuildStashMove);
            _guildTabs.Clear();
            _guildChanges.Clear();
            _guildOverflow = [];
            _guildTabsSent = false;
            var saved = (guildStash ?? []).ToList();
            int tabs = Math.Max(_guild?.Tabs ?? 1, 1);
            for (int i = 0; i < tabs; i++) _guildTabs.Add(NewGuildTab(i));
            // As the personal stash: an item whose cell is taken goes to the first free cell of its tab, then of any tab;
            // one that fits nowhere (a tab the guild no longer has) is kept aside and saved again, never dropped.
            foreach (var s in saved)
            {
                if (_itemTypesByHash.GetValueOrDefault(s.TypeHash) is not { } type || IsUnresolvedUnique(s)) { _guildOverflow.Add(s); continue; }
                var item = Restored(type, s);
                var tab = GuildTabOf(s.InventoryId, any: true);
                byte[]? change = tab?.Restore(item, type.Width, type.Height, s.X, s.Y) ?? tab?.Add(item, type.Width, type.Height, 1)
                    ?? _guildTabs.Select(t => t.Add(item, type.Width, type.Height, 1)).FirstOrDefault(c => c is not null);
                if (change is not null) _guildChanges.Add(change);
                else _guildOverflow.Add(s);
            }
            _savedGuildStash = SaveGuildStash();
        }
    }

    private static SavedGuild Clamped(SavedGuild g) => g with { Tabs = Math.Clamp(g.Tabs, 1, InstanceGuildPoe2.MaxTabs) };

    private static Poe2Inventory NewGuildTab(int i) => new(InstanceGuildPoe2.TabInventoryId(i), InstanceStashPoe2.TabWidth,
        InstanceStashPoe2.TabHeight, InstanceGuildPoe2.GuildManager);

    /// <summary>The account's guild as the session has it (null: none).</summary>
    public SavedGuild? Guild { get { lock (_lock) return _guild; } }

    /// <summary>The guild stash's items as the account record keeps them (inventory id 0x900 + tab).</summary>
    public IReadOnlyList<SavedItem> SavedGuildStash { get { lock (_lock) return SaveGuildStash(); } }

    /// <summary>The items of guild stash tab <paramref name="index"/>.</summary>
    public IReadOnlyList<Poe2Inventory.Entry> GuildStashTab(int index) { lock (_lock) return [.. _guildTabs[index].Items]; }

    public bool HasGuild { get { lock (_lock) return _guildsOn && _guild is not null; } }

    public uint GuildPoints { get { lock (_lock) return HasGuild ? _guild!.Points : 0; } }

    public IReadOnlyList<uint> GuildMicrotransactions { get { lock (_lock) return HasGuild ? [.. _guild!.Microtransactions ?? []] : []; } }

    private IReadOnlyList<SavedItem> SaveGuildStash() =>
        [.. _guildTabs.SelectMany(tab => tab.Items.Select(e => Saved(tab.InventoryId, e))), .. _guildOverflow];

    // A guild tab by inventory id: only once the client has the tabs (any: while restoring).
    private Poe2Inventory? GuildTabOf(uint inventoryId, bool any = false) =>
        (any || _guildsOn && _guild is not null && _guildTabsSent) && InstanceGuildPoe2.TabIndex(inventoryId) is int i && i < _guildTabs.Count
            ? _guildTabs[i] : null;

    private InstanceGuildPoe2.Details GuildDetails(SavedGuild g) => new(g.Name, g.Tag, g.Status, (ulong)Math.Max(g.CreatedUnix, 1));

    private IReadOnlyList<InstanceGuildPoe2.Member> GuildMembers() => [new(_guildAccount, _leaderType)];

    /// <summary>On entering with guilds on: the player's own entry in the area's player list (S→C 0xc6: the client takes
    /// its account name from there), then the guild (0x168) when the account has one.</summary>
    private IEnumerable<byte[]> GuildEnterMessages()
    {
        if (!_guildsOn) yield break;
        yield return InstanceGuildPoe2.PlayerInfo(_guildAccount, _player.Name, (byte)Math.Clamp(_level, 1, 100), (byte)_player.ClassRow);
        if (_guild is { } g) yield return InstanceGuildPoe2.Joined(GuildDetails(g), GuildMembers());
    }

    private void GuildChanged(SavedGuild? g)
    {
        _guild = g;
        _onGuild?.Invoke(g);
    }

    // After a move: a move that changed the guild stash saves it with the inventory (and the personal stash if that
    // changed too) in one call; false when the guild stash did not change (the caller saves as before).
    private bool SaveWithGuildStash()
    {
        if (!_guildsOn) return false;
        var guildStash = SaveGuildStash();
        if (_onGuildStashMove is null || guildStash.SequenceEqual(_savedGuildStash, SavedItemComparer.Instance)) return false;
        _savedGuildStash = guildStash;
        var stash = SaveStash();
        bool stashChanged = !stash.SequenceEqual(_savedStash, SavedItemComparer.Instance);
        if (stashChanged) _savedStash = stash;
        _onGuildStashMove(SaveItems(), stashChanged ? stash : null, guildStash);
        return true;
    }

    // The guild's messages (and the guild stash's Ctrl + clicks, kind 1), or null for any other: called from HandleLocked
    // before the personal stash's.
    private IReadOnlyList<byte[]>? HandleGuild(ReadOnlySpan<byte> message)
    {
        if (InstanceShopPoe2.ReadChat(message) is { } text && InstanceGuildPoe2.ParseCommand(text) is { } command)
            return GuildCommand(command.Kind, command.Argument);
        if (InstanceGuildPoe2.ReadString(message) is { } s) return _guildsOn ? GuildString(s.Id, s.Text) : [];
        if (InstanceGuildPoe2.ReadInviteAnswer(message) is { } answer)
        {
            GuildLog?.Invoke($"invite {(answer.Accept ? "accepted" : "declined")}: index {answer.Index} (no invites here)");
            return [];
        }
        if (!_guildsOn || _guild is null || !_guildTabsSent || message.Length < 2) return null;
        // Ctrl + click with the guild stash open: the kind byte's low bits are the stash kind (wave 52).
        ushort id = BinaryPrimitives.ReadUInt16BigEndian(message);
        if (id == InstanceStashPoe2.QuickDepositId && message.Length == InstanceStashPoe2.QuickDepositLength
            && (message[9] & 0x3f) == InstanceGuildPoe2.StashKind && InstanceStashPoe2.ReadQuickDeposit(message) is { } deposit)
            return GuildQuickDeposit(deposit.ItemId, [deposit.Tab]);
        if (id == InstanceStashPoe2.QuickDepositAffinityId && message.Length >= 11
            && (message[7] & 0x3f) == InstanceGuildPoe2.StashKind && InstanceStashPoe2.ReadQuickDepositAffinity(message) is { } affinity)
            return GuildQuickDeposit(affinity.ItemId, affinity.Tabs);
        if (id == InstanceStashPoe2.QuickWithdrawId && message.Length == InstanceStashPoe2.QuickWithdrawLength
            && (message[9] & 0x7f) == InstanceGuildPoe2.StashKind && InstanceStashPoe2.ReadQuickWithdraw(message) is { } withdraw)
            return withdraw.Tab < _guildTabs.Count ? MoveWhole(_guildTabs[withdraw.Tab], withdraw.ItemId, _mainInventory) : [];
        return null;
    }

    private IReadOnlyList<byte[]> GuildQuickDeposit(uint itemId, IEnumerable<ushort> tabs) =>
        tabs.Select(t => (int?)t).FirstOrDefault(t => t < _guildTabs.Count) is int tab ? MoveWhole(_mainInventory, itemId, _guildTabs[tab]) : [];

    // The Guild panel's messages.
    private IReadOnlyList<byte[]> GuildString(ushort id, string text)
    {
        switch (id)
        {
            case InstanceGuildPoe2.CreateId: return CreateGuild(text, null);
            case InstanceGuildPoe2.RenameId: return RenameGuild(text);
            case InstanceGuildPoe2.SetStatusId: return SetGuildStatus(text);
            case InstanceGuildPoe2.RemoveMemberId:
                // Leaving is the removal of the player's own account (0x140a6d560); there is nobody else to remove.
                if (_guild is not null && (string.Equals(text, _guildAccount, StringComparison.OrdinalIgnoreCase) || text.Length == 0))
                    return LeaveGuild();
                GuildLog?.Invoke($"remove member '{text}': not a member");
                return [InstanceShopPoe2.ChatLine($"Guild: {text} is not a member.")];
            case InstanceGuildPoe2.InviteId:
                GuildLog?.Invoke($"invite '{text}': nobody else plays here");
                return [InstanceShopPoe2.ChatLine($"Guild: {text} cannot be invited (this server has no other players).")];
            default:
                GuildLog?.Invoke($"0x{id:x3} '{text}' (meaning not known; not answered)");
                return [];
        }
    }

    private IReadOnlyList<byte[]> CreateGuild(string name, string? tag)
    {
        if (_guild is { } existing) return [InstanceShopPoe2.ChatLine($"Guild: you are already in {existing.Name} <{existing.Tag}>. Leave it first (/myguild leave).")];
        if (InstanceGuildPoe2.CleanName(name) is not { } clean)
            return [InstanceShopPoe2.ChatLine($"Guild: '{name}' is not a guild name (1 to {InstanceGuildPoe2.MaxName} letters, digits and spaces).")];
        string? cleanTag = tag is null ? InstanceGuildPoe2.DefaultTag(clean) : InstanceGuildPoe2.CleanTag(tag);
        if (cleanTag is null)
            return [InstanceShopPoe2.ChatLine($"Guild: '{tag}' is not a tag ({InstanceGuildPoe2.MinTag} to {InstanceGuildPoe2.MaxTag} letters or digits).")];
        // The guild stash's tabs stay as they were (a guild made again finds its items), at least one.
        var g = new SavedGuild(clean, cleanTag, "", 0, Math.Max(_guildTabs.Count, 1), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        GuildChanged(g);
        GuildLog?.Invoke($"created {g.Name} <{g.Tag}>");
        return [InstanceGuildPoe2.Joined(GuildDetails(g), GuildMembers()),
            InstanceShopPoe2.ChatLine($"Guild {g.Name} <{g.Tag}> created; you are its leader. /myguild tag <tag> changes the tag.")];
    }

    private IReadOnlyList<byte[]> RenameGuild(string name)
    {
        if (_guild is not { } g) return [InstanceShopPoe2.ChatLine("Guild: you are not in a guild.")];
        if (InstanceGuildPoe2.CleanName(name) is not { } clean)
            return [InstanceShopPoe2.ChatLine($"Guild: '{name}' is not a guild name."), InstanceGuildPoe2.DetailsChanged(GuildDetails(g))];
        GuildChanged(g with { Name = clean });
        GuildLog?.Invoke($"renamed to {clean}");
        return [InstanceGuildPoe2.DetailsChanged(GuildDetails(_guild!))];
    }

    private IReadOnlyList<byte[]> SetGuildTag(string tag)
    {
        if (_guild is not { } g) return [InstanceShopPoe2.ChatLine("Guild: you are not in a guild.")];
        if (InstanceGuildPoe2.CleanTag(tag) is not { } clean)
            return [InstanceShopPoe2.ChatLine($"Guild: '{tag}' is not a tag ({InstanceGuildPoe2.MinTag} to {InstanceGuildPoe2.MaxTag} letters or digits).")];
        GuildChanged(g with { Tag = clean });
        GuildLog?.Invoke($"tag <{clean}>");
        return [InstanceGuildPoe2.DetailsChanged(GuildDetails(_guild!)), InstanceShopPoe2.ChatLine($"Guild tag: <{clean}>.")];
    }

    private IReadOnlyList<byte[]> SetGuildStatus(string status)
    {
        if (_guild is not { } g) return [InstanceShopPoe2.ChatLine("Guild: you are not in a guild.")];
        string t = status.Trim();
        if (t.Length > InstanceGuildPoe2.MaxStatus) t = t[..InstanceGuildPoe2.MaxStatus];
        GuildChanged(g with { Status = t });
        GuildLog?.Invoke($"status message '{t}'");
        return [InstanceGuildPoe2.DetailsChanged(GuildDetails(_guild!))];
    }

    // Leaving disbands (the leader is the only member). The guild stash's items stay with the account.
    private IReadOnlyList<byte[]> LeaveGuild()
    {
        if (_guild is not { } g) return [InstanceShopPoe2.ChatLine("Guild: you are not in a guild.")];
        GuildChanged(null);
        GuildLog?.Invoke($"left {g.Name}: disbanded");
        return [InstanceGuildPoe2.Left(), InstanceShopPoe2.ChatLine($"You left {g.Name}; the guild is disbanded. Its stash's items are kept for your next guild.")];
    }

    private IReadOnlyList<byte[]> GuildCommand(InstanceGuildPoe2.CommandKind kind, string arg)
    {
        if (!_guildsOn) return [InstanceShopPoe2.ChatLine("Guilds are off on this server (start the Gateway with Game_POE2_GUILDS=1).")];
        switch (kind)
        {
            case InstanceGuildPoe2.CommandKind.Create:
            {
                // "/myguild create Name Words TAG": a last word in upper case of tag length is the tag.
                string[] words = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string? tag = words.Length > 1 && InstanceGuildPoe2.CleanTag(words[^1]) is { } t && t == t.ToUpperInvariant() ? t : null;
                return CreateGuild(string.Join(' ', tag is null ? words : words[..^1]), tag);
            }
            case InstanceGuildPoe2.CommandKind.Tag: return SetGuildTag(arg);
            case InstanceGuildPoe2.CommandKind.Status: return SetGuildStatus(arg);
            case InstanceGuildPoe2.CommandKind.Rename: return RenameGuild(arg);
            case InstanceGuildPoe2.CommandKind.Leave: return LeaveGuild();
            case InstanceGuildPoe2.CommandKind.Points: return GuildPointsCommand(arg);
            case InstanceGuildPoe2.CommandKind.Show:
                return [InstanceShopPoe2.ChatLine(_guild is { } g
                    ? $"Guild {g.Name} <{g.Tag}>: {g.Points} guild points, {_guildTabs.Count} stash tabs. Status: {(g.Status.Length == 0 ? "(none)" : g.Status)}"
                    : "You are not in a guild: create one in the Guild panel or with /myguild create <name> [TAG].")];
            default:
                return [InstanceShopPoe2.ChatLine("/myguild [create <name> [TAG] | tag <TAG> | motd <text> | rename <name> | leave | points [set] <amount>]")];
        }
    }

    // /myguild points [set] <amount>: the shop's /points for the guild's balance.
    private IReadOnlyList<byte[]> GuildPointsCommand(string arg)
    {
        if (_guild is not { } g) return [InstanceShopPoe2.ChatLine("Guild: you are not in a guild.")];
        if (InstanceShopPoe2.ParsePointsCommand(("/points " + arg).Trim()) is not { } p) return [];
        if (p.Error is not null) return [InstanceShopPoe2.ChatLine($"Guild points: {p.Error}. Usage: /myguild points <amount> or /myguild points set <amount>")];
        uint after = InstanceShopPoe2.Apply(p.Action, g.Points, p.Amount);
        if (after != g.Points)
        {
            GuildChanged(g with { Points = after });
            GuildLog?.Invoke($"guild points {g.Points} -> {after}");
        }
        return [InstanceShopPoe2.ChatLine($"Guild points: {g.Points} -> {after}."), InstanceShopPoe2.Balance(_shopPoints, after)];
    }

    /// <summary>The click on the GuildStash object, once the player is in reach: the guild's tabs (the first time, their
    /// inventories, manager 2, with the saved items), the guild tab list (0x14e kind 1) and the panel (0x98 kind 2). Without
    /// a guild a chat line says so.</summary>
    private IEnumerable<byte[]> OpenGuildStash(uint guildStashObject)
    {
        if (!_guildsOn) yield break;
        if (_guild is null)
        {
            yield return InstanceShopPoe2.ChatLine("The guild stash needs a guild: create one in the Guild panel or with /myguild create <name>.");
            yield break;
        }
        if (!_guildTabsSent)
        {
            _guildTabsSent = true;
            foreach (var tab in _guildTabs) yield return InstanceInventoriesPoe2.AddInventory(tab.InventoryId, InstanceStashPoe2.TabSlot, InstanceGuildPoe2.GuildManager);
            foreach (var change in _guildChanges) yield return change;
            _guildChanges.Clear();
        }
        yield return InstanceStashPoe2.TabList(InstanceGuildPoe2.Tabs(_guildTabs.Count), InstanceGuildPoe2.StashKind);
        yield return InstanceWaypointsPoe2.OpenUi(InstanceGuildPoe2.OpenGuildStashUi, guildStashObject, InstanceStashPoe2.NoAffinity);
    }

    /// <summary>Whether a click on the GuildStash object is taken (guilds on).</summary>
    private bool GuildStashUsable => _guildsOn;

    // ---- the shop ----

    public ushort SpendGuildPoints(string itemId, uint price, uint? mtxHash)
    {
        lock (_lock) return SpendGuildPoints(itemId, price, mtxHash, out _);
    }

    private ushort SpendGuildPoints(string itemId, uint price, uint? mtxHash, out IReadOnlyList<byte[]> sent)
    {
        sent = [];
        if (!_guildsOn || _guild is not { } g || price > g.Points) return InstanceShopPoe2.NotEnoughPoints;
        if (itemId == InstanceGuildPoe2.GuildStashTabItem)
        {
            if (_guildTabs.Count >= InstanceGuildPoe2.MaxTabs) return InstanceShopPoe2.AlreadyOwned;
            var tab = NewGuildTab(_guildTabs.Count);
            _guildTabs.Add(tab);
            GuildChanged(g with { Points = g.Points - price, Tabs = _guildTabs.Count });
            // A client that has the tabs gets the new one's inventory and the list at once.
            if (_guildTabsSent)
                sent = [InstanceInventoriesPoe2.AddInventory(tab.InventoryId, InstanceStashPoe2.TabSlot, InstanceGuildPoe2.GuildManager),
                    InstanceStashPoe2.TabList(InstanceGuildPoe2.Tabs(_guildTabs.Count), InstanceGuildPoe2.StashKind)];
            return InstanceShopPoe2.Success;
        }
        if (mtxHash is not uint hash) return InstanceShopPoe2.DoesNotExist;
        var owned = g.Microtransactions ?? [];
        if (owned.Contains(hash)) return InstanceShopPoe2.AlreadyOwned;
        GuildChanged(g with { Points = g.Points - price, Microtransactions = [.. owned.Append(hash).Order()] });
        return InstanceShopPoe2.Success;
    }

    // A 0x140 with the guild flag, while the player has a guild (called by the shop's Buy): paid from the guild's points.
    // A guild cosmetic's MtxTypes row is the catalogue id's, or the personal copy's (the id without "Guild": the
    // catalogue's guild copies have no MtxTypes row of their own, wave 56). Answered with the result and the balance
    // (both points), and a new guild tab's inventory and list.
    private IReadOnlyList<byte[]> BuyForGuild(InstanceShopPoe2.Purchase purchase)
    {
        uint? hash = (_mtxTable.Find(purchase.ItemId)
            ?? (purchase.ItemId.StartsWith("Guild", StringComparison.Ordinal) ? _mtxTable.Find(purchase.ItemId[5..]) : null))?.Hash;
        uint before = GuildPoints;
        ushort code = SpendGuildPoints(purchase.ItemId, purchase.Price, hash, out var sent);
        GuildLog?.Invoke(code == InstanceShopPoe2.Success
            ? $"guild bought {purchase.ItemId} for {purchase.Price} guild points; {before} -> {GuildPoints}"
            : $"guild purchase of {purchase.ItemId} for {purchase.Price} refused: code {code}, guild points {before}");
        return code == InstanceShopPoe2.Success ? InstanceShopPoe2.Completed(sent, _shopPoints, GuildPoints) : [InstanceShopPoe2.PurchaseResult(code)];
    }
}
