using StardewValley;
using SObject = StardewValley.Object;

namespace PelicanMercantileExchange;

public sealed record StockDef(
    string Ticker,
    string Name,
    MarketSector LinkedSector,
    int BasePrice,
    float WeeklyDivRate,
    string IconItemId
);

public sealed record AuctionPoolDef(
    string ItemQualifiedId,
    string DisplayName,
    int Quantity,
    int BasePrice
);

public sealed record PhilanthropyDef(
    string Id,
    string Name,
    int Cost,
    string RewardSummary
);

public static class EndgameEngine
{
    public const float StockFeeRate = 0.008f; // 0.8% 交易印花税与手续费
    public const int VipSalonCost = 50_000;
    public const int BodyguardPackCost = 150_000;
    public const int BodyguardPackCharges = 3;
    public const int MaxBodyguardCharges = 9;
    public const int CharityGalaCost = 350_000;
    public const int CharityGalaCooldownDays = 3;

    public static readonly StockDef[] AllStocks =
    {
        new("PEER", "皮埃尔有机种业", MarketSector.Produce,         1_200, 0.022f, "(O)24"),
        new("CLNT", "克林特重工冶炼", MarketSector.MiningAndGems,   2_500, 0.020f, "(O)337"),
        new("ROBN", "罗宾木业建筑",   MarketSector.TimberMaterials, 1_800, 0.019f, "(O)709"),
        new("STAR", "星露精酿控股",   MarketSector.ArtisanBrewery,  4_200, 0.026f, "(O)348"),
        new("WILL", "威利远洋渔业",   MarketSector.Fishery,         1_500, 0.021f, "(O)717")
    };

    private static readonly AuctionPoolDef[] AuctionPool =
    {
        new("(BC)272",                "自动抚摸机",        1, 280_000),
        new("(TR)FairyBox",           "传说饰品·仙女盒",   1, 450_000),
        new("(O)GoldenAnimalCracker", "黄金动物饼干礼袋",  2, 320_000),
        new("(O)74",                  "五彩碎片礼匣",      3, 240_000),
        new("(O)279",                 "魔法糖冰棍礼盒",    3, 180_000),
        new("(O)434",                 "神秘星之果实",      1, 650_000)
    };

    private static readonly string[] RivalTycoonNames =
    {
        "齐先生代理人",
        "祖祖城金融巨鳄",
        "沙漠绿洲赌场大亨"
    };

    public static readonly PhilanthropyDef[] PhilanthropyProjects =
    {
        new("CLINIC_SCHOOL",   "鹈鹕镇医疗教育基金", 1_000_000, "全镇好感 +1心 · 银行信用 +40 · 声望 +60"),
        new("TRADE_PORT",      "星露商贸港铁路扩建", 2_500_000, "八大板块永久卖价 +6% · 声望 +150"),
        new("GOLDEN_MEMORIAL", "星露黄金荣耀纪念碑", 5_000_000, "活期计息封顶升150万 · 赠无尽财富雕像 · +2心")
    };

    public static void EnsureInitialized(EconomySaveData data)
    {
        foreach (var s in AllStocks)
        {
            if (!data.StockPrices.ContainsKey(s.Ticker))
                data.StockPrices[s.Ticker] = s.BasePrice;

            if (!data.StockHistory.TryGetValue(s.Ticker, out var hist) || hist.Count == 0)
            {
                float cur = data.StockPrices[s.Ticker];
                data.StockHistory[s.Ticker] = new List<float>
                {
                    s.BasePrice * 0.96f, s.BasePrice * 1.01f, s.BasePrice * 0.99f,
                    s.BasePrice * 1.03f, s.BasePrice * 0.98f, cur, cur
                };
            }

            if (!data.StockSharesOwned.ContainsKey(s.Ticker))
                data.StockSharesOwned[s.Ticker] = 0;

            if (!data.StockAvgCost.ContainsKey(s.Ticker))
                data.StockAvgCost[s.Ticker] = 0f;
        }

        int today = BankEngine.GetEffectiveToday(data);
        if (data.CurrentAuctionLots.Count == 0 || data.LastAuctionDayGenerated != today)
        {
            if (IsFriday(today) || data.CurrentAuctionLots.Count == 0)
                GenerateAuctionLotsForDay(data, today);
        }
    }

