namespace PelicanMercantileExchange;

public enum MarketSector
{
    Produce = 0,          // 鲜果与时令蔬菜
    ForageAndFlowers = 1, // 花卉、蜂蜜与采集
    ArtisanBrewery = 2,   // 精酿酒坊与工匠品
    RanchAndDairy = 3,    // 牧场禽蛋与乳制品
    Fishery = 4,          // 淡水与远洋水产
    MiningAndGems = 5,    // 深岩矿冶与宝石
    GourmetCooking = 6,   // 名厨烹饪料理
    TimberMaterials = 7   // 林木与基础建材
}

public sealed class TermDepositRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string PlanName { get; set; } = "";
    public int Principal { get; set; }
    public float TotalBonusRate { get; set; } // 到期总利率（如 7天 1.8%，14天 4.5%，28天 11.0%）
    public int StartTotalDays { get; set; }
    public int TermDays { get; set; }
    public int MaturityTotalDays => StartTotalDays + TermDays;
}

public sealed class BankLoanRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string LoanTypeName { get; set; } = "";
    public bool IsInstallmentLoan { get; set; } // false = 7天短期周转贷；true = 28天四期分期经营贷
    public int OriginalPrincipal { get; set; }
    public int RemainingPrincipal { get; set; }
    public int AccruedInterest { get; set; }
    public float DailyInterestRate { get; set; }
    public int StartTotalDays { get; set; }
    public int NextDueTotalDays { get; set; }
    public int RemainingInstallments { get; set; } = 1;
    public int OverdueDays { get; set; } = 0;
}

public sealed class CaravanOrderRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string ClientName { get; set; } = "";
    public string QualifiedItemId { get; set; } = "";
    public string ItemDisplayName { get; set; } = "";
    public int RequiredCount { get; set; }
    public int DeliveredCount { get; set; }
    public int LockedUnitPrice { get; set; }
    public int DeadlineTotalDays { get; set; }
    public int PrestigeReward { get; set; }
    public bool Completed { get; set; }
    public int RemainingCount => Math.Max(0, RequiredCount - DeliveredCount);
}

public sealed class FuturesContractRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public MarketSector Sector { get; set; }
    public bool IsLong { get; set; } // true = 做多看涨, false = 做空看跌
    public int NotionalAmount { get; set; }
    public int MarginLocked { get; set; } // 20% 保证金 (5倍杠杆)
    public float EntryMultiplier { get; set; }
    public int OpenTotalDays { get; set; }
    public int SettleTotalDays { get; set; } // OpenTotalDays + 5
}

public sealed class OceanVentureRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public int TierIndex { get; set; }
    public string TierName { get; set; } = "";
    public int InvestedGold { get; set; }
    public int DepartTotalDays { get; set; }
    public int ReturnTotalDays { get; set; } // DepartTotalDays + 3
}

public enum EstateOwnershipStatus
{
    Unowned = 0,
    Leased = 1,
    Owned = 2
}

public sealed class EstateRecord
{
    public string LocationName { get; set; } = "";
    public EstateOwnershipStatus Status { get; set; } = EstateOwnershipStatus.Unowned;
    public int NextRentDueTotalDays { get; set; } = -1;
    public int RentOverdueDays { get; set; } = 0;
    public string MortgageLoanId { get; set; } = "";
    public int ButlerTier { get; set; } = 0; // 0=无, 1=初级农夫(2万/周), 2=全能总管(5.5万/周)
    public string AutoSeedItemId { get; set; } = ""; // ""=智能当季优选, "NONE"=仅收割浇水, 或具体种子ID如 "472"/"486"/"454"
    public bool AutoManageArtisan { get; set; } = true;
    public int NextButlerPayDueTotalDays { get; set; } = -1;
    public int ButlerUnpaidDays { get; set; } = 0;
    public int TotalHarvestedByButler { get; set; } = 0;
    public int TotalArtisanProcessedByButler { get; set; } = 0;
}

