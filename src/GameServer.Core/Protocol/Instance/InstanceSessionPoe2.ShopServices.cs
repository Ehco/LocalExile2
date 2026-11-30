using GameServer.Core.Accounts;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The shop's account services (PORTING-POE2.md, wave 59): the catalogue's products that are neither a cosmetic (an
/// MtxTypes row, <see cref="InstanceSessionPoe2"/>'s Buy), a stash tab, a bundle nor a mystery box. In the cached
/// catalogue of build 26744644 that is only the Extra Character Slot ("CharacterSlot", 30 points) and its bundle of ten
/// ("CharacterSlotBundle", 180 points): both have <c>itemHash</c> 0 and are granted here. There is no character name
/// change in the PoE2 shop; the client's own rename at character select (login 0x3d → 0x3e) is answered by Auth
/// (<see cref="Login.LoginServerSession"/>). Guild member slots are guild items, refused with every guild item.
/// </summary>
public static class InstanceShopServicesPoe2
{
    /// <summary>BackendErrors row 380 TooManyCharacterSlots + 1: "You can not have more than 255 character slots on a
    /// single account." (build 26744644).</summary>
    public const ushort TooManyCharacterSlots = 381;

    /// <summary>The character slots a catalogue item adds: "CharacterSlot" one, "CharacterSlotBundle" ten (its
    /// <c>items</c>: 10 × CharacterSlot); null for any other item.</summary>
    public static int? CharacterSlotsOf(string itemId) => itemId switch
    {
        "CharacterSlot" => 1,
        "CharacterSlotBundle" => 10,
        _ => null,
    };
}

public sealed partial class InstanceSessionPoe2
{
    private bool _servicesSetUp;
    private int _boughtCharacterSlots, _baseCharacterSlots;
    private Action<int, uint>? _onCharacterSlots;

    /// <summary>Gives the session the account's character slots: <paramref name="baseSlots"/> every account has (Auth's
    /// AccountService.MaxCharacters) and <paramref name="boughtSlots"/> bought ones. <paramref name="onCharacterSlots"/>
    /// gets the new bought slots and shop points to save together after a purchase ("set_character_slots"). Without this
    /// call a character slot purchase is refused (MicrotransactionDoesNotExist): it could not be saved.</summary>
    public void SetUpAccountServices(int baseSlots, int boughtSlots, Action<int, uint>? onCharacterSlots)
    {
        lock (_lock)
        {
            _servicesSetUp = true;
            _baseCharacterSlots = Math.Max(0, baseSlots);
            _boughtCharacterSlots = Math.Max(0, boughtSlots);
            _onCharacterSlots = onCharacterSlots;
        }
    }

    /// <summary>The character slots the account bought, as the session has them.</summary>
    public int BoughtCharacterSlots { get { lock (_lock) return _boughtCharacterSlots; } }

    // An account service from the shop, or null for any other item (Buy goes on with the cosmetics). The price is the
    // catalogue's as the client sends it, as for a cosmetic. Refused (0x141 with a BackendErrors code, nothing changes)
    // without the account's slots, above 255 slots in all, or above the balance; else the points are paid, the slots
    // added, both saved in one write, and the client gets the result and the new balance. The new slots show at
    // character select: its 0x15 counts them (B29), asked for each time the screen opens.
    private IReadOnlyList<byte[]>? BuyAccountService(InstanceShopPoe2.Purchase purchase)
    {
        if (purchase.Guild || InstanceShopServicesPoe2.CharacterSlotsOf(purchase.ItemId) is not { } slots) return null;
        int total = _baseCharacterSlots + _boughtCharacterSlots;
        ushort refused = !_servicesSetUp ? InstanceShopPoe2.DoesNotExist
            : total + slots > AccountService.CharacterSlotLimit ? InstanceShopServicesPoe2.TooManyCharacterSlots
            : purchase.Price > _shopPoints ? InstanceShopPoe2.NotEnoughPoints
            : InstanceShopPoe2.Success;
        if (refused != InstanceShopPoe2.Success)
        {
            ShopLog?.Invoke($"purchase of {purchase.ItemId} ({slots} character slot{(slots == 1 ? "" : "s")}) for {purchase.Price} points refused: " +
                $"code {refused}, balance {_shopPoints}, slots {total}{(_servicesSetUp ? "" : " (the account's slots are not known)")}");
            return [InstanceShopPoe2.PurchaseResult(refused)];
        }
        _shopPoints -= purchase.Price;
        _boughtCharacterSlots += slots;
        _onCharacterSlots?.Invoke(_boughtCharacterSlots, _shopPoints);
        ShopLog?.Invoke($"bought {purchase.ItemId} for {purchase.Price} points: {slots} character slot{(slots == 1 ? "" : "s")}, " +
            $"{total + slots} in all ({_boughtCharacterSlots} bought); balance {_shopPoints}");
        return [InstanceShopPoe2.PurchaseResult(InstanceShopPoe2.Success), InstanceShopPoe2.Balance(_shopPoints, GuildPoints)];
    }
}
