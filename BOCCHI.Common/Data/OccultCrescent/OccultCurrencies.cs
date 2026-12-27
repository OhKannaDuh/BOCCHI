namespace BOCCHI.Common.Data.OccultCrescent;

public static class OccultCurrencies
{
    public const uint SilverPieceItemId = 45043;

    public const uint GoldPieceItemId = 45044;

    public const uint SilverObolItemId = 51975;

    public const uint GoldObolItemId = 51976;

    public const uint SouthHornCipherItemId = 47739;

    public const uint NorthHornCipherItemId = 51977;

    public static bool IsSilverCurrency(uint itemId) =>
        itemId == SilverPieceItemId || itemId == SilverObolItemId;

    public static bool IsGoldCurrency(uint itemId) =>
        itemId == GoldPieceItemId || itemId == GoldObolItemId;

    public static bool IsTrackedCurrency(uint itemId) =>
        IsSilverCurrency(itemId) || IsGoldCurrency(itemId);
}
