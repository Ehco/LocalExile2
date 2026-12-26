using GameServer.Core.Accounts;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The stash tabs' order, affinities and public flags (<see cref="InstanceStashSettingsPoe2"/>), saved with the account and
/// sent back in every tab list (0x23 on entering, 0x14e). They are kept by storage index and a position is only a field
/// of a tab's record: whatever the order, a tab keeps its list index, its inventory id (0x800 + storage index, its
/// sub-stashes' 0x10000 + storage index × 0x100) and so its items. The client applies what it sends to its own records,
/// and any list it is sent replaces them: the positions here are those of its records, so that a later 0xec, which
/// names only what changed, lands on the same numbers.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private readonly Dictionary<int, SavedStashTabSettings> _tabSettings = [];
    private Action<IReadOnlyList<SavedStashTabSettings>>? _onStashSettings;
    private IReadOnlyList<SavedStashFolder> _savedFolders = [];
    private IReadOnlyList<SavedStashTabSettings> _savedTabSettings = [];

    // When the last tab list went out as an answer (AnswerApplied).
    private double _stashListSentAt = double.NegativeInfinity;

    /// <summary>How long after a tab list a change the client made itself may have crossed it (AnswerApplied).</summary>
    public const double StashListInFlight = 0.5;

    /// <summary>The stash tabs' settings as the account keeps them, by storage index; a tab with none is left out.</summary>
    public IReadOnlyList<SavedStashTabSettings> StashTabSettings { get { lock (_lock) return KeptTabSettings(); } }

    private IReadOnlyList<SavedStashTabSettings> KeptTabSettings() =>
        [.. _tabSettings.Values.Where(s => s != new SavedStashTabSettings(s.Tab)).OrderBy(s => s.Tab)];

    private IReadOnlyList<SavedStashFolder> FilledFolders() => [.. _stashFolders.Where(f => f.Tabs.Count > 0)];

    private SavedStashTabSettings SettingsOf(int tab) => _tabSettings.GetValueOrDefault(tab) ?? new(tab);

    // The saved settings, those of tabs the stash does not have left out. Two tabs with one affinity (nothing the client
    // sends makes that): the client's map takes each list's tabs in order and a later one replaces an earlier one
    // (0x1424ebdb0), so the last tab of the list keeps it.
    private void InitStashSettings(IEnumerable<SavedStashTabSettings>? settings, Action<IReadOnlyList<SavedStashTabSettings>>? onStashSettings)
    {
        foreach (var s in settings ?? [])
            if (s.Tab >= 0 && s.Tab < _stashTabs.Count) _tabSettings.TryAdd(s.Tab, s with { Position = s.Position is int p ? Math.Clamp(p, 0, ushort.MaxValue) : null });
        foreach (byte kind in (byte[])[InstanceStash.Personal, InstanceStashPoe2.TradeKind])
        {
            uint taken = 0;
            foreach (int tab in InstanceStashPoe2.ListedTabs(_boughtTabs, kind).Reverse())
            {
                if (!_tabSettings.TryGetValue(tab, out var s)) continue;
                _tabSettings[tab] = s with { Affinities = s.Affinities & ~taken };
                taken |= s.Affinities;
            }
        }
        _savedFolders = FilledFolders();
        _savedTabSettings = KeptTabSettings();
        _onStashSettings = onStashSettings;
    }

    // The positions a list of this kind goes out with, which are then the client's.
    private void TakeNumbering(byte kind)
    {
        bool personal = kind == InstanceStash.Personal;
        var (tabs, folders) = InstanceStashSettingsPoe2.Number(personal ? _stashFolders : [], _boughtTabs, [.. _tabSettings.Values], kind);
        foreach (var (tab, position) in tabs) _tabSettings[tab] = SettingsOf(tab) with { Position = position };
        for (int f = 0; f < folders.Count; f++) _stashFolders[f] = _stashFolders[f] with { Position = folders[f] };
    }

    // The folders and the tab settings go to the account, each when it is not what was saved last. Together: the
    // folders' positions and the tabs' are one numbering, and one saved without the other would mix two.
    private void SaveStashLayout()
    {
        var folders = FilledFolders();
        if (folders.Count != _savedFolders.Count || folders.Zip(_savedFolders).Any(p => (p.First.Name, p.First.Colour, p.First.Position)
                != (p.Second.Name, p.Second.Colour, p.Second.Position) || !p.First.Tabs.SequenceEqual(p.Second.Tabs)))
        {
            _savedFolders = folders;
            _onStashFolders?.Invoke(folders);
        }
        var settings = KeptTabSettings();
        if (settings.SequenceEqual(_savedTabSettings)) return;
        _savedTabSettings = settings;
        _onStashSettings?.Invoke(settings);
    }

    // The answer to a change the client made to its own records before sending it: none, because a list would undo what
    // it did since (the rest of a drag). Unless a list went out just before: one confirmed settings window sends several
    // messages, and the list that answers the name or the colour reaches the client after it moved the tab, with the tab
    // where it was.
    private IReadOnlyList<byte[]> AnswerApplied(byte kind, double now) =>
        now - _stashListSentAt < StashListInFlight ? [StashList(kind, now)] : [];

    private void TakeOutOfFolders(IReadOnlyCollection<int> tabs)
    {
        for (int f = 0; f < _stashFolders.Count; f++)
            if (_stashFolders[f].Tabs.Any(tabs.Contains))
                _stashFolders[f] = _stashFolders[f] with { Tabs = [.. _stashFolders[f].Tabs.Where(t => !tabs.Contains(t))] };
    }

    /// <summary>The folder a list index names (its place in <see cref="_stashFolders"/>), or null.</summary>
    private int? FolderOf(byte kind, int index) =>
        kind == InstanceStash.Personal && index - PersonalTabCount is int folder && folder >= 0 && folder < _stashFolders.Count ? folder : null;

    // The order and the settings beside name and colour, or null for any other message. The guild stash (kind 1) has none
    // of them here: framed and dropped.
    private IReadOnlyList<byte[]>? HandleStashSettings(ReadOnlySpan<byte> message, double now)
    {
        if (Poe2ClientMessages.ReadStashTabOrder(message) is { } order) return OrderStashTabs(order.Kind, order.Order);
        if (InstanceStashSettingsPoe2.ReadAffinities(message) is { } affinities)
            return SetTabAffinities(affinities.Kind, affinities.Tab, affinities.Changes, now);
        if (InstanceStashSettingsPoe2.ReadPublic(message) is { } shown) return SetTabPublic(shown.Kind, shown.Tab, shown.On, now);
        if (InstanceStashSettingsPoe2.ReadDeleteFolder(message) is { } deleted) return DeleteStashFolder(deleted.Kind, deleted.Folder, now);
        if (InstanceStashSettingsPoe2.ReadNamedFolder(message) is { } named) return CreateStashFolder(named.Kind, named.Name, named.Tabs, now);
        return null;
    }

    // C→S 0xec: the positions that changed, already in the client's records. An index with no tab or folder (the
    // Merchant's folder is the client's own) is passed over.
    private IReadOnlyList<byte[]> OrderStashTabs(byte kind, IReadOnlyList<(ushort Tab, ushort Position)> order)
    {
        if (kind is not (InstanceStash.Personal or InstanceStashPoe2.TradeKind)) return [];
        foreach (var (index, position) in order)
        {
            if (kind == InstanceStash.Personal) _stashTabPositions[index] = position;
            if (StorageOf(kind, index) is int tab) _tabSettings[tab] = SettingsOf(tab) with { Position = position };
            else if (FolderOf(kind, index) is int folder) _stashFolders[folder] = _stashFolders[folder] with { Position = position };
        }
        SaveStashLayout();
        return [];
    }

    // C→S 0xf4: an affinity has one tab, so one switched on leaves the tab that had it (the client sends that too).
    private IReadOnlyList<byte[]> SetTabAffinities(byte kind, ushort index, IReadOnlyList<(byte Affinity, bool On)> changes, double now)
    {
        if (kind is not (InstanceStash.Personal or InstanceStashPoe2.TradeKind) || index == InstanceStashSettingsPoe2.NoTab) return [];
        if (StorageOf(kind, index) is not int tab) return [StashList(kind, now)];
        foreach (var (affinity, on) in changes)
        {
            if (affinity >= InstanceStashPoe2.NoAffinity) continue;
            uint bit = 1u << affinity;
            foreach (int other in on ? InstanceStashPoe2.ListedTabs(_boughtTabs, kind) : [tab])
                if ((SettingsOf(other).Affinities & bit) != 0) _tabSettings[other] = SettingsOf(other) with { Affinities = SettingsOf(other).Affinities & ~bit };
            if (on) _tabSettings[tab] = SettingsOf(tab) with { Affinities = SettingsOf(tab).Affinities | bit };
        }
        SaveStashLayout();
        return [];
    }

    // C→S 0xef.
    private IReadOnlyList<byte[]> SetTabPublic(byte kind, ushort index, bool on, double now)
    {
        if (kind is not (InstanceStash.Personal or InstanceStashPoe2.TradeKind)) return [];
        if (StorageOf(kind, index) is int tab)
        {
            _tabSettings[tab] = SettingsOf(tab) with { Public = on };
            SaveStashLayout();
        }
        return [StashList(kind, now)];
    }

    // C→S 0xf2: the folder goes, its tabs stay in the stash.
    private IReadOnlyList<byte[]> DeleteStashFolder(byte kind, ushort index, double now)
    {
        if (kind != InstanceStash.Personal) return [];
        if (FolderOf(kind, index) is not int folder) return [StashList(kind, now)];
        TakeOutOfFolders(_stashFolders[folder].Tabs);
        var answer = AnswerApplied(kind, now);
        SaveStashLayout();
        return answer;
    }

    // C→S 0xf3: a folder of a name with these tabs, taken out of the folders they were in.
    private IReadOnlyList<byte[]> CreateStashFolder(byte kind, string name, IReadOnlyList<ushort> indices, double now)
    {
        if (kind != InstanceStash.Personal) return [];
        List<int> tabs = [.. indices.Select(i => StorageOf(kind, i)).OfType<int>().Distinct()];
        if (tabs.Count == 0) return [StashList(kind, now)];
        name = name.Trim();
        TakeOutOfFolders(tabs);
        _stashFolders.Add(new(name.Length is > 0 and <= InstanceStashTabsPoe2.MaxNameLength ? name : InstanceStashPoe2.NewFolderName, tabs));
        byte[] list = StashList(kind, now);
        SaveStashLayout();
        return [list];
    }
}
