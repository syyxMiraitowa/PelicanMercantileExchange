using StardewValley;

namespace PelicanMercantileExchange;

public sealed record TermPlanDef(string Name, int Days, float TotalBonusRate, int MaxSinglePrincipal, int CreditReward);

public static class BankEngine
{
    public const long DemandInterestCap = 500_000L;     // 基础前 50万g 享受活期利息（建成黄金荣耀基金后扩至 150万g）
    public const long ExpandedDemandInterestCap = 1_500_000L;

    public static long GetDemandInterestCap(EconomySaveData data) =>
        data.CompletedPhilanthropyIds.Contains("GOLDEN_MEMORIAL") ? ExpandedDemandInterestCap : DemandInterestCap;
    public const float DemandDailyRate = 0.0012f;       // 活期日息 0.12%（50万封顶约 600g/日）
    public const float EarlyWithdrawFeeRate = 0.03f;    // 定期提前赎回违约金 3%
    public const int MaxActiveTermDeposits = 4;
    public const int MaxActiveLoans = 3;

    public static readonly TermPlanDef[] TermPlans =
    {
        new("7天短期定存",  7,  0.018f, 300_000,   8),
        new("14天双周定存", 14, 0.045f, 600_000,  16),
        new("28天整季定存", 28, 0.110f, 1_200_000, 35)
    };

    public static int GetEffectiveToday(EconomySaveData data)
    {
        int gameDays = Game1.netWorldState?.Value?.Date?.TotalDays ?? 0;
        return Math.Max(gameDays, data.LastProcessedTotalDays > 0 ? data.LastProcessedTotalDays : gameDays);
    }

    public static string GetCreditTierLabel(int score) => score switch
    {
        >= 780 => "AAA 皇家授信",
        >= 700 => "A 优质信用",
        >= 600 => "B 标准信用",
        >= 450 => "C 风险关注",
        _ => "D 失信冻结"
    };

    public static int GetMaxCreditLine(EconomySaveData data) => data.CreditScore switch
    {
        >= 780 => 1_500_000,
        >= 700 => 800_000,
        >= 600 => 350_000,
        >= 450 => 100_000,
        _ => 0
    };

    public static float GetLoanRateMultiplier(int score) => score switch
    {
        >= 780 => 0.80f,
        >= 700 => 0.90f,
        >= 600 => 1.00f,
        >= 450 => 1.25f,
        _ => 1.50f
    };

    public static int GetTotalLoanDebt(EconomySaveData data)
    {
        long total = 0;
        foreach (var loan in data.ActiveLoans)
            total += (long)loan.RemainingPrincipal + loan.AccruedInterest;
        return (int)Math.Min(int.MaxValue, total);
    }

    public static int GetAvailableCreditToBorrow(EconomySaveData data)
    {
        int maxLine = GetMaxCreditLine(data);
        int usedPrincipal = data.ActiveLoans.Sum(l => l.RemainingPrincipal);
        return Math.Max(0, maxLine - usedPrincipal);
    }

    public static void AddLog(EconomySaveData data, string message, int? totalDaysOverride = null)
    {
        string datePrefix = "";
        int effectiveDays = totalDaysOverride ?? (data.LastProcessedTotalDays >= 0 ? data.LastProcessedTotalDays : -1);
        if (effectiveDays >= 0)
        {
            int zeroBased = Math.Max(0, effectiveDays);
            // Stardew TotalDays: Spring 1 Y1 = 0 -> DayOfMonth = (totalDays % 28) + 1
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
            datePrefix = $"[{seasonShort}{dayOfMonth}日] ";
        }
        else if (Game1.netWorldState?.Value?.Date is { } date)
        {
            string seasonShort = date.SeasonIndex switch
            {
                0 => "春",
                1 => "夏",
                2 => "秋",
                3 => "冬",
                _ => ""
            };
            datePrefix = $"[{seasonShort}{date.DayOfMonth}日] ";
        }

        data.RecentBankLogs.Insert(0, datePrefix + message);
        while (data.RecentBankLogs.Count > 12)
            data.RecentBankLogs.RemoveAt(data.RecentBankLogs.Count - 1);
    }

