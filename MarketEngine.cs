using StardewValley;
using SObject = StardewValley.Object;

namespace PelicanMercantileExchange;

public sealed record MacroNewsTemplate(
    string Title,
    string Description,
    MarketSector TargetSector,
    float Multiplier,
    int DurationDays
);

public static class MarketEngine
{
    public const float MinPriceMultiplier = 0.45f;
    public const float MaxPriceMultiplier = 2.40f;

    public static readonly MarketSector[] AllSectors =
    {
        MarketSector.Produce,
        MarketSector.ForageAndFlowers,
        MarketSector.ArtisanBrewery,
        MarketSector.RanchAndDairy,
        MarketSector.Fishery,
        MarketSector.MiningAndGems,
        MarketSector.GourmetCooking,
        MarketSector.TimberMaterials
    };

    private static readonly MacroNewsTemplate[] NewsPool =
    {
        new("祖祖城皇家庆典晚宴", "贵族宴会大举采购陈年佳酿与手工果酱，精酿工匠板块大幅走强！", MarketSector.ArtisanBrewery, 1.52f, 4),
        new("芬吉尔铁路扩建招标", "铁路局紧急征调大批金属锭与矿石原料，深岩矿冶板块价格飙升！", MarketSector.MiningAndGems, 1.62f, 4),
        new("海滨美食文化周开幕", "外地食客涌入星露谷品尝海味，远洋水产板块需求激增！", MarketSector.Fishery, 1.48f, 3),
        new("有机鲜食健康风潮", "祖祖城高端超市抢购天然农场果蔬，鲜果时令蔬菜全面看涨！", MarketSector.Produce, 1.45f, 4),
        new("糕点烘焙大赛备战周", "各大餐厅大量囤积鲜奶、禽蛋与奶酪，牧场乳品行情火热！", MarketSector.RanchAndDairy, 1.46f, 3),
        new("山谷花艺与香氛展", "鲜花、野蜜与山林珍稀采集品成为时尚宠儿，收购价大幅上扬！", MarketSector.ForageAndFlowers, 1.50f, 3),
        new("寒潮行军口粮采购", "商队高价收购现成热食料理与饮品，名厨料理板块溢价显著！", MarketSector.GourmetCooking, 1.50f, 3),
        new("沿海风暴灾后重建", "周边城镇急需木材与石料修缮房屋，林木建材价格暴涨！", MarketSector.TimberMaterials, 1.58f, 4),

        // Bearish / Black-Swan Market Dips (真实市场回调与风险事件！)
        new("南方低价果酒倾销潮", "外地廉价工业果酒涌入市场冲击价格，精酿工匠板块短期承压下跌。", MarketSector.ArtisanBrewery, 0.72f, 3),
        new("温室大棚丰产过剩", "周边农庄集中上市大批普通蔬果，鲜果蔬菜收购价阶段性回落。", MarketSector.Produce, 0.74f, 3),
        new("旧矿坑库存集中抛售", "祖祖城矿业公会清仓陈年矿石库存，矿冶宝石板块短期走弱。", MarketSector.MiningAndGems, 0.76f, 3),
        new("远洋捕捞船满载归港", "大批量海鱼集中抵港导致码头冷库爆满，水产板块价格回调。", MarketSector.Fishery, 0.75f, 3)
    };

    public static string GetSectorName(MarketSector sector) => sector switch
    {
        MarketSector.Produce => "鲜果与蔬菜",
        MarketSector.ForageAndFlowers => "花卉与采集",
        MarketSector.ArtisanBrewery => "精酿与工匠",
        MarketSector.RanchAndDairy => "牧场与乳品",
        MarketSector.Fishery => "远洋与水产",
        MarketSector.MiningAndGems => "矿冶与宝石",
        MarketSector.GourmetCooking => "名厨与料理",
        MarketSector.TimberMaterials => "林木与建材",
        _ => "综合商品"
    };

