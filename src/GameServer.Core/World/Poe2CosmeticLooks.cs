using System.Text.Json;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// What each worn cosmetic draws (PORTING-POE2.md, wave 94), from data/poe2/mtx-looks.json
/// (scripts/re/poe2/mtx_looks.py). The worn table (Sâ†’C 0x226) only marks a cosmetic worn; the model draws what the
/// player's Inventories records carry. Each record (0x1426d6940) has two cosmetic references before its own art: a skin
/// (u16 ItemVisualIdentity HASH16, u32 MTXTypeGameSpecific HASH32, u8; 0x1426d6520 â†’ +0x18) and a weapon effect (u16
/// ItemVisualEffect HASH16, u32 HASH32, u8; 0x1426d66f0 â†’ +0x40); both resolve the HASH32 in
/// Data/Balance/MTXTypeGameSpecific.dat (0x142f92860). The character screen's records (0x1426c41a0) are the same.
/// <list type="bullet">
/// <item>A MicrotransactionSlot's column _7 is the visual slot it dresses: an item's (Weapon1 0 â€¦ Amulet1 17, as
/// Inventories row byte 23) or one only cosmetics fill (<see cref="CosmeticOnlySlots"/>: 7 back attachment, 18
/// character effect, 19 footprints, 20 and 21 helmet attachments, 22 hip, 26 character skin); 31 is none (pets,
/// portals, the HUD â€¦). Column _11 is the slot's group, which ItemisedVisualEffect _8 lists for each cosmetic.</item>
/// <item>A skin or an attachment is ItemisedVisualEffect's VisualIdentity, a weapon effect its VisualEffect; Stats
/// with the values of column _7 are stats it gives the character (footprints footstep_effect_variation, apparitions
/// imp_variation â€¦).</item>
/// <item>A pet is a Pet row (its MtxTypeGameSpecific row): an object of its own (<see cref="PetObjectPoe2"/>).</item>
/// </list>
/// </summary>
public sealed class Poe2CosmeticLooks
{
    public const string DefaultPath = "data/poe2/mtx-looks.json";

    /// <summary>Whether worn cosmetics are drawn (env <c>Game_POE2_MTX_DRAW=1</c>; off by default: the model, the
    /// character screen and the world show no cosmetic, as before wave 94).</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MTX_DRAW") == "1";

    /// <summary>The visual slots only cosmetics fill (MicrotransactionSlot _7 values no Inventories row has).</summary>
    public static readonly IReadOnlySet<byte> CosmeticOnlySlots = new HashSet<byte> { 7, 18, 19, 20, 21, 22, 26 };

    /// <summary>The Cosmetics tab slots whose pick is one skill's (Skill Gem Effect): its stats are not the character's.</summary>
    public const byte SkillGemEffectSlot = 55;

    /// <summary>The Pet slots (MicrotransactionSlot 18 and 19).</summary>
    public const byte PetSlot1 = 18, PetSlot2 = 19;

    /// <summary>A Cosmetics tab slot: its MicrotransactionSlot Id, name, the visual slot it dresses (null: none), its
    /// group (column _11) and whether it holds a weapon effect (group 2: the record's second reference).</summary>
    public sealed record Slot(byte Id, string Name, byte? Model, int Group, bool WeaponEffect);

    /// <summary>A pet's object type: its Pet row, the type path, the components the client deserializes (Positioned
    /// first, the .ot chain parents first), Animated's .ao and StateMachine's shared states with their defaults.</summary>
    public sealed record PetType(int Row, string Type, IReadOnlyList<string> Components, string? Model,
        IReadOnlyList<(string Name, int Default)> SharedStates, int SharedTimers = 0);

    /// <summary>One cosmetic's look (by its MtxTypes / MTXTypeGameSpecific HASH32): ItemVisualIdentity and
    /// ItemVisualEffect HASH16s (0 for none), the slot groups it fits, its stats (client keys = Stats row + 1) and,
    /// for a pet, the pet's object type.</summary>
    public sealed record Look(uint Hash, ushort Visual, ushort Effect, IReadOnlyList<int> Groups,
        IReadOnlyList<(uint Key, int Value)> Stats, PetType? Pet = null);

