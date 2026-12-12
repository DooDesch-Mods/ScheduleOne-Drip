#if DEBUG
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Money;
using Il2CppScheduleOne.PlayerScripts;

namespace Drip;

public sealed partial class Mod
{
    int shopStep;
    uint inventoryBefore;
    double moneyBefore;
    void ShopProbe(PlayerInventory inv,float seconds)
    {
        var mode=Environment.GetEnvironmentVariable("DRIP_PROBE");
        if((mode!="shop" && mode!="wash") || seconds<5 || hardware==null || shopStep==3) return;
        var product=mode=="wash"?SpongeId:CanId;
        float price=product==CanId?CanPrice:SpongePrice;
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
}
#endif
