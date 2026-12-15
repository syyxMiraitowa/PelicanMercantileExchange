using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;
using xTile;
using xTile.Layers;
using xTile.Tiles;
using SObject = StardewValley.Object;

namespace PelicanMercantileExchange;

public static class EconomyPatches
{
    // Wooden Mercantile & Bank Signpost right next to Pierre's General Store entrance (Town 48, 56)
    public const int TownSignX = 48;
    public const int TownSignY = 56;

    private static bool _insideTvCheckForAction;

    private readonly record struct ShopSaleSnapshot(Item? Item, int PreStack, int PreMoney);

    public static void Apply(Harmony harmony)
    {
        // 1. Dynamic Market Sell Price Multiplier (powers Shipping Bin, Mini-Shipping Bin, Shop Sales, and UIInfoSuite2 tooltips!)
        harmony.Patch(
            AccessTools.Method(typeof(SObject), nameof(SObject.sellToStorePrice), new[] { typeof(long) }),
            postfix: new HarmonyMethod(typeof(EconomyPatches), nameof(Object_SellToStorePrice_Postfix)));

        // 2. Direct Shop Counter Sales Tracking (records player selling items inside ShopMenu)
        harmony.Patch(
            AccessTools.Method(typeof(ShopMenu), nameof(ShopMenu.receiveLeftClick)),
            prefix: new HarmonyMethod(typeof(EconomyPatches), nameof(ShopMenu_Click_Prefix)),
            postfix: new HarmonyMethod(typeof(EconomyPatches), nameof(ShopMenu_Click_Postfix)));

        harmony.Patch(
            AccessTools.Method(typeof(ShopMenu), nameof(ShopMenu.receiveRightClick)),
            prefix: new HarmonyMethod(typeof(EconomyPatches), nameof(ShopMenu_Click_Prefix)),
            postfix: new HarmonyMethod(typeof(EconomyPatches), nameof(ShopMenu_Click_Postfix)));

        // 3. TV Channel Injection: 【祖祖财经频道】
        // NOTE: Patch DialogueBox(string, Response[], int) directly because GameLocation.createQuestionDialogue (IL=33)
        // and Game1.drawObjectQuestionDialogue (IL=35) can be inlined or bypassed on x64 JIT.
        harmony.Patch(
            AccessTools.Method(typeof(TV), nameof(TV.checkForAction)),
            prefix: new HarmonyMethod(typeof(EconomyPatches), nameof(TV_CheckForAction_Prefix)),
            finalizer: new HarmonyMethod(typeof(EconomyPatches), nameof(TV_CheckForAction_Finalizer)));

        harmony.Patch(
            AccessTools.Constructor(
                typeof(DialogueBox),
                new[] { typeof(string), typeof(Response[]), typeof(int) }),
            prefix: new HarmonyMethod(typeof(EconomyPatches), nameof(DialogueBox_QuestionCtor_Prefix)));

        harmony.Patch(
            AccessTools.Method(typeof(TV), nameof(TV.selectChannel)),
            prefix: new HarmonyMethod(typeof(EconomyPatches), nameof(TV_SelectChannel_Prefix)));

        // 4. Phase 5: Bodyguard Fatal-Damage Rescue inside Mines/Combat
        harmony.Patch(
            AccessTools.Method(typeof(Farmer), nameof(Farmer.takeDamage)),
            postfix: new HarmonyMethod(typeof(EconomyPatches), nameof(Farmer_TakeDamage_Postfix)));

        if (AutoTestRunner.IsEnabled)
        {
            harmony.Patch(
                AccessTools.Method(typeof(GameRunner), "Draw", new[] { typeof(GameTime) }),
                postfix: new HarmonyMethod(typeof(AutoTestRunner), nameof(AutoTestRunner.OnGameRunnerDrawPostfix)));
        }
    }

