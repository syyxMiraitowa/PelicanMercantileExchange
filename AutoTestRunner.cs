using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using xTile.Dimensions;
using SObject = StardewValley.Object;

namespace PelicanMercantileExchange;

internal static class AutoTestRunner
{
    public static bool IsEnabled { get; private set; }
    private static string _outputDir = "";
    private static IModHelper? _helper;
    private static IMonitor? _monitor;

    private static string? _pendingScreenshotPath;
    private static bool _started;
    private static bool _finished;
    private static int _phase;
    private static int _totalTicks;
    private static int _waitTicks;
    private static int _captureDelayFrames;
    private static int _subWaitTicks;
    private static string _waitForLocation = "";
    private static bool _waitingForWarp;
    private static HashSet<string> _preExistingSaves = new(StringComparer.OrdinalIgnoreCase);
    private static string? _createdTestSavePath;
    private static Vector2 _butlerStartPos;

    private static readonly List<(string Name, bool Passed, string Detail)> Results = new();

    public static void Initialize(IModHelper helper, IMonitor monitor)
    {
        string? dir = Environment.GetEnvironmentVariable("PME_AUTOTEST_DIR");
        if (string.IsNullOrWhiteSpace(dir))
        {
            IsEnabled = false;
            return;
        }

        IsEnabled = true;
        _outputDir = dir;
        _helper = helper;
        _monitor = monitor;
        Directory.CreateDirectory(_outputDir);

        _preExistingSaves = Directory.Exists(Constants.SavesPath)
            ? new HashSet<string>(Directory.GetDirectories(Constants.SavesPath), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
        monitor.Log($"[AUTOTEST] Enabled. Output directory: {_outputDir}", LogLevel.Alert);
    }

    private static void Record(string name, bool passed, string detail)
    {
        Results.Add((name, passed, detail));
        _monitor?.Log($"[AUTOTEST] {(passed ? "PASS" : "FAIL")} | {name}: {detail}", passed ? LogLevel.Info : LogLevel.Error);
    }

    private static void QueueScreenshot(string fileName, int delayFrames = 4)
    {
        _captureDelayFrames = delayFrames;
        _pendingScreenshotPath = Path.Combine(_outputDir, fileName);
    }

    private static void StartWarp(string locationName, int tileX, int tileY, int facing)
    {
        _waitForLocation = locationName;
        _waitingForWarp = true;
        _warpWaitTicks = 0;
        Game1.player.isInBed.Value = false;
        Game1.player.CanMove = true;
        Game1.dialogueUp = false;
        Game1.player.freezePause = 0;
        Game1.warpFarmer(locationName, tileX, tileY, facing);
    }

    private static int _warpWaitTicks;

    private static void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (!IsEnabled || _finished)
            return;

        _totalTicks++;
        if (_totalTicks > 60 * 90)
        {
            Record($"WatchdogTimeout_Phase{_phase}", false, $"Timed out after {_totalTicks} ticks at phase {_phase}");
            FinishAndExit();
            return;
        }

        try
        {
            RunStateMachineTick();
        }
        catch (Exception ex)
        {
            Record($"UnhandledException_Phase{_phase}", false, ex.ToString());
            FinishAndExit();
        }
    }