    public static string GetSectorIconItemId(MarketSector sector) => sector switch
    {
        MarketSector.Produce => "(O)254",          // 甜瓜 Melon
        MarketSector.ForageAndFlowers => "(O)591", // 郁金香 Tulip
        MarketSector.ArtisanBrewery => "(O)348",   // 果酒 Wine
        MarketSector.RanchAndDairy => "(O)424",    // 奶酪 Cheese
        MarketSector.Fishery => "(O)145",          // 太阳鱼 Sunfish
        MarketSector.MiningAndGems => "(O)336",    // 金锭 Gold Bar
        MarketSector.GourmetCooking => "(O)221",   // 粉红蛋糕 Pink Cake
        MarketSector.TimberMaterials => "(O)388",  // 木材 Wood
        _ => "(O)24"
    };

    public static bool TryClassifySector(SObject? obj, out MarketSector sector)
    {
        sector = MarketSector.Produce;
        if (obj == null || obj.bigCraftable.Value || obj.HasContextTag("fashion_item"))
            return false;

        // Ranch & Dairy artisan products (Cheese 424, Goat Cheese 426, Mayonnaise 306..308, Cloth 428, Truffle Oil 432 -> Artisan)
        string qid = obj.QualifiedItemId;
        if (qid is "(O)424" or "(O)426" or "(O)306" or "(O)307" or "(O)308" or "(O)428")
        {
            sector = MarketSector.RanchAndDairy;
            return true;
        }
        // Roe / Aged Roe / Caviar -> Fishery
        if (qid is "(O)445" or "(O)447" or "(O)812")
        {
            sector = MarketSector.Fishery;
            return true;
        }
        // Honey -> Forage & Flowers
        if (qid == "(O)340")
        {
            sector = MarketSector.ForageAndFlowers;
            return true;
        }

        switch (obj.Category)
        {
            case SObject.VegetableCategory:
            case SObject.FruitsCategory:
                sector = MarketSector.Produce;
                return true;

            case SObject.flowersCategory:
            case SObject.GreensCategory:
            case SObject.syrupCategory:
                sector = MarketSector.ForageAndFlowers;
                return true;

            case SObject.artisanGoodsCategory:
                sector = MarketSector.ArtisanBrewery;
                return true;

            case SObject.EggCategory:
            case SObject.MilkCategory:
            case SObject.meatCategory:
            case SObject.sellAtPierresAndMarnies:
                sector = MarketSector.RanchAndDairy;
                return true;

            case SObject.FishCategory:
            case SObject.baitCategory:
                sector = MarketSector.Fishery;
                return true;

            case SObject.GemCategory:
            case SObject.mineralsCategory:
            case SObject.metalResources:
                sector = MarketSector.MiningAndGems;
                return true;

            case SObject.CookingCategory:
            case SObject.ingredientsCategory:
                sector = MarketSector.GourmetCooking;
                return true;

            case SObject.buildingResources:
            case SObject.monsterLootCategory:
                sector = MarketSector.TimberMaterials;
                return true;

            default:
                return false;
        }
    }

    public static void EnsureInitialized(EconomySaveData data)
    {
        foreach (var sec in AllSectors)
        {
            if (!data.SectorMultipliers.ContainsKey(sec))
                data.SectorMultipliers[sec] = 1.0f;

            if (!data.SectorHistory.TryGetValue(sec, out var hist) || hist.Count == 0)
            {
                data.SectorHistory[sec] = new List<float> { 1.0f, 0.98f, 1.02f, 1.00f, 1.01f, 0.99f, data.SectorMultipliers[sec] };
            }

            if (!data.NextDayForecastTrend.ContainsKey(sec))
                data.NextDayForecastTrend[sec] = 0;
        }

        if (data.LastProcessedTotalDays < 0 && Game1.Date != null)
        {
            AdvanceDailyMarket(data, Game1.Date.TotalDays, isFirstInit: true);
        }
    }

