using StardewValley;
using StardewValley.Inventories;

namespace PelicanMercantileExchange;

public readonly record struct StockpileValuation(
    bool IsSuperChestConnected,
    int TotalStacks,
    long BaseTotalValue,
    long TodayMarketValue,
    string TopBullItemSummary
);

/// <summary>
/// Soft cross-mod bridge to Antigravity.SuperSharedChest ("Antigravity.SuperSharedChest_GlobalStorage").
/// Works seamlessly when SuperSharedChest is installed, and degrades gracefully if absent.
/// </summary>
public static class SuperChestBridge
{
    public const string SuperChestGlobalKey = "Antigravity.SuperSharedChest_GlobalStorage";

    public static bool TryGetSuperChestInventory(out Inventory inventory)
    {
        if (Game1.player?.team?.globalInventories != null &&
            Game1.player.team.globalInventories.TryGetValue(SuperChestGlobalKey, out Inventory? found) &&
            found != null)
        {
            inventory = found;
            return true;
        }

        inventory = null!;
        return false;
    }

    public static StockpileValuation ComputeValuation()
    {
        bool connected = TryGetSuperChestInventory(out Inventory? inv);
        if (!connected || inv == null)
        {
            return new StockpileValuation(false, 0, 0, 0, "未检测到全局超级大箱子");
        }

        int stacks = 0;
        long baseVal = 0;
        long marketVal = 0;
        float bestMult = 1.0f;
        string bestItemName = "";

        for (int i = 0; i < inv.Count; i++)
        {
            Item? item = inv[i];
            if (item is not StardewValley.Object obj || obj.Price <= 0)
                continue;

            if (!MarketEngine.TryClassifySector(obj, out _))
                continue;

            int unitToday = obj.sellToStorePrice(Game1.player.UniqueMultiplayerID);
            if (unitToday <= 0)
                continue;

            float mult = MarketEngine.GetEffectiveItemMultiplier(obj);
            int unitBase = mult > 0.05f ? (int)Math.Round(unitToday / mult) : unitToday;

            stacks++;
            baseVal += (long)unitBase * obj.Stack;
            marketVal += (long)unitToday * obj.Stack;

            if (mult > bestMult && obj.Stack >= 1)
            {
                bestMult = mult;
                bestItemName = $"{obj.DisplayName} ({mult * 100f:0}%)";
            }
        }

        string topHint = string.IsNullOrEmpty(bestItemName)
            ? "仓内暂无溢价商品"
            : $"仓内领涨：{bestItemName}";

        return new StockpileValuation(true, stacks, baseVal, marketVal, topHint);
    }
}
