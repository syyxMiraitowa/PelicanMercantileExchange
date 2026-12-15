using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace PelicanMercantileExchange;

public sealed class MercantileExchangeMenu : IClickableMenu
{
    private enum PageTab
    {
        Market = 0,
        Bank = 1,
        Caravan = 2,
        Estate = 3,
        Stocks = 4,
        BlackMarket = 5
    }

    private const int MenuW = 940;
    private const int MenuH = 636;

    private PageTab _activeTab = PageTab.Market;
    private MarketSector _selectedSector = MarketSector.ArtisanBrewery;
    private MarketSector _futuresSector = MarketSector.ArtisanBrewery;
    private int _selectedFuturesMarginIdx = 1;
    private int _selectedStockIdx;

    private readonly List<(PageTab Tab, ClickableComponent Bounds, Item Icon, string Title)> _topTabs = new();
    private readonly Dictionary<MarketSector, Item> _sectorIcons = new();
    private readonly Dictionary<MarketSector, Rectangle> _sectorRowRects = new();
    private readonly Dictionary<string, Item> _orderItemIcons = new();
    private readonly Item[] _stockIcons = new Item[5];

    private Rectangle _colorModeBtn;

    // ---- Bank Tab Controls ----
    private readonly TextBox _amountBox;
    private Rectangle _amountBoxRect;
    private readonly List<(string Label, int Amount, Rectangle Rect)> _presetAmountBtns = new();
    private Rectangle _depositDemandBtn;
    private Rectangle _withdrawDemandBtn;
    private Rectangle _withdrawAllDemandBtn;
    private readonly Rectangle[] _termPlanBtns = new Rectangle[3];
    private Rectangle _loan7DayBtn;
    private Rectangle _loan28DayBtn;
    private readonly List<(string Id, Rectangle Rect)> _redeemCdBtns = new();
    private readonly List<(string Id, bool PayAll, Rectangle Rect)> _repayLoanBtns = new();

    // ---- Phase 2: Caravan, Futures & Venture Controls ----
    private readonly Rectangle[] _orderFulfillBtns = new Rectangle[3];
    private Rectangle _futuresSectorBtn;
    private readonly Rectangle[] _futuresMarginBtns = new Rectangle[3];
    private Rectangle _futuresLongBtn;
    private Rectangle _futuresShortBtn;
    private readonly List<(string Id, Rectangle Rect)> _closeFuturesBtns = new();
    private readonly Rectangle[] _ventureTierBtns = new Rectangle[3];

    // ---- Phase 3 & 4: Estate Leasing, Mortgage & Butler Controls ----
    private readonly Rectangle[] _estateTopLeftBtns = new Rectangle[3];
    private readonly Rectangle[] _estateTopRightBtns = new Rectangle[3];
    private readonly Rectangle[] _estateTopFullBtns = new Rectangle[3];
    private readonly Rectangle[] _estateBotLeftBtns = new Rectangle[3];
    private readonly Rectangle[] _estateBotRightBtns = new Rectangle[3];
    private readonly Rectangle[] _estateBotFullBtns = new Rectangle[3];
    private readonly Rectangle[] _estateSeedBtns = new Rectangle[3];
    private readonly Rectangle[] _estateMidBtns = new Rectangle[3];
    private readonly Rectangle[] _estateBuyBtns = new Rectangle[3];

    // ---- Phase 5: Stock Exchange, Royal Black Market, Weather/Bodyguard & Philanthropy ----
    private readonly Rectangle[] _stockRowRects = new Rectangle[5];
    private readonly Rectangle[] _stockBuyBtns = new Rectangle[3];
    private readonly Rectangle[] _stockSellBtns = new Rectangle[3];

    private Rectangle _auctionVipBtn;
    private readonly Rectangle[] _auctionBidBtns = new Rectangle[2];
    private readonly Rectangle[] _auctionBuyoutBtns = new Rectangle[2];
    private readonly Rectangle[] _weatherBtns = new Rectangle[3];
    private Rectangle _bodyguardBtn;
    private readonly Rectangle[] _philanthropyBtns = new Rectangle[3];
    private Rectangle _charityGalaBtn;

    private string _statusMessage = "";
    private bool _statusIsError;
    private string _hoverText = "";

    internal Rectangle TestGetTabBounds(int idx) => idx >= 0 && idx < _topTabs.Count ? _topTabs[idx].Bounds.bounds : Rectangle.Empty;
    internal Rectangle TestColorModeBtn => _colorModeBtn;
    internal Rectangle TestSectorRow(MarketSector sec) => _sectorRowRects.GetValueOrDefault(sec, Rectangle.Empty);
    internal Rectangle TestPresetBtn(int idx) => idx >= 0 && idx < _presetAmountBtns.Count ? _presetAmountBtns[idx].Rect : Rectangle.Empty;
    internal Rectangle TestDepositDemandBtn => _depositDemandBtn;
    internal Rectangle TestWithdrawDemandBtn => _withdrawDemandBtn;
    internal Rectangle TestWithdrawAllDemandBtn => _withdrawAllDemandBtn;
    internal Rectangle TestTermPlanBtn(int idx) => idx >= 0 && idx < _termPlanBtns.Length ? _termPlanBtns[idx] : Rectangle.Empty;
    internal Rectangle TestLoan7DayBtn => _loan7DayBtn;
    internal Rectangle TestLoan28DayBtn => _loan28DayBtn;
    internal Rectangle TestFulfillOrderBtn(int idx) => idx >= 0 && idx < _orderFulfillBtns.Length ? _orderFulfillBtns[idx] : Rectangle.Empty;
    internal Rectangle TestFuturesSectorBtn => _futuresSectorBtn;
    internal Rectangle TestFuturesMarginBtn(int idx) => idx >= 0 && idx < _futuresMarginBtns.Length ? _futuresMarginBtns[idx] : Rectangle.Empty;
    internal Rectangle TestFuturesLongBtn => _futuresLongBtn;
    internal Rectangle TestFuturesShortBtn => _futuresShortBtn;
    internal Rectangle TestVentureTierBtn(int idx) => idx >= 0 && idx < _ventureTierBtns.Length ? _ventureTierBtns[idx] : Rectangle.Empty;
    internal Rectangle TestEstateLeaseBtn(int idx) => idx >= 0 && idx < 3 ? _estateTopLeftBtns[idx] : Rectangle.Empty;
    internal Rectangle TestEstateMortgageBtn(int idx) => idx >= 0 && idx < 3 ? _estateTopRightBtns[idx] : Rectangle.Empty;
    internal Rectangle TestEstateBuyoutBtn(int idx, bool alreadyLeased = false) =>
        idx >= 0 && idx < 3 ? (alreadyLeased ? _estateBotLeftBtns[idx] : _estateBotFullBtns[idx]) : Rectangle.Empty;
    internal Rectangle TestEstateWarpBtn(int idx, bool isOwned = false) =>
        idx >= 0 && idx < 3 ? (isOwned ? _estateTopFullBtns[idx] : _estateTopLeftBtns[idx]) : Rectangle.Empty;
    internal Rectangle TestEstateCancelLeaseBtn(int idx) => idx >= 0 && idx < 3 ? _estateBotRightBtns[idx] : Rectangle.Empty;
    internal Rectangle TestEstateHireFarmerBtn(int idx) => idx >= 0 && idx < 3 ? _estateTopRightBtns[idx] : Rectangle.Empty;
    internal Rectangle TestEstateHireStewardBtn(int idx, int curTier) =>
        idx >= 0 && idx < 3 ? (curTier == 0 ? _estateBotLeftBtns[idx] : _estateTopRightBtns[idx]) : Rectangle.Empty;
    internal Rectangle TestEstateFireButlerBtn(int idx, int curTier) =>
        idx >= 0 && idx < 3 ? (curTier >= 2 ? _estateTopRightBtns[idx] : _estateBotLeftBtns[idx]) : Rectangle.Empty;
    internal Rectangle TestEstateSeedBtn(int idx) => idx >= 0 && idx < 3 ? _estateSeedBtns[idx] : Rectangle.Empty;
    internal Rectangle TestEstateArtisanBtn(int idx) => idx >= 0 && idx < 3 ? _estateMidBtns[idx] : Rectangle.Empty;
    internal Rectangle TestStockRowBtn(int idx) => idx >= 0 && idx < 5 ? _stockRowRects[idx] : Rectangle.Empty;
    internal Rectangle TestStockBuyBtn(int idx) => idx >= 0 && idx < 3 ? _stockBuyBtns[idx] : Rectangle.Empty;
    internal Rectangle TestStockSellBtn(int idx) => idx >= 0 && idx < 3 ? _stockSellBtns[idx] : Rectangle.Empty;
    internal Rectangle TestAuctionVipBtn => _auctionVipBtn;
    internal Rectangle TestAuctionBidBtn(int idx) => idx >= 0 && idx < 2 ? _auctionBidBtns[idx] : Rectangle.Empty;
    internal Rectangle TestAuctionBuyoutBtn(int idx) => idx >= 0 && idx < 2 ? _auctionBuyoutBtns[idx] : Rectangle.Empty;
    internal Rectangle TestWeatherBtn(int idx) => idx >= 0 && idx < 3 ? _weatherBtns[idx] : Rectangle.Empty;
    internal Rectangle TestBodyguardBtn => _bodyguardBtn;
    internal Rectangle TestPhilanthropyBtn(int idx) => idx >= 0 && idx < 3 ? _philanthropyBtns[idx] : Rectangle.Empty;
    internal Rectangle TestCharityGalaBtn => _charityGalaBtn;
    internal string TestStatusMessage => _statusMessage;

    public MercantileExchangeMenu(int initialTab = 0)
        : base(
            (Game1.uiViewport.Width - MenuW) / 2,
            Math.Max(64, (Game1.uiViewport.Height - MenuH) / 2 + 16),
            MenuW,
            MenuH,
            showUpperRightCloseButton: true)
    {
        _activeTab = initialTab switch
        {
            1 => PageTab.Bank,
            2 => PageTab.Caravan,
            3 => PageTab.Estate,
            4 => PageTab.Stocks,
            5 => PageTab.BlackMarket,
            _ => PageTab.Market
        };

        // Top Wooden Tabs (6 tabs x 142px + 4px gap = 872px, cleanly clearing upperRightCloseButton)
        int tabX = xPositionOnScreen + 16;
        int tabY = yPositionOnScreen - 56;
        _topTabs.Add((PageTab.Market,      new ClickableComponent(new Rectangle(tabX,           tabY, 142, 60), "Market"),      ItemRegistry.Create("(O)348"), "今日行情"));
        _topTabs.Add((PageTab.Bank,        new ClickableComponent(new Rectangle(tabX + 146,     tabY, 142, 60), "Bank"),        ItemRegistry.Create("(O)336"), "商业银行"));
        _topTabs.Add((PageTab.Caravan,     new ClickableComponent(new Rectangle(tabX + 146 * 2, tabY, 142, 60), "Caravan"),     ItemRegistry.Create("(O)373"), "商队风投"));
        _topTabs.Add((PageTab.Estate,      new ClickableComponent(new Rectangle(tabX + 146 * 3, tabY, 142, 60), "Estate"),      ItemRegistry.Create("(O)709"), "地产管家"));
        _topTabs.Add((PageTab.Stocks,      new ClickableComponent(new Rectangle(tabX + 146 * 4, tabY, 142, 60), "Stocks"),      ItemRegistry.Create("(O)337"), "证券股市"));
        _topTabs.Add((PageTab.BlackMarket, new ClickableComponent(new Rectangle(tabX + 146 * 5, tabY, 142, 60), "BlackMarket"), ItemRegistry.Create("(O)74"),  "黑市公益"));

        foreach (var sec in MarketEngine.AllSectors)
        {
            _sectorIcons[sec] = ItemRegistry.Create(MarketEngine.GetSectorIconItemId(sec));
        }

        for (int i = 0; i < EndgameEngine.AllStocks.Length; i++)
        {
            _stockIcons[i] = ItemRegistry.Create(EndgameEngine.AllStocks[i].IconItemId);
        }

        Texture2D tbTex = Game1.content.Load<Texture2D>("LooseSprites\\textBox");
        _amountBox = new TextBox(tbTex, null, Game1.smallFont, Game1.textColor)
        {
            numbersOnly = true,
            textLimit = 9,
            Text = "50000",
            Selected = false
        };

        BuildLayout();
    }