    public static void AddStockLog(EconomySaveData data, string msg, int? dayOverride = null)
    {
        AddTaggedLog(data.RecentStockLogs, msg, dayOverride ?? BankEngine.GetEffectiveToday(data));
    }

    public static void AddEndgameLog(EconomySaveData data, string msg, int? dayOverride = null)
    {
        AddTaggedLog(data.RecentEndgameLogs, msg, dayOverride ?? BankEngine.GetEffectiveToday(data));
    }

    private static void AddTaggedLog(List<string> target, string msg, int totalDays)
    {
        int zero = Math.Max(0, totalDays);
        int seasonIdx = (zero / 28) % 4;
        int dom = (zero % 28) + 1;
        string sName = seasonIdx switch { 0 => "春", 1 => "夏", 2 => "秋", 3 => "冬", _ => "" };
        target.Insert(0, $"[{sName}{dom}日] {msg}");
        while (target.Count > 10)
            target.RemoveAt(target.Count - 1);
    }

    // ========================================================================
    // 1. PELICAN FIVE ENTERPRISE STOCK EXCHANGE
    // ========================================================================
    public static float GetStockPrice(EconomySaveData data, string ticker)
    {
        EnsureInitialized(data);
        var def = AllStocks.FirstOrDefault(x => x.Ticker == ticker);
        float fallback = def?.BasePrice ?? 1_000f;
        return data.StockPrices.GetValueOrDefault(ticker, fallback);
    }

    public static bool TryBuyStock(EconomySaveData data, string ticker, int shares, out string message)
    {
        EnsureInitialized(data);
        var def = AllStocks.FirstOrDefault(s => s.Ticker == ticker);
        if (def == null || shares <= 0)
        {
            message = "无效的股票代码或购买数量。";
            return false;
        }

        float unitPrice = data.StockPrices[ticker];
        double rawCost = (double)unitPrice * shares;
        double fee = rawCost * StockFeeRate;
        long totalLong = (long)Math.Round(rawCost + fee);
        if (totalLong > int.MaxValue || totalLong <= 0)
        {
            message = "单笔委托金额超出交易上限，请分批买入。";
            return false;
        }

        int totalCost = (int)totalLong;
        if (!EstateEngine.TrySpendLiquid(data, totalCost))
        {
            message = $"资金（现金+活期）不足买入 {shares} 股【{def.Name}】（含税费 {totalCost:N0}g）。";
            return false;
        }

        int oldShares = data.StockSharesOwned.GetValueOrDefault(ticker, 0);
        float oldAvg = data.StockAvgCost.GetValueOrDefault(ticker, 0f);
        float newAvg = (float)(((double)oldShares * oldAvg + rawCost) / Math.Max(1, oldShares + shares));

        data.StockSharesOwned[ticker] = oldShares + shares;
        data.StockAvgCost[ticker] = newAvg;
        AddStockLog(data, $"买入 {def.Ticker} x{shares} @ {unitPrice:N0}g (-{totalCost:N0}g)");
        message = $"成交！买入 {shares} 股【{def.Name}】（共 {totalCost:N0}g，持仓 {data.StockSharesOwned[ticker]} 股）。";
        return true;
    }