    // Optional headless test wallet hook; when null (normal gameplay), uses Game1.player.Money directly.
    public static Func<int>? TestWalletGetter { get; set; }
    public static Action<int>? TestWalletSetter { get; set; }

    private static int GetWallet() => TestWalletGetter != null ? TestWalletGetter() : Game1.player.Money;

    private static void SetWallet(int val)
    {
        if (TestWalletSetter != null)
            TestWalletSetter(val);
        else
            Game1.player.Money = val;
    }

    private static void AdjustPlayerWallet(int delta)
    {
        long target = Math.Clamp((long)GetWallet() + delta, 0L, 999_999_999L);
        SetWallet((int)target);
    }

    // ========================================================================
    // Demand Deposit Operations
    // ========================================================================
    public static bool TryDepositDemand(EconomySaveData data, int amount, out string message)
    {
        if (amount <= 0)
        {
            message = "请输入有效的存款金额。";
            return false;
        }
        int actual = Math.Min(amount, GetWallet());
        if (actual <= 0)
        {
            message = "随身现金不足，无法存入。";
            return false;
        }

        AdjustPlayerWallet(-actual);
        data.DemandDepositBalance += actual;
        AddLog(data, $"活期存入 +{actual:N0}g（余额 {data.DemandDepositBalance:N0}g）");
        message = $"已存入活期账户 {actual:N0}g。";
        return true;
    }

    public static bool TryWithdrawDemand(EconomySaveData data, int amount, out string message)
    {
        if (amount <= 0 || data.DemandDepositBalance <= 0)
        {
            message = "活期账户没有可取余额。";
            return false;
        }

        long maxWalletRoom = Math.Max(0L, 999_999_999L - GetWallet());
        int actual = (int)Math.Min(Math.Min((long)amount, data.DemandDepositBalance), maxWalletRoom);
        if (actual <= 0)
        {
            message = "随身钱包已达上限。";
            return false;
        }

        data.DemandDepositBalance -= actual;
        AdjustPlayerWallet(actual);
        AddLog(data, $"活期支取 -{actual:N0}g（余额 {data.DemandDepositBalance:N0}g）");
        message = $"已从活期账户取出 {actual:N0}g。";
        return true;
    }

    // ========================================================================
    // Term Deposit (CD) Operations
    // ========================================================================
    public static bool TryCreateTermDeposit(EconomySaveData data, int planIndex, int principal, out string message)
    {
        if (planIndex < 0 || planIndex >= TermPlans.Length)
        {
            message = "无效的定存方案。";
            return false;
        }
        if (data.TermDeposits.Count >= MaxActiveTermDeposits)
        {
            message = $"最多同时持有 {MaxActiveTermDeposits} 笔定期存单。";
            return false;
        }

        var plan = TermPlans[planIndex];
        int actual = Math.Min(principal, plan.MaxSinglePrincipal);
        if (actual < 5000)
        {
            message = "定期存单起存金额为 5,000g。";
            return false;
        }

        // Allow funding from Wallet first, then Demand Deposit!
        long totalLiquid = (long)GetWallet() + data.DemandDepositBalance;
        if (totalLiquid < actual)
        {
            message = $"可用资金（现金+活期）不足 {actual:N0}g。";
            return false;
        }

        int fromWallet = Math.Min(GetWallet(), actual);
        int fromDemand = actual - fromWallet;
        if (fromWallet > 0) AdjustPlayerWallet(-fromWallet);
        if (fromDemand > 0) data.DemandDepositBalance -= fromDemand;

        int today = GetEffectiveToday(data);
        var cd = new TermDepositRecord
        {
            PlanName = plan.Name,
            Principal = actual,
            TotalBonusRate = plan.TotalBonusRate,
            StartTotalDays = today,
            TermDays = plan.Days
        };
        data.TermDeposits.Add(cd);

        int expectedInterest = (int)Math.Round(actual * plan.TotalBonusRate);
        AddLog(data, $"办理{plan.Name} {actual:N0}g（预计利息 +{expectedInterest:N0}g）");
        message = $"成功认购 {plan.Name} {actual:N0}g！";
        return true;
    }