    private void BuildLayout()
    {
        int x0 = xPositionOnScreen;
        int y0 = yPositionOnScreen;

        _colorModeBtn = new Rectangle(x0 + width - 194, y0 + 78, 158, 36);

        // Market Tab: 8 sector cards on the left
        int listX = x0 + 32;
        int listY = y0 + 168;
        for (int i = 0; i < MarketEngine.AllSectors.Length; i++)
        {
            var sec = MarketEngine.AllSectors[i];
            _sectorRowRects[sec] = new Rectangle(listX, listY + i * 54, 412, 48);
        }

        // Bank Tab: Amount input bar & presets
        int barY = y0 + 78;
        _amountBox.X = x0 + 136;
        _amountBox.Y = barY;
        _amountBox.Width = 196;
        _amountBox.Height = 48;
        _amountBoxRect = new Rectangle(_amountBox.X, _amountBox.Y, _amountBox.Width, 44);

        _presetAmountBtns.Clear();
        (string lbl, int amt)[] presets =
        {
            ("1万", 10_000),
            ("5万", 50_000),
            ("25万", 250_000),
            ("100万", 1_000_000),
            ("全部现金", -1)
        };
        int px = _amountBox.X + _amountBox.Width + 14;
        foreach (var (lbl, amt) in presets)
        {
            int bw = amt < 0 ? 108 : 76;
            _presetAmountBtns.Add((lbl, amt, new Rectangle(px, barY + 2, bw, 40)));
            px += bw + 8;
        }

        // Left Bank Column (Savings & Term Deposits)
        int leftX = x0 + 36;
        _depositDemandBtn = new Rectangle(leftX + 14, y0 + 226, 126, 42);
        _withdrawDemandBtn = new Rectangle(leftX + 148, y0 + 226, 126, 42);
        _withdrawAllDemandBtn = new Rectangle(leftX + 282, y0 + 226, 120, 42);

        for (int i = 0; i < 3; i++)
        {
            _termPlanBtns[i] = new Rectangle(leftX + 14 + i * 134, y0 + 314, 126, 52);
        }

        // Right Bank Column (Credit & Commercial Loans)
        int rightX = x0 + 484;
        _loan7DayBtn = new Rectangle(rightX + 14, y0 + 244, 192, 46);
        _loan28DayBtn = new Rectangle(rightX + 214, y0 + 244, 192, 46);

        // Caravan Tab Controls
        int ordCardX = x0 + 48;
        int ordStartY = y0 + 152;
        for (int i = 0; i < 3; i++)
        {
            int cy = ordStartY + i * 136;
            _orderFulfillBtns[i] = new Rectangle(ordCardX + 402 - 110, cy + 78, 100, 38);
        }

        int rPanX = x0 + 476;
        int futY = y0 + 72;
        _futuresSectorBtn = new Rectangle(rPanX + 68, futY + 42, 348, 36);
        for (int i = 0; i < 3; i++)
        {
            _futuresMarginBtns[i] = new Rectangle(rPanX + 16 + i * 64, futY + 86, 58, 38);
        }
        _futuresLongBtn = new Rectangle(rPanX + 214, futY + 86, 98, 38);
        _futuresShortBtn = new Rectangle(rPanX + 318, futY + 86, 98, 38);

        int venY = y0 + 344;
        for (int i = 0; i < 3; i++)
        {
            _ventureTierBtns[i] = new Rectangle(rPanX + 16 + i * 136, venY + 46, 128, 46);
        }

        // Estate Tab Controls (3 vertical estate cards)
        for (int i = 0; i < 3; i++)
        {
            int cardX = x0 + 32;
            int cardY = y0 + 110 + i * 154;
            int cardRight = cardX + 876;
            int colX = cardRight - 318;
            _estateTopLeftBtns[i] = new Rectangle(colX, cardY + 14, 146, 46);
            _estateTopRightBtns[i] = new Rectangle(colX + 154, cardY + 14, 148, 46);
            _estateTopFullBtns[i] = new Rectangle(colX, cardY + 14, 302, 48);

            _estateBotLeftBtns[i] = new Rectangle(colX, cardY + 72, 146, 46);
            _estateBotRightBtns[i] = new Rectangle(colX + 154, cardY + 72, 148, 46);
            _estateBotFullBtns[i] = new Rectangle(colX, cardY + 72, 302, 46);

            // Compact bottom-left strip for Seed Strategy / Artisan Toggle / Leased Buyout
            _estateSeedBtns[i] = new Rectangle(cardX + 18, cardY + 78, 246, 44);
            _estateMidBtns[i] = new Rectangle(cardX + 272, cardY + 78, 134, 44);
            _estateBuyBtns[i] = new Rectangle(cardX + 414, cardY + 78, 130, 44);
        }

        // Stocks Tab Controls (Tab 5)
        for (int i = 0; i < 5; i++)
        {
            _stockRowRects[i] = new Rectangle(x0 + 32, y0 + 114 + i * 90, 428, 82);
        }
        int sRightX = x0 + 474;
        int sRightY = y0 + 114;
        for (int i = 0; i < 3; i++)
        {
            _stockBuyBtns[i] = new Rectangle(sRightX + 16 + i * 136, sRightY + 204, 128, 44);
            _stockSellBtns[i] = new Rectangle(sRightX + 16 + i * 136, sRightY + 256, 128, 44);
        }

        // Black Market & Philanthropy Tab Controls (Tab 6)
        int bLeftX = x0 + 32;
        int bTopY = y0 + 108;
        _auctionVipBtn = new Rectangle(bLeftX + 20, bTopY + 72, 384, 48);
        for (int i = 0; i < 2; i++)
        {
            int lotY = bTopY + 48 + i * 168;
            _auctionBidBtns[i] = new Rectangle(bLeftX + 26, lotY + 102, 180, 42);
            _auctionBuyoutBtns[i] = new Rectangle(bLeftX + 218, lotY + 102, 180, 42);
        }

        int bRightX = x0 + 470;
        for (int i = 0; i < 3; i++)
        {
            _weatherBtns[i] = new Rectangle(bRightX + 14 + i * 140, bTopY + 44, 132, 44);
        }
        _bodyguardBtn = new Rectangle(bRightX + 14, bTopY + 98, 410, 48);

        int pBaseY = y0 + 280;
        for (int i = 0; i < 3; i++)
        {
            _philanthropyBtns[i] = new Rectangle(bRightX + 294, pBaseY + 22 + i * 68, 130, 44);
        }
        _charityGalaBtn = new Rectangle(bRightX + 14, pBaseY + 226, 410, 48);
    }

    private int GetTypedAmount()
    {
        if (int.TryParse(_amountBox.Text, out int val) && val > 0)
            return val;
        return 0;
    }

    private void SetStatus(string msg, bool isError)
    {
        _statusMessage = msg;
        _statusIsError = isError;
    }

    public override void update(GameTime time)
    {
        base.update(time);
        if (_activeTab == PageTab.Bank)
            _amountBox.Update();
    }

    public override bool readyToClose() => !_amountBox.Selected;

    public override void receiveKeyPress(Keys key)
    {
        if (_amountBox.Selected)
        {
            if (key is Keys.Escape or Keys.Enter)
            {
                _amountBox.Selected = false;
                Game1.playSound("smallSelect");
            }
            return;
        }

        if (Game1.options.doesInputListContain(Game1.options.menuButton, key) && readyToClose())
        {
            exitThisMenu();
            return;
        }

        base.receiveKeyPress(key);
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (upperRightCloseButton != null && upperRightCloseButton.containsPoint(x, y))
        {
            _amountBox.Selected = false;
            exitThisMenu(playSound);
            return;
        }

        foreach (var (tab, bounds, _, _) in _topTabs)
        {
            if (bounds.containsPoint(x, y))
            {
                if (_activeTab != tab)
                {
                    _activeTab = tab;
                    _amountBox.Selected = false;
                    _statusMessage = "";
                    Game1.playSound("smallSelect");
                }
                return;
            }
        }

        var data = ModEntry.SaveData;
        if (data == null)
            return;

        if (_activeTab == PageTab.Market)
        {
            HandleMarketTabClick(x, y);
        }
        else if (_activeTab == PageTab.Bank)
        {
            HandleBankTabClick(data, x, y);
        }
        else if (_activeTab == PageTab.Caravan)
        {
            HandleCaravanTabClick(data, x, y);
        }
        else if (_activeTab == PageTab.Estate)
        {
            HandleEstateTabClick(data, x, y);
        }
        else if (_activeTab == PageTab.Stocks)
        {
            HandleStockTabClick(data, x, y);
        }
        else if (_activeTab == PageTab.BlackMarket)
        {
            HandleBlackMarketTabClick(data, x, y);
        }
    }

    private void HandleMarketTabClick(int x, int y)
    {
        if (_colorModeBtn.Contains(x, y))
        {
            ModEntry.Config.RedUpGreenDown = !ModEntry.Config.RedUpGreenDown;
            ModEntry.SaveConfig();
            Game1.playSound("drumkit6");
            return;
        }

        foreach (var (sec, rect) in _sectorRowRects)
        {
            if (rect.Contains(x, y))
            {
                _selectedSector = sec;
                Game1.playSound("smallSelect");
                return;
            }
        }
    }

    private void HandleBankTabClick(EconomySaveData data, int x, int y)
    {
        if (_amountBoxRect.Contains(x, y))
        {
            _amountBox.SelectMe();
            Game1.playSound("smallSelect");
            return;
        }
        _amountBox.Selected = false;

        foreach (var (_, amt, rect) in _presetAmountBtns)
        {
            if (rect.Contains(x, y))
            {
                int val = amt < 0 ? Math.Max(0, Game1.player.Money) : amt;
                _amountBox.Text = val.ToString();
                Game1.playSound("smallSelect");
                return;
            }
        }

        int inputAmt = GetTypedAmount();

        if (_depositDemandBtn.Contains(x, y))
        {
            bool ok = BankEngine.TryDepositDemand(data, inputAmt, out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "coin" : "cancel");
            return;
        }
        if (_withdrawDemandBtn.Contains(x, y))
        {
            bool ok = BankEngine.TryWithdrawDemand(data, inputAmt, out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "coin" : "cancel");
            return;
        }
        if (_withdrawAllDemandBtn.Contains(x, y))
        {
            int all = (int)Math.Min(int.MaxValue, data.DemandDepositBalance);
            bool ok = BankEngine.TryWithdrawDemand(data, all, out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "coin" : "cancel");
            return;
        }

        for (int i = 0; i < 3; i++)
        {
            if (_termPlanBtns[i].Contains(x, y))
            {
                bool ok = BankEngine.TryCreateTermDeposit(data, i, inputAmt, out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "purchaseClick" : "cancel");
                return;
            }
        }

        if (_loan7DayBtn.Contains(x, y))
        {
            bool ok = BankEngine.TryTakeLoan(data, installment28Day: false, inputAmt, out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "coin" : "cancel");
            return;
        }
        if (_loan28DayBtn.Contains(x, y))
        {
            bool ok = BankEngine.TryTakeLoan(data, installment28Day: true, inputAmt, out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "coin" : "cancel");
            return;
        }

        foreach (var (id, rect) in _redeemCdBtns.ToList())
        {
            if (rect.Contains(x, y))
            {
                bool ok = BankEngine.TryRedeemTermDeposit(data, id, out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "coin" : "cancel");
                return;
            }
        }

        foreach (var (id, payAll, rect) in _repayLoanBtns.ToList())
        {
            if (rect.Contains(x, y))
            {
                int pay = payAll ? int.MaxValue : Math.Max(1, inputAmt);
                bool ok = BankEngine.TryRepayLoan(data, id, pay, out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "coin" : "cancel");
                return;
            }
        }
    }

