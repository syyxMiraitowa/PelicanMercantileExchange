using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;
using xTile;
using SObject = StardewValley.Object;

namespace PelicanMercantileExchange;

public sealed class ModEntry : Mod
{
    public static ModEntry Instance { get; private set; } = null!;
    public static ModConfig Config { get; private set; } = new();
    public static EconomySaveData? SaveData { get; private set; }

    public override void Entry(IModHelper helper)
    {
        Instance = this;
        Config = helper.ReadConfig<ModConfig>();

        EconomyPatches.RegisterTileActions();
        AutoTestRunner.Initialize(helper, Monitor);

        var harmony = new Harmony(ModManifest.UniqueID);
        EconomyPatches.Apply(harmony);

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.GameLoop.SaveLoaded += OnSaveLoaded;
        helper.Events.GameLoop.DayStarted += OnDayStarted;
        helper.Events.GameLoop.DayEnding += OnDayEnding;
        helper.Events.GameLoop.Saving += OnSaving;
        helper.Events.GameLoop.Saved += OnSaved;
        helper.Events.GameLoop.ReturnedToTitle += OnReturnedToTitle;
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
        helper.Events.GameLoop.TimeChanged += OnTimeChanged;
        helper.Events.Content.AssetRequested += OnAssetRequested;
        helper.Events.Display.RenderedWorld += OnRenderedWorld;
        helper.Events.Input.ButtonPressed += OnButtonPressed;
        helper.Events.Input.ButtonsChanged += OnButtonsChanged;

        RegisterConsoleCommands(helper);
    }

    public static void SaveConfig()
    {
        Instance.Helper.WriteConfig(Config);
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        var gmcm = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (gmcm == null)
            return;

        gmcm.Register(
            mod: ModManifest,
            reset: () => Config = new ModConfig(),
            save: () => Helper.WriteConfig(Config));

        gmcm.AddSectionTitle(ModManifest, () => "星露谷商会与商业银行设置 (Phase 1)");
        gmcm.AddParagraph(
            ModManifest,
            () => "第一阶段包含八大商品板块动态行情、单品倾销压价机制、祖祖财经电视频道、皮埃尔门口行情牌以及鹈鹕镇商业银行（活期/定存/信用分/贷款）。");

        gmcm.AddBoolOption(
            ModManifest,
            getValue: () => Config.EnableMod,
            setValue: v => Config.EnableMod = v,
            name: () => "启用动态经济与银行系统",
            tooltip: () => "关闭后所有商品恢复原版固定售价");

        gmcm.AddKeybindList(
            ModManifest,
            getValue: () => Config.OpenExchangeKey,
            setValue: v => Config.OpenExchangeKey = v,
            name: () => "随身打开商会与银行面板",
            tooltip: () => "默认按键：N（已避开你现有全部模组的快捷键）");

        gmcm.AddBoolOption(
            ModManifest,
            getValue: () => Config.AllowHotkeyAnywhere,
            setValue: v => Config.AllowHotkeyAnywhere = v,
            name: () => "允许快捷键随身打开面板",
            tooltip: () => "关闭后需前往皮埃尔杂货店右侧木质行情牌点击打开");

        gmcm.AddBoolOption(
            ModManifest,
            getValue: () => Config.RedUpGreenDown,
            setValue: v => Config.RedUpGreenDown = v,
            name: () => "使用“红涨绿跌”行情配色",
            tooltip: () => "开启为国内红涨绿跌配色；关闭为国际绿涨红跌配色");

        gmcm.AddNumberOption(
            ModManifest,
            getValue: () => Config.MarketVolatilityScale,
            setValue: v => Config.MarketVolatilityScale = v,
            name: () => "市场价格波动幅度倍率",
            tooltip: () => "1.0 为标准波动；调高更刺激，调低更平缓",
            min: 0.5f,
            max: 2.0f,
            interval: 0.1f);

        gmcm.AddNumberOption(
            ModManifest,
            getValue: () => Config.DumpingSensitivity,
            setValue: v => Config.DumpingSensitivity = v,
            name: () => "单品倾销压价敏感度",
            tooltip: () => "单日大批量抛售同一种高价物品导致次日价格下跌的幅度（设为 0 则关闭倾销压价）",
            min: 0.0f,
            max: 2.0f,
            interval: 0.1f);

        gmcm.AddBoolOption(
            ModManifest,
            getValue: () => Config.ShowMorningMarketToast,
            setValue: v => Config.ShowMorningMarketToast = v,
            name: () => "每日清晨弹出领涨行情提示",
            tooltip: () => "每天早上起床时在左下角简短提示今日领涨板块与银行到账通知");

        gmcm.AddBoolOption(
            ModManifest,
            getValue: () => Config.EnableTownSignTickerBubble,
            setValue: v => Config.EnableTownSignTickerBubble = v,
            name: () => "皮埃尔门口行情牌显示悬浮行情气泡",
            tooltip: () => "路过鹈鹕镇广场时在木牌上方显示今日领涨板块");
    }