    public static bool TrySellStock(EconomySaveData data, string ticker, int shares, out string message)
    {
        EnsureInitialized(data);
        var def = AllStocks.FirstOrDefault(s => s.Ticker == ticker);
        if (def == null || shares <= 0)
        {
            message = "无效的股票代码或卖出数量。";
            return false;
        }

        int owned = data.StockSharesOwned.GetValueOrDefault(ticker, 0);
        if (owned <= 0)
        {
            message = $"你当前未持有【{def.Name}】股票。";
            return false;
        }

        int sellQty = Math.Min(owned, shares);
        float unitPrice = data.StockPrices[ticker];
        double gross = (double)unitPrice * sellQty;
        long netLong = Math.Max(1L, (long)Math.Round(gross * (1.0 - StockFeeRate)));

        float avgCost = data.StockAvgCost.GetValueOrDefault(ticker, unitPrice);
        long pnl = (long)Math.Round((unitPrice - avgCost) * sellQty - gross * StockFeeRate);

        data.StockSharesOwned[ticker] = owned - sellQty;
        if (data.StockSharesOwned[ticker] <= 0)
            data.StockAvgCost[ticker] = 0f;

        DepositCashSafely(data, netLong);
        string pnlStr = pnl >= 0 ? $"+{pnl:N0}g" : $"{pnl:N0}g";
        AddStockLog(data, $"卖出 {def.Ticker} x{sellQty} +{netLong:N0}g (盈亏 {pnlStr})");
        message = $"成交！卖出 {sellQty} 股【{def.Name}】，实收 {netLong:N0}g（参考盈亏 {pnlStr}）。";
        return true;
    }

    public static bool TriggerStockBlackSwan(EconomySaveData data, string ticker, out string message)
    {
        EnsureInitialized(data);
        var def = AllStocks.FirstOrDefault(s => s.Ticker == ticker);
        if (def == null)
        {
            message = "未找到该股票。";
            return false;
        }

        int owned = data.StockSharesOwned.GetValueOrDefault(ticker, 0);
        float oldPrice = data.StockPrices[ticker];
        float crashed = Math.Max(def.BasePrice * 0.35f, (float)Math.Round(oldPrice * 0.72f));
        data.StockPrices[ticker] = crashed;
        if (data.StockHistory.TryGetValue(ticker, out var h) && h.Count > 0)
            h[^1] = crashed;

        long assessment = owned > 0 ? Math.Max(1_000L, (long)Math.Round(owned * crashed * 0.10)) : 0L;
        string extra = "当前无持仓仅股价受挫";
        if (assessment > 0)
        {
            int payAmt = (int)Math.Min(int.MaxValue, assessment);
            if (EstateEngine.TrySpendLiquid(data, payAmt))
            {
                data.TotalBlackSwanLosses += payAmt;
                extra = $"大股东强制抢修分摊 -{payAmt:N0}g";
            }
            else
            {
                int diluted = Math.Max(1, owned / 4);
                data.StockSharesOwned[ticker] = Math.Max(0, owned - diluted);
                data.TotalBlackSwanLosses += (long)Math.Round(diluted * crashed);
                extra = $"无力分摊遭债权稀释 -{diluted}股";
            }
        }

        AddStockLog(data, $"黑天鹅! {def.Ticker}跌至{crashed:N0}g ({extra})");
        message = $"【黑天鹅突发】{def.Name}发生生产事故！股价暴跌至 {crashed:N0}g（{extra}）。";
        return true;
    }

    // ========================================================================
    // 2. FRIDAY ROYAL BLACK MARKET LIVE AI AUCTION
    // ========================================================================
    public static bool IsFriday(int totalDays) => totalDays >= 0 && (totalDays % 7 == 4); // Day 5 (Fri): 0-based index 4 % 7 == 4!

    public static bool IsAuctionOpenToday(EconomySaveData data)
    {
        int today = BankEngine.GetEffectiveToday(data);
        int dom = Game1.Date != null ? Game1.dayOfMonth : ((today % 28) + 1);
        return dom % 7 == 5 || data.VipAuctionPassDay == today;
    }