    public static void RegisterTileActions()
    {
        GameLocation.RegisterTileAction("PelicanExchange_Open", (_, _, _, _) =>
        {
            if (!ModEntry.Config.EnableMod)
                return false;

            Game1.playSound("bigSelect");
            Game1.activeClickableMenu = new MercantileExchangeMenu();
            return true;
        });

        GameLocation.RegisterTileAction("PelicanExchange_EstateSign", (loc, args, _, _) =>
        {
            if (!ModEntry.Config.EnableMod)
                return false;

            string estateId = args.Length > 1 ? args[1] : loc.Name;
            string estateTitle = EstateMapBuilder.AllEstates.FirstOrDefault(e => e.LocationName == estateId)?.DisplayName ?? "商会庄园";
            var data = ModEntry.SaveData;
            EstateRecord? rec = null;
            if (data != null)
                data.Estates.TryGetValue(estateId, out rec);

            var choices = new List<Response>
            {
                new("OpenEstateUI", "打开商会地产与管家面板")
            };
            if (data != null && rec != null && rec.Status != EstateOwnershipStatus.Unowned)
            {
                if (rec.ButlerTier == 0)
                    choices.Add(new Response("HireSteward", "立即聘用全能总管 (55,000g/周)"));
                else
                    choices.Add(new Response("CycleSeed", $"切换自动补种 ({EstateButlerEngine.GetSeedModeLabel(rec.AutoSeedItemId)})"));
            }
            choices.Add(new Response("ReturnTown", "乘商会马车返回鹈鹕镇广场"));
            choices.Add(new Response("Cancel", "继续视察庄园"));

            string butlerDesc = rec != null && rec.ButlerTier > 0
                ? $"[管家: {EstateButlerEngine.GetTierTitle(rec.ButlerTier)} · 补种:{EstateButlerEngine.GetSeedModeLabel(rec.AutoSeedItemId)}]"
                : "[暂未雇佣驻场管家]";

            loc.createQuestionDialogue($"【{estateTitle}】{butlerDesc}：", choices.ToArray(), (_, answer) =>
            {
                if (answer == "OpenEstateUI")
                {
                    Game1.playSound("bigSelect");
                    Game1.activeClickableMenu = new MercantileExchangeMenu(3);
                }
                else if (answer == "HireSteward" && data != null)
                {
                    bool ok = EstateButlerEngine.TrySetButlerTier(data, estateId, 2, out string msg);
                    Game1.playSound(ok ? "achievement" : "cancel");
                    Game1.addHUDMessage(new HUDMessage(msg, HUDMessage.newQuest_type));
                }
                else if (answer == "CycleSeed" && data != null)
                {
                    EstateButlerEngine.CycleButlerSeedPreference(data, estateId, out string msg);
                    Game1.playSound("smallSelect");
                    Game1.addHUDMessage(new HUDMessage(msg, HUDMessage.newQuest_type));
                }
                else if (answer == "ReturnTown")
                {
                    Game1.playSound("wand");
                    Game1.warpFarmer("Town", TownSignX, TownSignY + 1, 2);
                }
            });
            return true;
        });
    }

    public static void PatchTownSignpost(Map map)
    {
        TileSheet? townSheet = map.GetTileSheet("Town")
            ?? map.TileSheets.FirstOrDefault(ts => ts.ImageSource != null && ts.ImageSource.Contains("town", StringComparison.OrdinalIgnoreCase));
        if (townSheet == null)
            return;

        Layer? bldg = map.GetLayer("Buildings");
        Layer? front = map.GetLayer("Front");
        if (bldg == null || front == null)
            return;

        // Vanilla Town wooden notice signpost (tile 23 top on Front, tile 55 post base on Buildings - automatically seasonal & snow-covered in winter!)
        front.Tiles[TownSignX, TownSignY - 1] = new StaticTile(front, townSheet, BlendMode.Alpha, 23);
        bldg.Tiles[TownSignX, TownSignY] = new StaticTile(bldg, townSheet, BlendMode.Alpha, 55);
        bldg.Tiles[TownSignX, TownSignY].Properties["Action"] = "PelicanExchange_Open";
    }

    private static void Object_SellToStorePrice_Postfix(SObject __instance, ref int __result)
    {
        if (__result <= 0 || !ModEntry.Config.EnableMod)
            return;

        float mult = MarketEngine.GetEffectiveItemMultiplier(__instance);
        if (Math.Abs(mult - 1.0f) > 0.001f)
        {
            __result = Math.Max(1, (int)Math.Round(__result * mult));
        }
    }

    private static void ShopMenu_Click_Prefix(ShopMenu __instance, int x, int y, out ShopSaleSnapshot __state)
    {
        __state = default;
        if (!ModEntry.Config.EnableMod || __instance.heldItem != null || __instance.readOnly)
            return;

        int slot = __instance.inventory.getInventoryPositionOfClick(x, y);
        if (slot >= 0 && slot < __instance.inventory.actualInventory.Count)
        {
            Item? clicked = __instance.inventory.actualInventory[slot];
            if (clicked != null)
            {
                __state = new ShopSaleSnapshot(clicked.getOne(), clicked.Stack, Game1.player.Money);
            }
        }
    }