    public override void performHoverAction(int x, int y)
    {
        base.performHoverAction(x, y);
        _hoverText = "";

        if (_activeTab == PageTab.Bank)
        {
            for (int i = 0; i < 3; i++)
            {
                if (_termPlanBtns[i].Contains(x, y))
                {
                    var p = BankEngine.TermPlans[i];
                    _hoverText = $"{p.Name}：锁定 {p.Days} 天，到期总利率 +{p.TotalBonusRate * 100f:0.0}%\n单笔上限 {p.MaxSinglePrincipal:N0}g，到期信用分 +{p.CreditReward}\n（提前支取将损失利息并扣 3% 手续费）";
                    return;
                }
            }
            if (_loan7DayBtn.Contains(x, y))
            {
                _hoverText = "7天短期商业周转贷：7天后一次性到期归还本息，支持随时提前还款（按实际天数计息）";
                return;
            }
            if (_loan28DayBtn.Contains(x, y))
            {
                _hoverText = "28天四期经营按揭贷：每7天自动从活期/钱包扣还 1/4 本金及当期利息，日息更低";
                return;
            }
        }
        else if (_activeTab == PageTab.Caravan)
        {
            for (int i = 0; i < 3; i++)
            {
                if (_ventureTierBtns[i].Contains(x, y))
                {
                    var tier = CaravanEngine.VentureTiers[i];
                    _hoverText = $"{tier.Name}（投资 {tier.CostGold:N0}g）\n{tier.Summary}";
                    return;
                }
            }
            if (_futuresLongBtn.Contains(x, y))
            {
                _hoverText = "5倍杠杆做多合约：若5天后该板块涨幅超成本即盈利；亏损达保证金 85% 将提前强制爆仓！";
                return;
            }
            if (_futuresShortBtn.Contains(x, y))
            {
                _hoverText = "5倍杠杆做空合约：若未来5天该板块回调下跌即盈利；反向上涨亏损达 85% 将提前爆仓！";
                return;
            }
        }
    }

    private Color GetTrendColor(float mult)
    {
        if (Math.Abs(mult - 1.0f) < 0.02f)
            return Game1.textColor;

        bool isUp = mult > 1.0f;
        bool useRed = ModEntry.Config.RedUpGreenDown ? isUp : !isUp;
        return useRed ? new Color(196, 38, 42) : new Color(34, 132, 56);
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.6f);

        var data = ModEntry.SaveData;
        if (data == null)
            return;

        MarketEngine.EnsureInitialized(data);

        // 1. Draw Top Wooden Tabs
        foreach (var (tab, comp, icon, title) in _topTabs)
        {
            bool active = _activeTab == tab;
            int dy = comp.bounds.Y + (active ? 6 : 0);
            drawTextureBox(
                b,
                Game1.menuTexture,
                new Rectangle(0, 256, 60, 60),
                comp.bounds.X,
                dy,
                comp.bounds.Width,
                comp.bounds.Height,
                active ? Color.White : new Color(224, 204, 184),
                1f,
                drawShadow: false);

            icon.drawInMenu(b, new Vector2(comp.bounds.X - 10, dy - 2), 0.48f, 1f, 0.86f, StackDrawType.Hide, Color.White, false);
            DrawScaledSmallText(b, title, new Vector2(comp.bounds.X + 42, dy + 17), Game1.textColor, 0.90f);
        }

        // 2. Main Outer Wood Window
        drawTextureBox(
            b,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            xPositionOnScreen,
            yPositionOnScreen,
            width,
            height,
            Color.White,
            1f,
            drawShadow: true);

        // 3. Top Summary Header Bar (Wallet + Bank Demand + SuperChest Valuation + Credit Tier)
        var val = SuperChestBridge.ComputeValuation();
        string summary =
            $"现金: {Game1.player.Money:N0}g   |   银行活期: {data.DemandDepositBalance:N0}g   |   信用: {BankEngine.GetCreditTierLabel(data.CreditScore)} ({data.CreditScore})"
            + (val.IsSuperChestConnected ? $"   |   大箱子市值: {val.TodayMarketValue:N0}g" : "");

        Utility.drawTextWithShadow(
            b,
            summary,
            Game1.smallFont,
            new Vector2(xPositionOnScreen + 36, yPositionOnScreen + 26),
            new Color(86, 46, 28));

        drawHorizontalPartition(b, yPositionOnScreen + 48, small: true);

        if (_activeTab == PageTab.Market)
        {
            DrawMarketTab(b, data, val);
        }
        else if (_activeTab == PageTab.Bank)
        {
            DrawBankTab(b, data);
        }
        else if (_activeTab == PageTab.Caravan)
        {
            DrawCaravanTab(b, data);
        }
        else if (_activeTab == PageTab.Estate)
        {
            DrawEstateTab(b, data);
        }
        else if (_activeTab == PageTab.Stocks)
        {
            DrawStockTab(b, data);
        }
        else
        {
            DrawBlackMarketTab(b, data);
        }

        base.draw(b);

        if (!string.IsNullOrEmpty(_hoverText))
        {
            drawHoverText(b, _hoverText, Game1.smallFont);
        }