    private void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
    {
        if (e.NameWithoutLocale.IsEquivalentTo("Maps/Town"))
        {
            e.Edit(asset =>
            {
                EconomyPatches.PatchTownSignpost(asset.AsMap().Data);
            }, AssetEditPriority.Late);
        }
        else if (e.NameWithoutLocale.IsEquivalentTo("Data/Locations"))
        {
            e.Edit(asset =>
            {
                EstateMapBuilder.RegisterLocations(asset.AsDictionary<string, StardewValley.GameData.Locations.LocationData>().Data);
            });
        }
        else if (e.NameWithoutLocale.BaseName.StartsWith("Maps/Custom_PME_", StringComparison.OrdinalIgnoreCase))
        {
            string name = e.NameWithoutLocale.BaseName;
            e.LoadFrom(() => EstateMapBuilder.BuildMapForAsset(name), AssetLoadPriority.Exclusive);
        }
        else if (e.NameWithoutLocale.IsEquivalentTo(EstateButlerEngine.FarmerSpriteAsset))
        {
            e.LoadFrom(() => EstateButlerEngine.BuildButlerSpriteTexture(isSteward: false), AssetLoadPriority.Exclusive);
        }
        else if (e.NameWithoutLocale.IsEquivalentTo(EstateButlerEngine.StewardSpriteAsset))
        {
            e.LoadFrom(() => EstateButlerEngine.BuildButlerSpriteTexture(isSteward: true), AssetLoadPriority.Exclusive);
        }
        else if (e.NameWithoutLocale.BaseName.StartsWith("Portraits/PME_Butler_", StringComparison.OrdinalIgnoreCase))
        {
            e.LoadFrom(() => Game1.content.Load<Texture2D>("Portraits/Lewis"), AssetLoadPriority.Exclusive);
        }
    }

    private void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
    {
        if (Context.IsMainPlayer)
        {
            SaveData = Helper.Data.ReadSaveData<EconomySaveData>(EconomySaveData.SaveDataKey) ?? new EconomySaveData();
        }
        else
        {
            SaveData = new EconomySaveData();
        }

        MarketEngine.EnsureInitialized(SaveData);
        CaravanEngine.EnsureWeeklyOrders(SaveData, SaveData.LastProcessedTotalDays >= 0 ? SaveData.LastProcessedTotalDays : Game1.Date.TotalDays);
        EstateEngine.EnsureEstatesInitialized(SaveData);
        EndgameEngine.EnsureInitialized(SaveData);
        ApplyEstateLocationFlags();
        EstateButlerEngine.DespawnAllButlers();
        EstateButlerEngine.RespawnActiveButlers(SaveData);

        GameLocation? town = Game1.getLocationFromName("Town");
        if (town?.Map != null)
            EconomyPatches.PatchTownSignpost(town.Map);
    }

    private static void ApplyEstateLocationFlags()
    {
        foreach (var def in EstateMapBuilder.AllEstates)
        {
            GameLocation? loc = Game1.getLocationFromName(def.LocationName);
            if (loc == null)
                continue;

            loc.isOutdoors.Value = def.IsOutdoors;
            loc.isGreenhouse.Value = def.IsGreenhouse;
        }
    }