    readonly Dictionary<byte, Slot> _slots;
    readonly Dictionary<uint, Look> _looks;

    public Poe2CosmeticLooks(IEnumerable<Slot> slots, IEnumerable<Look> looks)
    {
        _slots = [];
        foreach (var s in slots) _slots.TryAdd(s.Id, s);
        _looks = [];
        foreach (var l in looks) _looks.TryAdd(l.Hash, l);
    }

    public static readonly Poe2CosmeticLooks Empty = new([], []);

    public int Count => _looks.Count;

    public Slot? SlotOf(byte id) => _slots.GetValueOrDefault(id);

    public Look? Of(uint hash) => _looks.GetValueOrDefault(hash);

    static readonly Lazy<Poe2CosmeticLooks> Loaded = new(() => Load());

    /// <summary>The table in <see cref="DefaultPath"/>, loaded on first use.</summary>
    public static Poe2CosmeticLooks Current => Loaded.Value;

    /// <summary>The look and slot of a worn cosmetic when it fits the slot (its groups name the slot's group, or it
    /// lists none), else null.</summary>
    public (Slot Slot, Look Look)? Worn(byte slot, uint hash) =>
        SlotOf(slot) is { } s && Of(hash) is { } l && (l.Groups.Count == 0 || l.Groups.Contains(s.Group)) ? (s, l) : null;

    /// <summary>
    /// The model's records dressed in the worn cosmetics (MicrotransactionSlot Id â†’ MtxTypes HASH32): a skin or
    /// attachment in the first reference of the item record in its visual slot, a weapon effect in the second; a
    /// cosmetic-only visual slot gets a record of its own (the cosmetic's art as the record's and the skin's, type 1, no
    /// stance). A skin needs an item in its slot: a slot whose record is missing or empty is left alone. With
    /// <paramref name="emptied"/>, a record that takes each of those cosmetic-only slots off the model (they showed a
    /// cosmetic that is no longer worn) is added.
    /// </summary>
    public IReadOnlyList<VisibleItem> Dress(IReadOnlyList<VisibleItem> looks, IEnumerable<(byte Slot, uint Hash)> worn,
        IEnumerable<byte>? emptied = null)
    {
        var dressed = looks.ToList();
        var own = new SortedDictionary<byte, VisibleItem>();
        foreach (var (id, hash) in worn)
        {
            if (Worn(id, hash) is not ({ } slot, { } look) || slot.Model is not byte model) continue;
            if (CosmeticOnlySlots.Contains(model))
            {
                if (look.Visual != 0 && !slot.WeaponEffect)
                    own[model] = new VisibleItem(model, look.Visual) { SkinVisual = look.Visual, SkinHash = hash };
                continue;
            }
            int at = dressed.FindIndex(v => v.Slot == model);
            if (at < 0 || dressed[at] is not { VisualIdentity: not 0, Type: not 0 } item) continue;
            if (slot.WeaponEffect) { if (look.Effect != 0) dressed[at] = item with { EffectVisual = look.Effect, EffectHash = hash }; }
            else if (look.Visual != 0) dressed[at] = item with { SkinVisual = look.Visual, SkinHash = hash };
        }
        foreach (byte gone in emptied ?? [])
            if (CosmeticOnlySlots.Contains(gone) && !own.ContainsKey(gone)) own[gone] = VisibleItem.Empty(gone);
        dressed.AddRange(own.Values);
        return dressed;
    }

    /// <summary>The character screen's records (0x15 / 0x11 Data, <see cref="Protocol.Login.CharacterPreviewPoe2"/>, the
    /// same record as the model's) dressed in a saved character's worn cosmetics when <see cref="Enabled"/>; else as
    /// they are. The account's ownership is not checked again: a pick is only saved for an owned cosmetic.</summary>
    public static IReadOnlyList<VisibleItem> DressPreview(IReadOnlyList<VisibleItem> preview, IEnumerable<Accounts.SavedCosmeticPoe2>? worn,
        Poe2CosmeticLooks? table = null)
    {
        if (table is null && !Enabled) return preview;
        var pairs = (worn ?? []).Select(w => (w.Slot, w.Hash)).ToList();
        return pairs.Count == 0 || preview.Count == 0 ? preview : (table ?? Current).Dress(preview, pairs);
    }

