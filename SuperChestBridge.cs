using StardewValley;
using StardewValley.GameData.Crops;
using StardewValley.Inventories;
using SObject = StardewValley.Object;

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

    public static int CountItemAvailable(string qualifiedItemId)
    {
        if (string.IsNullOrEmpty(qualifiedItemId))
            return 0;

        int total = 0;
        if (TryGetSuperChestInventory(out Inventory? globalInv) && globalInv != null)
        {
            for (int i = 0; i < globalInv.Count; i++)
            {
                Item? item = globalInv[i];
                if (item != null && item.QualifiedItemId == qualifiedItemId)
                    total += item.Stack;
            }
        }

        if (Game1.player?.Items != null)
        {
            for (int i = 0; i < Game1.player.Items.Count; i++)
            {
                Item? item = Game1.player.Items[i];
                if (item != null && item.QualifiedItemId == qualifiedItemId)
                    total += item.Stack;
            }
        }

        return total;
    }

    public static int ConsumeItem(string qualifiedItemId, int maxToConsume)
    {
        if (string.IsNullOrEmpty(qualifiedItemId) || maxToConsume <= 0)
            return 0;

        int remaining = maxToConsume;
        int consumed = 0;

        void DeductFromList(IList<Item?> list)
        {
            for (int i = 0; i < list.Count && remaining > 0; i++)
            {
                Item? item = list[i];
                if (item == null || item.QualifiedItemId != qualifiedItemId || item.Stack <= 0)
                    continue;

                int take = Math.Min(remaining, item.Stack);
                item.Stack -= take;
                remaining -= take;
                consumed += take;
                if (item.Stack <= 0)
                    list[i] = null;
            }
        }

        if (TryGetSuperChestInventory(out Inventory? globalInv) && globalInv != null)
            DeductFromList(globalInv);

        if (remaining > 0 && Game1.player?.Items != null)
            DeductFromList(Game1.player.Items);

        return consumed;
    }

    public static string DeliverItemToStorageOrPlayer(Item? item)
    {
        if (item == null)
            return "";

        if (TryGetSuperChestInventory(out Inventory? globalInv) && globalInv != null)
        {
            for (int i = 0; i < globalInv.Count; i++)
            {
                Item? existing = globalInv[i];
                if (existing != null && existing.canStackWith(item) && existing.Stack < existing.maximumStackSize())
                {
                    int add = Math.Min(item.Stack, existing.maximumStackSize() - existing.Stack);
                    existing.Stack += add;
                    item.Stack -= add;
                    if (item.Stack <= 0)
                        return "已存入超级大箱子";
                }
            }

            if (item.Stack > 0)
            {
                globalInv.Add(item);
                return "已存入超级大箱子";
            }
        }

        if (Game1.player != null)
        {
            if (Game1.player.addItemToInventoryBool(item))
                return "已放入随身背包";

            if (Game1.currentLocation != null)
            {
                Game1.createItemDebris(item, Game1.player.Position, -1, Game1.currentLocation);
                return "背包已满，已掉落至脚下";
            }
        }

        return "待领取";
    }

    public static string? FindBestPlantableSeedInStorage(GameLocation loc)
    {
        if (loc == null || Game1.cropData == null)
            return null;

        bool ignoreSeasons = loc.IsGreenhouse || loc.SeedsIgnoreSeasonsHere();
        Season season = loc.GetSeason();

        string? bestSeedId = null;
        int bestHarvestPrice = -1;

        void ScanList(IList<Item?>? list)
        {
            if (list == null)
                return;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is not SObject obj || obj.Stack <= 0 || obj.TypeDefinitionId != "(O)")
                    continue;

                if (!Game1.cropData.TryGetValue(obj.ItemId, out CropData? cropData) || cropData == null)
                    continue;

                if (!ignoreSeasons && cropData.Seasons != null && !cropData.Seasons.Contains(season))
                    continue;

                int harvestPrice = 10;
                if (!string.IsNullOrEmpty(cropData.HarvestItemId) &&
                    Game1.objectData != null &&
                    Game1.objectData.TryGetValue(cropData.HarvestItemId, out var harvestData) &&
                    harvestData != null)
                {
                    harvestPrice = harvestData.Price;
                }

                if (harvestPrice > bestHarvestPrice)
                {
                    bestHarvestPrice = harvestPrice;
                    bestSeedId = obj.ItemId;
                }
            }
        }

        if (TryGetSuperChestInventory(out Inventory? globalInv))
            ScanList(globalInv);

        ScanList(Game1.player?.Items);
        return bestSeedId;
    }

    public static bool TryConsumeBestArtisanInput(bool isKeg, out SObject? consumedOne)
    {
        consumedOne = null;
        IList<Item?>? bestList = null;
        int bestIndex = -1;
        int bestPrice = -1;

        static bool IsEligibleInput(SObject obj, bool forKeg)
        {
            if (obj.Stack <= 0 || obj.Price <= 0 || obj.TypeDefinitionId != "(O)")
                return false;

            if (obj.Category == SObject.FruitsCategory || obj.Category == SObject.VegetableCategory)
                return true;

            if (forKeg && (obj.QualifiedItemId == "(O)304" || obj.QualifiedItemId == "(O)262")) // Hops or Wheat
                return true;

            if (!forKeg && obj.QualifiedItemId == "(O)812") // Fish Roe
                return true;

            return false;
        }

        void Scan(IList<Item?>? list)
        {
            if (list == null)
                return;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is not SObject obj || !IsEligibleInput(obj, isKeg))
                    continue;

                if (obj.Price > bestPrice)
                {
                    bestPrice = obj.Price;
                    bestList = list;
                    bestIndex = i;
                }
            }
        }

        if (TryGetSuperChestInventory(out Inventory? globalInv))
            Scan(globalInv);

        if (bestList == null)
            Scan(Game1.player?.Items);

        if (bestList == null || bestIndex < 0 || bestList[bestIndex] is not SObject target)
            return false;

        if (target.getOne() is not SObject clone)
            return false;

        clone.Stack = 1;
        target.Stack -= 1;
        if (target.Stack <= 0)
            bestList[bestIndex] = null;

        consumedOne = clone;
        return true;
    }
}