    private void OnDayStarted(object? sender, DayStartedEventArgs e)
    {
        if (!Config.EnableMod || SaveData == null)
            return;

        ApplyEstateLocationFlags();

        int today = Game1.Date.TotalDays;
        if (SaveData.LastProcessedTotalDays != today)
        {
            bool isInit = SaveData.LastProcessedTotalDays < 0;
            MarketEngine.AdvanceDailyMarket(SaveData, today, isFirstInit: isInit);
            var bankNotes = isInit ? new List<string>() : BankEngine.ProcessDailyBankTick(SaveData, today);
            var caravanNotes = isInit ? new List<string>() : CaravanEngine.ProcessDailyCaravanTick(SaveData, today);
            var estateNotes = isInit ? new List<string>() : EstateEngine.ProcessDailyEstateTick(SaveData, today);
            var butlerNotes = isInit ? new List<string>() : EstateButlerEngine.ProcessDailyButlerTick(SaveData, today);
            var endgameNotes = isInit ? new List<string>() : EndgameEngine.ProcessDailyEndgameTick(SaveData, today);
            if (isInit)
            {
                CaravanEngine.EnsureWeeklyOrders(SaveData, today);
                EstateEngine.EnsureEstatesInitialized(SaveData);
                EndgameEngine.EnsureInitialized(SaveData);
            }
            SaveData.LastProcessedTotalDays = today;

            foreach (string note in bankNotes.Concat(caravanNotes).Concat(estateNotes).Concat(butlerNotes).Concat(endgameNotes))
            {
                Game1.addHUDMessage(new HUDMessage(note, HUDMessage.newQuest_type));
            }
        }

        EstateButlerEngine.RespawnActiveButlers(SaveData);

        if (Config.ShowMorningMarketToast)
        {
            var top = MarketEngine.AllSectors.OrderByDescending(s => SaveData.SectorMultipliers.GetValueOrDefault(s, 1f)).First();
            float topM = SaveData.SectorMultipliers[top];
            Game1.addHUDMessage(new HUDMessage($"【今日商会领涨】{MarketEngine.GetSectorName(top)} ({topM * 100f:0}%) · 按 {Config.OpenExchangeKey} 查看行情与银行", HUDMessage.newQuest_type) { timeLeft = 3800f });
        }
    }

    private void OnDayEnding(object? sender, DayEndingEventArgs e)
    {
        if (!Config.EnableMod || SaveData == null || !Context.IsMainPlayer)
            return;

        EndgameEngine.ReapplyForcedWeatherIfPending(SaveData);

        // Record all items placed in Farm Shipping Bin & Mini-Shipping Bins before overnight shipping clears them!
        Farm? farm = Game1.getFarm();
        if (farm != null)
        {
            foreach (Item? item in farm.getShippingBin(Game1.player))
            {
                if (item is SObject obj)
                {
                    int price = obj.sellToStorePrice(Game1.player.UniqueMultiplayerID);
                    MarketEngine.RecordItemSold(obj, obj.Stack, price);
                }
            }
        }

        Utility.ForEachLocation(loc =>
        {
            foreach (var pair in loc.Objects.Pairs)
            {
                if (pair.Value is Chest chest && chest.SpecialChestType == Chest.SpecialChestTypes.MiniShippingBin)
                {
                    foreach (Item? item in chest.GetItemsForPlayer(Game1.player.UniqueMultiplayerID))
                    {
                        if (item is SObject obj)
                        {
                            int price = obj.sellToStorePrice(Game1.player.UniqueMultiplayerID);
                            MarketEngine.RecordItemSold(obj, obj.Stack, price);
                        }
                    }
                }
            }
            return true;
        });
    }

    private void OnSaving(object? sender, SavingEventArgs e)
    {
        // Always despawn virtual butler NPCs prior to XML save serialization to keep save files 100% clean
        EstateButlerEngine.DespawnAllButlers();

        if (Context.IsMainPlayer && SaveData != null)
        {
            Helper.Data.WriteSaveData(EconomySaveData.SaveDataKey, SaveData);
        }
    }

