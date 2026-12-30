using DooDesch.Compat;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.UI.Shop;
using UnityEngine;

namespace Drip;

public sealed partial class Mod
{
    // Shop codes are the same in every game language, shop names are translated from 0.4.8 on.
    static readonly string[] HardwareStores = { "handy_hanks", "dans_hardware" };
    readonly List<S1API.Items.ItemDefinition> goods = new();
    bool listed;
    float nextShop;
#if DEBUG
    ShopInterface hardware;
#endif

    void ListInShops()
    {
        bool first = nextShop == 0;
        nextShop = Time.unscaledTime + 3;
        try
        {
            var windows = new List<ShopInterface>();
            foreach (var window in ShopInterface.AllShops)
                if (window != null && HardwareStores.Contains(GameCompat.Get<string>(window, "ShopCode"))) windows.Add(window);
            // S1API finds a shop by its name only, so it gets the name the game shows right now.
            var shops = windows.Select(window => S1API.Shops.ShopManager.GetShopByName(GameCompat.Get<string>(window, "ShopName")))
                .Where(shop => shop != null).ToArray();
            if (shops.Length == 0)
            {
                if (first) LoggerInstance.Warning("Waiting for the hardware stores. Found " +
                    string.Join(", ", S1API.Shops.ShopManager.GetAllShops().Select(shop => shop.Name)));
                return;
            }
            foreach (var item in goods) ShowUnderTools(item.ID);
            foreach (var shop in shops)
            {
                foreach (var item in goods)
                    if (!shop.HasItem(item.ID) && !shop.AddItem(item))
                        LoggerInstance.Error($"Cannot list {item.ID} at {shop.Name}");
                LoggerInstance.Msg($"Drip listed at {shop.Name}");
            }
            listed = true;
#if DEBUG
            hardware = windows.LastOrDefault();
#endif
        }
        catch (Exception ex)
        {
            listed = true;
            LoggerInstance.Error("Cannot list Drip in the hardware stores: " + ex);
        }
    }

    // S1API has no call for the shop's category tabs, so the item carries the tab itself.
    static void ShowUnderTools(string id)
    {
        var item = Il2CppScheduleOne.Registry.GetItem(id).TryCast<StorableItemDefinition>();
        item.ShopCategories ??= new();
        foreach (var entry in item.ShopCategories)
            if (entry.Category == EShopCategory.Tools) return;
        item.ShopCategories.Add(new ShopListing.CategoryInstance { Category = EShopCategory.Tools });
    }
}