    private static void GenerateAuctionLotsForDay(EconomySaveData data, int today)
    {
        data.LastAuctionDayGenerated = today;
        data.CurrentAuctionLots.Clear();

        var shuffled = AuctionPool.OrderBy(_ => Game1.random.Next()).Take(2).ToArray();
        // Guarantee Auto-Petter or FairyBox leads on first generation or VIP salon for exhilarating auction!
        if (!shuffled.Any(l => l.ItemQualifiedId == "(BC)272"))
            shuffled[0] = AuctionPool[0];

        foreach (var def in shuffled)
        {
            double maxRatio = 1.32 + Game1.random.NextDouble() * 0.45;
            data.CurrentAuctionLots.Add(new BlackMarketLotRecord
            {
                ItemQualifiedId = def.ItemQualifiedId,
                DisplayName = def.DisplayName,
                Quantity = def.Quantity,
                BasePrice = def.BasePrice,
                CurrentBid = def.BasePrice,
                HighestBidderName = RivalTycoonNames[Game1.random.Next(RivalTycoonNames.Length)],
                AiMaxBudget = (int)(Math.Round((def.BasePrice * maxRatio) / 10_000.0) * 10_000),
                IsClosed = false,
                IsWonByPlayer = false
            });
        }
    }

    public static bool TryActivateVipSalonAuction(EconomySaveData data, out string message)
    {
        EnsureInitialized(data);
        int today = BankEngine.GetEffectiveToday(data);
        if (IsAuctionOpenToday(data))
        {
            message = "当前黑市拍卖厅已在营业中！";
            return false;
        }

        if (!EstateEngine.TrySpendLiquid(data, VipSalonCost))
        {
            message = $"资金不足 VIP 秘密包场通行证费用 {VipSalonCost:N0}g。";
            return false;
        }

        data.VipAuctionPassDay = today;
        GenerateAuctionLotsForDay(data, today);
        AddEndgameLog(data, $"开启皇家黑市 VIP 秘密加场 -{VipSalonCost:N0}g", today);
        message = $"已支付 {VipSalonCost:N0}g 密令包场，今日【皇家黑市暗拍厅】提前开放！";
        return true;
    }

    public static bool TryBidOnAuctionLot(EconomySaveData data, int lotIndex, int stepIncrement, bool buyoutNow, out string message)
    {
        EnsureInitialized(data);
        if (!IsAuctionOpenToday(data))
        {
            message = "皇家黑市仅每周五开拍（或先购 VIP 包场令立即开拍）。";
            return false;
        }

        if (lotIndex < 0 || lotIndex >= data.CurrentAuctionLots.Count)
        {
            message = "无效的拍品编号。";
            return false;
        }

        var lot = data.CurrentAuctionLots[lotIndex];
        if (lot.IsClosed)
        {
            message = $"【{lot.DisplayName}】本场已拍结。";
            return false;
        }

        int buyoutPrice = (int)Math.Round(lot.BasePrice * 2.10 / 10_000.0) * 10_000;
        int offer = buyoutNow ? Math.Max(lot.CurrentBid + stepIncrement, buyoutPrice) : lot.CurrentBid + stepIncrement;

        long totalLiquid = Math.Max(0, Game1.player?.Money ?? 0) + data.DemandDepositBalance;
        if (totalLiquid < offer)
        {
            message = $"现金+活期不足本次出价 {offer:N0}g！";
            return false;
        }

        // Rival AI tycoons counter-bid if offer is still well below their psychological ceiling
        if (!buyoutNow && offer + stepIncrement <= lot.AiMaxBudget)
        {
            string rival = RivalTycoonNames[Game1.random.Next(RivalTycoonNames.Length)];
            lot.CurrentBid = offer + stepIncrement;
            lot.HighestBidderName = rival;
            message = $"你出价 {offer:N0}g，但【{rival}】当场举牌加价至 {lot.CurrentBid:N0}g！继续加价或直接一口价截胡！";
            return false; // Keeps lot open for player to raise bid!
        }

        // Player wins the lot!
        if (!EstateEngine.TrySpendLiquid(data, offer))
        {
            message = $"扣款失败，请确认可用余额充足（{offer:N0}g）。";
            return false;
        }

        lot.CurrentBid = offer;
        lot.HighestBidderName = "玩家";
        lot.IsClosed = true;
        lot.IsWonByPlayer = true;
        data.MercantilePrestige += 20;

        Item reward = CreateSafeLotItem(lot.ItemQualifiedId, lot.Quantity);
        string dest = SuperChestBridge.DeliverItemToStorageOrPlayer(reward);
        AddEndgameLog(data, $"黑市拍得【{lot.DisplayName}】-{offer:N0}g ({dest})");
        message = $"落槌成交！以 {offer:N0}g 击退竞争对手拍得【{lot.DisplayName} x{lot.Quantity}】（{dest}，声望 +20）！";
        return true;
    }