    private void OnSaved(object? sender, SavedEventArgs e)
    {
        if (SaveData != null)
            EstateButlerEngine.RespawnActiveButlers(SaveData);
    }

    private void OnReturnedToTitle(object? sender, ReturnedToTitleEventArgs e)
    {
        EstateButlerEngine.DespawnAllButlers();
    }

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (!Context.IsWorldReady || !Config.EnableMod || SaveData == null)
            return;

        if (Context.IsPlayerFree)
            EstateButlerEngine.UpdateLiveInCurrentLocation(SaveData, Game1.currentGameTime);
    }

    private void OnTimeChanged(object? sender, TimeChangedEventArgs e)
    {
        if (!Context.IsWorldReady || !Config.EnableMod || SaveData == null || !Context.IsMainPlayer)
            return;

        EstateButlerEngine.PerformTenMinuteOffscreenWork(SaveData, e.NewTime);
    }

    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (!Context.IsWorldReady || !Context.IsPlayerFree || !Config.EnableMod || SaveData == null)
            return;

        if (!e.Button.IsActionButton() || Game1.currentLocation == null)
            return;

        if (EstateButlerEngine.TryHandleButlerInteraction(SaveData, Game1.currentLocation, e.Cursor.GrabTile, e.Cursor.Tile))
            Helper.Input.Suppress(e.Button);
    }

    private void OnButtonsChanged(object? sender, ButtonsChangedEventArgs e)
    {
        if (!Context.IsWorldReady || !Config.EnableMod || !Config.AllowHotkeyAnywhere)
            return;

        if (Config.OpenExchangeKey.JustPressed())
        {
            if (Game1.activeClickableMenu is MercantileExchangeMenu menu)
            {
                if (menu.readyToClose())
                {
                    Game1.playSound("bigDeSelect");
                    menu.exitThisMenu();
                }
            }
            else if (Context.IsPlayerFree)
            {
                Game1.playSound("bigSelect");
                Game1.activeClickableMenu = new MercantileExchangeMenu();
            }
        }
    }

    private void OnRenderedWorld(object? sender, RenderedWorldEventArgs e)
    {
        if (!Context.IsWorldReady || !Config.EnableMod || !Config.EnableTownSignTickerBubble || SaveData == null)
            return;

        if (Game1.currentLocation?.Name != "Town")
            return;

        // Draw subtle floating ticker badge above the wooden signpost at (48, 56) when player is nearby
        Vector2 signWorldPos = new(EconomyPatches.TownSignX * 64f, (EconomyPatches.TownSignY - 1) * 64f);
        if (Vector2.Distance(Game1.player.Position, signWorldPos) > 640f)
            return;

        var top = MarketEngine.AllSectors.OrderByDescending(s => SaveData.SectorMultipliers.GetValueOrDefault(s, 1f)).First();
        float topM = SaveData.SectorMultipliers.GetValueOrDefault(top, 1f);
        string text = $"商会行情: {MarketEngine.GetSectorName(top)} {topM * 100f:0}%";

        Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, signWorldPos + new Vector2(32f, -24f));
        Vector2 textSize = Game1.smallFont.MeasureString(text);
        Rectangle bubble = new((int)(screenPos.X - textSize.X / 2f - 12), (int)(screenPos.Y - textSize.Y - 8), (int)textSize.X + 24, (int)textSize.Y + 14);

        IClickableMenu.drawTextureBox(
            e.SpriteBatch,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            bubble.X,
            bubble.Y,
            bubble.Width,
            bubble.Height,
            Color.White * 0.92f,
            0.75f,
            drawShadow: false);

        Utility.drawTextWithShadow(
            e.SpriteBatch,
            text,
            Game1.smallFont,
            new Vector2(bubble.X + 12, bubble.Y + 8),
            new Color(142, 46, 32));
    }

    // ========================================================================
    // Phase 1 Testing & Diagnostic Console Commands
    // ========================================================================
    private void RegisterConsoleCommands(IModHelper helper)
    {
        helper.ConsoleCommands.Add(
            "pme_open",
            "立即打开《星露谷商会与商业银行》主界面（用法：pme_open [market|bank|caravan|estate|stock|blackmarket]）。",
            (_, args) =>
            {
                if (!Context.IsWorldReady || SaveData == null)
                {
                    Monitor.Log("请先加载一个游戏存档！", LogLevel.Warn);
                    return;
                }
                int tab = 0;
                if (args.Length > 0)
                {
                    if (args[0].Equals("bank", StringComparison.OrdinalIgnoreCase)) tab = 1;
                    else if (args[0].Equals("caravan", StringComparison.OrdinalIgnoreCase)) tab = 2;
                    else if (args[0].Equals("estate", StringComparison.OrdinalIgnoreCase)) tab = 3;
                    else if (args[0].Equals("stock", StringComparison.OrdinalIgnoreCase)) tab = 4;
                    else if (args[0].Equals("blackmarket", StringComparison.OrdinalIgnoreCase)) tab = 5;
                }
                Game1.activeClickableMenu = new MercantileExchangeMenu(tab);
                Monitor.Log("已打开商会与银行界面。", LogLevel.Info);
            });

        helper.ConsoleCommands.Add(
            "pme_blackswan",
            "在指定或首只股票触发一次黑天鹅事故与大股东分摊（用法：pme_blackswan [STAR|PEER|CLNT|ROBN|WILL]）。",
            (_, args) =>
            {
                if (!Context.IsWorldReady || SaveData == null) return;
                string ticker = args.Length > 0 ? args[0].ToUpperInvariant() : "STAR";
                EndgameEngine.TriggerStockBlackSwan(SaveData, ticker, out string msg);
                Monitor.Log(msg, LogLevel.Info);
            });

        helper.ConsoleCommands.Add(
            "pme_auction",
            "免费开放今日皇家黑市特邀拍卖会（测试或随时体验竞拍）。",
            (_, _) =>
            {
                if (!Context.IsWorldReady || SaveData == null) return;
                SaveData.VipAuctionPassDay = BankEngine.GetEffectiveToday(SaveData);
                EndgameEngine.EnsureInitialized(SaveData);
                Game1.activeClickableMenu = new MercantileExchangeMenu(5);
                Monitor.Log("已开启皇家黑市暗拍厅！", LogLevel.Info);
            });

        helper.ConsoleCommands.Add(
            "pme_estate_warp",
            "快捷传送至3套新扩展庄园地图（用法：pme_estate_warp [0|1|2]：0晴风农庄 1橡木酒庄 2皇家恒温花房）。",
            (_, args) =>
            {
                if (!Context.IsWorldReady) return;
                int idx = (args.Length > 0 && int.TryParse(args[0], out int i)) ? Math.Clamp(i, 0, 2) : 0;
                var def = EstateMapBuilder.AllEstates[idx];
                Game1.warpFarmer(def.LocationName, def.ArrivalX, def.ArrivalY, 0);
                Monitor.Log($"已传送至【{def.DisplayName}】。", LogLevel.Info);
            });

        helper.ConsoleCommands.Add(
            "pme_caravan_refresh",
            "强制刷新本周商队大宗高价批发订单。",
            (_, _) =>
            {
                if (!Context.IsWorldReady || SaveData == null) return;
                CaravanEngine.EnsureWeeklyOrders(SaveData, BankEngine.GetEffectiveToday(SaveData), forceRefresh: true);
                Monitor.Log($"已刷新 {SaveData.CaravanOrders.Count} 笔高价商队批发订单。", LogLevel.Info);
            });

        helper.ConsoleCommands.Add(
            "pme_warp",
            "传送到鹈鹕镇皮埃尔杂货店右侧的《商会木质行情牌》旁。",
            (_, _) =>
            {
                if (!Context.IsWorldReady) return;
                Game1.warpFarmer("Town", EconomyPatches.TownSignX, EconomyPatches.TownSignY + 1, 0);
                Monitor.Log("已传送至皮埃尔杂货店右侧商会行情牌前。", LogLevel.Info);
            });

        helper.ConsoleCommands.Add(
            "pme_event",
            "立即触发一次宏观财经风口或利空事件（用法：pme_event bull 或 pme_event bear）。",
            (_, args) =>
            {
                if (!Context.IsWorldReady || SaveData == null) return;
                bool bull = args.Length == 0 || !args[0].Equals("bear", StringComparison.OrdinalIgnoreCase);
                MarketEngine.ForceTriggerRandomEvent(SaveData, bull);
                Monitor.Log($"已触发{(bull ? "利好暴涨" : "利空回调")}事件：【{SaveData.ActiveHeadlineTitle}】-> {MarketEngine.GetSectorName(SaveData.EventTargetSector!.Value)} ({SaveData.EventSectorMultiplier * 100f:0}%)", LogLevel.Info);
            });

        helper.ConsoleCommands.Add(
            "pme_nextday",
            "快速模拟推进 N 天的市场行情波动与银行计息/定存到期/贷款扣款催收（用法：pme_nextday [天数，默认1]）。",
            (_, args) =>
            {
                if (!Context.IsWorldReady || SaveData == null) return;
                int days = (args.Length > 0 && int.TryParse(args[0], out int d)) ? Math.Clamp(d, 1, 60) : 1;
                int baseDay = SaveData.LastProcessedTotalDays > 0 ? SaveData.LastProcessedTotalDays : Game1.Date.TotalDays;
                for (int i = 1; i <= days; i++)
                {
                    int simDay = baseDay + i;
                    MarketEngine.AdvanceDailyMarket(SaveData, simDay, isFirstInit: false);
                    var notes = BankEngine.ProcessDailyBankTick(SaveData, simDay);
                    var cNotes = CaravanEngine.ProcessDailyCaravanTick(SaveData, simDay);
                    var eNotes = EstateEngine.ProcessDailyEstateTick(SaveData, simDay);
                    var bNotes = EstateButlerEngine.ProcessDailyButlerTick(SaveData, simDay);
                    var gNotes = EndgameEngine.ProcessDailyEndgameTick(SaveData, simDay);
                    SaveData.LastProcessedTotalDays = simDay;
                    foreach (string n in notes.Concat(cNotes).Concat(eNotes).Concat(bNotes).Concat(gNotes))
                        Monitor.Log("  " + n, LogLevel.Info);
                }
                Monitor.Log($"已模拟结算 {days} 天的市场行情与银行利息/存贷款账期！活期余额={SaveData.DemandDepositBalance:N0}g，信用分={SaveData.CreditScore}。", LogLevel.Info);
            });

        helper.ConsoleCommands.Add(
            "pme_status",
            "打印当前八大板块行情倍率、倾销饱和度及银行账户完整状态。",
            (_, _) =>
            {
                if (SaveData == null)
                {
                    Monitor.Log("尚未加载存档数据。", LogLevel.Warn);
                    return;
                }
                Monitor.Log($"=== 星露谷商会与银行状态 (信用: {SaveData.CreditScore} {BankEngine.GetCreditTierLabel(SaveData.CreditScore)}) ===", LogLevel.Info);
                Monitor.Log($"财经头条: 【{SaveData.ActiveHeadlineTitle}】 {SaveData.ActiveHeadlineDesc}", LogLevel.Info);
                foreach (var sec in MarketEngine.AllSectors)
                {
                    Monitor.Log($"  {MarketEngine.GetSectorName(sec)}: {SaveData.SectorMultipliers.GetValueOrDefault(sec, 1f) * 100f:0}%", LogLevel.Info);
                }
                Monitor.Log($"活期存款: {SaveData.DemandDepositBalance:N0}g | 定期存单: {SaveData.TermDeposits.Count} 笔 | 活跃贷款: {SaveData.ActiveLoans.Count} 笔 (总欠款 {BankEngine.GetTotalLoanDebt(SaveData):N0}g)", LogLevel.Info);
            });
    }
}