    private static void RunStateMachineTick()
    {
        if (_pendingScreenshotPath != null)
            return;

        if (_waitTicks > 0)
        {
            _waitTicks--;
            return;
        }

        if (_waitingForWarp)
        {
            _warpWaitTicks++;
            if (_warpWaitTicks % 180 == 0)
            {
                _monitor?.Log($"[AUTOTEST] Waiting warp to {_waitForLocation}: isWarping={Game1.isWarping}, fadeToBlack={Game1.fadeToBlack}, alpha={Game1.fadeToBlackAlpha:0.00}, loc={Game1.currentLocation?.Name}, menu={Game1.activeClickableMenu?.GetType().Name}", LogLevel.Info);
            }
            if (Game1.isWarping || Game1.fadeToBlack || Game1.currentLocation?.Name != _waitForLocation)
                return;

            _waitingForWarp = false;
            _waitTicks = 12;
            return;
        }

        switch (_phase)
        {
            case 0:
                // Skip splash screens & create disposable temporary save
                TitleMenu.SkipSplashScreens = true;
                if (!_started && Game1.gameMode == Game1.titleScreenGameMode && Game1.activeClickableMenu is TitleMenu tm)
                {
                    tm.skipToTitleButtons();
                    _started = true;
                    _waitTicks = 20;
                    return;
                }

                if (_started && Game1.gameMode == Game1.titleScreenGameMode && Game1.activeClickableMenu is TitleMenu tmReady && TitleMenu.subMenu == null && !Game1.fadeToBlack)
                {
                    Game1.player.Name = "AutoTester";
                    Game1.player.farmName.Value = "AutoTest";
                    Game1.player.favoriteThing.Value = "Economy";
                    Game1.whichFarm = 0;
                    Game1.spawnMonstersAtNight = false;
                    tmReady.createdNewCharacter(skipIntro: true);
                    _phase = 1;
                    _waitTicks = 30;
                }
                break;

            case 1:
                // Wait until the temporary game world is completely loaded and SaveData initialized
                if (!Context.IsWorldReady || Game1.gameMode != Game1.playingGameMode || Game1.fadeToBlack || Game1.currentLocation == null)
                    return;

                DetectCreatedSaveFolder();
                if (ModEntry.SaveData == null || ModEntry.SaveData.LastProcessedTotalDays < 0)
                    return;

                // Keep window running smoothly even if backgrounded, and get character out of Day-1 starting bed
                Game1.options.pauseWhenOutOfFocus = false;
                Game1.player.isInBed.Value = false;
                Game1.player.CanMove = true;
                Game1.player.Position = new Vector2(6f * 64f, 6f * 64f);

                Record("T01_WorldReady", true, $"Location={Game1.currentLocation.Name}, Locale={LocalizedContentManager.CurrentLanguageCode}, Viewport={Game1.uiViewport.Width}x{Game1.uiViewport.Height}, UIScale={Game1.options.uiScale:0.00}");
                Record("T01_EightSectorsInit", ModEntry.SaveData.SectorMultipliers.Count == 8, $"Sectors={ModEntry.SaveData.SectorMultipliers.Count}");

                QueueScreenshot("01_farmhouse_spawn.png", delayFrames: 6);
                _phase = 2;
                break;

            case 2:
                // Verify & screenshot TV channel menu ("祖祖财经频道")
                var tv = Game1.currentLocation?.furniture.OfType<TV>().FirstOrDefault();
                Record("T02_FindFarmhouseTV", tv != null, tv != null ? $"TV at {tv.TileLocation}" : "No TV found in FarmHouse");
                if (tv != null)
                {
                    tv.checkForAction(Game1.player, false);
                    bool hasChannel = Game1.activeClickableMenu is DialogueBox db &&
                                      db.responses.Any(r => r.responseKey == "ZuzuFinance");
                    Record("T02_TVHasFinanceChannel", hasChannel, $"Menu={Game1.activeClickableMenu?.GetType().Name}, Responses={string.Join(",", (Game1.activeClickableMenu as DialogueBox)?.responses.Select(r => r.responseKey) ?? Array.Empty<string>())}");
                    QueueScreenshot("02_tv_channel_list.png", delayFrames: 5);
                }
                _phase = 3;
                break;

            case 3:
                // Select ZuzuFinance channel & wait for DialogueBox to finish opening before screenshotting
                var tv2 = Game1.currentLocation?.furniture.OfType<TV>().FirstOrDefault();
                Game1.exitActiveMenu();
                Game1.dialogueUp = false;
                if (tv2 != null)
                {
                    tv2.selectChannel(Game1.player, "ZuzuFinance");
                }
                _subWaitTicks = 0;
                _phase = 30;
                break;

            case 30:
                _subWaitTicks++;
                if (Game1.activeClickableMenu is DialogueBox tvDlg && tvDlg.transitioning && _subWaitTicks < 40)
                    return;

                bool tvOk = Game1.activeClickableMenu is DialogueBox;
                if (Game1.activeClickableMenu is DialogueBox readyDlg)
                {
                    readyDlg.finishTyping();
                }
                Record("T02_TVSelectChannelDialogue", tvOk, $"DialogueBox={tvOk}");
                QueueScreenshot("03_tv_finance_broadcast.png", delayFrames: 6);
                _phase = 4;
                break;

            case 4:
                // Setup Farm chest + open via SuperSharedChest + warp to Farm
                Game1.exitActiveMenu();
                Game1.dialogueUp = false;
                Game1.player.CanMove = true;
                Farm farm = Game1.getFarm();
                var chestPos = new Vector2(63, 16);
                farm.Objects.Remove(chestPos);
                var testChest = new Chest(playerChest: true, chestPos);
                testChest.Items.Add(ItemRegistry.Create("(O)348", 50)); // Ancient Fruit Wine
                testChest.Items.Add(ItemRegistry.Create("(O)432", 30)); // Truffle Oil
                testChest.Items.Add(ItemRegistry.Create("(O)74", 5));   // Prismatic Shard
                testChest.Items.Add(ItemRegistry.Create("(O)337", 20)); // Iridium Bar
                testChest.Items.Add(ItemRegistry.Create("(O)388", 400));// Wood
                testChest.Items.Add(ItemRegistry.Create("(O)390", 300));// Stone
                farm.Objects[chestPos] = testChest;
                StartWarp("Farm", 63, 17, 0);
                _phase = 5;
                break;

            case 5:
                // Open the Farm chest via Chest.ShowMenu() (bypassing didPlayerJustRightClick hardware mouse check)
                // This directly exercises SuperSharedChest's Harmony Chest.ShowMenu prefix, consolidation, & UI!
                var c = Game1.getFarm().Objects.TryGetValue(new Vector2(63, 16), out SObject? obj) ? obj as Chest : null;
                if (c != null)
                {
                    c.Location = Game1.getFarm();
                    c.ShowMenu();
                }
                _subWaitTicks = 0;
                _phase = 50;
                break;

            case 50:
                _subWaitTicks++;
                if (Game1.activeClickableMenu?.GetType().FullName != "SuperSharedChest.SuperChestMenu" && _subWaitTicks < 20)
                    return;

                string? openType = Game1.activeClickableMenu?.GetType().FullName;
                Record("T03_SuperSharedChestOpens", openType == "SuperSharedChest.SuperChestMenu", $"ActiveMenu={openType ?? "null"} (waited {_subWaitTicks} ticks)");
                QueueScreenshot("04_super_chest_menu.png", delayFrames: 6);
                _phase = 6;
                break;

            case 6:
                // Close SuperChestMenu, test SuperChestBridge + Dumping Saturation + Bull event + Market Tab
                Game1.exitActiveMenu();
                var data = ModEntry.SaveData!;
                var val = SuperChestBridge.ComputeValuation();
                Record("T04_SuperChestBridgeValuation", val.IsSuperChestConnected && val.TodayMarketValue > 0 && val.TotalStacks >= 6,
                    $"Connected={val.IsSuperChestConnected}, Stacks={val.TotalStacks}, MarketValue={val.TodayMarketValue:N0}g");

                var wine = ItemRegistry.Create<SObject>("(O)348");
                MarketEngine.ForceTriggerRandomEvent(data, bullish: true);
                int priceBefore = wine.sellToStorePrice(Game1.player.UniqueMultiplayerID);
                MarketEngine.RecordItemSold(wine, 80, priceBefore);
                MarketEngine.AdvanceDailyMarket(data, data.LastProcessedTotalDays + 1, isFirstInit: false);
                data.LastProcessedTotalDays += 1;
                float sectorMult = data.SectorMultipliers.GetValueOrDefault(MarketSector.ArtisanBrewery, 1f);
                float effectiveMult = MarketEngine.GetEffectiveItemMultiplier(wine);
                float sat = data.ItemSaturation.GetValueOrDefault("(O)348", 0f);
                int priceAfter = wine.sellToStorePrice(Game1.player.UniqueMultiplayerID);
                Record("T04_DumpingSaturationLowersSellPrice", sat > 0.10f && effectiveMult < sectorMult && priceAfter > 0,
                    $"Before={priceBefore}g, After={priceAfter}g, SectorMult={sectorMult:0.00}, EffMult={effectiveMult:0.00}, Sat={sat:P0}");

                var marketMenu = new MercantileExchangeMenu(0);
                Game1.activeClickableMenu = marketMenu;
                QueueScreenshot("05_market_tab_overview.png", delayFrames: 5);
                _phase = 7;
                break;

            case 7:
                // Click Color Mode toggle in Market Tab
                if (Game1.activeClickableMenu is MercantileExchangeMenu m1)
                {
                    bool prevRed = ModEntry.Config.RedUpGreenDown;
                    Point btnCenter = m1.TestColorModeBtn.Center;
                    m1.receiveLeftClick(btnCenter.X, btnCenter.Y);
                    Record("T04_ColorModeToggleWorks", ModEntry.Config.RedUpGreenDown != prevRed, $"RedUpGreenDown={ModEntry.Config.RedUpGreenDown}");
                    QueueScreenshot("06_market_green_up.png", delayFrames: 5);
                }
                _phase = 8;
                break;

            case 8:
                // Restore RedUpGreenDown, switch to Bank Tab via real tab click, execute Demand + CD + Loans
                if (Game1.activeClickableMenu is MercantileExchangeMenu m2)
                {
                    if (!ModEntry.Config.RedUpGreenDown)
                    {
                        Point cBtn = m2.TestColorModeBtn.Center;
                        m2.receiveLeftClick(cBtn.X, cBtn.Y);
                    }

                    var tab1 = m2.TestGetTabBounds(1);
                    m2.receiveLeftClick(tab1.Center.X, tab1.Center.Y);

                    var sd = ModEntry.SaveData!;
                    Game1.player.Money = 2_000_000;

                    // Click preset "100万" (index 3) and Deposit Demand
                    m2.receiveLeftClick(m2.TestPresetBtn(3).Center.X, m2.TestPresetBtn(3).Center.Y);
                    m2.receiveLeftClick(m2.TestDepositDemandBtn.Center.X, m2.TestDepositDemandBtn.Center.Y);
                    Record("T05_BankDemandDeposit", sd.DemandDepositBalance == 1_000_000 && Game1.player.Money == 1_000_000,
                        $"Demand={sd.DemandDepositBalance:N0}g, Cash={Game1.player.Money:N0}g, Msg={m2.TestStatusMessage}");

                    // Click preset "25万" (index 2) and create 14d + 28d CDs (so Day-7 maturity won't mask the Day-7 loan overdue test)
                    m2.receiveLeftClick(m2.TestPresetBtn(2).Center.X, m2.TestPresetBtn(2).Center.Y);
                    m2.receiveLeftClick(m2.TestTermPlanBtn(1).Center.X, m2.TestTermPlanBtn(1).Center.Y);
                    m2.receiveLeftClick(m2.TestTermPlanBtn(2).Center.X, m2.TestTermPlanBtn(2).Center.Y);
                    Record("T05_BankCreateTermDeposits", sd.TermDeposits.Count == 2, $"CDs={sd.TermDeposits.Count}");

                    // Click preset "5万" (index 1) and take 7d + 28d Loans
                    m2.receiveLeftClick(m2.TestPresetBtn(1).Center.X, m2.TestPresetBtn(1).Center.Y);
                    m2.receiveLeftClick(m2.TestLoan7DayBtn.Center.X, m2.TestLoan7DayBtn.Center.Y);
                    m2.receiveLeftClick(m2.TestLoan28DayBtn.Center.X, m2.TestLoan28DayBtn.Center.Y);
                    Record("T05_BankTakeLoans", sd.ActiveLoans.Count == 2, $"Loans={sd.ActiveLoans.Count}, Msg={m2.TestStatusMessage}");

                    // Hover 28d CD button so hover tooltip renders in screenshot
                    m2.performHoverAction(m2.TestTermPlanBtn(2).Center.X, m2.TestTermPlanBtn(2).Center.Y);
                    QueueScreenshot("07_bank_tab_active.png", delayFrames: 5);
                }
                _phase = 9;
                break;

            case 9:
                // Test 500k interest cap on 1,000,000 demand (+600g), then trigger 2-day overdue UI state
                var sd2 = ModEntry.SaveData!;
                long preDemand = sd2.DemandDepositBalance;
                int simDay1 = sd2.LastProcessedTotalDays + 1;
                MarketEngine.AdvanceDailyMarket(sd2, simDay1, isFirstInit: false);
                BankEngine.ProcessDailyBankTick(sd2, simDay1);
                sd2.LastProcessedTotalDays = simDay1;
                long demandGain = sd2.DemandDepositBalance - preDemand;
                Record("T05_DemandInterest500kCap", demandGain == 600, $"Pre={preDemand:N0}g, Gain={demandGain}g (Expected 600g)");

                // Withdraw all demand + zero cash to force overdue
                if (Game1.activeClickableMenu is MercantileExchangeMenu m3)
                {
                    m3.receiveLeftClick(m3.TestWithdrawAllDemandBtn.Center.X, m3.TestWithdrawAllDemandBtn.Center.Y);
                }
                Game1.player.Money = 0;

                // Advance until first loan has OverdueDays == 2
                for (int step = 0; step < 12; step++)
                {
                    if (sd2.ActiveLoans.Any(l => l.OverdueDays == 2))
                        break;
                    int nextDay = sd2.LastProcessedTotalDays + 1;
                    MarketEngine.AdvanceDailyMarket(sd2, nextDay, isFirstInit: false);
                    BankEngine.ProcessDailyBankTick(sd2, nextDay);
                    sd2.LastProcessedTotalDays = nextDay;
                }
                Record("T05_LoanOverdueGraceTriggered", sd2.ActiveLoans.Any(l => l.OverdueDays >= 2),
                    $"OverdueLoanDays={sd2.ActiveLoans.FirstOrDefault()?.OverdueDays ?? -1}, Score={sd2.CreditScore}");

                QueueScreenshot("08_bank_overdue_state.png", delayFrames: 5);
                _phase = 10;
                break;

            case 10:
                // Advance 2 more days -> verify Day-4 forced CD liquidation
                var sd3 = ModEntry.SaveData!;
                int cdBeforeSeize = sd3.TermDeposits.Count;
                for (int step = 0; step < 3; step++)
                {
                    int nextDay = sd3.LastProcessedTotalDays + 1;
                    MarketEngine.AdvanceDailyMarket(sd3, nextDay, isFirstInit: false);
                    BankEngine.ProcessDailyBankTick(sd3, nextDay);
                    sd3.LastProcessedTotalDays = nextDay;
                }
                Record("T05_ForcedCDSeizureOnDay4Overdue", sd3.TermDeposits.Count < cdBeforeSeize,
                    $"CDs before={cdBeforeSeize}, after={sd3.TermDeposits.Count}, Score={sd3.CreditScore}");

                // Warp to Pelican Town wooden Mercantile Signpost (48, 56) during daytime
                Game1.exitActiveMenu();
                Game1.timeOfDay = 1100;
                Game1.player.Money = 500_000;
                StartWarp("Town", EconomyPatches.TownSignX, EconomyPatches.TownSignY + 1, 0);
                _phase = 11;
                break;

            case 11:
                // Verify Town signpost action & floating ticker bubble screenshot
                string? signAction = Game1.currentLocation?.doesTileHaveProperty(EconomyPatches.TownSignX, EconomyPatches.TownSignY, "Action", "Buildings");
                Record("T06_TownSignpostPatched", signAction == "PelicanExchange_Open", $"Action={signAction ?? "null"}");
                QueueScreenshot("09_town_signpost_bubble.png", delayFrames: 6);
                _phase = 12;
                break;

            case 12:
                // Verify activating the signpost tile actually opens MercantileExchangeMenu
                bool actionHandled = Game1.currentLocation!.performAction(
                    "PelicanExchange_Open",
                    Game1.player,
                    new Location(EconomyPatches.TownSignX, EconomyPatches.TownSignY));
                Record("T06_SignpostActionOpensMenu", actionHandled && Game1.activeClickableMenu is MercantileExchangeMenu,
                    $"Handled={actionHandled}, Menu={Game1.activeClickableMenu?.GetType().Name}");
                Game1.exitActiveMenu();

                // Now warp in front of Starlight Fashion Boutique (Town 49, 78) to check coexistence!
                StartWarp("Town", 49, 78, 0);
                _phase = 13;
                break;

            case 13:
                string? doorAction = Game1.currentLocation?.doesTileHaveProperty(49, 77, "Action", "Buildings");
                Record("T07_StarlightBoutiqueCoexistsInTown", doorAction == "StarlightFashion_Door", $"DoorAction={doorAction ?? "null"}");
                QueueScreenshot("10_town_starlight_boutique_ext.png", delayFrames: 6);
                _phase = 14;
                break;

            case 14:
                // Enter Starlight Fashion Boutique and verify Celina NPC & interior map
                Game1.currentLocation!.performAction("StarlightFashion_Door", Game1.player, new Location(49, 77));
                _waitForLocation = "Custom_StarlightBoutique";
                _waitingForWarp = true;
                _phase = 15;
                break;

            case 15:
                bool celinaHere = Game1.currentLocation?.characters.Any(n => n.Name == "Celina") == true;
                Record("T07_BoutiqueInteriorAndCelina", celinaHere, $"Location={Game1.currentLocation?.Name}, CelinaPresent={celinaHere}");
                QueueScreenshot("11_boutique_interior_celina.png", delayFrames: 6);
                _phase = 16;
                break;

            case 16:
                // Open Boutique Shop Counter (7 category tabs!)
                PerformBuildingActionByPrefix(Game1.currentLocation!, "StarlightFashion_Shop", 7, 5);
                Record("T08_BoutiqueShopOpens", Game1.activeClickableMenu is ShopMenu, $"Menu={Game1.activeClickableMenu?.GetType().Name}");
                QueueScreenshot("12_boutique_shop_tabs.png", delayFrames: 5);
                _phase = 17;
                break;

            case 17:
                // Open Fashion Wardrobe UI via Boutique Mirror
                Game1.exitActiveMenu();
                PerformBuildingActionByPrefix(Game1.currentLocation!, "StarlightFashion_Mirror", 11, 4);
                Record("T08_FashionWardrobeOpens", Game1.activeClickableMenu?.GetType().FullName == "StarlightFashionBoutique.FashionWardrobeMenu",
                    $"Menu={Game1.activeClickableMenu?.GetType().FullName}");
                QueueScreenshot("13_fashion_wardrobe_ui.png", delayFrames: 5);
                _phase = 18;
                break;

            case 18:
                // Open GameMenu -> World Map tab (MapTeleport & UIInfoSuite2 coexistence check)
                Game1.exitActiveMenu();
                Game1.activeClickableMenu = new GameMenu(GameMenu.mapTab, -1);
                Record("T09_WorldMapTabOpensCleanly", Game1.activeClickableMenu is GameMenu gm && gm.currentTab == GameMenu.mapTab,
                    $"Menu={Game1.activeClickableMenu?.GetType().Name}");
                QueueScreenshot("14_world_map_coexistence.png", delayFrames: 5);
                _phase = 19;
                break;

            case 19:
                // Phase 2 Tests: Caravan Wholesale Orders, 20% Margin Futures, & 3-Day Ocean Ventures
                Game1.exitActiveMenu();
                var sdCaravan = ModEntry.SaveData!;
                sdCaravan.CreditScore = 720;
                CaravanEngine.EnsureWeeklyOrders(sdCaravan, BankEngine.GetEffectiveToday(sdCaravan), forceRefresh: true);
                var caravanMenu = new MercantileExchangeMenu(0);
                Game1.activeClickableMenu = caravanMenu;

                // Click Tab 2 ("商队与风投")
                var tab2 = caravanMenu.TestGetTabBounds(2);
                caravanMenu.receiveLeftClick(tab2.Center.X, tab2.Center.Y);
                Record("T10_CaravanOrdersReady", sdCaravan.CaravanOrders.Count == 3, $"Orders={sdCaravan.CaravanOrders.Count}");

                // Stage exact required item count into SuperSharedChest and click [一键交割]
                var ord0 = sdCaravan.CaravanOrders[0];
                int needQty = ord0.RequiredCount;
                int preGold = Game1.player.Money;
                SuperChestBridge.DeliverItemToStorageOrPlayer(ItemRegistry.Create(ord0.QualifiedItemId, needQty));
                caravanMenu.receiveLeftClick(caravanMenu.TestFulfillOrderBtn(0).Center.X, caravanMenu.TestFulfillOrderBtn(0).Center.Y);
                int expectedPay = needQty * ord0.LockedUnitPrice;
                Record("T11_CaravanFulfillFromSuperChest", ord0.Completed && Game1.player.Money >= preGold + expectedPay,
                    $"Item={ord0.ItemDisplayName} x{needQty}, Completed={ord0.Completed}, GoldDelta={Game1.player.Money - preGold:N0}g (Expected >={expectedPay:N0}g)");

                // Fund player and open 2 Futures contracts (Long + Short) + 2 Ocean Ventures
                Game1.player.Money = 2_500_000;
                caravanMenu.receiveLeftClick(caravanMenu.TestFuturesMarginBtn(1).Center.X, caravanMenu.TestFuturesMarginBtn(1).Center.Y);
                caravanMenu.receiveLeftClick(caravanMenu.TestFuturesLongBtn.Center.X, caravanMenu.TestFuturesLongBtn.Center.Y);
                caravanMenu.receiveLeftClick(caravanMenu.TestFuturesSectorBtn.Center.X, caravanMenu.TestFuturesSectorBtn.Center.Y);
                caravanMenu.receiveLeftClick(caravanMenu.TestFuturesShortBtn.Center.X, caravanMenu.TestFuturesShortBtn.Center.Y);
                caravanMenu.receiveLeftClick(caravanMenu.TestVentureTierBtn(0).Center.X, caravanMenu.TestVentureTierBtn(0).Center.Y);
                caravanMenu.receiveLeftClick(caravanMenu.TestVentureTierBtn(2).Center.X, caravanMenu.TestVentureTierBtn(2).Center.Y);

                Record("T12_FuturesAndVentureUI", sdCaravan.ActiveFutures.Count == 2 && sdCaravan.ActiveVentures.Count == 2,
                    $"Futures={sdCaravan.ActiveFutures.Count}, Ventures={sdCaravan.ActiveVentures.Count}, Msg={caravanMenu.TestStatusMessage}");

                QueueScreenshot("15_caravan_futures_venture_active.png", delayFrames: 6);
                _phase = 20;
                break;

            case 20:
                // Simulate 5 days -> settle 3-day ocean ventures & 5-day futures contracts cleanly
                var sdSettle = ModEntry.SaveData!;
                for (int d = 0; d < 5; d++)
                {
                    int nextD = sdSettle.LastProcessedTotalDays + 1;
                    MarketEngine.AdvanceDailyMarket(sdSettle, nextD, isFirstInit: false);
                    BankEngine.ProcessDailyBankTick(sdSettle, nextD);
                    CaravanEngine.ProcessDailyCaravanTick(sdSettle, nextD);
                    sdSettle.LastProcessedTotalDays = nextD;
                }
                Record("T13_FuturesAndVentureSettlement",
                    sdSettle.ActiveFutures.Count == 0 && sdSettle.ActiveVentures.Count == 0 && sdSettle.RecentCaravanLogs.Count >= 3,
                    $"ActiveFutures={sdSettle.ActiveFutures.Count}, ActiveVentures={sdSettle.ActiveVentures.Count}, Logs={sdSettle.RecentCaravanLogs.Count}, NetProfit={sdSettle.TotalVentureNetProfit:+#,##0;-#,##0;0}g");

                QueueScreenshot("16_caravan_settled_results.png", delayFrames: 6);
                _phase = 21;
                break;

            case 21:
                // Phase 3 Tests: 3 New Farmland Estates, Leasing, Bank Mortgage, Buyout, YAAW Watering & Greenhouse
                Game1.exitActiveMenu();
                var sdEst = ModEntry.SaveData!;
                sdEst.CreditScore = 750;
                Game1.player.Money = 4_000_000;

                var meadowLoc = Game1.getLocationFromName(EstateMapBuilder.MeadowFarmId);
                var wineryLoc = Game1.getLocationFromName(EstateMapBuilder.OakWineryId);
                var greenhouseLoc = Game1.getLocationFromName(EstateMapBuilder.RoyalGreenhouseId);
                Record("T14_EstatesLoadedAndGreenhouseFlag",
                    meadowLoc != null && wineryLoc != null && greenhouseLoc != null && greenhouseLoc.IsGreenhouse,
                    $"Meadow={meadowLoc != null}, Winery={wineryLoc != null}, Greenhouse={greenhouseLoc != null}, IsGH={greenhouseLoc?.IsGreenhouse}");

                var estMenu = new MercantileExchangeMenu(0);
                Game1.activeClickableMenu = estMenu;
                var tab3 = estMenu.TestGetTabBounds(3);
                estMenu.receiveLeftClick(tab3.Center.X, tab3.Center.Y);

                int preLoans = sdEst.ActiveLoans.Count;
                // Lease MeadowFarm (idx 0), 30%-Mortgage OakWinery (idx 1), Full-Buyout RoyalGreenhouse (idx 2)
                estMenu.receiveLeftClick(estMenu.TestEstateLeaseBtn(0).Center.X, estMenu.TestEstateLeaseBtn(0).Center.Y);
                estMenu.receiveLeftClick(estMenu.TestEstateMortgageBtn(1).Center.X, estMenu.TestEstateMortgageBtn(1).Center.Y);
                estMenu.receiveLeftClick(estMenu.TestEstateBuyoutBtn(2).Center.X, estMenu.TestEstateBuyoutBtn(2).Center.Y);

                bool estUiOk = sdEst.Estates[EstateMapBuilder.MeadowFarmId].Status == EstateOwnershipStatus.Leased
                    && sdEst.Estates[EstateMapBuilder.OakWineryId].Status == EstateOwnershipStatus.Owned
                    && sdEst.Estates[EstateMapBuilder.RoyalGreenhouseId].Status == EstateOwnershipStatus.Owned
                    && sdEst.ActiveLoans.Count == preLoans + 1;
                Record("T15_EstateLeaseMortgageBuyoutUI", estUiOk,
                    $"Meadow={sdEst.Estates[EstateMapBuilder.MeadowFarmId].Status}, Winery={sdEst.Estates[EstateMapBuilder.OakWineryId].Status}, GH={sdEst.Estates[EstateMapBuilder.RoyalGreenhouseId].Status}, LoansDelta={sdEst.ActiveLoans.Count - preLoans}");

                QueueScreenshot("17_estate_center_ui.png", delayFrames: 6);
                _phase = 22;
                break;

            case 22:
                // Warp to MeadowFarm and test Diggable soil, Water canal, YetAnotherAutoWatering & Keg placement
                Game1.exitActiveMenu();
                StartWarp(EstateMapBuilder.MeadowFarmId, 24, 18, 0);
                _phase = 23;
                break;

            case 23:
                var mf = Game1.currentLocation!;
                bool diggable = mf.doesTileHaveProperty(15, 11, "Diggable", "Back") != null;
                bool waterCanRefill = mf.CanRefillWateringCanOnTile(20, 5);

                for (int py = 11; py <= 12; py++)
                {
                    for (int px = 15; px <= 17; px++)
                    {
                        var plotTile = new Vector2(px, py);
                        mf.terrainFeatures.Remove(plotTile);
                        var hd = new HoeDirt();
                        mf.terrainFeatures.Add(plotTile, hd);
                        hd.plant("472", Game1.player, isFertilizer: false);
                    }
                }

                var keg = ItemRegistry.Create<SObject>("(BC)12");
                keg.TileLocation = new Vector2(23, 20);
                mf.Objects[new Vector2(23, 20)] = keg;

                _subWaitTicks = 0;
                _phase = 230;
                Record("T16_MeadowFarmMapProperties", diggable && waterCanRefill, $"Diggable(15,11)={diggable}, Water(20,5)={waterCanRefill}");
                break;

            case 230:
                _subWaitTicks++;
                if (_subWaitTicks < 8)
                    return;

                var wateredDirt = Game1.currentLocation?.terrainFeatures.TryGetValue(new Vector2(15, 11), out var tf) == true ? tf as HoeDirt : null;
                Record("T16_YetAnotherAutoWateringNativeCompat", wateredDirt != null && wateredDirt.isWatered(),
                    $"CropPresent={wateredDirt?.crop != null}, IsWatered={wateredDirt?.isWatered()}");

                QueueScreenshot("18_estate_meadow_farm.png", delayFrames: 6);
                _phase = 24;
                break;

            case 24:
                // Warp to OakWinery & verify artisan patio + orchard
                StartWarp(EstateMapBuilder.OakWineryId, 23, 18, 0);
                _phase = 25;
                break;

            case 25:
                var ow = Game1.currentLocation!;
                for (int kx = 25; kx <= 28; kx++)
                {
                    var wk = ItemRegistry.Create<SObject>("(BC)12");
                    wk.TileLocation = new Vector2(kx, 15);
                    ow.Objects[new Vector2(kx, 15)] = wk;
                }
                for (int wy = 15; wy <= 16; wy++)
                {
                    for (int wx = 15; wx <= 17; wx++)
                    {
                        var wTile = new Vector2(wx, wy);
                        ow.terrainFeatures.Remove(wTile);
                        var wDirt = new HoeDirt();
                        ow.terrainFeatures.Add(wTile, wDirt);
                        wDirt.plant("472", Game1.player, isFertilizer: false);
                    }
                }

                QueueScreenshot("19_estate_oak_winery.png", delayFrames: 6);
                _phase = 26;
                break;

            case 26:
                // Warp to RoyalGreenhouse & verify out-of-season Starfruit planting (486) in Spring!
                StartWarp(EstateMapBuilder.RoyalGreenhouseId, 10, 21, 0);
                _phase = 27;
                break;

            case 27:
                var gh = Game1.currentLocation!;
                bool ghDig = gh.doesTileHaveProperty(10, 14, "Diggable", "Back") != null;
                var ghTile = new Vector2(10, 14);
                gh.terrainFeatures.Remove(ghTile);
                var ghDirt = new HoeDirt();
                gh.terrainFeatures.Add(ghTile, ghDirt);
                bool plantedStarfruit = ghDirt.plant("486", Game1.player, isFertilizer: false);
                Record("T17_RoyalGreenhouseOutOfSeasonPlant", gh.IsGreenhouse && ghDig && plantedStarfruit,
                    $"IsGH={gh.IsGreenhouse}, Diggable={ghDig}, StarfruitInSpring={plantedStarfruit}");

                QueueScreenshot("20_estate_royal_greenhouse.png", delayFrames: 6);
                _phase = 28;
                break;

            case 28:
                // Phase 4 Tests (T19): Butler Hire, Upgrade, Seed Config & Artisan Toggle UI
                Game1.exitActiveMenu();
                var sd4 = ModEntry.SaveData!;
                Game1.player.Money = 4_000_000;

                var butlerMenu = new MercantileExchangeMenu(3);
                Game1.activeClickableMenu = butlerMenu;

                // MeadowFarm (idx 0): Hire Tier 1 Farmer (20,000g)
                var farmerBtn = butlerMenu.TestEstateHireFarmerBtn(0);
                butlerMenu.receiveLeftClick(farmerBtn.Center.X, farmerBtn.Center.Y);

                // OakWinery (idx 1): Hire Tier 2 Master Steward (55,000g), cycle seed 3x to Parsnip (472), toggle artisan off & back on
                var stewardBtn = butlerMenu.TestEstateHireStewardBtn(1, 0);
                butlerMenu.receiveLeftClick(stewardBtn.Center.X, stewardBtn.Center.Y);

                var seedBtn = butlerMenu.TestEstateSeedBtn(1);
                for (int sc = 0; sc < 3; sc++)
                    butlerMenu.receiveLeftClick(seedBtn.Center.X, seedBtn.Center.Y);

                var artisanBtn = butlerMenu.TestEstateArtisanBtn(1);
                butlerMenu.receiveLeftClick(artisanBtn.Center.X, artisanBtn.Center.Y);
                butlerMenu.receiveLeftClick(artisanBtn.Center.X, artisanBtn.Center.Y);

                var mRec = sd4.Estates[EstateMapBuilder.MeadowFarmId];
                var oRec = sd4.Estates[EstateMapBuilder.OakWineryId];
                Record("T19_ButlerHireAndConfigUI",
                    mRec.ButlerTier == 1 && oRec.ButlerTier == 2 && oRec.AutoSeedItemId == "472" && oRec.AutoManageArtisan,
                    $"MeadowTier={mRec.ButlerTier}, WineryTier={oRec.ButlerTier}, WinerySeed={oRec.AutoSeedItemId}, Artisan={oRec.AutoManageArtisan}");

                QueueScreenshot("21_estate_butler_hired_ui.png", delayFrames: 6);
                _phase = 29;
                break;

            case 29:
                // Stock SuperSharedChest with seeds & fruit, stage mature crop + ready/empty Kegs in OakWinery, then warp there
                Game1.exitActiveMenu();
                SuperChestBridge.DeliverItemToStorageOrPlayer(ItemRegistry.Create("(O)472", 180));
                SuperChestBridge.DeliverItemToStorageOrPlayer(ItemRegistry.Create("(O)268", 20));

                var owPrep = Game1.getLocationFromName(EstateMapBuilder.OakWineryId)!;
                // Ready Keg at (24, 15) holding Wine (O)348
                var readyKeg = ItemRegistry.Create<SObject>("(BC)12");
                readyKeg.TileLocation = new Vector2(24, 15);
                var wineOut = ItemRegistry.Create<SObject>("(O)348");
                readyKeg.heldObject.Value = wineOut;
                readyKeg.readyForHarvest.Value = true;
                owPrep.Objects[new Vector2(24, 15)] = readyKeg;

                // Ensure empty Kegs at (25..27, 15) are idle & empty
                for (int kx = 25; kx <= 27; kx++)
                {
                    if (!owPrep.Objects.TryGetValue(new Vector2(kx, 15), out var ek) || ek == null)
                    {
                        ek = ItemRegistry.Create<SObject>("(BC)12");
                        ek.TileLocation = new Vector2(kx, 15);
                        owPrep.Objects[new Vector2(kx, 15)] = ek;
                    }
                    ek.heldObject.Value = null;
                    ek.readyForHarvest.Value = false;
                    ek.MinutesUntilReady = 0;
                }

                // Stage mature Parsnip at (19, 15) right next to walkway, and ensure empty plot soil at (19, 16)
                var matTile = new Vector2(19, 15);
                owPrep.terrainFeatures.Remove(matTile);
                var matDirt = new HoeDirt();
                owPrep.terrainFeatures.Add(matTile, matDirt);
                matDirt.plant("472", Game1.player, isFertilizer: false);
                matDirt.crop?.growCompletely();
                matDirt.state.Value = HoeDirt.watered;

                owPrep.terrainFeatures.Remove(new Vector2(19, 16));
                owPrep.Objects.Remove(new Vector2(19, 16));

                EstateButlerEngine.EnsureButlerSpawnedForEstate(ModEntry.SaveData!, EstateMapBuilder.OakWineryId);
                var spawnedNpc = owPrep.characters.FirstOrDefault(c => c.Name == EstateButlerEngine.GetButlerNpcName(EstateMapBuilder.OakWineryId));
                if (spawnedNpc != null)
                {
                    spawnedNpc.Position = new Vector2(22 * 64f, 17 * 64f);
                    _butlerStartPos = spawnedNpc.Position;
                }

                StartWarp(EstateMapBuilder.OakWineryId, 23, 18, 0);
                _subWaitTicks = 0;
                _phase = 40;
                break;

            case 40:
                // Let live BFS run cleanly (~42 frames) so Butler walks visibly into frame beside crops & Kegs
                _subWaitTicks++;
                if (_subWaitTicks < 42)
                    return;

                var owLive = Game1.currentLocation!;
                var liveNpc = owLive.characters.FirstOrDefault(c => c.Name == EstateButlerEngine.GetButlerNpcName(EstateMapBuilder.OakWineryId));
                bool npcOk = liveNpc != null
                    && liveNpc.Sprite != null
                    && liveNpc.Sprite.SpriteWidth == 16
                    && liveNpc.Sprite.SpriteHeight == 32
                    && Vector2.Distance(liveNpc.Position, _butlerStartPos) >= 24f;

                Record("T20_PhysicalButlerSpawnAndLiveBFSWalk", npcOk,
                    $"Present={liveNpc != null}, Sprite={liveNpc?.Sprite?.SpriteWidth}x{liveNpc?.Sprite?.SpriteHeight}, MovedDist={(liveNpc != null ? Vector2.Distance(liveNpc.Position, _butlerStartPos) : 0f):0.0}px");

                QueueScreenshot("22_oak_winery_butler_working.png", delayFrames: 4);
                _phase = 41;
                break;

            case 41:
                // Finish full sweep on OakWinery and assert Harvest, Till+Plant+Water, and Keg Collect+Refill
                var sdWork = ModEntry.SaveData!;
                var owRec = sdWork.Estates[EstateMapBuilder.OakWineryId];
                EstateButlerEngine.PerformImmediateWorkSweep(sdWork, EstateMapBuilder.OakWineryId, 300, playFx: false);

                var owAfter = Game1.getLocationFromName(EstateMapBuilder.OakWineryId)!;
                bool plantedPlotOk = owAfter.terrainFeatures.TryGetValue(new Vector2(19, 16), out var ptf)
                    && ptf is HoeDirt pd
                    && pd.crop != null
                    && pd.isWatered();
                bool wineStored = SuperChestBridge.CountItemAvailable("(O)348") >= 1;
                bool kegsRunning = owAfter.Objects.TryGetValue(new Vector2(24, 15), out var rkAfter)
                    && rkAfter.heldObject.Value != null
                    && rkAfter.MinutesUntilReady > 0
                    && owAfter.Objects.TryGetValue(new Vector2(25, 15), out var ekAfter)
                    && ekAfter.heldObject.Value != null
                    && ekAfter.MinutesUntilReady > 0;

                Record("T21_ButlerCropAndKegAutomation",
                    owRec.TotalHarvestedByButler >= 1 && owRec.TotalArtisanProcessedByButler >= 2 && plantedPlotOk && wineStored && kegsRunning,
                    $"Harvested={owRec.TotalHarvestedByButler}, ArtisanOps={owRec.TotalArtisanProcessedByButler}, Plot(19,16)Planted={plantedPlotOk}, WineStored={wineStored}, KegsRunning={kegsRunning}");

                _phase = 42;
                break;

            case 42:
                // T22: Zero-Save-Residue Despawn / Respawn verification
                EstateButlerEngine.DespawnAllButlers();
                int residCount = 0;
                Utility.ForEachLocation(l =>
                {
                    residCount += l.characters.Count(c => c.Name != null && c.Name.StartsWith(EstateButlerEngine.NpcNamePrefix, StringComparison.Ordinal));
                    return true;
                });

                EstateButlerEngine.RespawnActiveButlers(ModEntry.SaveData!);
                int respawnCount = 0;
                Utility.ForEachLocation(l =>
                {
                    respawnCount += l.characters.Count(c => c.Name != null && c.Name.StartsWith(EstateButlerEngine.NpcNamePrefix, StringComparison.Ordinal));
                    return true;
                });

                Record("T22_ZeroSaveResidueDespawnRespawn", residCount == 0 && respawnCount == 2,
                    $"AfterDespawn={residCount}, AfterRespawn={respawnCount}");
                _phase = 43;
                break;

            case 43:
                // T23: Butler Weekly Payroll Deduction & 3-Day Unpaid Resignation
                var sdPay = ModEntry.SaveData!;
                var payRec = sdPay.Estates[EstateMapBuilder.OakWineryId];
                sdPay.DemandDepositBalance = 200_000;
                payRec.NextButlerPayDueTotalDays = sdPay.LastProcessedTotalDays + 1;
                int simPayDay = sdPay.LastProcessedTotalDays + 1;
                long preSalaryDemand = sdPay.DemandDepositBalance;
                EstateButlerEngine.ProcessDailyButlerTick(sdPay, simPayDay);
                bool paidSalaryOk = sdPay.DemandDepositBalance <= preSalaryDemand - 55_000 && payRec.ButlerTier == 2 && payRec.ButlerUnpaidDays == 0;

                // Now test 3 consecutive unpaid salary days -> automatic butler dismissal & NPC despawn
                Game1.player.Money = 0;
                sdPay.DemandDepositBalance = 0;
                payRec.NextButlerPayDueTotalDays = simPayDay + 1;
                for (int d = 1; d <= 4; d++)
                    EstateButlerEngine.ProcessDailyButlerTick(sdPay, simPayDay + d);

                var owResign = Game1.getLocationFromName(EstateMapBuilder.OakWineryId)!;
                bool resignedCleanly = payRec.ButlerTier == 0
                    && !owResign.characters.Any(c => c.Name == EstateButlerEngine.GetButlerNpcName(EstateMapBuilder.OakWineryId));

                Record("T23_ButlerWeeklyPayrollAndResignation", paidSalaryOk && resignedCleanly,
                    $"PaidSalary={paidSalaryOk}, ResignedCleanly={resignedCleanly}, FinalTier={payRec.ButlerTier}");
                _phase = 51;
                break;

            case 51:
                // Phase 5 (T24): Pelican Five Enterprise Stock Exchange Buy, Black Swan & Partial Sell
                Game1.exitActiveMenu();
                var sd5 = ModEntry.SaveData!;
                Game1.player.Money = 12_000_000;
                EndgameEngine.EnsureInitialized(sd5);

                var stockMenu = new MercantileExchangeMenu(4);
                Game1.activeClickableMenu = stockMenu;

                var starRow = stockMenu.TestStockRowBtn(3); // STAR
                stockMenu.receiveLeftClick(starRow.Center.X, starRow.Center.Y);
                var buy50 = stockMenu.TestStockBuyBtn(1);
                stockMenu.receiveLeftClick(buy50.Center.X, buy50.Center.Y);
                stockMenu.receiveLeftClick(buy50.Center.X, buy50.Center.Y); // 100 shares

                var peerRow = stockMenu.TestStockRowBtn(0); // PEER
                stockMenu.receiveLeftClick(peerRow.Center.X, peerRow.Center.Y);
                stockMenu.receiveLeftClick(buy50.Center.X, buy50.Center.Y); // 50 shares

                // Re-select STAR and trigger Black Swan shock so chart, holdings & black swan log show cleanly
                stockMenu.receiveLeftClick(starRow.Center.X, starRow.Center.Y);
                EndgameEngine.TriggerStockBlackSwan(sd5, "STAR", out _);

                int starAfterBuy = sd5.StockSharesOwned.GetValueOrDefault("STAR", 0);
                long blackSwanLoss = sd5.TotalBlackSwanLosses;
                var sell50 = stockMenu.TestStockSellBtn(1);
                stockMenu.receiveLeftClick(sell50.Center.X, sell50.Center.Y);
                int starAfterSell = sd5.StockSharesOwned.GetValueOrDefault("STAR", 0);

                Record("T24_StockExchangeBuyBlackSwanAndSell",
                    starAfterBuy == 100 && blackSwanLoss > 0 && starAfterSell == 50,
                    $"AfterBuy={starAfterBuy}, SwanLoss={blackSwanLoss:N0}g, AfterSell={starAfterSell}");

                QueueScreenshot("23_stock_exchange_tab.png", delayFrames: 6);
                _phase = 52;
                break;

            case 52:
                // Phase 5 (T25-T27): Royal Black Market Live Bidding, Tomorrow Rain Altar & Bodyguard Rescue
                var sdBm = ModEntry.SaveData!;
                var bmMenu = new MercantileExchangeMenu(5);
                Game1.activeClickableMenu = bmMenu;

                if (!EndgameEngine.IsAuctionOpenToday(sdBm))
                {
                    var vipBtn = bmMenu.TestAuctionVipBtn;
                    bmMenu.receiveLeftClick(vipBtn.Center.X, vipBtn.Center.Y);
                }

                bool aiCounterBidObserved = false;
                var lot0 = sdBm.CurrentAuctionLots[0];
                int initBid = lot0.CurrentBid;
                for (int b = 0; b < 10 && !lot0.IsWonByPlayer; b++)
                {
                    var bidBtn = bmMenu.TestAuctionBidBtn(0);
                    bmMenu.receiveLeftClick(bidBtn.Center.X, bidBtn.Center.Y);
                    if (!lot0.IsWonByPlayer && lot0.CurrentBid > initBid)
                        aiCounterBidObserved = true;
                }
                if (!lot0.IsWonByPlayer)
                {
                    var boBtn = bmMenu.TestAuctionBuyoutBtn(0);
                    bmMenu.receiveLeftClick(boBtn.Center.X, boBtn.Center.Y);
                }

                Record("T25_RoyalBlackMarketLiveBidding",
                    lot0.IsWonByPlayer && lot0.CurrentBid > initBid,
                    $"Lot={lot0.DisplayName}, Won={lot0.IsWonByPlayer}, FinalBid={lot0.CurrentBid:N0}g, AiCounterBid={aiCounterBidObserved}");

                var rainBtn = bmMenu.TestWeatherBtn(1);
                bmMenu.receiveLeftClick(rainBtn.Center.X, rainBtn.Center.Y);
                bool rainLocked = Game1.weatherForTomorrow == Game1.weather_rain
                    && Game1.netWorldState.Value.GetWeatherForLocation("Default").WeatherForTomorrow == Game1.weather_rain;
                Record("T26_WeatherAltarTomorrowForecast", rainLocked, $"WeatherForTomorrow={Game1.weatherForTomorrow}");

                var bgBtn = bmMenu.TestBodyguardBtn;
                bmMenu.receiveLeftClick(bgBtn.Center.X, bgBtn.Center.Y);
                Game1.activeClickableMenu = null;
                Game1.player.temporarilyInvincible = false;
                Game1.player.health = 4;
                Game1.player.takeDamage(999, overrideParry: true, null!);
                Record("T27_BodyguardLethalDamageRescue",
                    Game1.player.health == Game1.player.maxHealth && sdBm.ActiveBodyguardCharges == 2,
                    $"Health={Game1.player.health}/{Game1.player.maxHealth}, ChargesLeft={sdBm.ActiveBodyguardCharges}");
                Game1.activeClickableMenu = bmMenu;

                QueueScreenshot("24_black_market_philanthropy_tab.png", delayFrames: 6);
                _phase = 53;
                break;

            case 53:
                // Phase 5 (T28): Million-Gold Town Philanthropy (+6% Port Boost, 150w Cap, Endless Fortune) & Charity Gala
                var sdPh = ModEntry.SaveData!;
                var phMenu = (Game1.activeClickableMenu as MercantileExchangeMenu) ?? new MercantileExchangeMenu(5);
                Game1.activeClickableMenu = phMenu;

                sdPh.ItemSaturation.Clear();
                var sampleMelon = ItemRegistry.Create<SObject>("(O)254");
                float prePortMult = MarketEngine.GetEffectiveItemMultiplier(sampleMelon);

                phMenu.receiveLeftClick(phMenu.TestPhilanthropyBtn(0).Center.X, phMenu.TestPhilanthropyBtn(0).Center.Y); // 100w Clinic
                phMenu.receiveLeftClick(phMenu.TestPhilanthropyBtn(1).Center.X, phMenu.TestPhilanthropyBtn(1).Center.Y); // 250w Trade Port (+6%)
                float postPortMult = MarketEngine.GetEffectiveItemMultiplier(sampleMelon);

                phMenu.receiveLeftClick(phMenu.TestPhilanthropyBtn(2).Center.X, phMenu.TestPhilanthropyBtn(2).Center.Y); // 500w Golden Memorial
                bool memorialRewardsOk = BankEngine.GetDemandInterestCap(sdPh) == 1_500_000L
                    && SuperChestBridge.CountItemAvailable("(BC)127") >= 1;

                sdPh.ItemSaturation["(O)254"] = 0.40f;
                phMenu.receiveLeftClick(phMenu.TestCharityGalaBtn.Center.X, phMenu.TestCharityGalaBtn.Center.Y); // 35w Gala
                float postGalaSat = sdPh.ItemSaturation.GetValueOrDefault("(O)254", 0f);

                Record("T28_MillionGoldPhilanthropyAndGala",
                    sdPh.CompletedPhilanthropyIds.Count == 3 && postPortMult > prePortMult * 1.04f && memorialRewardsOk && postGalaSat <= 0.21f,
                    $"Projects={sdPh.CompletedPhilanthropyIds.Count}/3, PortMult={prePortMult:0.00}->{postPortMult:0.00}, Cap={BankEngine.GetDemandInterestCap(sdPh)}, SatAfterGala={postGalaSat:0.00}");

                QueueScreenshot("25_endgame_tycoon_completed.png", delayFrames: 6);
                _phase = 54;
                break;

            case 54:
                // Test T18: 3-day rent default safe evacuation returning Keg (BC)12 from MeadowFarm into SuperSharedChest!
                var sdEvac = ModEntry.SaveData!;
                int kegsBefore = SuperChestBridge.CountItemAvailable("(BC)12");
                Game1.player.Money = 0;
                sdEvac.DemandDepositBalance = 0;

                for (int d = 0; d < 12; d++)
                {
                    if (sdEvac.Estates[EstateMapBuilder.MeadowFarmId].Status == EstateOwnershipStatus.Unowned)
                        break;
                    int nextD = sdEvac.LastProcessedTotalDays + 1;
                    MarketEngine.AdvanceDailyMarket(sdEvac, nextD, isFirstInit: false);
                    BankEngine.ProcessDailyBankTick(sdEvac, nextD);
                    CaravanEngine.ProcessDailyCaravanTick(sdEvac, nextD);
                    EstateEngine.ProcessDailyEstateTick(sdEvac, nextD);
                    sdEvac.LastProcessedTotalDays = nextD;
                }

                int kegsAfter = SuperChestBridge.CountItemAvailable("(BC)12");
                Record("T18_RentDefaultSafeEvacuationToSuperChest",
                    sdEvac.Estates[EstateMapBuilder.MeadowFarmId].Status == EstateOwnershipStatus.Unowned && kegsAfter > kegsBefore,
                    $"MeadowStatus={sdEvac.Estates[EstateMapBuilder.MeadowFarmId].Status}, KegsBefore={kegsBefore}, KegsAfter={kegsAfter}");

                Game1.exitActiveMenu();
                FinishAndExit();
                break;
        }
    }