    public static Item CreateSafeLotItem(string qid, int quantity)
    {
        Item? created = ItemRegistry.Create(qid, Math.Max(1, quantity), 0, allowNull: true);
        return created ?? ItemRegistry.Create("(O)74", Math.Max(1, quantity));
    }

    // ========================================================================
    // 3. CUSTOM WEATHER ALTAR & MINE BODYGUARD PROTECTION
    // ========================================================================
    public static bool TryOrderTomorrowWeather(EconomySaveData data, string weatherId, int cost, string label, out string message)
    {
        Season nextSeason = Game1.season;
        int nextDom = Game1.dayOfMonth + 1;
        if (nextDom > 28)
        {
            nextDom = 1;
            nextSeason = (Season)(((int)Game1.season + 1) % 4);
        }

        if (Game1.weatherForTomorrow == Game1.weather_festival ||
            Game1.weatherForTomorrow == Game1.weather_wedding ||
            Utility.isFestivalDay(nextDom, nextSeason))
        {
            message = "明日为小镇节日或婚礼庆典日，天象祭坛无法篡改官方天气（未扣费）。";
            return false;
        }

        if (!EstateEngine.TrySpendLiquid(data, cost))
        {
            message = $"资金不足支付明日{label}天象费用 {cost:N0}g。";
            return false;
        }

        int today = BankEngine.GetEffectiveToday(data);
        data.PendingForcedWeather = weatherId;
        data.PendingForcedWeatherForDay = today + 1;

        ApplyTomorrowWeatherNow(weatherId);
        AddEndgameLog(data, $"天象祭坛预约明日【{label}】-{cost:N0}g", today);
        message = $"天象已应验！已将明日星露谷天气锁定为【{label}】（实付 {cost:N0}g）。";
        return true;
    }

    public static void ReapplyForcedWeatherIfPending(EconomySaveData data)
    {
        int today = BankEngine.GetEffectiveToday(data);
        if (!string.IsNullOrEmpty(data.PendingForcedWeather) && data.PendingForcedWeatherForDay == today + 1)
        {
            ApplyTomorrowWeatherNow(data.PendingForcedWeather);
        }
    }

    private static void ApplyTomorrowWeatherNow(string weatherId)
    {
        Game1.weatherForTomorrow = weatherId;
        if (Game1.netWorldState?.Value != null)
        {
            Game1.netWorldState.Value.WeatherForTomorrow = weatherId;
            Game1.netWorldState.Value.GetWeatherForLocation("Default").WeatherForTomorrow = weatherId;
        }
    }

    public static bool TryHireBodyguard(EconomySaveData data, out string message)
    {
        if (data.ActiveBodyguardCharges >= MaxBodyguardCharges)
        {
            message = $"铁壁护卫次数已满 {MaxBodyguardCharges} 次上限。";
            return false;
        }

        if (!EstateEngine.TrySpendLiquid(data, BodyguardPackCost))
        {
            message = $"资金不足雇佣铁壁护卫队 {BodyguardPackCost:N0}g。";
            return false;
        }

        data.ActiveBodyguardCharges = Math.Min(MaxBodyguardCharges, data.ActiveBodyguardCharges + BodyguardPackCharges);
        AddEndgameLog(data, $"雇佣铁壁护卫 +{BodyguardPackCharges}次 -{BodyguardPackCost:N0}g");
        message = $"签约成功！下矿/探险受致命伤害时将自动救主回满状态（当前护卫次数：{data.ActiveBodyguardCharges} 次）。";
        return true;
    }