    public static void AdvanceDailyMarket(EconomySaveData data, int currentTotalDays, bool isFirstInit = false)
    {
        float volScale = Math.Clamp(ModEntry.Config.MarketVolatilityScale, 0.4f, 2.0f);
        float dumpSens = Math.Clamp(ModEntry.Config.DumpingSensitivity, 0.0f, 2.5f);

        // 1. Convert yesterday's player sales into item saturation & decay older saturation naturally
        if (!isFirstInit)
        {
            var keys = data.ItemSaturation.Keys.ToList();
            foreach (string k in keys)
            {
                float decayed = data.ItemSaturation[k] - 0.11f;
                if (decayed <= 0.005f)
                    data.ItemSaturation.Remove(k);
                else
                    data.ItemSaturation[k] = decayed;
            }

            foreach (var (qid, soldGold) in data.TodaySoldRevenueByItem)
            {
                if (soldGold <= 2500)
                    continue; // Small daily farm sales never get penalized!

                // Every 25,000g of single-item dumping adds ~0.12 saturation penalty (capped at 0.52)
                float addedPenalty = (soldGold / 25000f) * 0.12f * dumpSens;
                float prev = data.ItemSaturation.GetValueOrDefault(qid, 0f);
                data.ItemSaturation[qid] = Math.Clamp(prev + addedPenalty, 0f, 0.52f);
            }

            data.TodaySoldRevenueByItem.Clear();
            data.TodaySoldRevenueBySector.Clear();
        }

        // 2. Roll or tick Macro Financial News Event (pure deterministic Random, safe in all lifecycle stages)
        var rng = new Random(unchecked((int)((long)Game1.uniqueIDForThisGame * 31L + currentTotalDays * 997L)));
        if (!isFirstInit && data.EventDaysRemaining > 0)
        {
            data.EventDaysRemaining--;
        }

        bool isMonday = (Game1.dayOfMonth % 7) == 1;
        if (data.EventDaysRemaining <= 0 && (isMonday || isFirstInit || rng.NextDouble() < 0.35))
        {
            var picked = NewsPool[rng.Next(NewsPool.Length)];
            data.ActiveHeadlineTitle = picked.Title;
            data.ActiveHeadlineDesc = picked.Description;
            data.EventTargetSector = picked.TargetSector;
            data.EventSectorMultiplier = 1.0f + (picked.Multiplier - 1.0f) * volScale;
            data.EventDaysRemaining = picked.DurationDays;
        }
        else if (data.EventDaysRemaining <= 0)
        {
            data.ActiveHeadlineTitle = "星露谷商贸行情平稳";
            data.ActiveHeadlineDesc = "各大商会按常规季节需求收购，适合关注库存低饱和品类择机出货。";
            data.EventTargetSector = null;
            data.EventSectorMultiplier = 1.0f;
        }

        // 3. Calculate Today's 8 Sector Multipliers & Tomorrow's Trend Preview
        var nextRng = new Random(unchecked((int)((long)Game1.uniqueIDForThisGame * 31L + (currentTotalDays + 1) * 997L)));
        foreach (var sec in AllSectors)
        {
            float seasonal = GetSeasonalAndWeatherFactor(sec, Game1.currentSeason, Game1.isRaining, Game1.dayOfMonth);
            float wave = (float)(rng.NextDouble() * 0.28 - 0.13) * volScale; // -13% ~ +15% daily organic oscillation
            float eventFactor = (data.EventTargetSector == sec && data.EventDaysRemaining > 0)
                ? data.EventSectorMultiplier
                : 1.0f;

            float raw = (seasonal + wave) * eventFactor;
            float clamped = Math.Clamp(raw, MinPriceMultiplier, MaxPriceMultiplier);
            clamped = (float)Math.Round(clamped, 2);
            data.SectorMultipliers[sec] = clamped;

            if (!data.SectorHistory.TryGetValue(sec, out var hist))
            {
                hist = new List<float>();
                data.SectorHistory[sec] = hist;
            }
            hist.Add(clamped);
            while (hist.Count > 7)
                hist.RemoveAt(0);

            // Pre-compute tomorrow's organic wave direction so forecast hints are genuinely accurate!
            float tomorrowWave = (float)(nextRng.NextDouble() * 0.28 - 0.13) * volScale;
            float tomorrowEst = seasonal + tomorrowWave;
            if (tomorrowEst > clamped + 0.05f)
                data.NextDayForecastTrend[sec] = 1;
            else if (tomorrowEst < clamped - 0.05f)
                data.NextDayForecastTrend[sec] = -1;
            else
                data.NextDayForecastTrend[sec] = 0;
        }
    }

