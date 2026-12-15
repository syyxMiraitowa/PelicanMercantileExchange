using StardewValley;

namespace PelicanMercantileExchange;

public static class CaravanEngine
{
    public const int MaxActiveFutures = 2;
    public const int MaxActiveVentures = 2;
    public const int FuturesTermDays = 5;
    public const int VentureTermDays = 3;

    public static readonly int[] FuturesMarginPresets = { 10_000, 30_000, 100_000 };

    public sealed record VentureTierDef(int Index, string Name, int CostGold, string Summary);

    public static readonly VentureTierDef[] VentureTiers =
    {
        new(0, "近海香料船", 100_000, "3天返航 · 中等风浪与火山/热带特产收益"),
        new(1, "宝石海武装船", 450_000, "3天返航 · 高现金回流 + 铱锭/龙牙/五彩碎片"),
        new(2, "帝国皇家宝船", 1_200_000, "3天返航 · 最高 205% 回报 + 自动抚摸机/大量碎片，遇难重损")
    };

    private sealed record OrderTemplate(string QualifiedItemId, string DisplayName, int BasePrice, int MinQty, int MaxQty, string ClientName);

    private static readonly OrderTemplate[] OrderCatalog =
    {
        new("(O)348", "果酒", 1200, 10, 28, "祖祖城皇家宴会厅"),
        new("(O)432", "松露油", 1065, 12, 32, "芬吉尔米其林联盟"),
        new("(O)337", "铱锭", 1000, 10, 24, "矮人精密锻造坊"),
        new("(O)424", "奶酪", 230, 20, 48, "卡利科西餐连锁"),
        new("(O)340", "野生蜂蜜", 100, 25, 60, "姜岛度假甜品屋"),
        new("(O)724", "枫糖浆", 200, 18, 45, "祖祖城糖果商社"),
        new("(O)72", "钻石", 750, 8, 20, "宝石街拍卖行"),
        new("(O)303", "淡啤酒", 300, 20, 50, "星之果实远洋酒吧"),
        new("(O)344", "果酱", 160, 20, 50, "翡翠谷商旅车队"),
        new("(O)336", "金锭", 250, 18, 45, "格林普尔钟表厂"),
        new("(O)388", "木材", 10, 200, 450, "罗宾木工联合商会"),
        new("(O)335", "铁锭", 100, 25, 65, "铁匠铺远征工坊")
    };

    public static void AddCaravanLog(EconomySaveData data, string message, int? totalDaysOverride = null)
    {
        int effectiveDays = totalDaysOverride ?? (data.LastProcessedTotalDays >= 0 ? data.LastProcessedTotalDays : (Game1.netWorldState?.Value?.Date?.TotalDays ?? 0));
        int zeroBased = Math.Max(0, effectiveDays);
        int seasonIdx = (zeroBased / 28) % 4;
        int dayOfMonth = (zeroBased % 28) + 1;
        string seasonShort = seasonIdx switch
        {
            0 => "春",
            1 => "夏",
            2 => "秋",
            3 => "冬",
            _ => ""
        };
        data.RecentCaravanLogs.Insert(0, $"[{seasonShort}{dayOfMonth}日] {message}");
        while (data.RecentCaravanLogs.Count > 12)
            data.RecentCaravanLogs.RemoveAt(data.RecentCaravanLogs.Count - 1);
    }