    public static bool TryRedeemTermDeposit(EconomySaveData data, string id, out string message)
    {
        var cd = data.TermDeposits.FirstOrDefault(t => t.Id == id);
        if (cd == null)
        {
            message = "未找到该笔存单。";
            return false;
        }

        int today = GetEffectiveToday(data);
        data.TermDeposits.Remove(cd);

        if (today >= cd.MaturityTotalDays)
        {
            int interest = (int)Math.Round(cd.Principal * cd.TotalBonusRate);
            data.DemandDepositBalance += cd.Principal + interest;
            data.TotalInterestEarned += interest;
            data.CreditScore = Math.Clamp(data.CreditScore + 12, 300, 850);
            AddLog(data, $"{cd.PlanName}到期兑付：本息 +{cd.Principal + interest:N0}g 转入活期");
            message = $"存单到期兑付！本息共 {cd.Principal + interest:N0}g 已转入活期账户。";
        }
        else
        {
            int fee = Math.Max(100, (int)Math.Round(cd.Principal * EarlyWithdrawFeeRate));
            int payout = Math.Max(0, cd.Principal - fee);
            AdjustPlayerWallet(payout);
            AddLog(data, $"提前赎回{cd.PlanName}：扣除手续费 {fee:N0}g，退回现金 {payout:N0}g");
            message = $"已提前支取（损失利息并扣 3% 手续费 {fee:N0}g），退回现金 {payout:N0}g。";
        }
        return true;
    }

    // ========================================================================
    // Commercial Loan Operations
    // ========================================================================
    public static bool TryTakeLoan(EconomySaveData data, bool installment28Day, int amount, out string message)
    {
        if (data.CreditScore < 450)
        {
            message = "当前信用评级为 D（失信冻结），无法申请新贷款。请先结清逾期欠款或办理定存修复信用。";
            return false;
        }
        if (data.ActiveLoans.Count >= MaxActiveLoans)
        {
            message = $"最多同时持有 {MaxActiveLoans} 笔未结清贷款。";
            return false;
        }

        int avail = GetAvailableCreditToBorrow(data);
        if (avail < 5000)
        {
            message = "剩余可用授信额度不足 5,000g。";
            return false;
        }

        int actual = Math.Clamp(amount, 5000, avail);
        float baseDailyRate = installment28Day ? 0.0040f : 0.0075f;
        float finalDailyRate = baseDailyRate * GetLoanRateMultiplier(data.CreditScore);
        int today = GetEffectiveToday(data);

        var loan = new BankLoanRecord
        {
            LoanTypeName = installment28Day ? "28天四期经营按揭贷" : "7天短期商业周转贷",
            IsInstallmentLoan = installment28Day,
            OriginalPrincipal = actual,
            RemainingPrincipal = actual,
            AccruedInterest = 0,
            DailyInterestRate = finalDailyRate,
            StartTotalDays = today,
            NextDueTotalDays = today + 7,
            RemainingInstallments = installment28Day ? 4 : 1,
            OverdueDays = 0
        };

        data.ActiveLoans.Add(loan);
        AdjustPlayerWallet(actual);
        AddLog(data, $"申请{loan.LoanTypeName} +{actual:N0}g（日息 {finalDailyRate * 100f:0.00}%）");
        message = $"贷款审批通过！{actual:N0}g 已打入你的随身钱包。";
        return true;
    }