    public static void OnGameRunnerDrawPostfix()
    {
        if (_pendingScreenshotPath == null || Game1.graphics?.GraphicsDevice == null || Game1.graphics.GraphicsDevice.IsDisposed)
            return;

        if (_captureDelayFrames > 0)
        {
            _captureDelayFrames--;
            return;
        }

        string path = _pendingScreenshotPath;
        _pendingScreenshotPath = null;

        try
        {
            var gd = Game1.graphics.GraphicsDevice;
            int w = gd.PresentationParameters.BackBufferWidth;
            int h = gd.PresentationParameters.BackBufferHeight;
            if (w <= 0 || h <= 0)
                return;

            Color[] pixels = new Color[w * h];
            gd.GetBackBufferData(pixels);

            // Ensure opaque alpha so PNGs never look washed out in viewers
            for (int i = 0; i < pixels.Length; i++)
                pixels[i].A = 255;

            using var tex = new Texture2D(gd, w, h, false, SurfaceFormat.Color);
            tex.SetData(pixels);
            using var fs = File.Create(path);
            tex.SaveAsPng(fs, w, h);
            _monitor?.Log($"[AUTOTEST] Saved GPU screenshot ({w}x{h}): {Path.GetFileName(path)}", LogLevel.Info);
        }
        catch (Exception ex)
        {
            Record($"Screenshot_{Path.GetFileName(path)}", false, ex.Message);
        }
    }