    public static void EnsureWeeklyOrders(EconomySaveData data, int currentTotalDays, bool forceRefresh = false)
    {
        int today = Math.Max(0, currentTotalDays);
        int weekIdx = today / 7;
        if (!forceRefresh && data.LastCaravanRefreshWeek == weekIdx && data.CaravanOrders.Count > 0)
            return;

        data.LastCaravanRefreshWeek = weekIdx;
        data.CaravanOrders.Clear();

        int seed = unchecked((int)(Game1.uniqueIDForThisGame % int.MaxValue) + weekIdx * 9157 + (forceRefresh ? Environment.TickCount : 0));
        var rng = new Random(seed);
        var shuffled = OrderCatalog.OrderBy(_ => rng.Next()).Take(3).ToArray();

        for (int i = 0; i < shuffled.Length; i++)
        {
            var t = shuffled[i];
            int qty = rng.Next(t.MinQty, t.MaxQty + 1);
            double premium = 1.55 + rng.NextDouble() * 0.45; // 1.55x ~ 2.00x 锁价大宗溢价
            int lockedUnit = Math.Max(t.BasePrice + 2, (int)Math.Round(t.BasePrice * premium));
            string displayName = ItemRegistry.GetData(t.QualifiedItemId)?.DisplayName ?? t.DisplayName;

            data.CaravanOrders.Add(new CaravanOrderRecord
            {
                ClientName = t.ClientName,
                QualifiedItemId = t.QualifiedItemId,
                ItemDisplayName = displayName,
                RequiredCount = qty,
                DeliveredCount = 0,
                LockedUnitPrice = lockedUnit,
                DeadlineTotalDays = (weekIdx + 1) * 7,
                PrestigeReward = 12 + i * 5 + (t.BasePrice >= 700 ? 6 : 0),
                Completed = false
            });
        }

        AddCaravanLog(data, "新一期远洋商队高价批发采购单已到港（无倾销降价）", today);
    }

    public static bool TryFulfillOrder(EconomySaveData data, string orderId, out string message)
    {
        var order = data.CaravanOrders.FirstOrDefault(o => o.Id == orderId);
        if (order == null)
        {
            message = "未找到该商队订单。";
            return false;
        }
        if (order.Completed || order.RemainingCount <= 0)
        {
            message = "该订单已全部交割完毕！";
            return false;
        }

        int available = SuperChestBridge.CountItemAvailable(order.QualifiedItemId);
        if (available <= 0)
        {
            message = $"超级大箱子与随身背包中均无 {order.ItemDisplayName}。";
            return false;
        }

        int consumed = SuperChestBridge.ConsumeItem(order.QualifiedItemId, order.RemainingCount);
        if (consumed <= 0)
        {
            message = $"无法扣除 {order.ItemDisplayName} 库存。";
            return false;
        }

        order.DeliveredCount += consumed;
        long payout = (long)consumed * order.LockedUnitPrice;
        int safePay = (int)Math.Min(int.MaxValue - Math.Max(0, Game1.player.Money), payout);
        Game1.player.Money += safePay;

        if (order.DeliveredCount >= order.RequiredCount)
        {
            order.Completed = true;
            data.MercantilePrestige += order.PrestigeReward;
            data.CreditScore = Math.Clamp(data.CreditScore + 6, 300, 850);
            AddCaravanLog(data, $"完单【{order.ItemDisplayName} x{order.RequiredCount}】获 {payout:N0}g，声望 +{order.PrestigeReward}");
            message = $"订单完结！交割 {consumed} 个获 {payout:N0}g（零倾销惩罚，声望 +{order.PrestigeReward}，信用 +6）！";
        }
        else
        {
            AddCaravanLog(data, $"部分交割 {order.ItemDisplayName} x{consumed}，入账 {payout:N0}g");
            message = $"已先交割 {consumed} 个获 {payout:N0}g，还需 {order.RemainingCount} 个完单。";
        }

        return true;
    }

    // ========================================================================
    // 20% Margin Sector Futures (5x Leverage, 5-Day Term)
    // ========================================================================
    public static int ComputeFuturesPnL(EconomySaveData data, FuturesContractRecord c)
    {
        float cur = data.SectorMultipliers.GetValueOrDefault(c.Sector, 1.0f);
        float pctMove = (cur - c.EntryMultiplier) / Math.Max(0.2f, c.EntryMultiplier);
        if (!c.IsLong)
            pctMove = -pctMove;

        return (int)Math.Round(c.NotionalAmount * pctMove);
    }