    private static void ShopMenu_Click_Postfix(ShopMenu __instance, int x, int y, ShopSaleSnapshot __state)
    {
        if (__state.Item == null || Game1.player.Money <= __state.PreMoney)
            return;

        int slot = __instance.inventory.getInventoryPositionOfClick(x, y);
        if (slot < 0 || slot >= __instance.inventory.actualInventory.Count)
            return;

        Item? after = __instance.inventory.actualInventory[slot];
        int afterStack = after?.Stack ?? 0;
        int soldCount = __state.PreStack - afterStack;
        int goldEarned = Game1.player.Money - __state.PreMoney;

        if (soldCount > 0 && goldEarned > 0)
        {
            MarketEngine.RecordItemSold(__state.Item, soldCount, Math.Max(1, goldEarned / soldCount));
        }
    }

    private static void TV_CheckForAction_Prefix(bool justCheckingForActivity)
    {
        if (!justCheckingForActivity && ModEntry.Config.EnableMod)
            _insideTvCheckForAction = true;
    }

    private static void TV_CheckForAction_Finalizer()
    {
        _insideTvCheckForAction = false;
    }

    private static void DialogueBox_QuestionCtor_Prefix(ref Response[] responses)
    {
        if (!_insideTvCheckForAction || !ModEntry.Config.EnableMod || responses == null)
            return;

        if (responses.Any(r => r.responseKey == "ZuzuFinance"))
            return;

        var list = responses.ToList();
        int leaveIdx = list.FindIndex(r => r.responseKey == "(Leave)");
        var finResp = new Response("ZuzuFinance", "祖祖财经频道");
        if (leaveIdx >= 0)
            list.Insert(leaveIdx, finResp);
        else
            list.Add(finResp);

        responses = list.ToArray();
    }

    private static bool TV_SelectChannel_Prefix(TV __instance, string answer)
    {
        if (answer != "ZuzuFinance" || !ModEntry.Config.EnableMod || ModEntry.SaveData == null)
            return true;

        var data = ModEntry.SaveData;
        MarketEngine.EnsureInitialized(data);

        var best = MarketEngine.AllSectors.OrderByDescending(s => data.SectorMultipliers.GetValueOrDefault(s, 1f)).First();
        var worst = MarketEngine.AllSectors.OrderBy(s => data.SectorMultipliers.GetValueOrDefault(s, 1f)).First();
        float bestM = data.SectorMultipliers[best];
        float worstM = data.SectorMultipliers[worst];

        int debt = BankEngine.GetTotalLoanDebt(data);
        string bankLine = $"你在鹈鹕镇银行的活期存款为 {data.DemandDepositBalance:N0}g，信用评级【{BankEngine.GetCreditTierLabel(data.CreditScore)}】"
            + (debt > 0 ? $"，当前待还贷款本息 {debt:N0}g。" : "，当前无未结清贷款。");

        string report =
            $"『欢迎收看今日《祖祖财经早报》！』^" +
            $"【焦点快讯】{data.ActiveHeadlineTitle}：{data.ActiveHeadlineDesc}#$b#" +
            $"【今日行情】领涨板块为【{MarketEngine.GetSectorName(best)}】（{bestM * 100f:0}%），" +
            $"低迷板块为【{MarketEngine.GetSectorName(worst)}】（{worstM * 100f:0}%）。#$b#" +
            $"【账户速览】{bankLine}（按 {ModEntry.Config.OpenExchangeKey} 键或前往皮埃尔杂货店旁行情牌可随时办理业务）";

        Game1.drawObjectDialogue(report);
        Game1.afterDialogues = __instance.turnOffTV;
        return false;
    }

    private static void Farmer_TakeDamage_Postfix(Farmer __instance)
    {
        if (!ModEntry.Config.EnableMod || __instance != Game1.player || __instance.health > 0)
            return;

        var data = ModEntry.SaveData;
        if (data == null || data.ActiveBodyguardCharges <= 0)
            return;

        data.ActiveBodyguardCharges--;
        __instance.health = Math.Max(1, __instance.maxHealth);
        __instance.Stamina = Math.Max(1f, __instance.MaxStamina);
        __instance.temporarilyInvincible = true;
        __instance.temporaryInvincibilityTimer = 0;
        __instance.currentTemporaryInvincibilityDuration = 3000;
        __instance.flashDuringThisTemporaryInvincibility = true;

        EndgameEngine.AddEndgameLog(data, $"铁壁保镖挡下致命一击并回满生命（剩余 {data.ActiveBodyguardCharges} 次）");
        Game1.playSound("healSound");
        Game1.addHUDMessage(new HUDMessage(
            $"【铁壁保镖救驾】已替你挡下致命重伤并灌下圣药！生命体力全满（剩 {data.ActiveBodyguardCharges} 次）。",
            HUDMessage.achievement_type));
    }
}