    private static bool PerformBuildingActionByPrefix(GameLocation loc, string actionPrefix, int fallbackX, int fallbackY)
    {
        var layer = loc.Map?.GetLayer("Buildings");
        if (layer != null)
        {
            for (int x = 0; x < layer.LayerWidth; x++)
            {
                for (int y = 0; y < layer.LayerHeight; y++)
                {
                    var tile = layer.Tiles[x, y];
                    if (tile != null &&
                        tile.Properties.TryGetValue("Action", out var prop) &&
                        prop != null &&
                        prop.ToString().StartsWith(actionPrefix, StringComparison.Ordinal))
                    {
                        return loc.performAction(prop.ToString(), Game1.player, new Location(x, y));
                    }
                }
            }
        }

        return loc.performAction(actionPrefix, Game1.player, new Location(fallbackX, fallbackY));
    }

    private static void DetectCreatedSaveFolder()
    {
        if (!string.IsNullOrEmpty(Constants.CurrentSavePath))
        {
            _createdTestSavePath = Constants.CurrentSavePath;
            return;
        }

        if (!Directory.Exists(Constants.SavesPath))
            return;

        foreach (string dir in Directory.GetDirectories(Constants.SavesPath))
        {
            string name = Path.GetFileName(dir);
            if (!_preExistingSaves.Contains(dir) &&
                (name.StartsWith("AutoTest", StringComparison.OrdinalIgnoreCase)))
            {
                _createdTestSavePath = dir;
                break;
            }
        }
    }