    // ========================================================================
    // 4. MILLION-GOLD TOWN PHILANTHROPY & CHARITY GALA
    // ========================================================================
    public static bool TryFundPhilanthropy(EconomySaveData data, string projectId, out string message)
    {
        var def = PhilanthropyProjects.FirstOrDefault(p => p.Id == projectId);
        if (def == null)
        {
            message = "未知公益工程编号。";
            return false;
        }

        if (data.CompletedPhilanthropyIds.Contains(projectId))
        {
            message = $"【{def.Name}】早已全额竣工！";
            return false;
        }

        if (!EstateEngine.TrySpendLiquid(data, def.Cost))
        {
            message = $"资金不足捐建【{def.Name}】（需 {def.Cost:N0}g）。";
            return false;
        }

        data.CompletedPhilanthropyIds.Add(projectId);
        int today = BankEngine.GetEffectiveToday(data);

        switch (projectId)
        {
            case "CLINIC_SCHOOL":
                BoostAllVillagerFriendship(250);
                data.CreditScore = Math.Clamp(data.CreditScore + 40, 300, 850);
                data.MercantilePrestige += 60;
                break;

            case "TRADE_PORT":
                data.MercantilePrestige += 150;
                break;

            case "GOLDEN_MEMORIAL":
                BoostAllVillagerFriendship(500);
                data.MercantilePrestige += 350;
                SuperChestBridge.DeliverItemToStorageOrPlayer(ItemRegistry.Create("(BC)127", 1));
                break;
        }

        AddEndgameLog(data, $"捐建【{def.Name}】-{def.Cost:N0}g 永久竣工!", today);
        message = $"功德无量！【{def.Name}】竣工启用！（{def.RewardSummary}）";
        return true;
    }

    public static bool TryHostCharityGala(EconomySaveData data, out string message)
    {
        int today = BankEngine.GetEffectiveToday(data);
        int remain = (data.LastCharityGalaTotalDays + CharityGalaCooldownDays) - today;
        if (remain > 0)
        {
            message = $"全镇慈善晚宴冷却中，还需等待 {remain} 天后可再次举办。";
            return false;
        }

        if (!EstateEngine.TrySpendLiquid(data, CharityGalaCost))
        {
            message = $"资金不足举办慈善晚宴费用 {CharityGalaCost:N0}g。";
            return false;
        }

        data.LastCharityGalaTotalDays = today;
        data.MercantilePrestige += 30;
        BoostAllVillagerFriendship(125);

        // Halve all active item dumping saturation penalties across the economy!
        foreach (string key in data.ItemSaturation.Keys.ToList())
        {
            float halved = data.ItemSaturation[key] * 0.5f;
            if (halved < 0.01f)
                data.ItemSaturation.Remove(key);
            else
                data.ItemSaturation[key] = halved;
        }

        AddEndgameLog(data, $"举办鹈鹕镇慈善晚宴 -{CharityGalaCost:N0}g（全镇好感与去库存）", today);
        message = "晚宴宾主尽欢！全镇村民好感度 +125，所有滞销倾销压价减半，声望 +30！";
        return true;
    }

    private static void BoostAllVillagerFriendship(int points)
    {
        if (Game1.player == null || points <= 0)
            return;

        foreach (NPC npc in Utility.getAllCharacters())
        {
            if (npc == null || !npc.CanSocialize || !npc.IsVillager)
                continue;
            if (npc.Name != null && npc.Name.StartsWith(EstateButlerEngine.NpcNamePrefix, StringComparison.Ordinal))
                continue;

            Game1.player.changeFriendship(points, npc);
        }
    }