public sealed class BlackMarketLotRecord
{
    public string LotId { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string ItemQualifiedId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public int BasePrice { get; set; }
    public int CurrentBid { get; set; }
    public string HighestBidderName { get; set; } = "";
    public int AiMaxBudget { get; set; }
    public bool IsClosed { get; set; }
    public bool IsWonByPlayer { get; set; }
}

public sealed class EconomySaveData
{
    public const string SaveDataKey = "Antigravity.PelicanMercantileExchange.SaveData.v1";

    public int LastProcessedTotalDays { get; set; } = -1;
    public int MercantilePrestige { get; set; } = 0;

    // ---- Market State ----
    public Dictionary<MarketSector, float> SectorMultipliers { get; set; } = new();
    public Dictionary<MarketSector, List<float>> SectorHistory { get; set; } = new();
    public Dictionary<MarketSector, int> NextDayForecastTrend { get; set; } = new(); // +1 看涨, 0 平稳, -1 看跌
    public Dictionary<string, float> ItemSaturation { get; set; } = new(); // QualifiedItemId -> 0.00 ~ 0.55 penalty
    public Dictionary<string, int> TodaySoldRevenueByItem { get; set; } = new();
    public Dictionary<MarketSector, int> TodaySoldRevenueBySector { get; set; } = new();

    public string ActiveHeadlineTitle { get; set; } = "鹈鹕镇商贸平稳开市";
    public string ActiveHeadlineDesc { get; set; } = "祖祖城与星露谷商路畅通，八大商品板块随季节自然浮动。";
    public MarketSector? EventTargetSector { get; set; } = null;
    public float EventSectorMultiplier { get; set; } = 1.0f;
    public int EventDaysRemaining { get; set; } = 0;

    // ---- Commercial Bank State ----
    public long DemandDepositBalance { get; set; } = 0;
    public int CreditScore { get; set; } = 680; // 300 ~ 850
    public long TotalInterestEarned { get; set; } = 0;
    public long TotalInterestPaid { get; set; } = 0;
    public List<TermDepositRecord> TermDeposits { get; set; } = new();
    public List<BankLoanRecord> ActiveLoans { get; set; } = new();
    public List<string> RecentBankLogs { get; set; } = new();

    // ---- Phase 2: Caravan Wholesale Orders, Futures & Ocean Ventures ----
    public int LastCaravanRefreshWeek { get; set; } = -1;
    public List<CaravanOrderRecord> CaravanOrders { get; set; } = new();
    public List<FuturesContractRecord> ActiveFutures { get; set; } = new();
    public List<OceanVentureRecord> ActiveVentures { get; set; } = new();
    public List<string> RecentCaravanLogs { get; set; } = new();
    public long TotalVentureNetProfit { get; set; } = 0;

    // ---- Phase 3 & 4: New Estates (Lease/Buyout/Mortgage) & Physical Butlers ----
    public Dictionary<string, EstateRecord> Estates { get; set; } = new();
    public List<string> RecentEstateLogs { get; set; } = new();

    // ---- Phase 5: Stock Exchange, Royal Black Market Auction, Privileges & Philanthropy ----
    public Dictionary<string, float> StockPrices { get; set; } = new();
    public Dictionary<string, List<float>> StockHistory { get; set; } = new();
    public Dictionary<string, int> StockSharesOwned { get; set; } = new();
    public Dictionary<string, float> StockAvgCost { get; set; } = new();
    public List<string> RecentStockLogs { get; set; } = new();
    public long TotalDividendsEarned { get; set; } = 0;
    public long TotalBlackSwanLosses { get; set; } = 0;

    public int LastAuctionDayGenerated { get; set; } = -1;
    public int VipAuctionPassDay { get; set; } = -1;
    public List<BlackMarketLotRecord> CurrentAuctionLots { get; set; } = new();

    public string PendingForcedWeather { get; set; } = "";
    public int PendingForcedWeatherForDay { get; set; } = -1;
    public int ActiveBodyguardCharges { get; set; } = 0;
    public HashSet<string> CompletedPhilanthropyIds { get; set; } = new();
    public int LastCharityGalaTotalDays { get; set; } = -99;
    public List<string> RecentEndgameLogs { get; set; } = new();

    // ---- Reserved Extensible State ----
    public Dictionary<string, string> ExtensionData { get; set; } = new();
}