        drawMouse(b);
    }

    // ========================================================================
    // TAB 1: MARKET OVERVIEW + 7-DAY PIXEL CHART
    // ========================================================================
    private void DrawMarketTab(SpriteBatch b, EconomySaveData data, StockpileValuation val)
    {
        int x0 = xPositionOnScreen;
        int y0 = yPositionOnScreen;

        // Macro News Banner
        Rectangle newsBox = new(x0 + 32, y0 + 72, width - 238, 84);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 320, 60, 60), newsBox.X, newsBox.Y, newsBox.Width, newsBox.Height, Color.White, 1f, false);

        string daysTag = data.EventDaysRemaining > 0 ? $"（剩余 {data.EventDaysRemaining} 天）" : "";
        Utility.drawTextWithShadow(
            b,
            $"【祖祖财经快讯】{data.ActiveHeadlineTitle}{daysTag}",
            Game1.smallFont,
            new Vector2(newsBox.X + 16, newsBox.Y + 12),
            new Color(148, 42, 32));

        string descWrapped = Game1.parseText(data.ActiveHeadlineDesc, Game1.smallFont, newsBox.Width - 32);
        string firstLine = descWrapped.Split('\n')[0];
        Utility.drawTextWithShadow(
            b,
            firstLine,
            Game1.smallFont,
            new Vector2(newsBox.X + 16, newsBox.Y + 42),
            Game1.textColor);

        DrawPillButton(b, _colorModeBtn, ModEntry.Config.RedUpGreenDown ? "配色：红涨绿跌" : "配色：绿涨红跌");

        // Left: 8 Sector Rows
        foreach (var sec in MarketEngine.AllSectors)
        {
            Rectangle row = _sectorRowRects[sec];
            bool selected = _selectedSector == sec;
            bool hovered = row.Contains(Game1.getOldMouseX(), Game1.getOldMouseY());

            drawTextureBox(
                b,
                Game1.menuTexture,
                new Rectangle(0, 256, 60, 60),
                row.X,
                row.Y,
                row.Width,
                row.Height,
                selected ? new Color(255, 236, 198) : (hovered ? new Color(255, 248, 232) : Color.White),
                1f,
                drawShadow: false);

            _sectorIcons[sec].drawInMenu(b, new Vector2(row.X - 6, row.Y - 8), 0.52f, 1f, 0.86f, StackDrawType.Hide, Color.White, false);

            Utility.drawTextWithShadow(
                b,
                MarketEngine.GetSectorName(sec),
                Game1.smallFont,
                new Vector2(row.X + 52, row.Y + 11),
                Game1.textColor);

            float mult = data.SectorMultipliers.GetValueOrDefault(sec, 1.0f);
            int deltaPct = (int)Math.Round((mult - 1.0f) * 100f);
            string sign = deltaPct > 0 ? "+" : "";
            string pctText = $"{mult * 100f:0}% ({sign}{deltaPct}%)";
            Utility.drawTextWithShadow(
                b,
                pctText,
                Game1.smallFont,
                new Vector2(row.X + 184, row.Y + 11),
                GetTrendColor(mult));

            int forecast = data.NextDayForecastTrend.GetValueOrDefault(sec, 0);
            string fcStr = forecast > 0 ? "明日涨" : (forecast < 0 ? "明日跌" : "明日稳");
            Color fcColor = forecast == 0 ? Color.DimGray : GetTrendColor(forecast > 0 ? 1.2f : 0.8f);
            Utility.drawTextWithShadow(
                b,
                fcStr,
                Game1.smallFont,
                new Vector2(row.Right - 82, row.Y + 11),
                fcColor);
        }

        // Right: Selected Sector 7-Day Pixel Trend Chart + Stockpile & Saturation Monitor
        Rectangle rightPanel = new(x0 + 458, y0 + 168, 450, 432);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), rightPanel.X, rightPanel.Y, rightPanel.Width, rightPanel.Height, Color.White, 1f, false);

        float curMult = data.SectorMultipliers.GetValueOrDefault(_selectedSector, 1.0f);
        Utility.drawTextWithShadow(
            b,
            $"【{MarketEngine.GetSectorName(_selectedSector)}】近 7 日价格指数走势（当前 {curMult * 100f:0}%）",
            Game1.smallFont,
            new Vector2(rightPanel.X + 20, rightPanel.Y + 18),
            Game1.textColor);

        // Pixel Line Chart Box
        Rectangle chartRect = new(rightPanel.X + 24, rightPanel.Y + 54, rightPanel.Width - 48, 172);
        b.Draw(Game1.staminaRect, chartRect, new Color(246, 232, 204));
        DrawBorder(b, chartRect, 2, new Color(168, 126, 86));

        // Baseline 100%, 150% horizontal guide lines
        float minChartM = 0.45f, maxChartM = 2.05f;
        int MapY(float m)
        {
            float t = Math.Clamp((m - minChartM) / (maxChartM - minChartM), 0f, 1f);
            return chartRect.Bottom - 20 - (int)(t * (chartRect.Height - 40));
        }

        int y100 = MapY(1.0f);
        int y150 = MapY(1.5f);
        b.Draw(Game1.staminaRect, new Rectangle(chartRect.X + 64, y100, chartRect.Width - 72, 2), new Color(162, 134, 108) * 0.6f);
        b.Draw(Game1.staminaRect, new Rectangle(chartRect.X + 64, y150, chartRect.Width - 72, 1), new Color(186, 156, 126) * 0.45f);
        DrawScaledSmallText(b, "150%", new Vector2(chartRect.X + 8, y150 - 11), Color.Gray, 0.78f);
        DrawScaledSmallText(b, "100%", new Vector2(chartRect.X + 8, y100 - 11), Color.DimGray, 0.78f);

        var hist = data.SectorHistory.GetValueOrDefault(_selectedSector) ?? new List<float> { 1.0f };
        int count = hist.Count;
        if (count > 0)
        {
            Vector2[] pts = new Vector2[count];
            const int leftPad = 78;
            const int rightPad = 42;
            int usableW = chartRect.Width - leftPad - rightPad;
            for (int i = 0; i < count; i++)
            {
                float px = chartRect.X + leftPad + (count == 1 ? usableW / 2f : i * (usableW / (float)(count - 1)));
                float py = MapY(hist[i]);
                pts[i] = new Vector2(px, py);
            }

            for (int i = 0; i < count - 1; i++)
            {
                Color segCol = GetTrendColor(hist[i + 1]);
                DrawPixelLine(b, pts[i], pts[i + 1], segCol, 3);
            }

            for (int i = 0; i < count; i++)
            {
                Color nodeCol = GetTrendColor(hist[i]);
                b.Draw(Game1.staminaRect, new Rectangle((int)pts[i].X - 4, (int)pts[i].Y - 4, 8, 8), nodeCol);
                if (i == count - 1 || i == 0 || (count >= 5 && i == count / 2))
                {
                    string lbl = $"{hist[i] * 100f:0}%";
                    Vector2 sz = Game1.smallFont.MeasureString(lbl) * 0.78f;
                    float lx = Math.Clamp(pts[i].X - sz.X / 2f, chartRect.X + leftPad - 8, chartRect.Right - sz.X - 6);
                    float ly = (pts[i].Y > chartRect.Y + 26) ? pts[i].Y - 22 : pts[i].Y + 8;
                    DrawScaledSmallText(b, lbl, new Vector2(lx, ly), nodeCol, 0.78f);
                }
            }
        }

        // Dumping Saturation & SuperSharedChest Stockpile Info below Chart
        int infoY = chartRect.Bottom + 16;
        Utility.drawTextWithShadow(
            b,
            "【单品倾销监测】（大额抛售触发次日压价，停售回暖）",
            Game1.smallFont,
            new Vector2(rightPanel.X + 20, infoY),
            new Color(112, 62, 38));

        var topSat = data.ItemSaturation
            .OrderByDescending(kv => kv.Value)
            .Take(2)
            .ToList();

        if (topSat.Count == 0)
        {
            Utility.drawTextWithShadow(
                b,
                "· 当前无任何单品积压降价，市场消化良好。",
                Game1.smallFont,
                new Vector2(rightPanel.X + 24, infoY + 30),
                new Color(44, 128, 62));
        }
        else
        {
            int sy = infoY + 28;
            foreach (var (qid, pen) in topSat)
            {
                string itemName = ItemRegistry.GetData(qid)?.DisplayName ?? qid;
                Utility.drawTextWithShadow(
                    b,
                    $"· {itemName}：库存积压折价 -{pen * 100f:0}%（每日自然恢复 +11%）",
                    Game1.smallFont,
                    new Vector2(rightPanel.X + 24, sy),
                    new Color(188, 52, 42));
                sy += 26;
            }
        }

        // SuperChest Bridge Card
        int boxY = rightPanel.Bottom - 98;
        b.Draw(Game1.staminaRect, new Rectangle(rightPanel.X + 20, boxY, rightPanel.Width - 40, 76), new Color(248, 238, 218));
        DrawBorder(b, new Rectangle(rightPanel.X + 20, boxY, rightPanel.Width - 40, 76), 2, new Color(184, 144, 102));

        if (val.IsSuperChestConnected)
        {
            long diff = val.TodayMarketValue - val.BaseTotalValue;
            string diffStr = diff >= 0 ? $"+{diff:N0}g" : $"{diff:N0}g";
            Color diffCol = GetTrendColor(diff >= 0 ? 1.15f : 0.85f);

            Utility.drawTextWithShadow(
                b,
                $"大箱子 {val.TotalStacks} 组 | 估值 {val.TodayMarketValue:N0}g ({diffStr})",
                Game1.smallFont,
                new Vector2(rightPanel.X + 32, boxY + 10),
                diffCol);

            Utility.drawTextWithShadow(
                b,
                val.TopBullItemSummary,
                Game1.smallFont,
                new Vector2(rightPanel.X + 32, boxY + 40),
                Game1.textColor);
        }
        else
        {
            Utility.drawTextWithShadow(
                b,
                "提示：可配合《全局超级大箱子》囤积产品，待行情冲高时集中抛售！",
                Game1.smallFont,
                new Vector2(rightPanel.X + 32, boxY + 22),
                Game1.textColor);
        }
    }

    // ========================================================================
    // TAB 2: PELICAN TOWN COMMERCIAL BANK
    // ========================================================================
    private void DrawBankTab(SpriteBatch b, EconomySaveData data)
    {
        int x0 = xPositionOnScreen;
        int y0 = yPositionOnScreen;

        _redeemCdBtns.Clear();
        _repayLoanBtns.Clear();

        // Top Amount Input Toolbar
        Utility.drawTextWithShadow(b, "操作金额:", Game1.smallFont, new Vector2(x0 + 36, y0 + 88), Game1.textColor);
        _amountBox.Draw(b, drawShadow: false);
        foreach (var (lbl, _, rect) in _presetAmountBtns)
        {
            DrawPillButton(b, rect, lbl);
        }

        // Left Panel: Demand Savings & Term Deposits
        Rectangle leftPanel = new(x0 + 32, y0 + 136, 434, 444);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), leftPanel.X, leftPanel.Y, leftPanel.Width, leftPanel.Height, Color.White, 1f, false);

        Utility.drawTextWithShadow(
            b,
            $"【活期储蓄】余额：{data.DemandDepositBalance:N0}g",
            Game1.smallFont,
            new Vector2(leftPanel.X + 18, leftPanel.Y + 18),
            new Color(38, 98, 56));

        Utility.drawTextWithShadow(
            b,
            $"日息 0.12%（前{BankEngine.GetDemandInterestCap(data) / 10000}万计息） | 累计获息：{data.TotalInterestEarned:N0}g",
            Game1.smallFont,
            new Vector2(leftPanel.X + 18, leftPanel.Y + 48),
            Color.DimGray);

        DrawPillButton(b, _depositDemandBtn, "存入活期");
        DrawPillButton(b, _withdrawDemandBtn, "取出金额");
        DrawPillButton(b, _withdrawAllDemandBtn, "全部取出");

        Utility.drawTextWithShadow(
            b,
            $"【办理定期存单】({data.TermDeposits.Count}/{BankEngine.MaxActiveTermDeposits} 笔 · 到期涨信用)",
            Game1.smallFont,
            new Vector2(leftPanel.X + 18, y0 + 280),
            Game1.textColor);

        for (int i = 0; i < 3; i++)
        {
            var p = BankEngine.TermPlans[i];
            DrawPillButton(b, _termPlanBtns[i], $"{p.Days}天 +{p.TotalBonusRate * 100f:0.0}%");
        }

        int cdY = y0 + 378;
        int today = BankEngine.GetEffectiveToday(data);
        if (data.TermDeposits.Count == 0)
        {
            Utility.drawTextWithShadow(b, "暂无持有中的定期存单。", Game1.smallFont, new Vector2(leftPanel.X + 20, cdY + 12), Color.Gray);
        }
        else
        {
            foreach (var cd in data.TermDeposits)
            {
                int remDays = Math.Max(0, cd.MaturityTotalDays - today);
                int expInt = (int)Math.Round(cd.Principal * cd.TotalBonusRate);
                Rectangle row = new(leftPanel.X + 16, cdY, leftPanel.Width - 32, 44);
                b.Draw(Game1.staminaRect, row, new Color(248, 238, 216));
                DrawBorder(b, row, 1, new Color(188, 150, 110));

                string shortPlan = cd.TermDays switch
                {
                    7 => "7天短存",
                    14 => "14天双周",
                    _ => "28天月存"
                };
                string txt = $"{shortPlan} {cd.Principal:N0}g (+{expInt:N0}) {(remDays == 0 ? "到期" : $"剩{remDays}天")}";
                Utility.drawTextWithShadow(b, txt, Game1.smallFont, new Vector2(row.X + 8, row.Y + 9), Game1.textColor);

                Rectangle rBtn = new(row.Right - 82, row.Y + 5, 76, 34);
                DrawPillButton(b, rBtn, remDays == 0 ? "兑付" : "赎回");
                _redeemCdBtns.Add((cd.Id, rBtn));
                cdY += 48;
            }
        }

        // Right Panel: Credit Rating & Commercial Loans
        Rectangle rightPanel = new(x0 + 476, y0 + 136, 432, 444);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), rightPanel.X, rightPanel.Y, rightPanel.Width, rightPanel.Height, Color.White, 1f, false);

        int maxLine = BankEngine.GetMaxCreditLine(data);
        int availLoan = BankEngine.GetAvailableCreditToBorrow(data);
        float rateMult = BankEngine.GetLoanRateMultiplier(data.CreditScore);

        Utility.drawTextWithShadow(
            b,
            $"【授信中心】{BankEngine.GetCreditTierLabel(data.CreditScore)}（{data.CreditScore}分）",
            Game1.smallFont,
            new Vector2(rightPanel.X + 18, rightPanel.Y + 18),
            data.CreditScore >= 600 ? new Color(42, 86, 148) : new Color(186, 42, 38));

        Utility.drawTextWithShadow(
            b,
            $"总额度 {maxLine:N0}g | 可借 {availLoan:N0}g | 利率系数 {rateMult * 100f:0}%",
            Game1.smallFont,
            new Vector2(rightPanel.X + 18, rightPanel.Y + 48),
            Color.DimGray);

        Utility.drawTextWithShadow(
            b,
            "申请贷款（逾期双倍罚息并强扣资产）：",
            Game1.smallFont,
            new Vector2(rightPanel.X + 18, rightPanel.Y + 78),
            Game1.textColor);

        DrawPillButton(b, _loan7DayBtn, $"7天周转贷 ({0.75f * rateMult:0.00}%/日)");
        DrawPillButton(b, _loan28DayBtn, $"28天分期贷 ({0.40f * rateMult:0.00}%/日)");

        int lnY = y0 + 302;
        if (data.ActiveLoans.Count == 0)
        {
            Utility.drawTextWithShadow(b, "当前名下无未结清贷款，信用记录良好。", Game1.smallFont, new Vector2(rightPanel.X + 20, lnY + 8), new Color(46, 128, 64));
            lnY += 44;
        }
        else
        {
            foreach (var ln in data.ActiveLoans)
            {
                Rectangle card = new(rightPanel.X + 16, lnY, rightPanel.Width - 32, 74);
                b.Draw(Game1.staminaRect, card, ln.OverdueDays > 0 ? new Color(255, 224, 222) : new Color(246, 236, 214));
                DrawBorder(b, card, 1, ln.OverdueDays > 0 ? Color.Crimson : new Color(184, 146, 106));

                int totalOwed = ln.RemainingPrincipal + ln.AccruedInterest;
                int dueIn = ln.NextDueTotalDays - today;
                string dueTag = ln.OverdueDays > 0
                    ? $"逾期{ln.OverdueDays}天·双倍罚息!"
                    : $"下次扣款:{Math.Max(0, dueIn)}天后";

                string shortLoan = ln.IsInstallmentLoan ? "28天分期贷" : "7天周转贷";
                Utility.drawTextWithShadow(
                    b,
                    $"{shortLoan} 欠 {totalOwed:N0}g (息{ln.AccruedInterest:N0}g)",
                    Game1.smallFont,
                    new Vector2(card.X + 8, card.Y + 6),
                    ln.OverdueDays > 0 ? Color.DarkRed : Game1.textColor);

                Utility.drawTextWithShadow(
                    b,
                    dueTag,
                    Game1.smallFont,
                    new Vector2(card.X + 8, card.Y + 38),
                    ln.OverdueDays > 0 ? Color.Crimson : Color.DimGray);

                Rectangle payPartBtn = new(card.Right - 156, card.Y + 34, 72, 34);
                Rectangle payAllBtn = new(card.Right - 78, card.Y + 34, 72, 34);
                DrawPillButton(b, payPartBtn, "还款");
                DrawPillButton(b, payAllBtn, "结清");
                _repayLoanBtns.Add((ln.Id, false, payPartBtn));
                _repayLoanBtns.Add((ln.Id, true, payAllBtn));

                lnY += 80;
            }
        }

        // Recent Bank Activity Logs at bottom of right panel
        int logStartY = Math.Max(lnY + 4, y0 + 472);
        if (logStartY < rightPanel.Bottom - 36)
        {
            Utility.drawTextWithShadow(b, "最近账务流水：", Game1.smallFont, new Vector2(rightPanel.X + 18, logStartY), new Color(108, 68, 42));
            int ly = logStartY + 26;
            foreach (string log in data.RecentBankLogs.Take(3))
            {
                if (ly > rightPanel.Bottom - 26) break;
                string clipped = log.Length > 23 ? log[..23] + "..." : log;
                Utility.drawTextWithShadow(b, clipped, Game1.smallFont, new Vector2(rightPanel.X + 18, ly), Color.DimGray);
                ly += 24;
            }
        }

        // Bottom Status Toast Feedback
        DrawStatusMessage(b, x0, y0);
    }

    private void HandleCaravanTabClick(EconomySaveData data, int x, int y)
    {
        CaravanEngine.EnsureWeeklyOrders(data, BankEngine.GetEffectiveToday(data));

        for (int i = 0; i < Math.Min(3, data.CaravanOrders.Count); i++)
        {
            if (_orderFulfillBtns[i].Contains(x, y))
            {
                bool ok = CaravanEngine.TryFulfillOrder(data, data.CaravanOrders[i].Id, out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "coin" : "cancel");
                return;
            }
        }

        if (_futuresSectorBtn.Contains(x, y))
        {
            int nextIdx = ((int)_futuresSector + 1) % MarketEngine.AllSectors.Length;
            _futuresSector = MarketEngine.AllSectors[nextIdx];
            Game1.playSound("smallSelect");
            return;
        }

        for (int i = 0; i < 3; i++)
        {
            if (_futuresMarginBtns[i].Contains(x, y))
            {
                _selectedFuturesMarginIdx = i;
                Game1.playSound("smallSelect");
                return;
            }
        }

        int chosenMargin = CaravanEngine.FuturesMarginPresets[Math.Clamp(_selectedFuturesMarginIdx, 0, 2)];
        if (_futuresLongBtn.Contains(x, y))
        {
            bool ok = CaravanEngine.TryOpenFutures(data, _futuresSector, isLong: true, chosenMargin, out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "purchaseClick" : "cancel");
            return;
        }
        if (_futuresShortBtn.Contains(x, y))
        {
            bool ok = CaravanEngine.TryOpenFutures(data, _futuresSector, isLong: false, chosenMargin, out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "purchaseClick" : "cancel");
            return;
        }

        foreach (var (id, rect) in _closeFuturesBtns.ToList())
        {
            if (rect.Contains(x, y))
            {
                bool ok = CaravanEngine.TryCloseFuturesEarly(data, id, out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "coin" : "cancel");
                return;
            }
        }

        for (int i = 0; i < 3; i++)
        {
            if (_ventureTierBtns[i].Contains(x, y))
            {
                bool ok = CaravanEngine.TryDispatchVenture(data, i, out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "purchaseClick" : "cancel");
                return;
            }
        }
    }

    // ========================================================================
    // TAB 3: CARAVAN WHOLESALE ORDERS, 20% MARGIN FUTURES & OCEAN VENTURES
    // ========================================================================
    private void DrawCaravanTab(SpriteBatch b, EconomySaveData data)
    {
        int x0 = xPositionOnScreen;
        int y0 = yPositionOnScreen;
        int today = BankEngine.GetEffectiveToday(data);
        CaravanEngine.EnsureWeeklyOrders(data, today);
        _closeFuturesBtns.Clear();

        // Left Panel: Weekly Wholesale Caravan Orders
        Rectangle leftPanel = new(x0 + 32, y0 + 72, 434, 510);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), leftPanel.X, leftPanel.Y, leftPanel.Width, leftPanel.Height, Color.White, 1f, false);

        Utility.drawTextWithShadow(
            b,
            $"【商队周度批发订单】 (商会声望: {data.MercantilePrestige})",
            Game1.smallFont,
            new Vector2(leftPanel.X + 18, leftPanel.Y + 16),
            new Color(122, 54, 24));

        Utility.drawTextWithShadow(
            b,
            "1.55x~2.0x高价锁单 | 无倾销降价 | 优先扣大箱子",
            Game1.smallFont,
            new Vector2(leftPanel.X + 18, leftPanel.Y + 46),
            Color.DimGray);

        for (int i = 0; i < Math.Min(3, data.CaravanOrders.Count); i++)
        {
            var ord = data.CaravanOrders[i];
            Rectangle card = new(leftPanel.X + 16, y0 + 152 + i * 136, leftPanel.Width - 32, 126);
            b.Draw(Game1.staminaRect, card, ord.Completed ? new Color(230, 242, 224) : new Color(248, 238, 218));
            DrawBorder(b, card, 1, ord.Completed ? new Color(72, 146, 84) : new Color(184, 144, 102));

            if (!_orderItemIcons.TryGetValue(ord.QualifiedItemId, out Item? iconItem))
            {
                iconItem = ItemRegistry.Create(ord.QualifiedItemId);
                _orderItemIcons[ord.QualifiedItemId] = iconItem;
            }
            iconItem.drawInMenu(b, new Vector2(card.X + 2, card.Y + 4), 0.65f, 1f, 0.86f, StackDrawType.Hide, Color.White, false);

            int remDays = Math.Max(0, ord.DeadlineTotalDays - today);
            Utility.drawTextWithShadow(
                b,
                $"{ord.ItemDisplayName} x{ord.RequiredCount}（剩{remDays}天）",
                Game1.smallFont,
                new Vector2(card.X + 60, card.Y + 10),
                ord.Completed ? new Color(36, 122, 56) : Game1.textColor);

            DrawScaledSmallText(
                b,
                $"采购：{ord.ClientName} | 声望 +{ord.PrestigeReward}",
                new Vector2(card.X + 60, card.Y + 44),
                Color.DimGray,
                0.86f);

            int avail = SuperChestBridge.CountItemAvailable(ord.QualifiedItemId);
            DrawScaledSmallText(
                b,
                $"锁价 {ord.LockedUnitPrice:N0}g | 进度 {ord.DeliveredCount}/{ord.RequiredCount}",
                new Vector2(card.X + 12, card.Y + 76),
                new Color(142, 46, 32),
                0.85f);

            DrawScaledSmallText(
                b,
                $"可用库存：{avail} 个",
                new Vector2(card.X + 12, card.Y + 100),
                avail > 0 ? new Color(34, 122, 56) : Color.Gray,
                0.82f);

            DrawPillButton(b, _orderFulfillBtns[i], ord.Completed ? "已完单" : "一键交割");
        }

        // Right Top Panel: 20% Margin Sector Futures (5x Leverage)
        Rectangle futPanel = new(x0 + 476, y0 + 72, 432, 262);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), futPanel.X, futPanel.Y, futPanel.Width, futPanel.Height, Color.White, 1f, false);

        Utility.drawTextWithShadow(
            b,
            "【板块远期期货】20%保证金 · 5倍杠杆",
            Game1.smallFont,
            new Vector2(futPanel.X + 16, futPanel.Y + 14),
            new Color(42, 78, 146));

        Utility.drawTextWithShadow(b, "标的:", Game1.smallFont, new Vector2(futPanel.X + 16, futPanel.Y + 48), Game1.textColor);
        float fMult = data.SectorMultipliers.GetValueOrDefault(_futuresSector, 1.0f);
        DrawPillButton(b, _futuresSectorBtn, $"{MarketEngine.GetSectorName(_futuresSector)} ({fMult * 100f:0}%) [点此切换]");

        for (int i = 0; i < 3; i++)
        {
            int m = CaravanEngine.FuturesMarginPresets[i];
            bool activeM = _selectedFuturesMarginIdx == i;
            DrawPillButton(b, _futuresMarginBtns[i], $"{m / 10000}万", highlighted: activeM);
        }
        DrawPillButton(b, _futuresLongBtn, "做多看涨");
        DrawPillButton(b, _futuresShortBtn, "做空看跌");

        int fCardY = futPanel.Y + 134;
        if (data.ActiveFutures.Count == 0)
        {
            Utility.drawTextWithShadow(
                b,
                "暂无持仓期货（5天到期结算，亏损85%爆仓）。",
                Game1.smallFont,
                new Vector2(futPanel.X + 16, fCardY + 16),
                Color.Gray);
        }
        else
        {
            foreach (var c in data.ActiveFutures)
            {
                Rectangle fCard = new(futPanel.X + 16, fCardY, futPanel.Width - 32, 54);
                int pnl = CaravanEngine.ComputeFuturesPnL(data, c);
                b.Draw(Game1.staminaRect, fCard, new Color(246, 236, 214));
                DrawBorder(b, fCard, 1, new Color(184, 146, 106));

                Color pnlCol = pnl == 0 ? Game1.textColor : GetTrendColor(pnl > 0 ? 1.25f : 0.75f);
                string dirLabel = c.IsLong ? "做多" : "做空";
                DrawScaledSmallText(
                    b,
                    $"{MarketEngine.GetSectorName(c.Sector)}·{dirLabel} 保{c.MarginLocked / 10000}万 盈亏 {(pnl >= 0 ? "+" : "")}{pnl:N0}g",
                    new Vector2(fCard.X + 8, fCard.Y + 5),
                    pnlCol,
                    0.85f);

                float curM = data.SectorMultipliers.GetValueOrDefault(c.Sector, 1.0f);
                int rem = Math.Max(0, c.SettleTotalDays - today);
                DrawScaledSmallText(
                    b,
                    $"建仓 {c.EntryMultiplier * 100f:0}% -> 现价 {curM * 100f:0}% | 剩{rem}天",
                    new Vector2(fCard.X + 8, fCard.Y + 29),
                    Color.DimGray,
                    0.80f);

                Rectangle closeBtn = new(fCard.Right - 76, fCard.Y + 10, 68, 34);
                DrawPillButton(b, closeBtn, "平仓");
                _closeFuturesBtns.Add((c.Id, closeBtn));
                fCardY += 60;
            }
        }

        // Right Bottom Panel: 3-Day Ocean Caravan Cash Ventures
        Rectangle venPanel = new(x0 + 476, y0 + 344, 432, 238);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), venPanel.X, venPanel.Y, venPanel.Width, venPanel.Height, Color.White, 1f, false);

        string netSign = data.TotalVentureNetProfit > 0 ? "+" : "";
        Utility.drawTextWithShadow(
            b,
            $"【远洋风投】战绩: {netSign}{data.TotalVentureNetProfit:N0}g",
            Game1.smallFont,
            new Vector2(venPanel.X + 16, venPanel.Y + 14),
            data.TotalVentureNetProfit >= 0 ? new Color(138, 64, 24) : new Color(188, 42, 42));

        string[] tierLabels = { "近海 10万", "宝石海 45万", "帝国 120万" };
        for (int i = 0; i < 3; i++)
        {
            DrawPillButton(b, _ventureTierBtns[i], tierLabels[i]);
        }

        int vY = venPanel.Y + 100;
        if (data.ActiveVentures.Count == 0)
        {
            DrawScaledSmallText(
                b,
                "暂无在途商船（3天开奖：获珍宝或海难亏损）",
                new Vector2(venPanel.X + 16, vY + 6),
                Color.Gray,
                0.88f);
            vY += 34;
        }
        else
        {
            foreach (var v in data.ActiveVentures)
            {
                int rem = Math.Max(0, v.ReturnTotalDays - today);
                DrawScaledSmallText(
                    b,
                    $"航行中：{v.TierName} ({v.InvestedGold / 10000}万g) · 剩{rem}天返港",
                    new Vector2(venPanel.X + 16, vY),
                    new Color(44, 88, 146),
                    0.86f);
                vY += 26;
            }
        }

        int logY = Math.Max(vY + 4, venPanel.Y + 158);
        if (data.RecentCaravanLogs.Count > 0 && logY < venPanel.Bottom - 26)
        {
            DrawScaledSmallText(b, "最近商队战报：", new Vector2(venPanel.X + 16, logY), new Color(108, 68, 42), 0.82f);
            logY += 22;
            foreach (string log in data.RecentCaravanLogs.Take(2))
            {
                if (logY > venPanel.Bottom - 20) break;
                string clipped = log.Length > 28 ? log[..28] + "..." : log;
                DrawScaledSmallText(b, clipped, new Vector2(venPanel.X + 16, logY), Color.DimGray, 0.80f);
                logY += 20;
            }
        }

        DrawStatusMessage(b, x0, y0);
    }

    private void HandleEstateTabClick(EconomySaveData data, int x, int y)
    {
        EstateEngine.EnsureEstatesInitialized(data);

        for (int i = 0; i < Math.Min(3, EstateMapBuilder.AllEstates.Length); i++)
        {
            var def = EstateMapBuilder.AllEstates[i];
            var rec = data.Estates[def.LocationName];

            if (rec.Status == EstateOwnershipStatus.Unowned)
            {
                if (_estateTopLeftBtns[i].Contains(x, y))
                {
                    bool ok = EstateEngine.TryLeaseEstate(data, def.LocationName, out string msg);
                    SetStatus(msg, !ok);
                    Game1.playSound(ok ? "coin" : "cancel");
                    return;
                }
                if (_estateTopRightBtns[i].Contains(x, y))
                {
                    bool ok = EstateEngine.TryBuyEstateWithMortgage(data, def.LocationName, out string msg);
                    SetStatus(msg, !ok);
                    Game1.playSound(ok ? "purchaseClick" : "cancel");
                    return;
                }
                if (_estateBotFullBtns[i].Contains(x, y))
                {
                    bool ok = EstateEngine.TryBuyoutEstateFull(data, def.LocationName, out string msg);
                    SetStatus(msg, !ok);
                    Game1.playSound(ok ? "achievement" : "cancel");
                    return;
                }
            }
            else
            {
                // Held Estate (Leased or Owned): Left strip handles Seed, Artisan & Buyout; Right 2x2 grid handles Warp, Butler Hire/Fire & Terminate
                if (_estateSeedBtns[i].Contains(x, y))
                {
                    bool ok = EstateButlerEngine.CycleButlerSeedPreference(data, def.LocationName, out string msg);
                    SetStatus(msg, !ok);
                    Game1.playSound(ok ? "smallSelect" : "cancel");
                    return;
                }
                if (_estateMidBtns[i].Contains(x, y))
                {
                    bool ok = EstateButlerEngine.ToggleButlerArtisan(data, def.LocationName, out string msg);
                    SetStatus(msg, !ok);
                    Game1.playSound(ok ? "smallSelect" : "cancel");
                    return;
                }
                if (rec.Status == EstateOwnershipStatus.Leased && _estateBuyBtns[i].Contains(x, y))
                {
                    bool ok = EstateEngine.TryBuyoutEstateFull(data, def.LocationName, out string msg);
                    SetStatus(msg, !ok);
                    Game1.playSound(ok ? "achievement" : "cancel");
                    return;
                }
                if (_estateTopLeftBtns[i].Contains(x, y))
                {
                    Game1.playSound("wand");
                    exitThisMenuNoSound();
                    Game1.warpFarmer(def.LocationName, def.ArrivalX, def.ArrivalY, 0);
                    return;
                }
                if (_estateTopRightBtns[i].Contains(x, y))
                {
                    int targetTier = rec.ButlerTier == 0 ? 1 : (rec.ButlerTier == 1 ? 2 : 0);
                    bool ok = EstateButlerEngine.TrySetButlerTier(data, def.LocationName, targetTier, out string msg);
                    SetStatus(msg, !ok);
                    Game1.playSound(ok ? (targetTier > 0 ? "purchaseClick" : "trashcan") : "cancel");
                    return;
                }
                if (_estateBotLeftBtns[i].Contains(x, y))
                {
                    if (rec.ButlerTier == 0)
                    {
                        bool ok = EstateButlerEngine.TrySetButlerTier(data, def.LocationName, 2, out string msg);
                        SetStatus(msg, !ok);
                        Game1.playSound(ok ? "purchaseClick" : "cancel");
                    }
                    else if (rec.ButlerTier == 1)
                    {
                        bool ok = EstateButlerEngine.TrySetButlerTier(data, def.LocationName, 0, out string msg);
                        SetStatus(msg, !ok);
                        Game1.playSound(ok ? "trashcan" : "cancel");
                    }
                    else if (rec.Status == EstateOwnershipStatus.Leased)
                    {
                        bool ok = EstateEngine.TryBuyEstateWithMortgage(data, def.LocationName, out string msg);
                        SetStatus(msg, !ok);
                        Game1.playSound(ok ? "purchaseClick" : "cancel");
                    }
                    else
                    {
                        SetStatus($"【{EstateButlerEngine.GetButlerDisplayName(def.LocationName, 2)}】全天候托管中（累计代收 {rec.TotalHarvestedByButler} 份，工坊 {rec.TotalArtisanProcessedByButler} 次）。", false);
                        Game1.playSound("smallSelect");
                    }
                    return;
                }
                if (_estateBotRightBtns[i].Contains(x, y) && rec.Status == EstateOwnershipStatus.Leased)
                {
                    bool ok = EstateEngine.TryTerminateLease(data, def.LocationName, out string msg);
                    SetStatus(msg, !ok);
                    Game1.playSound(ok ? "trashcan" : "cancel");
                    return;
                }
            }
        }
    }

    // ========================================================================
    // TAB 4: ESTATE LEASING, BUYOUT & BANK MORTGAGE CENTER
    // ========================================================================
    private void DrawEstateTab(SpriteBatch b, EconomySaveData data)
    {
        int x0 = xPositionOnScreen;
        int y0 = yPositionOnScreen;
        int today = BankEngine.GetEffectiveToday(data);
        EstateEngine.EnsureEstatesInitialized(data);

        DrawScaledSmallText(
            b,
            "【商业地产与驻场管家中心】租赁/按揭买断庄园，可指派实体管家自动取种补种、采收及装卸酒桶",
            new Vector2(x0 + 36, y0 + 76),
            new Color(102, 58, 28),
            0.88f);

        for (int i = 0; i < Math.Min(3, EstateMapBuilder.AllEstates.Length); i++)
        {
            var def = EstateMapBuilder.AllEstates[i];
            var rec = data.Estates[def.LocationName];

            Rectangle card = new(x0 + 32, y0 + 110 + i * 154, 876, 144);
            Color cardTint = rec.Status switch
            {
                EstateOwnershipStatus.Owned => new Color(234, 246, 228),
                EstateOwnershipStatus.Leased => new Color(255, 248, 224),
                _ => Color.White
            };
            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), card.X, card.Y, card.Width, card.Height, cardTint, 1f, false);

            string badgeText = rec.Status switch
            {
                EstateOwnershipStatus.Owned => string.IsNullOrEmpty(rec.MortgageLoanId) ? "[永久产权]" : "[永久产权·按揭还款中]",
                EstateOwnershipStatus.Leased => rec.RentOverdueDays > 0
                    ? $"[欠租第{rec.RentOverdueDays}/3天·速存租金!]"
                    : $"[周租中 · 剩{Math.Max(0, rec.NextRentDueTotalDays - today)}天扣租]",
                _ => "[待租/待售]"
            };
            Color badgeColor = rec.Status switch
            {
                EstateOwnershipStatus.Owned => new Color(34, 128, 56),
                EstateOwnershipStatus.Leased => rec.RentOverdueDays > 0 ? Color.Crimson : new Color(172, 92, 22),
                _ => Color.DimGray
            };

            Utility.drawTextWithShadow(b, def.DisplayName, Game1.smallFont, new Vector2(card.X + 20, card.Y + 14), Game1.textColor);
            Vector2 nameSize = Game1.smallFont.MeasureString(def.DisplayName);
            Utility.drawTextWithShadow(b, badgeText, Game1.smallFont, new Vector2(card.X + 34 + nameSize.X, card.Y + 14), badgeColor);

            if (rec.Status == EstateOwnershipStatus.Unowned)
            {
                DrawScaledSmallText(b, def.Summary, new Vector2(card.X + 20, card.Y + 48), Color.DimGray, 0.90f);
                int downPay = (int)Math.Round(def.BuyoutPrice * 0.30);
                DrawScaledSmallText(
                    b,
                    $"周租: {def.WeeklyRent:N0}g/周   |   全款: {def.BuyoutPrice:N0}g   |   30%首付按揭: {downPay:N0}g",
                    new Vector2(card.X + 20, card.Y + 84),
                    new Color(118, 58, 28),
                    0.88f);

                DrawPillButton(b, _estateTopLeftBtns[i], "签约周租");
                DrawPillButton(b, _estateTopRightBtns[i], "30%按揭买地");
                DrawPillButton(b, _estateBotFullBtns[i], $"全款买断 ({def.BuyoutPrice / 10000}万g)");
            }
            else
            {
                string butlerInfo = rec.ButlerTier == 0
                    ? "驻场管家: 未雇佣（雇佣后将在此地皮实体巡逻农作）"
                    : rec.ButlerUnpaidDays > 0
                        ? $"驻场管家: {EstateButlerEngine.GetButlerDisplayName(def.LocationName, rec.ButlerTier)} [欠薪停工{rec.ButlerUnpaidDays}/3天!]"
                        : $"驻场管家: {EstateButlerEngine.GetButlerDisplayName(def.LocationName, rec.ButlerTier)} ({EstateButlerEngine.GetTierTitle(rec.ButlerTier)}) · 累计代收 {rec.TotalHarvestedByButler} | 工坊 {rec.TotalArtisanProcessedByButler}";
                DrawScaledSmallText(
                    b,
                    butlerInfo,
                    new Vector2(card.X + 20, card.Y + 46),
                    rec.ButlerUnpaidDays > 0 ? Color.Crimson : (rec.ButlerTier > 0 ? new Color(36, 98, 54) : Color.DimGray),
                    0.85f);

                DrawPillButton(b, _estateSeedBtns[i], $"补种:{EstateButlerEngine.GetSeedModeLabel(rec.AutoSeedItemId)}");
                DrawPillButton(b, _estateMidBtns[i], $"工坊:{(rec.AutoManageArtisan ? "开启" : "关闭")}", highlighted: rec.ButlerTier >= 2 && rec.AutoManageArtisan);
                if (rec.Status == EstateOwnershipStatus.Leased)
                {
                    DrawPillButton(b, _estateBuyBtns[i], "全款买断");
                }
                else
                {
                    DrawPillButton(b, _estateBuyBtns[i], "大箱子自动联动");
                }

                DrawPillButton(b, _estateTopLeftBtns[i], "前往庄园", highlighted: true);
                if (rec.ButlerTier == 0)
                {
                    DrawPillButton(b, _estateTopRightBtns[i], "雇农夫(2万/周)");
                    DrawPillButton(b, _estateBotLeftBtns[i], "雇总管(5.5万/周)");
                }
                else if (rec.ButlerTier == 1)
                {
                    DrawPillButton(b, _estateTopRightBtns[i], "升总管(+3.5万)");
                    DrawPillButton(b, _estateBotLeftBtns[i], "解雇管家");
                }
                else
                {
                    DrawPillButton(b, _estateTopRightBtns[i], "解雇管家");
                    DrawPillButton(b, _estateBotLeftBtns[i], rec.Status == EstateOwnershipStatus.Leased ? "30%按揭" : "总管托管中");
                }

                if (rec.Status == EstateOwnershipStatus.Leased)
                    DrawPillButton(b, _estateBotRightBtns[i], "退租清场");
                else
                    DrawPillButton(b, _estateBotRightBtns[i], string.IsNullOrEmpty(rec.MortgageLoanId) ? "永久产权" : "按揭还款中");
            }
        }

        DrawStatusMessage(b, x0, y0);
    }

    // ========================================================================
    // TAB 5: PELICAN STOCK EXCHANGE
    // ========================================================================
    private void HandleStockTabClick(EconomySaveData data, int x, int y)
    {
        EndgameEngine.EnsureInitialized(data);

        for (int i = 0; i < 5; i++)
        {
            if (_stockRowRects[i].Contains(x, y))
            {
                _selectedStockIdx = i;
                Game1.playSound("smallSelect");
                return;
            }
        }

        string ticker = EndgameEngine.AllStocks[Math.Clamp(_selectedStockIdx, 0, 4)].Ticker;
        int[] buyQtys = { 10, 50, 200 };
        for (int i = 0; i < 3; i++)
        {
            if (_stockBuyBtns[i].Contains(x, y))
            {
                bool ok = EndgameEngine.TryBuyStock(data, ticker, buyQtys[i], out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "coin" : "cancel");
                return;
            }
        }

        int owned = data.StockSharesOwned.GetValueOrDefault(ticker, 0);
        int[] sellQtys = { 10, 50, Math.Max(1, owned) };
        for (int i = 0; i < 3; i++)
        {
            if (_stockSellBtns[i].Contains(x, y))
            {
                bool ok = EndgameEngine.TrySellStock(data, ticker, sellQtys[i], out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "coin" : "cancel");
                return;
            }
        }
    }

    private void DrawStockTab(SpriteBatch b, EconomySaveData data)
    {
        int x0 = xPositionOnScreen;
        int y0 = yPositionOnScreen;
        EndgameEngine.EnsureInitialized(data);

        DrawScaledSmallText(
            b,
            "【鹈鹕镇五强证券交易所】股价与所属商品板块景气联动；每周发息，重仓(>=100股)有黑天鹅风险",
            new Vector2(x0 + 36, y0 + 72),
            new Color(102, 58, 28),
            0.86f);

        for (int i = 0; i < EndgameEngine.AllStocks.Length; i++)
        {
            var s = EndgameEngine.AllStocks[i];
            Rectangle r = _stockRowRects[i];
            bool selected = i == _selectedStockIdx;
            Color tint = selected ? new Color(255, 240, 200) : Color.White;
            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), r.X, r.Y, r.Width, r.Height, tint, 1f, false);
            if (selected)
                DrawBorder(b, r, 3, new Color(188, 92, 32));

            _stockIcons[i].drawInMenu(b, new Vector2(r.X + 10, r.Y + 12), 0.68f, 1f, 0.9f, StackDrawType.Hide, Color.White, false);
            Utility.drawTextWithShadow(b, $"{s.Name} ({s.Ticker})", Game1.smallFont, new Vector2(r.X + 64, r.Y + 12), Game1.textColor);

            float price = data.StockPrices.GetValueOrDefault(s.Ticker, s.BasePrice);
            float ratio = price / s.BasePrice;
            DrawScaledSmallText(
                b,
                $"现价 {price:N0}g ({ratio * 100f:0}% · 关联:{MarketEngine.GetSectorName(s.LinkedSector)})",
                new Vector2(r.X + 64, r.Y + 46),
                GetTrendColor(ratio),
                0.80f);

            int owned = data.StockSharesOwned.GetValueOrDefault(s.Ticker, 0);
            if (owned > 0)
            {
                DrawScaledSmallText(b, $"{owned}股", new Vector2(r.Right - 84, r.Y + 14), new Color(36, 118, 52), 0.88f);
            }
        }

        // Right stock detail panel
        Rectangle right = new(x0 + 474, y0 + 114, 434, 442);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), right.X, right.Y, right.Width, right.Height, Color.White, 1f, false);

        var sel = EndgameEngine.AllStocks[Math.Clamp(_selectedStockIdx, 0, 4)];
        float selPrice = data.StockPrices.GetValueOrDefault(sel.Ticker, sel.BasePrice);
        int selShares = data.StockSharesOwned.GetValueOrDefault(sel.Ticker, 0);
        float avgCost = data.StockAvgCost.GetValueOrDefault(sel.Ticker, 0f);
        long pnl = selShares > 0 ? (long)Math.Round((selPrice - avgCost) * selShares) : 0L;

        Utility.drawTextWithShadow(b, $"{sel.Name} ({sel.Ticker})  现价 {selPrice:N0}g", Game1.smallFont, new Vector2(right.X + 18, right.Y + 14), Game1.textColor);
        string holdLine = selShares > 0
            ? $"持仓: {selShares}股 | 成本 {avgCost:N0}g | 浮盈: {(pnl >= 0 ? "+" : "")}{pnl:N0}g | 周息 {sel.WeeklyDivRate * 100f:0.0}%"
            : $"当前空仓 | 基准价 {sel.BasePrice:N0}g | 周度现金分红率 {sel.WeeklyDivRate * 100f:0.0}%";
        DrawScaledSmallText(b, holdLine, new Vector2(right.X + 18, right.Y + 46), pnl >= 0 ? new Color(38, 112, 54) : Color.Crimson, 0.80f);

        // 7-Day Stock Price Chart
        Rectangle chart = new(right.X + 16, right.Y + 78, 402, 112);
        b.Draw(Game1.staminaRect, chart, new Color(242, 224, 192));
        DrawBorder(b, chart, 2, new Color(162, 114, 72));

        var hist = data.StockHistory.GetValueOrDefault(sel.Ticker, new List<float> { selPrice });
        if (hist.Count > 1)
        {
            float minV = Math.Min(hist.Min(), sel.BasePrice * 0.45f);
            float maxV = Math.Max(hist.Max(), sel.BasePrice * 1.45f);
            float span = Math.Max(100f, maxV - minV);
            Color lineCol = selPrice >= sel.BasePrice
                ? (ModEntry.Config.RedUpGreenDown ? new Color(196, 38, 42) : new Color(34, 132, 56))
                : (ModEntry.Config.RedUpGreenDown ? new Color(34, 132, 56) : new Color(196, 38, 42));

            Vector2? prev = null;
            for (int k = 0; k < hist.Count; k++)
            {
                float px = chart.X + 20 + k * ((chart.Width - 40f) / Math.Max(1, hist.Count - 1));
                float py = chart.Bottom - 16 - ((hist[k] - minV) / span) * (chart.Height - 32f);
                Vector2 pt = new(px, py);
                if (prev.HasValue)
                    DrawPixelLine(b, prev.Value, pt, lineCol, 3);
                b.Draw(Game1.staminaRect, new Rectangle((int)px - 4, (int)py - 4, 8, 8), lineCol);
                prev = pt;
            }
            DrawScaledSmallText(b, $"7日区间 {hist.Min():N0}g - {hist.Max():N0}g", new Vector2(chart.X + 10, chart.Y + 6), Color.DimGray, 0.75f);
        }

        string[] buyLabels = { "买 10 股", "买 50 股", "买 200 股" };
        string[] sellLabels = { "卖 10 股", "卖 50 股", "清仓卖出" };
        for (int i = 0; i < 3; i++)
        {
            DrawPillButton(b, _stockBuyBtns[i], buyLabels[i], highlighted: i == 1);
            DrawPillButton(b, _stockSellBtns[i], sellLabels[i]);
        }

        DrawScaledSmallText(
            b,
            $"累计获股息: +{data.TotalDividendsEarned:N0}g   |   黑天鹅损失: -{data.TotalBlackSwanLosses:N0}g",
            new Vector2(right.X + 18, right.Y + 314),
            new Color(108, 62, 34),
            0.80f);

        int ly = right.Y + 344;
        foreach (string log in data.RecentStockLogs.Take(3))
        {
            string clipped = log.Length > 34 ? log[..34] + "..." : log;
            DrawScaledSmallText(b, clipped, new Vector2(right.X + 18, ly), Color.DimGray, 0.78f);
            ly += 24;
        }

        DrawStatusMessage(b, x0, y0);
    }

    // ========================================================================
    // TAB 6: FRIDAY ROYAL BLACK MARKET, PRIVILEGES & TOWN PHILANTHROPY
    // ========================================================================
    private void HandleBlackMarketTabClick(EconomySaveData data, int x, int y)
    {
        EndgameEngine.EnsureInitialized(data);

        if (!EndgameEngine.IsAuctionOpenToday(data))
        {
            if (_auctionVipBtn.Contains(x, y))
            {
                bool ok = EndgameEngine.TryActivateVipSalonAuction(data, out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "purchaseClick" : "cancel");
                return;
            }
        }
        else
        {
            for (int i = 0; i < Math.Min(2, data.CurrentAuctionLots.Count); i++)
            {
                if (_auctionBidBtns[i].Contains(x, y))
                {
                    bool ok = EndgameEngine.TryBidOnAuctionLot(data, i, 50_000, buyoutNow: false, out string msg);
                    SetStatus(msg, !ok && !msg.Contains("加价", StringComparison.Ordinal));
                    Game1.playSound(ok ? "achievement" : "smallSelect");
                    return;
                }
                if (_auctionBuyoutBtns[i].Contains(x, y))
                {
                    bool ok = EndgameEngine.TryBidOnAuctionLot(data, i, 50_000, buyoutNow: true, out string msg);
                    SetStatus(msg, !ok);
                    Game1.playSound(ok ? "achievement" : "cancel");
                    return;
                }
            }
        }

        if (_weatherBtns[0].Contains(x, y))
        {
            bool ok = EndgameEngine.TryOrderTomorrowWeather(data, Game1.weather_sunny, 80_000, "万里晴空", out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "yoba" : "cancel");
            return;
        }
        if (_weatherBtns[1].Contains(x, y))
        {
            bool ok = EndgameEngine.TryOrderTomorrowWeather(data, Game1.weather_rain, 120_000, "甘霖大雨", out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "yoba" : "cancel");
            return;
        }
        if (_weatherBtns[2].Contains(x, y))
        {
            bool ok = EndgameEngine.TryOrderTomorrowWeather(data, Game1.weather_lightning, 180_000, "雷暴充电夜", out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "yoba" : "cancel");
            return;
        }
        if (_bodyguardBtn.Contains(x, y))
        {
            bool ok = EndgameEngine.TryHireBodyguard(data, out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "purchaseClick" : "cancel");
            return;
        }

        for (int i = 0; i < EndgameEngine.PhilanthropyProjects.Length; i++)
        {
            if (_philanthropyBtns[i].Contains(x, y))
            {
                bool ok = EndgameEngine.TryFundPhilanthropy(data, EndgameEngine.PhilanthropyProjects[i].Id, out string msg);
                SetStatus(msg, !ok);
                Game1.playSound(ok ? "achievement" : "cancel");
                return;
            }
        }

        if (_charityGalaBtn.Contains(x, y))
        {
            bool ok = EndgameEngine.TryHostCharityGala(data, out string msg);
            SetStatus(msg, !ok);
            Game1.playSound(ok ? "achievement" : "cancel");
            return;
        }
    }

    private void DrawBlackMarketTab(SpriteBatch b, EconomySaveData data)
    {
        int x0 = xPositionOnScreen;
        int y0 = yPositionOnScreen;
        EndgameEngine.EnsureInitialized(data);

        DrawScaledSmallText(
            b,
            $"【皇家黑市与终局消费池】商会声望: {data.MercantilePrestige:N0}   |   每周五黑市开拍奇珍，天象护卫与百万公益助你挥金如土",
            new Vector2(x0 + 36, y0 + 72),
            new Color(102, 58, 28),
            0.86f);

        // Left: Royal Black Market Auction Hall
        Rectangle auctionPan = new(x0 + 32, y0 + 108, 424, 460);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), auctionPan.X, auctionPan.Y, auctionPan.Width, auctionPan.Height, Color.White, 1f, false);

        bool open = EndgameEngine.IsAuctionOpenToday(data);
        Utility.drawTextWithShadow(
            b,
            open ? "【皇家黑市竞拍大厅】火热竞价中" : "【皇家黑市竞拍大厅】休市中 (周五开放)",
            Game1.smallFont,
            new Vector2(auctionPan.X + 16, auctionPan.Y + 12),
            open ? new Color(162, 42, 42) : Color.DimGray);

        if (!open)
        {
            DrawScaledSmallText(
                b,
                "定期拍会每周五开放，拍品涵盖自动抚摸机、星之果实、\n仙女盒等传说稀世珍宝。支付包场令可立即召集大佬竞拍！",
                new Vector2(auctionPan.X + 18, auctionPan.Y + 140),
                Color.DimGray,
                0.84f);
            DrawPillButton(b, _auctionVipBtn, "支付 50,000g 开启VIP秘密专场", highlighted: true);
        }
        else
        {
            for (int i = 0; i < Math.Min(2, data.CurrentAuctionLots.Count); i++)
            {
                var lot = data.CurrentAuctionLots[i];
                Rectangle card = new(auctionPan.X + 14, auctionPan.Y + 48 + i * 168, 396, 158);
                Color ct = lot.IsWonByPlayer ? new Color(232, 246, 224) : Color.White;
                drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), card.X, card.Y, card.Width, card.Height, ct, 1f, false);

                Item lotItem = EndgameEngine.CreateSafeLotItem(lot.ItemQualifiedId, lot.Quantity);
                lotItem.drawInMenu(b, new Vector2(card.X + 10, card.Y + 12), 0.72f, 1f, 0.9f, StackDrawType.Draw, Color.White, false);

                Utility.drawTextWithShadow(b, $"{lot.DisplayName} x{lot.Quantity}", Game1.smallFont, new Vector2(card.X + 74, card.Y + 14), Game1.textColor);
                DrawScaledSmallText(
                    b,
                    $"当前出价: {lot.CurrentBid:N0}g  |  领拍: {lot.HighestBidderName}",
                    new Vector2(card.X + 74, card.Y + 48),
                    lot.IsWonByPlayer ? new Color(36, 128, 56) : new Color(168, 72, 28),
                    0.82f);
                DrawScaledSmallText(
                    b,
                    lot.IsClosed ? "状态: 已成交入库《超级大箱子》" : $"每次加价 +5万g  |  一口价约 {Math.Round(lot.BasePrice * 2.1 / 10000) * 10000:N0}g",
                    new Vector2(card.X + 14, card.Y + 76),
                    lot.IsClosed ? new Color(36, 128, 56) : Color.DimGray,
                    0.78f);

                DrawPillButton(b, _auctionBidBtns[i], lot.IsClosed ? "已拍结" : "加价 +5万g");
                DrawPillButton(b, _auctionBuyoutBtns[i], lot.IsClosed ? "恭喜拍得" : "一口价截胡", highlighted: !lot.IsClosed);
            }
        }

        int logY = auctionPan.Y + 392;
        foreach (string l in data.RecentEndgameLogs.Take(2))
        {
            string clipped = l.Length > 34 ? l[..34] + "..." : l;
            DrawScaledSmallText(b, clipped, new Vector2(auctionPan.X + 16, logY), Color.DimGray, 0.76f);
            logY += 24;
        }

        // Right Top: Weather Altar & Bodyguard Protection
        Rectangle privPan = new(x0 + 470, y0 + 108, 438, 164);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), privPan.X, privPan.Y, privPan.Width, privPan.Height, Color.White, 1f, false);

        string tomorrowLabel = Game1.weatherForTomorrow switch
        {
            var w when w == Game1.weather_rain => "大雨",
            var w when w == Game1.weather_lightning => "雷暴",
            var w when w == Game1.weather_sunny => "晴天",
            _ => "默认"
        };
        DrawScaledSmallText(
            b,
            $"【天象与护卫】铁壁护卫: {data.ActiveBodyguardCharges}/9次  |  明日天象: {tomorrowLabel}",
            new Vector2(privPan.X + 14, privPan.Y + 12),
            new Color(88, 48, 28),
            0.84f);

        DrawPillButton(b, _weatherBtns[0], "祈晴 8万");
        DrawPillButton(b, _weatherBtns[1], "祈雨 12万");
        DrawPillButton(b, _weatherBtns[2], "雷暴 18万");
        DrawPillButton(b, _bodyguardBtn, $"雇铁壁保镖 15万 (+3次下矿免死回满 · 剩{data.ActiveBodyguardCharges}次)", highlighted: data.ActiveBodyguardCharges > 0);

        // Right Bottom: Million-Gold Town Philanthropy & Charity Gala
        Rectangle philPan = new(x0 + 470, y0 + 280, 438, 288);
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), philPan.X, philPan.Y, philPan.Width, philPan.Height, Color.White, 1f, false);

        for (int i = 0; i < EndgameEngine.PhilanthropyProjects.Length; i++)
        {
            var p = EndgameEngine.PhilanthropyProjects[i];
            int py = philPan.Y + 16 + i * 68;
            bool done = data.CompletedPhilanthropyIds.Contains(p.Id);
            DrawScaledSmallText(b, p.Name, new Vector2(philPan.X + 14, py + 4), done ? new Color(36, 128, 56) : Game1.textColor, 0.90f);
            DrawScaledSmallText(b, p.RewardSummary, new Vector2(philPan.X + 14, py + 32), Color.DimGray, 0.76f);
            DrawPillButton(b, _philanthropyBtns[i], done ? "已竣工" : $"{p.Cost / 10000}万捐建", highlighted: done);
        }

        DrawPillButton(b, _charityGalaBtn, "举办皇家慈善晚宴 35万 (全镇好感 + 倾销减半)", highlighted: true);

        DrawStatusMessage(b, x0, y0);
    }

    private void DrawStatusMessage(SpriteBatch b, int x0, int y0)
    {
        if (!string.IsNullOrEmpty(_statusMessage))
        {
            Utility.drawTextWithShadow(
                b,
                _statusMessage,
                Game1.smallFont,
                new Vector2(x0 + 38, y0 + height - 46),
                _statusIsError ? new Color(196, 38, 38) : new Color(36, 128, 56));
        }
    }

    private static void DrawPillButton(SpriteBatch b, Rectangle rect, string text, bool highlighted = false)
    {
        bool hov = rect.Contains(Game1.getOldMouseX(), Game1.getOldMouseY());
        Color tint = highlighted
            ? new Color(255, 224, 152)
            : (hov ? new Color(255, 236, 196) : Color.White);

        drawTextureBox(
            b,
            Game1.menuTexture,
            new Rectangle(0, 256, 60, 60),
            rect.X,
            rect.Y,
            rect.Width,
            rect.Height,
            tint,
            1f,
            drawShadow: false);

        Vector2 sz = Game1.smallFont.MeasureString(text);
        float maxW = Math.Max(16f, rect.Width - 16f);
        float scale = sz.X > maxW ? Math.Max(0.66f, maxW / sz.X) : 1f;
        Vector2 drawSz = sz * scale;
        Vector2 pos = new(rect.Center.X - drawSz.X / 2f, rect.Center.Y - drawSz.Y / 2f + 2f);
        if (scale >= 0.99f)
        {
            Utility.drawTextWithShadow(b, text, Game1.smallFont, pos, Game1.textColor);
        }
        else
        {
            DrawScaledSmallText(b, text, pos, Game1.textColor, scale);
        }
    }

    private static void DrawBorder(SpriteBatch b, Rectangle r, int thickness, Color c)
    {
        b.Draw(Game1.staminaRect, new Rectangle(r.X, r.Y, r.Width, thickness), c);
        b.Draw(Game1.staminaRect, new Rectangle(r.X, r.Bottom - thickness, r.Width, thickness), c);
        b.Draw(Game1.staminaRect, new Rectangle(r.X, r.Y, thickness, r.Height), c);
        b.Draw(Game1.staminaRect, new Rectangle(r.Right - thickness, r.Y, thickness, r.Height), c);
    }

    private static void DrawScaledSmallText(SpriteBatch b, string text, Vector2 pos, Color color, float scale)
    {
        b.DrawString(Game1.smallFont, text, pos + new Vector2(1f, 1f), Color.Black * 0.22f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0.89f);
        b.DrawString(Game1.smallFont, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0.90f);
    }

    private static void DrawPixelLine(SpriteBatch b, Vector2 p1, Vector2 p2, Color color, int thickness)
    {
        Vector2 edge = p2 - p1;
        float angle = (float)Math.Atan2(edge.Y, edge.X);
        b.Draw(
            Game1.staminaRect,
            new Rectangle((int)p1.X, (int)p1.Y, (int)edge.Length(), thickness),
            null,
            color,
            angle,
            new Vector2(0f, 0.5f),
            SpriteEffects.None,
            0.9f);
    }
}
