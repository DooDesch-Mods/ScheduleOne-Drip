using DooDesch.Localization;
using UnityEngine;
using Il2CppScheduleOne.PlayerScripts;
using S1API.Items.Storable;
using Registry = Il2CppScheduleOne.Registry;

namespace Drip;

public sealed partial class Mod
{
    const string CanId = "dripcan";
    const string SpongeId = "dripsponge";
    const float CanPrice = 35;
    const float SpongePrice = 12;

    void RegisterItems()
    {
        goods.Clear();
        RegisterTool(CanId, "DripCan", L10n.T("Drip Spray Can"),
            L10n.T("Freehand spray paint. Hold right click for colors and caps."), CanPrice, "Icon.png");
        RegisterTool(SpongeId, "DripSponge", L10n.T("Drip Sponge"),
            L10n.T("Hold left click and wipe away Drip paint."), SpongePrice, "Sponge.png");
        registered = true;
    }

    void RegisterTool(string id, string equippable, string name, string description, float price, string icon)
    {
        var eq = ItemCreator.CreateEquippableBuilder()
            .CreateViewmodelEquippable(equippable)
            .WithViewmodelTransform(new Vector3(.15f, -.15f, .3f), Vector3.zero, Vector3.one)
            // Pickup stays off: right click opens the color palette and would also pick up furniture.
            .WithInteraction(canInteract: true, canPickup: false).Build();
        goods.Add(ItemCreator.CreateBuilder()
            .WithBasicInfo(id, name, description, S1API.Items.ItemCategory.Tools)
            .WithStackLimit(1).WithPricing(price, .4f)
            .WithLegalStatus(S1API.Items.LegalStatus.Legal)
            .WithIcon(Icon(icon)).WithEquippable(eq).Build());
        LoggerInstance.Msg("Registered " + id);
    }

    void Give(PlayerInventory inv, string id = CanId)
    {
        if (inv.GetAmountOfItem(id) == 0)
        {
            var item = Registry.GetItem(id).GetDefaultInstance(1);
            if (!inv.CanItemFitInInventory(item, 1))
            {
                Notice(L10n.T("Inventory full"));
                LoggerInstance.Msg("Inventory full, " + id + " not added");
                return;
            }
            inv.AddItemToInventory(item);
        }
        foreach (var slot in inv.hotbarSlots)
            if (slot.ItemInstance?.Definition?.ID == id)
            {
                if (inv.EquippedItem?.Definition?.ID == id) return;
                // Equip does not put the previous item away.
                if (inv.EquippedSlotIndex != -1) inv.IndexAllSlots(inv.EquippedSlotIndex).Deselect();
                inv.Equip(slot);
                return;
            }
        LoggerInstance.Warning(id + " missing from hotbar after request");
    }
}
