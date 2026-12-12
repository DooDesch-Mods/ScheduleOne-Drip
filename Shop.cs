using Il2CppScheduleOne.UI.Shop;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Money;
using Il2CppScheduleOne.PlayerScripts;
using UnityEngine;

namespace Drip;
public sealed partial class Mod
{
    const float Price = 35;
    bool listed;
    float nextShop;
    ShopInterface hardware;

    void ListCan()
    {
        bool first = nextShop==0;
        nextShop = Time.unscaledTime+3;
        var stores = ShopInterface.AllShops;
        var names = new List<string>();
        try
        {
            foreach(var shop in stores)
            {
                if(shop==null) continue;
                string name = shop.ShopCode+" "+shop.ShopName;
                names.Add(name);
                if(shop.ShopCode!="handy_hanks" && shop.ShopCode!="dans_hardware" &&
                   !name.Contains("hardware",StringComparison.OrdinalIgnoreCase)) continue;
                foreach(string id in new[]{Id,SpongeId})
                {
                    if(shop.GetListing(id)!=null) continue;
                    var item = Il2CppScheduleOne.Registry.GetItem(id).TryCast<StorableItemDefinition>();
                    item.ShopCategories ??= new();
                    var entry = new ShopListing { Item=item, name=item.Name, LimitedStock=false };
                    if(!entry.DoesListingMatchCategoryFilter(EShopCategory.Tools))
                        item.ShopCategories.Add(new ShopListing.CategoryInstance { Category=EShopCategory.Tools });
                    entry.Initialize(shop);
                    shop.Listings.Add(entry);
                    shop.CreateListingUI(entry);
                }
                hardware=shop;
                listed=true;
                LoggerInstance.Msg($"Drip listed at {name}, can ${shop.GetListing(Id).Price}, sponge ${shop.GetListing(SpongeId).Price}");
            }
            if(first && !listed) LoggerInstance.Warning("Waiting for hardware store. Found "+string.Join(", ",names));
        }
        catch(Exception ex)
        {
            listed=true;
            LoggerInstance.Error("Cannot list Drip in hardware store: "+ex);
        }
    }

#if DEBUG
    int shopStep;
    uint inventoryBefore;
    double moneyBefore;
    void ShopProbe(PlayerInventory inv,float seconds)
    {
        var mode=Environment.GetEnvironmentVariable("DRIP_PROBE");
        if((mode!="shop" && mode!="wash") || seconds<5 || hardware==null || shopStep==3) return;
        var product=mode=="wash"?SpongeId:Id;
        float price=product==Id?Price:12;
        var money=NetworkSingleton<MoneyManager>.Instance;
        // The played template's bank balance has a float spacing of $64.
        if(shopStep==0 && money.sync___get_value_onlineBalance()>10000000)
        {
            money.CreateOnlineTransaction("Drip fixture",1024-money.sync___get_value_onlineBalance(),1,"");
            shopStep=-1;
            return;
        }
        if(shopStep==-1)
        {
            if(money.sync___get_value_onlineBalance()!=1024)
            {
                if(seconds>10) throw new Exception("Test balance did not reach 1024");
                return;
            }
            shopStep=0;
        }
        double balance=(double)money.cashBalance+money.sync___get_value_onlineBalance();
        if(shopStep==0)
        {
            inventoryBefore=inv.GetAmountOfItem(product);
            moneyBefore=balance;
            hardware.Open();
            hardware.searchTerm="Drip";
            hardware.RefreshShownItems();
            foreach(var ui in hardware.listingUI)
                if(ui.Listing.Item.ID==product && ui.gameObject.activeSelf)
                {
                    hardware.AddItem(ui);
                    if(hardware.Cart.GetCartCount(ui.Listing)!=1 || hardware.Cart.GetPriceSum()!=price)
                        throw new Exception("Shop cart rejected Drip or has wrong price");
                    LoggerInstance.Msg("PASS visible Drip listing and cart");
                    shopStep=1;
                    return;
                }
            throw new Exception("Shop listing missing");
        }
        if(shopStep==1 && seconds>22) { hardware.Cart.Buy(); shopStep=2; }
        if(shopStep==2 && seconds>23)
        {
            var count=inv.GetAmountOfItem(product);
            if(count!=inventoryBefore+1 || Math.Abs(moneyBefore-balance-price)>.1)
                throw new Exception($"Shop test inventory {inventoryBefore}->{count} paid {moneyBefore-balance}");
            LoggerInstance.Msg($"PASS purchased Drip, paid {moneyBefore-balance}, count {count}");
            Give(inv,product);
            shopStep=3;
        }
    }
#endif
}