    public static bool TryOpenFutures(EconomySaveData data, MarketSector sector, bool isLong, int marginAmount, out string message)
    {
        if (data.CreditScore < 500)
        {
            message = "信用分低于 500（期货权限已冻结），请先提升信用后再开仓！";
            return false;
        }
        if (data.ActiveFutures.Count >= MaxActiveFutures)
        {
            message = $"同时最多持有 {MaxActiveFutures} 份未结算板块期货合约。";
            return false;
        }
        if (marginAmount < 5000)
        {
            message = "单笔期货保证金不得低于 5,000g。";
            return false;
        }

        if (!TrySpendLiquid(data, marginAmount, out _))
        {
            message = $"现金与活期合计不足保证金 {marginAmount:N0}g。";
            return false;
        }

        int today = BankEngine.GetEffectiveToday(data);
        float entryMult = data.SectorMultipliers.GetValueOrDefault(sector, 1.0f);
        int notional = marginAmount * 5; // 20% 保证金 = 5 倍名义杠杆

        var contract = new FuturesContractRecord
        {
            Sector = sector,
            IsLong = isLong,
            NotionalAmount = notional,
            MarginLocked = marginAmount,
            EntryMultiplier = entryMult,
            OpenTotalDays = today,
            SettleTotalDays = today + FuturesTermDays
        };
        data.ActiveFutures.Add(contract);

        string dirText = isLong ? "做多看涨" : "做空看跌";
        string secName = MarketEngine.GetSectorName(sector);
        AddCaravanLog(data, $"开仓{secName}{dirText} 保证金 {marginAmount:N0}g（名义 {notional:N0}g）");
        message = $"开仓成功！{secName}{dirText}，已冻结保证金 {marginAmount:N0}g（{FuturesTermDays}天后交割）。";
        return true;
    }

    public static bool TryCloseFuturesEarly(EconomySaveData data, string contractId, out string message)
    {
        var c = data.ActiveFutures.FirstOrDefault(f => f.Id == contractId);
        if (c == null)
        {
            message = "未找到该期货合约。";
            return false;
        }

        data.ActiveFutures.Remove(c);
        int pnl = ComputeFuturesPnL(data, c);
        int fee = Math.Max(200, (int)Math.Round(c.MarginLocked * 0.08f));
        int netReturn = Math.Max(0, c.MarginLocked + pnl - fee);
        data.DemandDepositBalance += netReturn;
        data.TotalVentureNetProfit += (netReturn - c.MarginLocked);

        string secName = MarketEngine.GetSectorName(c.Sector);
        AddCaravanLog(data, $"提前平仓{secName}，退回活期 {netReturn:N0}g（净盈亏 {(netReturn - c.MarginLocked):+#,##0;-#,##0;0}g）");
        message = $"已提前平仓！扣除 8% 手续费 {fee:N0}g 后，共 {netReturn:N0}g 已打入银行活期。";
        return true;
    }

    // ========================================================================
    // 3-Day Ocean Caravan Cash Ventures (Real Capital Loss vs Grand Treasure)
    // ========================================================================
    public static bool TryDispatchVenture(EconomySaveData data, int tierIndex, out string message)
    {
        if (tierIndex < 0 || tierIndex >= VentureTiers.Length)
        {
            message = "无效的远洋商船档位。";
            return false;
        }
        if (data.ActiveVentures.Count >= MaxActiveVentures)
        {
            message = $"同时最多派出 {MaxActiveVentures} 支远洋船队。";
            return false;
        }

        var tier = VentureTiers[tierIndex];
        if (!TrySpendLiquid(data, tier.CostGold, out _))
        {
            message = $"现金与活期合计不足 {tier.CostGold:N0}g 投资本金！";
            return false;
        }

        int today = BankEngine.GetEffectiveToday(data);
        data.ActiveVentures.Add(new OceanVentureRecord
        {
            TierIndex = tier.Index,
            TierName = tier.Name,
            InvestedGold = tier.CostGold,
            DepartTotalDays = today,
            ReturnTotalDays = today + VentureTermDays
        });

        AddCaravanLog(data, $"投资 {tier.Name} {tier.CostGold:N0}g 起航（{VentureTermDays}天后开奖）");
        message = $"【{tier.Name}】已扬帆出海！投资本金 {tier.CostGold:N0}g，{VentureTermDays} 天后返港结算。";
        return true;
    }

