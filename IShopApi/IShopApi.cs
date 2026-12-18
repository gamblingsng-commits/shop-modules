using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;
using CounterStrikeSharp.API.Modules.Menu;

namespace ShopAPI;

public interface IShopApi
{
    enum WhoChangeCredits
    {
        ByAdminCommand,
        ByFunction,
        ByBuyOrSell,
        ByTransfer,
        IgnoreCallbackHook
    }
    public static PluginCapability<IShopApi> Capability { get; } = new("Shop_Core:API");
    string dbConnectionString { get; }
    int GetClientCredits(CCSPlayerController player);
    bool? IsClientHasItem(CCSPlayerController player, int itemID);
    bool UseClientItem(CCSPlayerController player, int itemID);
    void SetClientCredits(CCSPlayerController player, int credits, WhoChangeCredits by_who = WhoChangeCredits.ByFunction);
    void AddClientCredits(CCSPlayerController player, int credits, WhoChangeCredits by_who = WhoChangeCredits.ByFunction);
    void TakeClientCredits(CCSPlayerController player, int credits, WhoChangeCredits by_who = WhoChangeCredits.ByFunction);
    int GetClientID(CCSPlayerController player);
    bool IsClientAuthorized(CCSPlayerController player);
    bool IsAdmin(CCSPlayerController player);
    IMenu CreateMenu(string title);
    void AddToFunctionsMenu(string display, Action<CCSPlayerController> openMenu);
    void RemoveFromFunctionsMenu(Action<CCSPlayerController> openMenu);
    void ShowFunctionsMenu(CCSPlayerController player);
    void OpenMainMenu(CCSPlayerController player);
    bool? GetItemState(string uniqueName, CCSPlayerController player);
    int GetItemIdByUniqueName(string uniqueName);
    bool GiveClientItem(CCSPlayerController player, int itemID, int customDuration);
    bool RemoveClientItem(CCSPlayerController player, int itemID, int count = -1);
    void CreateCategory(string categoryName, string displayName);
    Task<int> AddItem(string uniqueName, string itemName, string categoryName, int buyPrice, int sellPrice, int duration = -1, int count = -1);
    void SetItemCallbacks(int itemID, Func<CCSPlayerController, int, string, string, int, int, int, int, HookResult>? onBuyItem = null, Func<CCSPlayerController, int, string, int, HookResult>? onSellItem = null, Func<CCSPlayerController, int, string, int, HookResult>? onToggleItem = null, Func<CCSPlayerController, int, string, int, HookResult>? onUseItem = null, Action<CCSPlayerController, int, string, string>? onPreview = null);
    void UnregisterItem(int itemID);
    void UnregisterCategory(string categoryName, bool removeAllItems);
    bool IsItemExists(int itemID);
    int GetItemPrice(int ItemID);
    bool SetItemPrice(int ItemID, int Price);
    int GetItemSellPrice(int ItemID);
    bool SetItemSellPrice(int ItemID, int SellPrice);
    int GetItemDuration(int ItemID);
    bool SetItemDuration(int ItemID, int Duration);
    int GetItemCount(int ItemID);
    bool SetItemCount(int ItemID, int Count);
    string GetTranslatedText(CCSPlayerController? player, string name, params object[] args);
}
