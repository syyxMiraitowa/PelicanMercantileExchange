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

    // ---- Reserved Extensible State for Phases 2 ~ 5 ----
    public Dictionary<string, string> ExtensionData { get; set; } = new();
}
