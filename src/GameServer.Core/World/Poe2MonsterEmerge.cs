using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// PoE2 monsters that wait hidden until they emerge, and monsters whose Transitionable steps when they aggro
/// (PORTING-POE2.md, wave 80), from data/poe2/monster-emerge.json (scripts/re/poe2/monster_emerge.py).
/// <list type="bullet">
/// <item>An emerge monster is created untransitioned (Transitionable 1) or with a shared state at 0, whose client script
/// hides or freezes it: the Mud Burrow's HuhuGrubLarvaeEmerge plays <c>mobile_emerge_01_roof</c>, pauses it and disables
/// its rendering (it waits on the ceiling); HuhuGrubLarvaeRanged's <c>create_state_multistage_0</c> pauses
/// <c>mobile_burrow_01_emerge</c> (it waits under the ground). It shows when its emerge basic action starts
/// (<c>on_start_Emerge = { EnableRendering(); ... }</c>): S→C 0x1c8 with the action's skill id, ActionTypes HASH16 with
/// bit 29 (<see cref="Entry.ActionId"/>: Emerge 16641 → 0x20004101).</item>
/// <item>An "aggro" variety is not hidden, but its Transitionable's <c>on_transition</c> plays its aggro sound
/// (<c>Roll( 1, 2, { PlayEffect( '…AggroAudio.ao' ); } )</c>, 60+ types: Clearfell's Lumbering Drowned and Quill Crabs):
/// the server steps it from 1 to 2 when it aggroes.</item>
/// </list>
/// </summary>
public sealed class Poe2MonsterEmerge
{
    /// <param name="Action">The emerge basic action's ActionTypes Id (null for an aggro entry).</param>
    /// <param name="SkillId">The table's HASH16 &amp; 0x3fff (PoE1's rule; only a "has an action" mark now, the message
    /// names <see cref="ActionId"/>).</param>
    /// <param name="Hidden">It waits invisible or untargetable (DisableRendering / DisableTargetable): the server keeps it
    /// out of reach until it rises. Otherwise it waits visible, frozen in the clip's first frame ("lurking") and rises
    /// when hit.</param>
    /// <param name="Via">"transitionable" (rises with the Transitionable stepped to 2), "state" (rises with
    /// <paramref name="State"/> set to 1) or "aggro" (no emerge; the Transitionable steps to 2 on aggro).</param>
    /// <param name="EmergeMs">The emerge clip's last event (ms): a lower bound of its length, or null.</param>
    public sealed record Entry(string? Action = null, int Hash16 = 0, ushort SkillId = 0, bool Hidden = false,
        string Via = ViaTransitionable, string? State = null, bool OnTransition = false, string? Clip = null, int? EmergeMs = null)
    {
        public bool Emerges => Via is ViaTransitionable or ViaState && Action is not null && SkillId != 0;

        /// <summary>The id the 0x1c8 names: the action's HASH16 with bit 29 (<see
        /// cref="Protocol.Instance.ActorSkillsPoe2.BasicActionId"/>, Emerge → 0x20004101). The table's
        /// <see cref="SkillId"/> is PoE1's HASH16 &amp; 0x3fff, which names no skill of a PoE2 Actor.</summary>
        public uint ActionId => Hash16 is > 0 and <= ushort.MaxValue
            ? Protocol.Instance.ActorSkillsPoe2.BasicActionId((ushort)Hash16) : SkillId;

        /// <summary>How long the monster is busy rising: its clip's last event plus <see cref="ClipTail"/>, at least
        /// <see cref="MinimumRiseSeconds"/> (the clips' own lengths are in the rigs, not read).</summary>
        public double RiseSeconds => Math.Max(MinimumRiseSeconds, (EmergeMs ?? 0) / 1000.0 + ClipTail);
    }

    public const string ViaTransitionable = "transitionable", ViaState = "state", ViaAggro = "aggro";

    public const double MinimumRiseSeconds = 1.0, ClipTail = 0.3;

    /// <summary>How near the player must come before a waiting monster rises (cells): ours, as PoE1's server (the
    /// official one decides in its .ais AI files, not in the client). Env Game_POE2_EMERGE_CELLS overrides it.</summary>
    public static int RiseCells { get; set; } =
        int.TryParse(Environment.GetEnvironmentVariable("Game_POE2_EMERGE_CELLS"), out int cells) && cells > 0 ? cells : 24;

    /// <summary>Emerge and aggro transitions are on unless Game_POE2_EMERGE=0.</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable("Game_POE2_EMERGE") != "0";

    public const string DefaultPath = "data/poe2/monster-emerge.json";

    private readonly Dictionary<string, Entry> _byVariety;

    public Poe2MonsterEmerge(IReadOnlyDictionary<string, Entry> byVariety) =>
        _byVariety = new Dictionary<string, Entry>(byVariety, StringComparer.OrdinalIgnoreCase);

    public int Count => _byVariety.Count;

    /// <summary>A variety's entry, or null.</summary>
    public Entry? Find(string varietyId) => _byVariety.GetValueOrDefault(varietyId);

    /// <summary>The monsters with their entries (<see cref="Protocol.Instance.Poe2Monster.Emerge"/>); the others as they
    /// are.</summary>
    public IReadOnlyList<Protocol.Instance.Poe2Monster> Apply(IReadOnlyList<Protocol.Instance.Poe2Monster> monsters) =>
        [.. monsters.Select(m => Find(m.VarietyId) is { } e ? m with { Emerge = e } : m)];

    /// <summary>The table from <paramref name="path"/>; empty without the file.</summary>
    public static Poe2MonsterEmerge Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return new(new Dictionary<string, Entry>());
        var rows = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        return new(rows);
    }
}