    public static bool TryRepayLoan(EconomySaveData data, string loanId, int maxPayAmount, out string message)
    {
        var loan = data.ActiveLoans.FirstOrDefault(l => l.Id == loanId);
        if (loan == null)
        {
            message = "未找到该笔贷款。";
            return false;
        }

        int totalOwed = loan.RemainingPrincipal + loan.AccruedInterest;
        int wantPay = Math.Min(maxPayAmount, totalOwed);

        long totalLiquid = (long)GetWallet() + data.DemandDepositBalance;
        int actualPay = (int)Math.Min(wantPay, totalLiquid);
        if (actualPay <= 0)
        {
            message = "现金与活期存款均不足，无法还款。";
            return false;
        }

        // Deduct from Wallet first, then Demand Deposit
        int fromWallet = Math.Min(GetWallet(), actualPay);
        int fromDemand = actualPay - fromWallet;
        if (fromWallet > 0) AdjustPlayerWallet(-fromWallet);
        if (fromDemand > 0) data.DemandDepositBalance -= fromDemand;

        // Pay accrued interest first, then principal
        int interestPaid = Math.Min(actualPay, loan.AccruedInterest);
        loan.AccruedInterest -= interestPaid;
        data.TotalInterestPaid += interestPaid;

        int principalPaid = actualPay - interestPaid;
        loan.RemainingPrincipal -= principalPaid;

        if (loan.RemainingPrincipal <= 0 && loan.AccruedInterest <= 0)
        {
            data.ActiveLoans.Remove(loan);
            int reward = loan.OverdueDays == 0 ? (loan.IsInstallmentLoan ? 22 : 12) : 4;
            data.CreditScore = Math.Clamp(data.CreditScore + reward, 300, 850);
            AddLog(data, $"结清{loan.LoanTypeName} -{actualPay:N0}g（信用分 +{reward}）");
            message = $"贷款已全额结清！信用评分提升至 {data.CreditScore}。";
        }
        else
        {
            if (loan.OverdueDays > 0 && loan.AccruedInterest == 0)
                loan.OverdueDays = 0;
            AddLog(data, $"偿还{loan.LoanTypeName} -{actualPay:N0}g（剩余本息 {loan.RemainingPrincipal + loan.AccruedInterest:N0}g）");
            message = $"已还款 {actualPay:N0}g，剩余欠款 {loan.RemainingPrincipal + loan.AccruedInterest:N0}g。";
        }
        return true;
    }

