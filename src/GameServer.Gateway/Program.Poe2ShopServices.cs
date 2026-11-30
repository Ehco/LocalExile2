using GameServer.Core.Protocol.Instance;

// The shop's account services for the PoE2 client (PORTING-POE2.md, wave 59): Extra Character Slots, paid for and
// added in one Auth write ("set_character_slots").
partial class Program
{
    // Auth's resolve gives the account's bought slots and the slots every account has; a ticket Auth did not resolve
    // (base 0) leaves the purchase refused, as nothing could save it.
    static void SetUpPoe2ShopServices(InstanceSessionPoe2 session, string remote, uint ticket, Poe2Ticket resolved)
    {
        if (resolved.CharacterSlotBase <= 0)
        {
            Console.WriteLine($"[gateway] {remote} no character slots from Auth: Extra Character Slot purchases are refused");
            return;
        }
        session.SetUpAccountServices(resolved.CharacterSlotBase, resolved.CharacterSlots,
            (slots, points) => _ = SavePoe2CharacterSlots(remote, ticket, slots, points));
    }

    static async Task SavePoe2CharacterSlots(string remote, uint ticket, int slots, uint points)
    {
        var saved = await InstanceControl.CallAsync(new ControlRequest { Op = "set_character_slots", Ticket = ticket, CharacterSlots = slots, ShopPoints = points });
        Console.WriteLine(saved.Ok ? $"[gateway] {remote} {saved.CharacterSlots} bought character slots and shop points {saved.ShopPoints} saved"
            : $"[gateway] {remote} {slots} bought character slots not saved: {saved.Error ?? "no answer"}");
    }
}
