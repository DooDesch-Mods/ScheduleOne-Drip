using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.UI.Shop;
using UnityEngine;

namespace Drip;

public sealed partial class Mod
{
    static readonly string[] HardwareStores = { "Handy Hank's Hardware", "Dan's Hardware" };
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
            var shops = HardwareStores.Select(S1API.Shops.ShopManager.GetShopByName).Where(shop => shop != null).ToArray();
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
            foreach (var shop in ShopInterface.AllShops)
                if (shop != null && HardwareStores.Contains(shop.ShopName)) hardware = shop;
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