    private static float GetSeasonalAndWeatherFactor(MarketSector sec, string? season, bool raining, int dayOfMonth)
    {
        float f = 1.0f;
        bool isWinter = string.Equals(season, "winter", StringComparison.OrdinalIgnoreCase);
        bool isSpring = string.Equals(season, "spring", StringComparison.OrdinalIgnoreCase);
        bool isSummer = string.Equals(season, "summer", StringComparison.OrdinalIgnoreCase);
        bool isFall = string.Equals(season, "fall", StringComparison.OrdinalIgnoreCase);

        switch (sec)
        {
            case MarketSector.Produce:
                if (isWinter) f += 0.24f; // 冬季新鲜果蔬稀缺溢价
                if (isSummer && dayOfMonth is >= 8 and <= 11) f += 0.15f; // 夏威夷宴会前夕
                break;

            case MarketSector.ForageAndFlowers:
                if (isSpring && dayOfMonth is >= 20 and <= 24) f += 0.28f; // 花舞节鲜花热潮
                if (isWinter) f += 0.15f;
                break;

            case MarketSector.ArtisanBrewery:
                if (isWinter && dayOfMonth >= 18) f += 0.25f; // 冬日星盛宴备货周
                if (dayOfMonth % 7 is 5 or 6) f += 0.08f;     // 周末餐吧微涨
                break;

            case MarketSector.RanchAndDairy:
                if (isFall) f += 0.14f;
                break;

            case MarketSector.Fishery:
                if (raining) f += 0.20f; // 雨天渔港停航溢价
                break;

            case MarketSector.MiningAndGems:
                if (isWinter) f -= 0.06f; // 冬季全镇下矿人多，供给偏多
                else if (isSummer) f += 0.10f;
                break;

            case MarketSector.GourmetCooking:
                if (raining || isWinter) f += 0.16f;
                break;

            case MarketSector.TimberMaterials:
                if (raining) f += 0.15f;
                break;
        }

        return f;
    }

    public static float GetEffectiveItemMultiplier(SObject? obj)
    {
        if (!ModEntry.Config.EnableMod || obj == null)
            return 1.0f;

        var data = ModEntry.SaveData;
        if (data == null || !TryClassifySector(obj, out MarketSector sector))
            return 1.0f;

        float sectorMult = data.SectorMultipliers.GetValueOrDefault(sector, 1.0f);
        float satPenalty = data.ItemSaturation.GetValueOrDefault(obj.QualifiedItemId, 0f);
        float portBonus = data.CompletedPhilanthropyIds.Contains("TRADE_PORT") ? 1.06f : 1.0f;
        float combined = sectorMult * (1.0f - satPenalty) * portBonus;
        return Math.Clamp(combined, MinPriceMultiplier, MaxPriceMultiplier);
    }

    public static void RecordItemSold(Item? item, int stackCount, int unitSellPrice)
    {
        if (ModEntry.SaveData == null || item is not SObject obj || stackCount <= 0 || unitSellPrice <= 0)
            return;

        if (!TryClassifySector(obj, out MarketSector sector))
            return;

        int revenue = stackCount * unitSellPrice;
        string qid = obj.QualifiedItemId;
        ModEntry.SaveData.TodaySoldRevenueByItem[qid] =
            ModEntry.SaveData.TodaySoldRevenueByItem.GetValueOrDefault(qid, 0) + revenue;
        ModEntry.SaveData.TodaySoldRevenueBySector[sector] =
            ModEntry.SaveData.TodaySoldRevenueBySector.GetValueOrDefault(sector, 0) + revenue;
    }

    public static void ForceTriggerRandomEvent(EconomySaveData data, bool bullish)
    {
        var candidates = NewsPool.Where(n => bullish ? n.Multiplier > 1f : n.Multiplier < 1f).ToArray();
        var picked = candidates[Game1.random.Next(candidates.Length)];
        data.ActiveHeadlineTitle = picked.Title;
        data.ActiveHeadlineDesc = picked.Description;
        data.EventTargetSector = picked.TargetSector;
        data.EventSectorMultiplier = picked.Multiplier;
        data.EventDaysRemaining = picked.DurationDays;

        float cur = data.SectorMultipliers.GetValueOrDefault(picked.TargetSector, 1.0f);
        float updated = (float)Math.Round(Math.Clamp(picked.Multiplier, MinPriceMultiplier, MaxPriceMultiplier), 2);
        data.SectorMultipliers[picked.TargetSector] = updated;
        if (data.SectorHistory.TryGetValue(picked.TargetSector, out var hist) && hist.Count > 0)
            hist[^1] = updated;
    }
}
