using ECommons;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace BOCCHI.Common.Services;

public static unsafe class AddonHelpers
{
    public static bool IsShopExchangeOpen() =>
        GenericHelpers.TryGetAddonByName("ShopExchangeCurrency", out AtkUnitBase* shop)
        && GenericHelpers.IsAddonReady(shop);
}