    // ========================================================================
    // Daily Morning Bank Settlement (Interest, CD Maturity, Loan Billing & Seizure)
    // ========================================================================
    public static List<string> ProcessDailyBankTick(EconomySaveData data, int currentTotalDays)
    {
        var notifications = new List<string>();

        // 1. Demand deposit daily interest (capped at 500,000g base, or 1,500,000g with Golden Memorial upgrade)
        if (data.DemandDepositBalance > 0)
        {
            long interestBearing = Math.Min(data.DemandDepositBalance, GetDemandInterestCap(data));
            int dailyInt = (int)Math.Floor(interestBearing * DemandDailyRate);
            if (dailyInt > 0)
            {
                data.DemandDepositBalance += dailyInt;
                data.TotalInterestEarned += dailyInt;
            }
        }

        // 2. Auto-mature completed Term Deposits into Demand Deposit
        for (int i = data.TermDeposits.Count - 1; i >= 0; i--)
        {
            var cd = data.TermDeposits[i];
            if (currentTotalDays >= cd.MaturityTotalDays)
            {
                int interest = (int)Math.Round(cd.Principal * cd.TotalBonusRate);
                data.DemandDepositBalance += cd.Principal + interest;
                data.TotalInterestEarned += interest;
                int bonusCredit = TermPlans.FirstOrDefault(p => p.Days == cd.TermDays)?.CreditReward ?? 10;
                data.CreditScore = Math.Clamp(data.CreditScore + bonusCredit, 300, 850);
                data.TermDeposits.RemoveAt(i);

                string note = $"【鹈鹕镇银行】{cd.PlanName}到期，本息 {cd.Principal + interest:N0}g 已入账活期（信用 +{bonusCredit}）！";
                AddLog(data, $"{cd.PlanName}到期自动入账 +{cd.Principal + interest:N0}g", currentTotalDays);
                notifications.Add(note);
            }
        }

        // 3. Loan Daily Interest Accrual, Installment Auto-Debit, Overdue Penalty & Forced Seizure
        for (int i = data.ActiveLoans.Count - 1; i >= 0; i--)
        {
            var loan = data.ActiveLoans[i];
            float effRate = loan.OverdueDays > 0 ? loan.DailyInterestRate * 2.0f : loan.DailyInterestRate;
            int dayInterest = Math.Max(1, (int)Math.Round(loan.RemainingPrincipal * effRate));
            loan.AccruedInterest += dayInterest;

            if (currentTotalDays < loan.NextDueTotalDays)
                continue;

            // Due date reached! Calculate installment due
            int principalDue = loan.RemainingInstallments <= 1
                ? loan.RemainingPrincipal
                : (int)Math.Ceiling(loan.RemainingPrincipal / (double)loan.RemainingInstallments);
            int totalDueNow = principalDue + loan.AccruedInterest;

            // Try auto-debit from Demand Deposit first, then Player Wallet
            long availLiquid = data.DemandDepositBalance + GetWallet();
            if (availLiquid >= totalDueNow)
            {
                long fromDemand = Math.Min(data.DemandDepositBalance, totalDueNow);
                int fromWallet = (int)(totalDueNow - fromDemand);
                data.DemandDepositBalance -= fromDemand;
                if (fromWallet > 0) AdjustPlayerWallet(-fromWallet);

                data.TotalInterestPaid += loan.AccruedInterest;
                loan.AccruedInterest = 0;
                loan.RemainingPrincipal -= principalDue;
                loan.RemainingInstallments = Math.Max(0, loan.RemainingInstallments - 1);
                loan.OverdueDays = 0;

                if (loan.RemainingPrincipal <= 0)
                {
                    data.ActiveLoans.RemoveAt(i);
                    int creditUp = loan.IsInstallmentLoan ? 25 : 12;
                    data.CreditScore = Math.Clamp(data.CreditScore + creditUp, 300, 850);
                    AddLog(data, $"{loan.LoanTypeName}按期自动结清 -{totalDueNow:N0}g（信用 +{creditUp}）", currentTotalDays);
                    notifications.Add($"【鹈鹕镇银行】{loan.LoanTypeName}已自动扣款结清（-{totalDueNow:N0}g，信用 +{creditUp}）。");
                }
                else
                {
                    loan.NextDueTotalDays = currentTotalDays + 7;
                    AddLog(data, $"{loan.LoanTypeName}自动扣还分期 -{totalDueNow:N0}g", currentTotalDays);
                    notifications.Add($"【鹈鹕镇银行】已自动扣还贷款分期 {totalDueNow:N0}g（剩余本金 {loan.RemainingPrincipal:N0}g）。");
                }
            }
            else
            {
                // Partial sweep + Overdue penalty!
                if (availLiquid > 0)
                {
                    int swept = (int)availLiquid;
                    data.DemandDepositBalance = 0;
                    SetWallet(0);
                    int intCov = Math.Min(swept, loan.AccruedInterest);
                    loan.AccruedInterest -= intCov;
                    data.TotalInterestPaid += intCov;
                    loan.RemainingPrincipal -= (swept - intCov);
                }

                loan.OverdueDays++;
                data.CreditScore = Math.Clamp(data.CreditScore - 18, 300, 850);

                if (loan.OverdueDays > 3 && data.TermDeposits.Count > 0)
                {
                    // Forced Bank Seizure of Term Deposits after 3-day grace period!
                    var seized = data.TermDeposits[0];
                    data.TermDeposits.RemoveAt(0);
                    int liquidationValue = (int)Math.Round(seized.Principal * 0.95f);
                    int debt = loan.RemainingPrincipal + loan.AccruedInterest;
                    int applied = Math.Min(liquidationValue, debt);

                    int intCov = Math.Min(applied, loan.AccruedInterest);
                    loan.AccruedInterest -= intCov;
                    loan.RemainingPrincipal -= (applied - intCov);

                    int surplus = liquidationValue - applied;
                    if (surplus > 0) data.DemandDepositBalance += surplus;

                    data.CreditScore = Math.Clamp(data.CreditScore - 35, 300, 850);
                    AddLog(data, $"逾期超3天！银行强制折价赎回{seized.PlanName}抵债 {applied:N0}g", currentTotalDays);
                    notifications.Add($"【银行催收执行】贷款逾期超过3天，银行已强制清算你的{seized.PlanName}抵偿欠款，信用大幅下降！");

                    if (loan.RemainingPrincipal <= 0 && loan.AccruedInterest <= 0)
                        data.ActiveLoans.RemoveAt(i);
                }
                else
                {
                    AddLog(data, $"{loan.LoanTypeName}逾期第{loan.OverdueDays}天（双倍罚息计收中，信用 -18）", currentTotalDays);
                    notifications.Add($"【银行逾期警告】贷款还款余额不足（逾期第 {loan.OverdueDays}/3 天），正在计收双倍罚息并扣除信用分！");
                }
            }
        }

        return notifications;
    }
}