    // ========================================================================
    // 5. DAILY TICK (STOCK FLUCTUATIONS, DIVIDENDS, BLACK SWANS & FRIDAY AUCTION)
    // ========================================================================
    public static List<string> ProcessDailyEndgameTick(EconomySaveData data, int currentTotalDays)
    {
        EnsureInitialized(data);
        var notes = new List<string>();

        // 1. Update 5 Enterprise Stock Prices tied to Sector Multipliers
        foreach (var s in AllStocks)
        {
            float sectorMult = data.SectorMultipliers.GetValueOrDefault(s.LinkedSector, 1.0f);
            float curPrice = data.StockPrices.GetValueOrDefault(s.Ticker, s.BasePrice);
            float targetFair = s.BasePrice * Math.Clamp(sectorMult, 0.55f, 2.10f);
            double noise = (Game1.random.NextDouble() * 0.14) - 0.068; // -6.8% ~ +7.2%
            float blended = (float)(curPrice * 0.65 + targetFair * 0.35);
            float nextPrice = (float)Math.Round(Math.Clamp(blended * (1.0 + noise), s.BasePrice * 0.38f, s.BasePrice * 2.85f));
            data.StockPrices[s.Ticker] = nextPrice;

            if (!data.StockHistory.TryGetValue(s.Ticker, out var hist))
            {
                hist = new List<float>();
                data.StockHistory[s.Ticker] = hist;
            }
            hist.Add(nextPrice);
            while (hist.Count > 7)
                hist.RemoveAt(0);
        }

        // 2. Weekly Stock Dividends or Rare Black Swan Emergency Assessment every 7 days
        if (currentTotalDays > 0 && currentTotalDays % 7 == 0)
        {
            long weeklyDiv = 0;
            foreach (var s in AllStocks)
            {
                int shares = data.StockSharesOwned.GetValueOrDefault(s.Ticker, 0);
                if (shares <= 0)
                    continue;

                if (shares >= 100 && Game1.random.NextDouble() < 0.14)
                {
                    if (TriggerStockBlackSwan(data, s.Ticker, out string swanMsg))
                        notes.Add(swanMsg);
                }
                else
                {
                    weeklyDiv += (long)Math.Round(shares * data.StockPrices[s.Ticker] * s.WeeklyDivRate);
                }
            }

            if (weeklyDiv > 0)
            {
                data.DemandDepositBalance += weeklyDiv;
                data.TotalDividendsEarned += weeklyDiv;
                AddStockLog(data, $"周度股息分红到账 +{weeklyDiv:N0}g", currentTotalDays);
                notes.Add($"【证券交易所】本周股票现金分红 +{weeklyDiv:N0}g 已打入银行活期账户！");
            }
        }

        // 3. Generate Weekly Friday Royal Black Market Lots
        if (IsFriday(currentTotalDays) || (Game1.Date != null && Game1.dayOfMonth % 7 == 5))
        {
            GenerateAuctionLotsForDay(data, currentTotalDays);
            notes.Add("【皇家黑市预告】本周五暗拍会已开拍！自动抚摸机与传说饰品现身商会【黑市公益】大厅！");
        }

        // Clear yesterday's applied forced weather if day passed
        if (!string.IsNullOrEmpty(data.PendingForcedWeather) && currentTotalDays >= data.PendingForcedWeatherForDay)
        {
            data.PendingForcedWeather = "";
            data.PendingForcedWeatherForDay = -1;
        }

        return notes;
    }

    private static void DepositCashSafely(EconomySaveData data, long amount)
    {
        if (amount <= 0)
            return;

        if (Game1.player != null)
        {
            long walletRoom = Math.Max(0L, 999_999_999L - Game1.player.Money);
            int toWallet = (int)Math.Min(walletRoom, amount);
            if (toWallet > 0)
            {
                Game1.player.Money += toWallet;
                amount -= toWallet;
            }
        }

        if (amount > 0)
            data.DemandDepositBalance += amount;
    }
}