    /// <summary>The cosmetic-only visual slots the worn cosmetics fill (what <see cref="Dress"/> adds a record for).</summary>
    public IReadOnlySet<byte> CosmeticSlotsFilled(IEnumerable<(byte Slot, uint Hash)> worn)
    {
        var filled = new HashSet<byte>();
        foreach (var (id, hash) in worn)
            if (Worn(id, hash) is ({ } slot, { } look) && slot.Model is byte model && !slot.WeaponEffect && look.Visual != 0
                && CosmeticOnlySlots.Contains(model))
                filled.Add(model);
        return filled;
    }

    /// <summary>The stats the worn cosmetics give the character, summed per key (a Skill Gem Effect's are its skill's,
    /// not the character's: left out).</summary>
    public IReadOnlyList<(uint Key, int Value)> Stats(IEnumerable<(byte Slot, uint Hash)> worn)
    {
        var sums = new SortedDictionary<uint, int>();
        foreach (var (id, hash) in worn)
            if (id != SkillGemEffectSlot && Worn(id, hash) is (_, { } look))
                foreach (var (key, value) in look.Stats) sums[key] = sums.GetValueOrDefault(key) + value;
        return [.. sums.Select(s => (s.Key, s.Value))];
    }

    /// <summary>The worn pets: (Pet slot, pet type) for each Pet slot that wears one with a known object type.</summary>
    public IReadOnlyList<(byte Slot, PetType Pet)> Pets(IEnumerable<(byte Slot, uint Hash)> worn) =>
        [.. worn.Where(w => w.Slot is PetSlot1 or PetSlot2).OrderBy(w => w.Slot)
            .Select(w => (w.Slot, Pet: Of(w.Hash)?.Pet)).Where(p => p.Pet is not null).Select(p => (p.Slot, p.Pet!))];

    /// <summary>The table in <paramref name="path"/>, or <see cref="Empty"/> without the file.</summary>
    public static Poe2CosmeticLooks Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = doc.RootElement;
        var slots = root.TryGetProperty("slots", out var ss) ? ss.EnumerateArray().Select(s => new Slot(
            (byte)s.GetProperty("id").GetInt32(), s.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            s.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.Number ? (byte)m.GetInt32() : null,
            s.TryGetProperty("group", out var g) && g.ValueKind == JsonValueKind.Number ? g.GetInt32() : -1,
            s.TryGetProperty("weaponEffect", out var we) && we.ValueKind == JsonValueKind.True)).ToList() : [];
        var looks = root.TryGetProperty("looks", out var ls) ? ls.EnumerateArray().Select(ReadLook).ToList() : [];
        return new(slots, looks);
    }

    static Look ReadLook(JsonElement l)
    {
        PetType? pet = null;
        if (l.TryGetProperty("pet", out var p) && p.ValueKind == JsonValueKind.Object)
            pet = new PetType(p.GetProperty("row").GetInt32(), p.GetProperty("type").GetString() ?? "",
                [.. p.GetProperty("components").EnumerateArray().Select(c => c.GetString() ?? "")],
                p.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null,
                p.TryGetProperty("sharedStates", out var st)
                    ? [.. st.EnumerateArray().Select(s => (s[0].GetString() ?? "", s[1].ValueKind == JsonValueKind.Number ? s[1].GetInt32() : 0))]
                    : [],
                p.TryGetProperty("sharedTimers", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt32() : 0);
        return new Look(l.GetProperty("hash").GetUInt32(),
            (ushort)(l.TryGetProperty("visual", out var v) ? v.GetInt32() : 0),
            (ushort)(l.TryGetProperty("effect", out var e) ? e.GetInt32() : 0),
            l.TryGetProperty("groups", out var gs) ? [.. gs.EnumerateArray().Select(x => x.GetInt32())] : [],
            l.TryGetProperty("stats", out var sts) ? [.. sts.EnumerateArray().Select(x => ((uint)x[0].GetInt32(), x[1].GetInt32()))] : [],
            pet);
    }
}
