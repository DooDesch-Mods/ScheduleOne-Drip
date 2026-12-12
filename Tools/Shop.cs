using Il2CppScheduleOne.UI.Shop;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Money;
using Il2CppScheduleOne.PlayerScripts;
using UnityEngine;

namespace Drip;

public sealed partial class Mod
{
    bool listed;
    float nextShop;
    ShopInterface hardware;

    void ListInShops()
    {
        bool first = nextShop == 0;
        nextShop = Time.unscaledTime + 3;
        var stores = ShopInterface.AllShops;
        var names = new List<string>();
        try
        {
            foreach (var shop in stores)
            {
                if (shop == null) continue;
                string name = shop.ShopCode + " " + shop.ShopName;
                names.Add(name);
                if (shop.ShopCode != "handy_hanks" && shop.ShopCode != "dans_hardware" &&
                   !name.Contains("hardware", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (string id in new[] { CanId, SpongeId })
                {
                    if (shop.GetListing(id) != null) continue;
                    var item = Il2CppScheduleOne.Registry.GetItem(id).TryCast<StorableItemDefinition>();
                    item.ShopCategories ??= new();
                    var entry = new ShopListing { Item = item, name = item.Name, LimitedStock = false };
                    if (!entry.DoesListingMatchCategoryFilter(EShopCategory.Tools))
                        item.ShopCategories.Add(new ShopListing.CategoryInstance { Category = EShopCategory.Tools });
                    entry.Initialize(shop);
                    shop.Listings.Add(entry);
                    shop.CreateListingUI(entry);
                }
                hardware = shop;
                listed = true;
                LoggerInstance.Msg($"Drip listed at {name}, can ${shop.GetListing(CanId).Price}, sponge ${shop.GetListing(SpongeId).Price}");
            }
            if (first && !listed) LoggerInstance.Warning("Waiting for hardware store. Found " + string.Join(", ", names));
        }
        catch (Exception ex)
        {
            listed = true;
            LoggerInstance.Error("Cannot list Drip in hardware store: " + ex);
        }
    }
}