    private static void FinishAndExit()
    {
        if (_finished)
            return;

        _finished = true;

        int passCount = Results.Count(r => r.Passed);
        int failCount = Results.Count(r => !r.Passed);

        var lines = new List<string>
        {
            $"PelicanMercantileExchange Live Game AutoTest Report ({DateTime.Now:yyyy-MM-dd HH:mm:ss})",
            $"Total: {Results.Count} | Passed: {passCount} | Failed: {failCount}",
            ""
        };
        foreach (var r in Results)
        {
            lines.Add($"[{(r.Passed ? "PASS" : "FAIL")}] {r.Name} — {r.Detail}");
        }

        File.WriteAllLines(Path.Combine(_outputDir, "autotest_report.txt"), lines);
        _monitor?.Log($"[AUTOTEST] SUMMARY: Passed={passCount}, Failed={failCount}", failCount == 0 ? LogLevel.Alert : LogLevel.Error);

        // Clean up temporary AutoTester save folder(s) without ever touching user's real saves!
        try
        {
            if (!string.IsNullOrEmpty(_createdTestSavePath) &&
                Directory.Exists(_createdTestSavePath) &&
                Path.GetFileName(_createdTestSavePath).StartsWith("AutoTest", StringComparison.OrdinalIgnoreCase))
            {
                Directory.Delete(_createdTestSavePath, recursive: true);
                _monitor?.Log($"[AUTOTEST] Cleaned temp save: {_createdTestSavePath}", LogLevel.Info);
            }
            if (Directory.Exists(Constants.SavesPath))
            {
                foreach (string dir in Directory.GetDirectories(Constants.SavesPath))
                {
                    if (!_preExistingSaves.Contains(dir) && Path.GetFileName(dir).StartsWith("AutoTest", StringComparison.OrdinalIgnoreCase))
                    {
                        Directory.Delete(dir, recursive: true);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _monitor?.Log($"[AUTOTEST] Temp save cleanup deferred to wrapper: {ex.Message}", LogLevel.Warn);
        }

        Game1.quit = true;
        Game1.game1?.Exit();
    }
}