    public static List<string> ProcessDailyCaravanTick(EconomySaveData data, int currentTotalDays)
    {
        var notifications = new List<string>();
        EnsureWeeklyOrders(data, currentTotalDays);

        // 1. Settle or force-liquidate active Futures
        for (int i = data.ActiveFutures.Count - 1; i >= 0; i--)
        {
            var c = data.ActiveFutures[i];
            int pnl = ComputeFuturesPnL(data, c);
            string secName = MarketEngine.GetSectorName(c.Sector);

            if (pnl <= -(int)(c.MarginLocked * 0.85f) && currentTotalDays < c.SettleTotalDays)
            {
                data.ActiveFutures.RemoveAt(i);
                data.TotalVentureNetProfit -= c.MarginLocked;
                data.CreditScore = Math.Clamp(data.CreditScore - 10, 300, 850);
                AddCaravanLog(data, $"{secName}期货触发85%亏损强制爆仓，保证金 {c.MarginLocked:N0}g 归零（信用 -10）", currentTotalDays);
                notifications.Add($"【期货爆仓】{secName}行情逆转触发强制平仓，保证金 {c.MarginLocked:N0}g 已亏空！");
                continue;
            }

            if (currentTotalDays >= c.SettleTotalDays)
            {
                data.ActiveFutures.RemoveAt(i);
                int rawSettlement = c.MarginLocked + pnl;
                if (rawSettlement >= 0)
                {
                    data.DemandDepositBalance += rawSettlement;
                    data.TotalVentureNetProfit += pnl;
                    if (pnl > 0)
                        data.CreditScore = Math.Clamp(data.CreditScore + 4, 300, 850);
                    AddCaravanLog(data, $"{secName}期货交割入账活期 {rawSettlement:N0}g（盈亏 {pnl:+#,##0;-#,##0;0}g）", currentTotalDays);
                    notifications.Add($"【期货交割】{secName}合约到期，本金及盈亏共 {rawSettlement:N0}g 已入账银行活期！");
                }
                else
                {
                    int extraLoss = Math.Min(-rawSettlement, c.MarginLocked / 2);
                    int actualExtra = TrySweepLiquid(data, extraLoss);
                    data.TotalVentureNetProfit -= (c.MarginLocked + actualExtra);
                    data.CreditScore = Math.Clamp(data.CreditScore - 15, 300, 850);
                    AddCaravanLog(data, $"{secName}期货穿仓！保证金归零并追扣 {actualExtra:N0}g（信用 -15）", currentTotalDays);
                    notifications.Add($"【期货穿仓】{secName}暴跌穿仓，保证金归零且信用扣 15 分！");
                }
            }
        }

        // 2. Resolve returning 3-day Ocean Ventures
        for (int i = data.ActiveVentures.Count - 1; i >= 0; i--)
        {
            var v = data.ActiveVentures[i];
            if (currentTotalDays >= v.ReturnTotalDays)
            {
                data.ActiveVentures.RemoveAt(i);
                notifications.Add(ResolveVenture(data, v, currentTotalDays));
            }
        }

        return notifications;
    }

