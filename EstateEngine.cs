using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Objects;
using xTile.Dimensions;
using SObject = StardewValley.Object;

namespace PelicanMercantileExchange;

public static class EstateEngine
{
    public static void EnsureEstatesInitialized(EconomySaveData data)
    {
        foreach (var def in EstateMapBuilder.AllEstates)
        {
            if (!data.Estates.TryGetValue(def.LocationName, out var rec) || rec == null)
            {
                data.Estates[def.LocationName] = new EstateRecord
                {
                    LocationName = def.LocationName,
                    Status = EstateOwnershipStatus.Unowned
                };
            }
        }
    }

    public static void AddEstateLog(EconomySaveData data, string message, int? totalDaysOverride = null)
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
        data.RecentEstateLogs.Insert(0, $"[{seasonShort}{dayOfMonth}日] {message}");
        while (data.RecentEstateLogs.Count > 12)
            data.RecentEstateLogs.RemoveAt(data.RecentEstateLogs.Count - 1);
    }

    public static bool TryLeaseEstate(EconomySaveData data, string locName, out string message)
    {
        EnsureEstatesInitialized(data);
        var def = EstateMapBuilder.AllEstates.FirstOrDefault(e => e.LocationName == locName);
        if (def == null)
        {
            message = "未找到该庄园配置。";
            return false;
        }

        var rec = data.Estates[locName];
        if (rec.Status != EstateOwnershipStatus.Unowned)
        {
            message = rec.Status == EstateOwnershipStatus.Owned
                ? $"你已永久拥有【{def.DisplayName}】产权，无需租赁。"
                : $"你当前已在租赁【{def.DisplayName}】。";
            return false;
        }

        if (!TrySpendLiquid(data, def.WeeklyRent))
        {
            message = $"现金与活期存款合计不足首周租金 {def.WeeklyRent:N0}g。";
            return false;
        }

        int today = BankEngine.GetEffectiveToday(data);
        rec.Status = EstateOwnershipStatus.Leased;
        rec.NextRentDueTotalDays = today + 7;
        rec.RentOverdueDays = 0;
        AddEstateLog(data, $"签约周租【{def.DisplayName}】-{def.WeeklyRent:N0}g", today);
        message = $"签约成功！已支付首周租金 {def.WeeklyRent:N0}g，随时可传送前往【{def.DisplayName}】。";
        return true;
    }

    public static bool TryBuyoutEstateFull(EconomySaveData data, string locName, out string message)
    {
        EnsureEstatesInitialized(data);
        var def = EstateMapBuilder.AllEstates.FirstOrDefault(e => e.LocationName == locName);
        if (def == null)
        {
            message = "未找到该庄园配置。";
            return false;
        }

        var rec = data.Estates[locName];
        if (rec.Status == EstateOwnershipStatus.Owned)
        {
            message = $"你已持有【{def.DisplayName}】永久产权。";
            return false;
        }

        int rebate = rec.Status == EstateOwnershipStatus.Leased ? def.WeeklyRent / 2 : 0;
        int cost = Math.Max(0, def.BuyoutPrice - rebate);
        if (!TrySpendLiquid(data, cost))
        {
            message = $"现金与活期合计不足全款买断价 {cost:N0}g。";
            return false;
        }

        int today = BankEngine.GetEffectiveToday(data);
        rec.Status = EstateOwnershipStatus.Owned;
        rec.NextRentDueTotalDays = -1;
        rec.RentOverdueDays = 0;
        data.MercantilePrestige += 35;
        data.CreditScore = Math.Clamp(data.CreditScore + 15, 300, 850);

        AddEstateLog(data, $"全款买断【{def.DisplayName}】-{cost:N0}g（声望 +35，信用 +15）", today);
        message = $"恭喜买断【{def.DisplayName}】永久产权！（实付 {cost:N0}g，声望 +35，信用 +15）";
        return true;
    }

    public static bool TryBuyEstateWithMortgage(EconomySaveData data, string locName, out string message)
    {
        EnsureEstatesInitialized(data);
        var def = EstateMapBuilder.AllEstates.FirstOrDefault(e => e.LocationName == locName);
        if (def == null)
        {
            message = "未找到该庄园配置。";
            return false;
        }

        var rec = data.Estates[locName];
        if (rec.Status == EstateOwnershipStatus.Owned)
        {
            message = $"你已持有【{def.DisplayName}】永久产权。";
            return false;
        }
        if (data.CreditScore < 580)
        {
            message = "信用分低于 580，商业银行暂不支持 30% 首付地产按揭。";
            return false;
        }
        if (data.ActiveLoans.Count >= BankEngine.MaxActiveLoans + 1)
        {
            message = "名下未结清贷款（含按揭）已达上限，请先结清部分贷款后再申请按揭。";
            return false;
        }

        int downPayment = (int)Math.Round(def.BuyoutPrice * 0.30);
        int principal = def.BuyoutPrice - downPayment;

        if (!TrySpendLiquid(data, downPayment))
        {
            message = $"现金与活期合计不足 30% 首付 {downPayment:N0}g。";
            return false;
        }

        int today = BankEngine.GetEffectiveToday(data);
        float rateMult = BankEngine.GetLoanRateMultiplier(data.CreditScore);
        float dailyRate = 0.0040f * rateMult;

        var mortgage = new BankLoanRecord
        {
            LoanTypeName = "庄园地产按揭贷",
            IsInstallmentLoan = true,
            OriginalPrincipal = principal,
            RemainingPrincipal = principal,
            AccruedInterest = 0,
            DailyInterestRate = dailyRate,
            StartTotalDays = today,
            NextDueTotalDays = today + 7,
            RemainingInstallments = 4,
            OverdueDays = 0
        };
        data.ActiveLoans.Add(mortgage);
        BankEngine.AddLog(data, $"办理【{def.DisplayName}】按揭 {principal:N0}g（28天4期）", today);

        rec.Status = EstateOwnershipStatus.Owned;
        rec.MortgageLoanId = mortgage.Id;
        rec.NextRentDueTotalDays = -1;
        rec.RentOverdueDays = 0;
        data.MercantilePrestige += 25;

        AddEstateLog(data, $"30%首付({downPayment:N0}g)按揭购入【{def.DisplayName}】", today);
        message = $"按揭购房成功！已付首付 {downPayment:N0}g，余款 {principal:N0}g 分 28 天 4 期从银行自动扣还！";
        return true;
    }

    public static bool TryTerminateLease(EconomySaveData data, string locName, out string message)
    {
        EnsureEstatesInitialized(data);
        var def = EstateMapBuilder.AllEstates.FirstOrDefault(e => e.LocationName == locName);
        if (def == null)
        {
            message = "未找到该庄园配置。";
            return false;
        }

        var rec = data.Estates[locName];
        if (rec.Status != EstateOwnershipStatus.Leased)
        {
            message = rec.Status == EstateOwnershipStatus.Owned
                ? "永久产权庄园无需退租。"
                : "你当前并未租赁该庄园。";
            return false;
        }

        int evacuated = EvacuateEstateItemsToStorage(locName);
        EstateButlerEngine.DespawnButler(locName);
        rec.Status = EstateOwnershipStatus.Unowned;
        rec.NextRentDueTotalDays = -1;
        rec.RentOverdueDays = 0;
        rec.ButlerTier = 0;
        rec.NextButlerPayDueTotalDays = -1;
        rec.ButlerUnpaidDays = 0;

        AddEstateLog(data, $"主动退租【{def.DisplayName}】，安全回收 {evacuated} 组设备物品");
        message = $"已退租【{def.DisplayName}】！庄园内 {evacuated} 件机器/宝箱物品已全部退回大箱子/背包。";
        return true;
    }

    public static int EvacuateEstateItemsToStorage(string locName)
    {
        GameLocation? loc = Game1.getLocationFromName(locName);
        if (loc == null)
            return 0;

        int movedCount = 0;

        foreach (var pair in loc.Objects.Pairs.ToList())
        {
            Vector2 tile = pair.Key;
            SObject obj = pair.Value;

            if (obj is Chest chest && chest.playerChest.Value)
            {
                var items = chest.GetItemsForPlayer(Game1.player.UniqueMultiplayerID);
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null)
                    {
                        SuperChestBridge.DeliverItemToStorageOrPlayer(items[i]);
                        items[i] = null;
                        movedCount++;
                    }
                }
                SuperChestBridge.DeliverItemToStorageOrPlayer(ItemRegistry.Create(chest.QualifiedItemId, 1));
                loc.Objects.Remove(tile);
                movedCount++;
                continue;
            }

            if (obj.IsWeeds() || obj.IsTwig() || obj.IsBreakableStone())
            {
                loc.Objects.Remove(tile);
                continue;
            }

            if (obj.heldObject.Value != null && obj.readyForHarvest.Value)
            {
                SuperChestBridge.DeliverItemToStorageOrPlayer(obj.heldObject.Value);
                movedCount++;
            }

            SuperChestBridge.DeliverItemToStorageOrPlayer(ItemRegistry.Create(obj.QualifiedItemId, Math.Max(1, obj.Stack)));
            loc.Objects.Remove(tile);
            movedCount++;
        }

        loc.terrainFeatures.Clear();

        if (Game1.currentLocation?.Name == locName && Game1.player != null)
        {
            Game1.warpFarmer("Town", EconomyPatches.TownSignX, EconomyPatches.TownSignY + 1, 2);
        }

        return movedCount;
    }

    public static List<string> ProcessDailyEstateTick(EconomySaveData data, int currentTotalDays)
    {
        EnsureEstatesInitialized(data);
        var notifications = new List<string>();

        foreach (var def in EstateMapBuilder.AllEstates)
        {
            var rec = data.Estates[def.LocationName];
            if (rec.Status != EstateOwnershipStatus.Leased)
                continue;

            if (rec.NextRentDueTotalDays < 0)
                rec.NextRentDueTotalDays = currentTotalDays + 7;

            if (currentTotalDays < rec.NextRentDueTotalDays)
                continue;

            if (TrySpendLiquid(data, def.WeeklyRent))
            {
                rec.NextRentDueTotalDays = currentTotalDays + 7;
                rec.RentOverdueDays = 0;
                data.CreditScore = Math.Clamp(data.CreditScore + 2, 300, 850);
                AddEstateLog(data, $"自动扣缴【{def.DisplayName}】周租 -{def.WeeklyRent:N0}g（信用 +2）", currentTotalDays);
                notifications.Add($"【商会地产】已自动扣缴【{def.DisplayName}】本周租金 {def.WeeklyRent:N0}g。");
            }
            else
            {
                rec.RentOverdueDays++;
                data.CreditScore = Math.Clamp(data.CreditScore - 10, 300, 850);
                if (rec.RentOverdueDays > 3)
                {
                    int moved = EvacuateEstateItemsToStorage(def.LocationName);
                    EstateButlerEngine.DespawnButler(def.LocationName);
                    rec.Status = EstateOwnershipStatus.Unowned;
                    rec.NextRentDueTotalDays = -1;
                    rec.RentOverdueDays = 0;
                    rec.ButlerTier = 0;
                    rec.NextButlerPayDueTotalDays = -1;
                    rec.ButlerUnpaidDays = 0;

                    AddEstateLog(data, $"欠租超3天收回【{def.DisplayName}】，已退回 {moved} 件设备至大箱子", currentTotalDays);
                    notifications.Add($"【商会收地通知】{def.DisplayName} 欠租超过 3 天已收回租赁权，地皮上 {moved} 件设备与物品已全部退回大箱子！");
                }
                else
                {
                    AddEstateLog(data, $"【{def.DisplayName}】欠租第 {rec.RentOverdueDays}/3 天（信用 -10）", currentTotalDays);
                    notifications.Add($"【地产欠租预警】{def.DisplayName} 本周租金余额不足（第 {rec.RentOverdueDays}/3 天），超期将自动收回并返还设备！");
                }
            }
        }

        return notifications;
    }

    internal static bool TrySpendLiquid(EconomySaveData data, int amount)
    {
        if (amount <= 0)
            return true;

        int wallet = Math.Max(0, Game1.player?.Money ?? 0);
        if ((long)wallet + data.DemandDepositBalance < amount)
            return false;

        // Deduct from Demand Deposit first, then Player Wallet (prevents huge buyouts requiring cash moves)
        int fromDemand = (int)Math.Min(amount, data.DemandDepositBalance);
        int fromWallet = amount - fromDemand;
        if (fromDemand > 0)
            data.DemandDepositBalance -= fromDemand;
        if (fromWallet > 0 && Game1.player != null)
            Game1.player.Money -= fromWallet;

        return true;
    }
}