    public static string ResolveVenture(EconomySaveData data, OceanVentureRecord v, int currentTotalDays, int? forcedOutcomeRoll = null)
    {
        int seed = unchecked((int)(Game1.uniqueIDForThisGame % int.MaxValue) + currentTotalDays * 4871 + v.InvestedGold + v.TierIndex * 313);
        var rng = new Random(seed);
        int roll = forcedOutcomeRoll ?? rng.Next(100);

        if (roll < 28)
        {
            // 风暴海难 · 亏损本金 (仅打捞回 0% ~ 35%)
            double salvagePct = rng.NextDouble() * 0.35;
            int salvage = (int)Math.Round(v.InvestedGold * salvagePct);
            data.DemandDepositBalance += salvage;
            long netLoss = v.InvestedGold - salvage;
            data.TotalVentureNetProfit -= netLoss;

            AddCaravanLog(data, $"{v.TierName}遭遇海难！仅打捞回 {salvage:N0}g（亏损 -{netLoss:N0}g）", currentTotalDays);
            return $"【远洋海难】{v.TierName}遇风暴折戟，仅打捞回 {salvage:N0}g 至活期（净亏 {netLoss:N0}g）！";
        }

        if (roll < 60)
        {
            // 平稳归航 (112% ~ 125% + 热带货箱)
            double mult = 1.12 + rng.NextDouble() * 0.13;
            int cashBack = (int)Math.Round(v.InvestedGold * mult);
            data.DemandDepositBalance += cashBack;
            data.TotalVentureNetProfit += (cashBack - v.InvestedGold);

            string itemId = v.TierIndex == 0 ? "(O)791" : "(O)848"; // 金色椰子 or 火山晶石
            int qty = v.TierIndex == 0 ? 3 : 15;
            Item cargo = ItemRegistry.Create(itemId, qty);
            string where = SuperChestBridge.DeliverItemToStorageOrPlayer(cargo);

            AddCaravanLog(data, $"{v.TierName}平稳返港，回款 {cashBack:N0}g + {cargo.DisplayName}x{qty}（{where}）", currentTotalDays);
            return $"【远洋返航】{v.TierName}平安归来，回款 {cashBack:N0}g 至活期，另附 {cargo.DisplayName}x{qty}（{where}）！";
        }

        if (roll < 88)
        {
            // 满载奇珍 (150% ~ 180% + 稀有金属/碎片)
            double mult = 1.50 + rng.NextDouble() * 0.30;
            int cashBack = (int)Math.Round(v.InvestedGold * mult);
            data.DemandDepositBalance += cashBack;
            data.TotalVentureNetProfit += (cashBack - v.InvestedGold);

            (string iid, int count) = v.TierIndex switch
            {
                0 => ("(O)337", 8),  // 铱锭 x8
                1 => ("(O)852", 5),  // 龙牙 x5
                _ => ("(O)74", 2)    // 五彩碎片 x2
            };
            Item treasure = ItemRegistry.Create(iid, count);
            string where = SuperChestBridge.DeliverItemToStorageOrPlayer(treasure);

            AddCaravanLog(data, $"{v.TierName}大赚！回款 {cashBack:N0}g + {treasure.DisplayName}x{count}（{where}）", currentTotalDays);
            return $"【商船凯旋】{v.TierName}满载归来，{cashBack:N0}g 入账活期，获赠 {treasure.DisplayName}x{count}（{where}）！";
        }

        // >= 88: 传奇秘宝大捷 (205% + 极品神器)
        {
            int cashBack = (int)Math.Round(v.InvestedGold * 2.05);
            data.DemandDepositBalance += cashBack;
            data.TotalVentureNetProfit += (cashBack - v.InvestedGold);

            Item grandItem = v.TierIndex >= 1
                ? (rng.Next(2) == 0 ? ItemRegistry.Create("(BC)272", 1) : ItemRegistry.Create("(O)74", 5)) // 自动抚摸机 or 五彩碎片 x5
                : ItemRegistry.Create("(O)74", 2);
            string where = SuperChestBridge.DeliverItemToStorageOrPlayer(grandItem);

            AddCaravanLog(data, $"{v.TierName}传奇大捷！回款 {cashBack:N0}g + 珍宝【{grandItem.DisplayName} x{grandItem.Stack}】（{where}）", currentTotalDays);
            return $"【传奇海商】{v.TierName}发现黄金航路！{cashBack:N0}g 入账活期，并夺得【{grandItem.DisplayName} x{grandItem.Stack}】（{where}）！";
        }
    }

    private static bool TrySpendLiquid(EconomySaveData data, int amount, out int fromWallet)
    {
        fromWallet = 0;
        int wallet = Math.Max(0, Game1.player?.Money ?? 0);
        if ((long)wallet + data.DemandDepositBalance < amount)
            return false;

        fromWallet = Math.Min(wallet, amount);
        int fromDemand = amount - fromWallet;
        if (fromWallet > 0 && Game1.player != null)
            Game1.player.Money -= fromWallet;
        if (fromDemand > 0)
            data.DemandDepositBalance -= fromDemand;
        return true;
    }

    private static int TrySweepLiquid(EconomySaveData data, int maxAmount)
    {
        if (maxAmount <= 0)
            return 0;

        int swept = 0;
        if (data.DemandDepositBalance > 0)
        {
            int fromDemand = (int)Math.Min(maxAmount, data.DemandDepositBalance);
            data.DemandDepositBalance -= fromDemand;
            swept += fromDemand;
            maxAmount -= fromDemand;
        }
        if (maxAmount > 0 && Game1.player != null && Game1.player.Money > 0)
        {
            int fromWallet = Math.Min(maxAmount, Game1.player.Money);
            Game1.player.Money -= fromWallet;
            swept += fromWallet;
        }
        return swept;
    }
}
