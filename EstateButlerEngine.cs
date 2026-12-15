using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Characters;
using StardewValley.GameData.Crops;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using xTile.Dimensions;
using Point = Microsoft.Xna.Framework.Point;
using SObject = StardewValley.Object;

namespace PelicanMercantileExchange;

public static class EstateButlerEngine
{
    public const string NpcNamePrefix = "PME_Butler_";
    public const string FarmerSpriteAsset = "Characters/PME_Butler_Farmer";
    public const string StewardSpriteAsset = "Characters/PME_Butler_Steward";

    private sealed class ButlerHarvestCollector : JunimoHarvester
    {
        private readonly EstateRecord _record;

        public ButlerHarvestCollector(EstateRecord record, GameLocation dropLocation, Vector2 dropTile)
        {
            _record = record;
            currentLocation = dropLocation;
            Position = dropTile * 64f;
        }

        public override void tryToAddItemToHut(Item i)
        {
            if (i == null)
                return;

            _record.TotalHarvestedByButler += Math.Max(1, i.Stack);
            SuperChestBridge.DeliverItemToStorageOrPlayer(i);
        }
    }

    private sealed class ButlerRuntimeState
    {
        public Vector2? TargetTile;
        public Point? StandTile;
        public readonly Queue<Point> Path = new();
        public readonly HashSet<Point> FailedTilesToday = new();
        public double NextActionTimer;
        public double RepathCooldown;

        public void ClearRoute()
        {
            TargetTile = null;
            StandTile = null;
            Path.Clear();
        }
    }

    public static readonly (string SeedId, string Label)[] SeedOptions =
    {
        ("", "智能当季优选"),
        ("486", "杨桃种子"),
        ("454", "上古种子"),
        ("472", "防风草种子"),
        ("480", "蓝莓种子"),
        ("493", "蔓越莓种子"),
        ("490", "南瓜种子"),
        ("NONE", "仅采收浇水")
    };

    private static readonly Point[] CardinalDirs =
    {
        new(0, -1), // Up
        new(1, 0),  // Right
        new(0, 1),  // Down
        new(-1, 0)  // Left
    };

    private static readonly Dictionary<string, ButlerRuntimeState> RuntimeStates = new(StringComparer.OrdinalIgnoreCase);

    public static int GetWeeklySalary(int tier) => tier switch
    {
        1 => 20_000,
        2 => 55_000,
        _ => 0
    };

    public static string GetTierTitle(int tier) => tier switch
    {
        1 => "初级农夫",
        2 => "全能总管",
        _ => "未雇佣"
    };

    public static string GetButlerDisplayName(string locName, int tier) => (locName, tier) switch
    {
        (EstateMapBuilder.MeadowFarmId, 2) => "总管·格林",
        (EstateMapBuilder.OakWineryId, 2) => "总管·查理",
        (EstateMapBuilder.RoyalGreenhouseId, 2) => "花房总管·艾伦",
        (EstateMapBuilder.MeadowFarmId, _) => "农夫·阿福",
        (EstateMapBuilder.OakWineryId, _) => "农夫·汤姆",
        (EstateMapBuilder.RoyalGreenhouseId, _) => "花匠·米洛",
        _ => tier >= 2 ? "庄园总管" : "庄园农夫"
    };

    public static string GetButlerNpcName(string locName) => NpcNamePrefix + locName;

    public static string GetSeedModeLabel(string? seedId)
    {
        string key = seedId ?? "";
        foreach (var opt in SeedOptions)
        {
            if (opt.SeedId.Equals(key, StringComparison.OrdinalIgnoreCase))
                return opt.Label;
        }
        return string.IsNullOrEmpty(key) ? "智能当季优选" : $"种子#{key}";
    }

    public static Texture2D BuildButlerSpriteTexture(bool isSteward)
    {
        var gd = Game1.graphics.GraphicsDevice;
        const int width = 64;
        const int height = 128;

        Texture2D? source = null;
        string[] candidates = isSteward
            ? new[] { "Characters/Lewis", "Characters/Pierre", "Characters/Gus" }
            : new[] { "Characters/Pierre", "Characters/Shane", "Characters/Linus" };

        foreach (string asset in candidates)
        {
            try
            {
                var loaded = Game1.content.Load<Texture2D>(asset);
                if (loaded != null && loaded.Width >= width && loaded.Height >= height)
                {
                    source = loaded;
                    break;
                }
            }
            catch
            {
                // Try next vanilla sheet
            }
        }

        Color[] outPixels = new Color[width * height];
        if (source != null)
        {
            Color[] srcPixels = new Color[source.Width * source.Height];
            source.GetData(srcPixels);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Color c = srcPixels[y * source.Width + x];
                    if (c.A > 0)
                    {
                        // Subtle uniform coat/shirt shift below head (y % 32 >= 17) while preserving outlines & skin
                        int localY = y % 32;
                        if (localY >= 17 && !IsSkinOrDarkOutline(c))
                        {
                            c = isSteward
                                ? new Color(
                                    (int)Math.Clamp(c.R * 0.78f + 16, 0, 255),
                                    (int)Math.Clamp(c.G * 0.82f + 18, 0, 255),
                                    (int)Math.Clamp(c.B * 1.15f + 22, 0, 255),
                                    c.A)
                                : new Color(
                                    (int)Math.Clamp(c.R * 0.86f + 14, 0, 255),
                                    (int)Math.Clamp(c.G * 1.08f + 16, 0, 255),
                                    (int)Math.Clamp(c.B * 0.78f + 10, 0, 255),
                                    c.A);
                        }
                    }
                    outPixels[y * width + x] = c;
                }
            }
        }
        else
        {
            Color fill = isSteward ? new Color(46, 72, 138) : new Color(68, 128, 64);
            for (int i = 0; i < outPixels.Length; i++)
                outPixels[i] = fill;
        }

        var tex = new Texture2D(gd, width, height, false, SurfaceFormat.Color);
        tex.SetData(outPixels);
        return tex;
    }

    private static bool IsSkinOrDarkOutline(Color c)
    {
        if (c.R < 55 && c.G < 55 && c.B < 55)
            return true;
        // Peach / warm skin detection so face/hands never tint blue or green
        return c.R > 165 && c.G > 110 && c.G < c.R - 12 && c.B < c.G;
    }

    // ========================================================================
    // HIRING, SALARY, DISMISSAL & PREFERENCE CONFIG
    // ========================================================================
    public static bool TrySetButlerTier(EconomySaveData data, string locName, int targetTier, out string message)
    {
        EstateEngine.EnsureEstatesInitialized(data);
        var def = EstateMapBuilder.AllEstates.FirstOrDefault(e => e.LocationName == locName);
        if (def == null)
        {
            message = "未找到庄园配置。";
            return false;
        }

        var rec = data.Estates[locName];
        if (rec.Status == EstateOwnershipStatus.Unowned)
        {
            message = $"请先租赁或买断【{def.DisplayName}】，再雇佣驻场管家。";
            return false;
        }

        targetTier = Math.Clamp(targetTier, 0, 2);
        if (targetTier == 0)
        {
            if (rec.ButlerTier == 0)
            {
                message = $"【{def.DisplayName}】当前尚未雇佣管家。";
                return false;
            }
            rec.ButlerTier = 0;
            rec.NextButlerPayDueTotalDays = -1;
            rec.ButlerUnpaidDays = 0;
            DespawnButler(locName);
            EstateEngine.AddEstateLog(data, $"解雇【{def.DisplayName}】驻场管家");
            message = $"已解雇【{def.DisplayName}】管家，下周起停止发薪。";
            return true;
        }

        if (rec.ButlerTier == targetTier)
        {
            message = $"【{def.DisplayName}】已由{GetTierTitle(targetTier)}托管中。";
            return false;
        }

        int fullSalary = GetWeeklySalary(targetTier);
        int fee = (rec.ButlerTier == 1 && targetTier == 2 && rec.ButlerUnpaidDays == 0)
            ? fullSalary - GetWeeklySalary(1)
            : fullSalary;

        if (!EstateEngine.TrySpendLiquid(data, fee))
        {
            message = $"现金与活期合计不足管家费用 {fee:N0}g。";
            return false;
        }

        int today = BankEngine.GetEffectiveToday(data);
        rec.ButlerTier = targetTier;
        rec.ButlerUnpaidDays = 0;
        rec.NextButlerPayDueTotalDays = today + 7;

        EnsureButlerSpawnedForEstate(data, locName);
        EstateEngine.AddEstateLog(data, $"为【{def.DisplayName}】聘用{GetTierTitle(targetTier)} (-{fee:N0}g)", today);
        message = $"已为【{def.DisplayName}】指派{GetTierTitle(targetTier)}【{GetButlerDisplayName(locName, targetTier)}】（实付 {fee:N0}g，周期 {fullSalary:N0}g/周）！";
        return true;
    }

    public static bool CycleButlerSeedPreference(EconomySaveData data, string locName, out string message)
    {
        EstateEngine.EnsureEstatesInitialized(data);
        if (!data.Estates.TryGetValue(locName, out var rec) || rec.Status == EstateOwnershipStatus.Unowned)
        {
            message = "请先持有该庄园后再设置补种偏好。";
            return false;
        }

        int curIdx = -1;
        string cur = rec.AutoSeedItemId ?? "";
        for (int i = 0; i < SeedOptions.Length; i++)
        {
            if (SeedOptions[i].SeedId.Equals(cur, StringComparison.OrdinalIgnoreCase))
            {
                curIdx = i;
                break;
            }
        }

        int nextIdx = (curIdx + 1) % SeedOptions.Length;
        rec.AutoSeedItemId = SeedOptions[nextIdx].SeedId;
        message = $"自动补种策略已切换为：【{SeedOptions[nextIdx].Label}】（将从全局超级大箱子自动取种）。";
        return true;
    }

    public static bool ToggleButlerArtisan(EconomySaveData data, string locName, out string message)
    {
        EstateEngine.EnsureEstatesInitialized(data);
        if (!data.Estates.TryGetValue(locName, out var rec) || rec.Status == EstateOwnershipStatus.Unowned)
        {
            message = "请先持有该庄园后再设置工坊开关。";
            return false;
        }

        rec.AutoManageArtisan = !rec.AutoManageArtisan;
        string state = rec.AutoManageArtisan ? "开启" : "关闭";
        string hint = rec.ButlerTier < 2 ? "（提示：需雇佣全能总管才会执行酒桶/罐头瓶装卸）" : "";
        message = $"庄园自动装卸小桶/罐头瓶已{state}{hint}。";
        return true;
    }

    public static List<string> ProcessDailyButlerTick(EconomySaveData data, int currentTotalDays)
    {
        EstateEngine.EnsureEstatesInitialized(data);
        ClearDailyBlacklists();

        var notifications = new List<string>();
        foreach (var def in EstateMapBuilder.AllEstates)
        {
            var rec = data.Estates[def.LocationName];
            if (rec.Status == EstateOwnershipStatus.Unowned || rec.ButlerTier <= 0)
                continue;

            int wage = GetWeeklySalary(rec.ButlerTier);
            if (rec.NextButlerPayDueTotalDays < 0)
                rec.NextButlerPayDueTotalDays = currentTotalDays + 7;

            if (currentTotalDays >= rec.NextButlerPayDueTotalDays)
            {
                if (EstateEngine.TrySpendLiquid(data, wage))
                {
                    rec.NextButlerPayDueTotalDays = currentTotalDays + 7;
                    rec.ButlerUnpaidDays = 0;
                    EstateEngine.AddEstateLog(data, $"发放【{def.DisplayName}】管家周薪 -{wage:N0}g", currentTotalDays);
                    notifications.Add($"【庄园管家】已自动发放【{def.DisplayName}】{GetTierTitle(rec.ButlerTier)}周薪 {wage:N0}g。");
                }
                else
                {
                    rec.ButlerUnpaidDays++;
                    if (rec.ButlerUnpaidDays >= 3)
                    {
                        rec.ButlerTier = 0;
                        rec.NextButlerPayDueTotalDays = -1;
                        rec.ButlerUnpaidDays = 0;
                        DespawnButler(def.LocationName);
                        EstateEngine.AddEstateLog(data, $"【{def.DisplayName}】欠薪满3天管家离职", currentTotalDays);
                        notifications.Add($"【管家离职】{def.DisplayName} 管家已连续欠薪 3 天并离职，请结清资金后重新雇佣。");
                        continue;
                    }

                    EstateEngine.AddEstateLog(data, $"【{def.DisplayName}】欠薪停工第 {rec.ButlerUnpaidDays}/3 天", currentTotalDays);
                    notifications.Add($"【管家欠薪警告】{def.DisplayName} 无法发放周薪 {wage:N0}g（停工第 {rec.ButlerUnpaidDays}/3 天）。");
                    continue;
                }
            }

            if (rec.ButlerUnpaidDays == 0)
            {
                int done = PerformImmediateWorkSweep(data, def.LocationName, maxChores: rec.ButlerTier >= 2 ? 120 : 60, playFx: false);
                if (done > 0)
                    notifications.Add($"【庄园管家】{GetButlerDisplayName(def.LocationName, rec.ButlerTier)} 今晨在【{def.DisplayName}】完成了 {done} 项农事/酿造作业。");
            }
        }

        return notifications;
    }

    public static void PerformTenMinuteOffscreenWork(EconomySaveData data, int timeOfDay)
    {
        if (timeOfDay < 600 || timeOfDay > 2200)
            return;

        EstateEngine.EnsureEstatesInitialized(data);
        string? curLocName = Game1.currentLocation?.Name;

        foreach (var def in EstateMapBuilder.AllEstates)
        {
            if (def.LocationName == curLocName)
                continue;

            var rec = data.Estates[def.LocationName];
            if (rec.Status != EstateOwnershipStatus.Unowned && rec.ButlerTier > 0 && rec.ButlerUnpaidDays == 0)
            {
                PerformImmediateWorkSweep(data, def.LocationName, maxChores: rec.ButlerTier >= 2 ? 16 : 8, playFx: false);
            }
        }
    }

    // ========================================================================
    // PHYSICAL NPC SPAWN, ZERO-SAVE-POLLUTION & INTERACTION
    // ========================================================================
    public static void DespawnButler(string locName)
    {
        RuntimeStates.Remove(locName);
        GameLocation? loc = Game1.getLocationFromName(locName);
        if (loc == null)
            return;

        string npcName = GetButlerNpcName(locName);
        for (int i = loc.characters.Count - 1; i >= 0; i--)
        {
            if (loc.characters[i].Name == npcName)
                loc.characters.RemoveAt(i);
        }
    }

    public static void DespawnAllButlers()
    {
        RuntimeStates.Clear();
        Utility.ForEachLocation(loc =>
        {
            for (int i = loc.characters.Count - 1; i >= 0; i--)
            {
                if (loc.characters[i].Name != null &&
                    loc.characters[i].Name.StartsWith(NpcNamePrefix, StringComparison.Ordinal))
                {
                    loc.characters.RemoveAt(i);
                }
            }
            return true;
        });
    }

    public static void RespawnActiveButlers(EconomySaveData data)
    {
        EstateEngine.EnsureEstatesInitialized(data);
        foreach (var def in EstateMapBuilder.AllEstates)
        {
            if (data.Estates.TryGetValue(def.LocationName, out var rec) &&
                rec.Status != EstateOwnershipStatus.Unowned &&
                rec.ButlerTier > 0)
            {
                EnsureButlerSpawnedForEstate(data, def.LocationName);
            }
            else
            {
                DespawnButler(def.LocationName);
            }
        }
    }

    public static void EnsureButlerSpawnedForEstate(EconomySaveData data, string locName)
    {
        var def = EstateMapBuilder.AllEstates.FirstOrDefault(e => e.LocationName == locName);
        if (def == null || !data.Estates.TryGetValue(locName, out var rec))
            return;

        if (rec.Status == EstateOwnershipStatus.Unowned || rec.ButlerTier <= 0)
        {
            DespawnButler(locName);
            return;
        }

        GameLocation? loc = Game1.getLocationFromName(locName);
        if (loc == null)
            return;

        string npcName = GetButlerNpcName(locName);
        string spriteAsset = rec.ButlerTier >= 2 ? StewardSpriteAsset : FarmerSpriteAsset;
        string dispName = GetButlerDisplayName(locName, rec.ButlerTier);

        NPC? existing = loc.characters.FirstOrDefault(c => c.Name == npcName);
        if (existing != null)
        {
            if (existing.Sprite?.textureName?.Value != spriteAsset)
                existing.Sprite = new AnimatedSprite(spriteAsset, 0, 16, 32);
            existing.displayName = dispName;
            existing.farmerPassesThrough = true;
            existing.collidesWithOtherCharacters.Value = false;
            return;
        }

        Point spawnTile = FindNearestWalkableTile(loc, new Point(def.ArrivalX - 2, def.ArrivalY - 2));
        var npc = new NPC(
            new AnimatedSprite(spriteAsset, 0, 16, 32),
            new Vector2(spawnTile.X * 64f, spawnTile.Y * 64f),
            loc.Name,
            2,
            npcName,
            datable: false,
            portrait: null)
        {
            displayName = dispName,
            farmerPassesThrough = true
        };
        npc.collidesWithOtherCharacters.Value = false;
        npc.Breather = false;
        loc.characters.Add(npc);
    }

    public static bool TryHandleButlerInteraction(EconomySaveData data, GameLocation loc, Vector2 grabTile, Vector2 cursorTile)
    {
        if (!data.Estates.TryGetValue(loc.Name, out var rec) || rec.ButlerTier <= 0)
            return false;

        string npcName = GetButlerNpcName(loc.Name);
        NPC? butler = loc.characters.FirstOrDefault(c =>
            c.Name == npcName &&
            (c.Tile == grabTile || c.Tile == cursorTile || Vector2.Distance(c.Tile, grabTile) <= 1.5f));
        if (butler == null)
            return false;

        string seedLabel = GetSeedModeLabel(rec.AutoSeedItemId);
        string artisanText = rec.ButlerTier >= 2
            ? (rec.AutoManageArtisan ? "工坊代管: 开启" : "工坊代管: 关闭")
            : "工坊代管: 需升级总管";

        var responses = new List<Response>
        {
            new("CycleSeed", $"切换自动补种策略 (当前: {seedLabel})")
        };
        if (rec.ButlerTier >= 2)
            responses.Add(new("ToggleArtisan", $"切换自动装卸酒桶 ({(rec.AutoManageArtisan ? "开启中" : "已关闭")})"));
        responses.Add(new("OpenEstate", "打开地产与管家面板"));
        responses.Add(new("Close", "继续辛苦劳作"));

        loc.createQuestionDialogue(
            $"【{butler.displayName}】({GetTierTitle(rec.ButlerTier)})^累计代收作物: {rec.TotalHarvestedByButler:N0} 份 | 工坊装卸: {rec.TotalArtisanProcessedByButler:N0} 次 | {artisanText}",
            responses.ToArray(),
            (_, answer) =>
            {
                if (answer == "CycleSeed")
                {
                    CycleButlerSeedPreference(data, loc.Name, out string msg);
                    Game1.addHUDMessage(new HUDMessage(msg, HUDMessage.newQuest_type));
                }
                else if (answer == "ToggleArtisan")
                {
                    ToggleButlerArtisan(data, loc.Name, out string msg);
                    Game1.addHUDMessage(new HUDMessage(msg, HUDMessage.newQuest_type));
                }
                else if (answer == "OpenEstate")
                {
                    Game1.playSound("bigSelect");
                    Game1.activeClickableMenu = new MercantileExchangeMenu(3);
                }
            });

        return true;
    }

    // ========================================================================
    // LIVE IN-LOCATION BFS WALKING & EXECUTION (PORTED FROM ChildGrowUp)
    // ========================================================================
    public static void UpdateLiveInCurrentLocation(EconomySaveData data, GameTime time)
    {
        GameLocation? loc = Game1.currentLocation;
        if (loc == null || !data.Estates.TryGetValue(loc.Name, out var rec))
            return;

        if (rec.Status == EstateOwnershipStatus.Unowned || rec.ButlerTier <= 0 || rec.ButlerUnpaidDays > 0)
            return;

        string npcName = GetButlerNpcName(loc.Name);
        NPC? butler = loc.characters.FirstOrDefault(c => c.Name == npcName);
        if (butler == null)
        {
            EnsureButlerSpawnedForEstate(data, loc.Name);
            butler = loc.characters.FirstOrDefault(c => c.Name == npcName);
            if (butler == null)
                return;
        }

        if (!RuntimeStates.TryGetValue(loc.Name, out var state))
        {
            state = new ButlerRuntimeState();
            RuntimeStates[loc.Name] = state;
        }

        double dt = time.ElapsedGameTime.TotalSeconds;
        state.NextActionTimer = Math.Max(0.0, state.NextActionTimer - dt);
        state.RepathCooldown = Math.Max(0.0, state.RepathCooldown - dt);

        if (state.TargetTile == null)
        {
            StopWalkAnimation(butler);
            if (state.RepathCooldown > 0.0)
                return;

            if (TryFindNearestReachableWork(loc, butler, rec, state.FailedTilesToday, out Point standTile, out Vector2 targetTile, out List<Point>? path))
            {
                state.StandTile = standTile;
                state.TargetTile = targetTile;
                state.Path.Clear();
                if (path != null)
                {
                    foreach (Point p in path)
                        state.Path.Enqueue(p);
                }
            }
            else
            {
                state.RepathCooldown = 1.2;
            }
            return;
        }

        // Step along queued BFS waypoints
        while (state.Path.Count > 0)
        {
            Point nextStep = state.Path.Peek();
            OpenGateIfPresent(loc, nextStep, playFx: true);
            if (!IsTileWalkable(loc, nextStep))
            {
                state.ClearRoute();
                state.RepathCooldown = 0.25;
                StopWalkAnimation(butler);
                return;
            }

            Vector2 nextPixel = new(nextStep.X * 64f, nextStep.Y * 64f);
            Vector2 delta = nextPixel - butler.Position;
            const float stepSpeed = 3.4f;

            if (Math.Abs(delta.X) <= stepSpeed && Math.Abs(delta.Y) <= stepSpeed)
            {
                butler.Position = nextPixel;
                state.Path.Dequeue();
                continue;
            }

            int moveDir = Math.Abs(delta.X) >= Math.Abs(delta.Y)
                ? (delta.X >= 0f ? 1 : 3)
                : (delta.Y >= 0f ? 2 : 0);

            Vector2 dirVec = delta;
            dirVec.Normalize();
            butler.Position += dirVec * stepSpeed;
            butler.FacingDirection = moveDir;
            AnimateWalk(butler, moveDir, time);
            return;
        }

        // Arrived at StandTile -> execute work on TargetTile
        Vector2 target = state.TargetTile.Value;
        FaceTile(butler, target);
        StopWalkAnimation(butler);

        if (state.NextActionTimer > 0.0)
            return;

        state.NextActionTimer = rec.ButlerTier >= 2 ? 0.25 : 0.35;
        bool didWork = ExecuteChoreAtTile(loc, rec, target, playFx: true);
        if (!didWork)
        {
            state.FailedTilesToday.Add(new Point((int)target.X, (int)target.Y));
            state.ClearRoute();
            return;
        }

        // Keep working if same tile still has a pending follow-up action (e.g. till -> plant -> water, or collect -> refill)
        if (!IsTileStillActionable(loc, rec, target))
            state.ClearRoute();
    }

    public static int PerformImmediateWorkSweep(EconomySaveData data, string locName, int maxChores, bool playFx)
    {
        if (!data.Estates.TryGetValue(locName, out var rec) || rec.Status == EstateOwnershipStatus.Unowned || rec.ButlerTier <= 0)
            return 0;

        GameLocation? loc = Game1.getLocationFromName(locName);
        if (loc == null)
            return 0;

        int completed = 0;
        Vector2? lastTile = null;

        for (int pass = 0; pass < 3 && completed < maxChores; pass++)
        {
            CollectAllValidTargets(loc, rec, null, out HashSet<Point> validTargets, out _);
            if (validTargets.Count == 0)
                break;

            bool anyProgress = false;
            foreach (Point pt in validTargets.OrderBy(p => p.Y).ThenBy(p => p.X))
            {
                if (completed >= maxChores)
                    break;

                Vector2 tv = new(pt.X, pt.Y);
                while (completed < maxChores && ExecuteChoreAtTile(loc, rec, tv, playFx))
                {
                    completed++;
                    anyProgress = true;
                    lastTile = tv;
                }
            }

            if (!anyProgress)
                break;
        }

        if (lastTile.HasValue)
        {
            NPC? butler = loc.characters.FirstOrDefault(c => c.Name == GetButlerNpcName(locName));
            if (butler != null)
            {
                Point stand = FindNearestWalkableTile(loc, new Point((int)lastTile.Value.X, (int)lastTile.Value.Y));
                butler.Position = new Vector2(stand.X * 64f, stand.Y * 64f);
            }
        }

        return completed;
    }

    // ========================================================================
    // BFS TARGET COLLECTION & PATH RECONSTRUCTION
    // ========================================================================
    private static bool TryFindNearestReachableWork(
        GameLocation loc,
        NPC butler,
        EstateRecord rec,
        HashSet<Point> blacklist,
        out Point resultStandTile,
        out Vector2 resultTargetTile,
        out List<Point>? resultPath)
    {
        CollectAllValidTargets(loc, rec, blacklist, out HashSet<Point> validTargets, out HashSet<Point> adjacentOnlyTargets);
        if (validTargets.Count == 0)
        {
            resultStandTile = Point.Zero;
            resultTargetTile = Vector2.Zero;
            resultPath = null;
            return false;
        }

        return RunBfsToTargets(
            loc,
            butler,
            validTargets,
            adjacentOnlyTargets,
            allowStandingOnTarget: true,
            out resultStandTile,
            out resultTargetTile,
            out resultPath);
    }

    private static bool RunBfsToTargets(
        GameLocation loc,
        NPC butler,
        HashSet<Point> validTargets,
        HashSet<Point> adjacentOnlyTargets,
        bool allowStandingOnTarget,
        out Point resultStandTile,
        out Vector2 resultTargetTile,
        out List<Point>? resultPath)
    {
        resultStandTile = Point.Zero;
        resultTargetTile = Vector2.Zero;
        resultPath = null;

        int mapW = loc.Map?.Layers.Count > 0 ? loc.Map.Layers[0].LayerWidth : 64;
        int mapH = loc.Map?.Layers.Count > 0 ? loc.Map.Layers[0].LayerHeight : 64;
        if (mapW <= 2 || mapH <= 2)
            return false;

        Point start = butler.TilePoint;
        if (start.X < 0 || start.Y < 0 || start.X >= mapW || start.Y >= mapH)
            return false;

        int totalCells = mapW * mapH;
        int[] cameFrom = new int[totalCells];
        Array.Fill(cameFrom, -1);

        int startIdx = start.Y * mapW + start.X;
        cameFrom[startIdx] = startIdx;

        var queue = new Queue<Point>();
        queue.Enqueue(start);
        int visitedCount = 0;

        while (queue.Count > 0 && visitedCount < 30_000)
        {
            Point cur = queue.Dequeue();
            visitedCount++;
            Point curPt = cur;

            bool adjOnly = adjacentOnlyTargets.Contains(curPt);
            if (allowStandingOnTarget && !adjOnly && validTargets.Contains(curPt) && IsTileWalkable(loc, curPt))
            {
                resultStandTile = curPt;
                resultTargetTile = new Vector2(curPt.X, curPt.Y);
                resultPath = ReconstructGridPath(cameFrom, mapW, start, curPt);
                return true;
            }

            foreach (Point dir in CardinalDirs)
            {
                Point next = new(cur.X + dir.X, cur.Y + dir.Y);
                if (validTargets.Contains(next))
                {
                    resultStandTile = curPt;
                    resultTargetTile = new Vector2(next.X, next.Y);
                    resultPath = ReconstructGridPath(cameFrom, mapW, start, curPt);
                    return true;
                }
            }

            foreach (Point dir in CardinalDirs)
            {
                Point next = new(cur.X + dir.X, cur.Y + dir.Y);
                if (next.X < 1 || next.Y < 1 || next.X >= mapW - 1 || next.Y >= mapH - 1)
                    continue;

                int nIdx = next.Y * mapW + next.X;
                if (cameFrom[nIdx] != -1)
                    continue;

                if (!IsTileWalkable(loc, next))
                    continue;

                cameFrom[nIdx] = cur.Y * mapW + cur.X;
                queue.Enqueue(next);
            }
        }

        return false;
    }

    private static List<Point> ReconstructGridPath(int[] cameFrom, int mapWidth, Point start, Point goal)
    {
        var path = new List<Point>();
        Point cur = goal;
        int guard = 0;
        while (cur != start && guard++ < 4096)
        {
            path.Add(cur);
            int pIdx = cameFrom[cur.Y * mapWidth + cur.X];
            if (pIdx < 0)
                break;
            int px = pIdx % mapWidth;
            int py = pIdx / mapWidth;
            Point prev = new(px, py);
            if (prev == cur)
                break;
            cur = prev;
        }
        path.Reverse();
        return path;
    }

    private static void CollectAllValidTargets(
        GameLocation loc,
        EstateRecord rec,
        HashSet<Point>? blacklist,
        out HashSet<Point> validTargets,
        out HashSet<Point> adjacentOnlyTargets)
    {
        validTargets = new HashSet<Point>();
        adjacentOnlyTargets = new HashSet<Point>();

        string? plantSeedId = ResolveNextSeedIdForLocation(loc, rec, consumeOne: false);
        bool canPlant = !string.IsNullOrEmpty(plantSeedId);

        // 1. Existing TerrainFeatures (HoeDirt: harvest, dead crop, empty dirt to plant, unwatered crop)
        foreach (var pair in loc.terrainFeatures.Pairs)
        {
            if (pair.Value is not HoeDirt dirt)
                continue;

            Point pt = new((int)pair.Key.X, (int)pair.Key.Y);
            if (blacklist != null && blacklist.Contains(pt))
                continue;

            bool needs = false;
            bool adj = false;

            if (dirt.crop != null)
            {
                if (dirt.crop.dead.Value || dirt.readyForHarvest())
                    needs = true;
                else if (!dirt.isWatered())
                    needs = true;

                if (dirt.crop.raisedSeeds.Value)
                    adj = true;
            }
            else if (canPlant && !loc.objects.ContainsKey(pair.Key))
            {
                needs = true;
            }

            if (needs)
            {
                validTargets.Add(pt);
                if (adj)
                    adjacentOnlyTargets.Add(pt);
            }
        }

        // 2. Weeds and Tier-2 Artisan Machines (Keg (BC)12, Preserves Jar (BC)15)
        bool manageArtisan = rec.ButlerTier >= 2 && rec.AutoManageArtisan;
        foreach (var pair in loc.objects.Pairs)
        {
            Point pt = new((int)pair.Key.X, (int)pair.Key.Y);
            if (blacklist != null && blacklist.Contains(pt))
                continue;

            SObject obj = pair.Value;
            if (obj.IsWeeds())
            {
                validTargets.Add(pt);
                continue;
            }

            if (manageArtisan && (obj.QualifiedItemId == "(BC)12" || obj.QualifiedItemId == "(BC)15"))
            {
                if (IsArtisanMachineActionable(obj))
                {
                    validTargets.Add(pt);
                    adjacentOnlyTargets.Add(pt);
                }
            }
        }

        // 3. Untilled fertile estate soil tiles when seeds are ready
        if (canPlant)
        {
            int w = loc.Map?.Layers.Count > 0 ? loc.Map.Layers[0].LayerWidth : 48;
            int h = loc.Map?.Layers.Count > 0 ? loc.Map.Layers[0].LayerHeight : 36;
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    Point pt = new(x, y);
                    if (blacklist != null && blacklist.Contains(pt))
                        continue;

                    if (CanButlerTillTile(loc, x, y))
                        validTargets.Add(pt);
                }
            }
        }
    }

    private static bool IsTileStillActionable(GameLocation loc, EstateRecord rec, Vector2 tile)
    {
        if (loc.objects.TryGetValue(tile, out var obj))
        {
            if (obj.IsWeeds())
                return true;
            if (rec.ButlerTier >= 2 && rec.AutoManageArtisan &&
                (obj.QualifiedItemId == "(BC)12" || obj.QualifiedItemId == "(BC)15") &&
                IsArtisanMachineActionable(obj))
            {
                return true;
            }
        }

        if (loc.terrainFeatures.TryGetValue(tile, out var tf) && tf is HoeDirt dirt)
        {
            if (dirt.crop != null)
                return dirt.crop.dead.Value || dirt.readyForHarvest() || !dirt.isWatered();
            return !string.IsNullOrEmpty(ResolveNextSeedIdForLocation(loc, rec, consumeOne: false));
        }

        return false;
    }

    private static bool IsArtisanMachineActionable(SObject machine)
    {
        if (machine.readyForHarvest.Value && machine.heldObject.Value != null)
            return true;

        if (machine.heldObject.Value == null && machine.MinutesUntilReady <= 0)
        {
            bool isKeg = machine.QualifiedItemId == "(BC)12";
            return HasAvailableArtisanInput(isKeg);
        }

        return false;
    }

    private static bool HasAvailableArtisanInput(bool isKeg)
    {
        if (SuperChestBridge.TryGetSuperChestInventory(out var inv) && HasArtisanInputInList(inv, isKeg))
            return true;
        return HasArtisanInputInList(Game1.player?.Items, isKeg);
    }

    private static bool HasArtisanInputInList(IList<Item?>? list, bool isKeg)
    {
        if (list == null)
            return false;

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] is not SObject o || o.Stack <= 0 || o.Price <= 0 || o.TypeDefinitionId != "(O)")
                continue;

            if (o.Category == SObject.FruitsCategory || o.Category == SObject.VegetableCategory)
                return true;
            if (isKeg && (o.QualifiedItemId == "(O)304" || o.QualifiedItemId == "(O)262"))
                return true;
            if (!isKeg && o.QualifiedItemId == "(O)812")
                return true;
        }
        return false;
    }

    // ========================================================================
    // CHORE EXECUTION (HARVEST, CLEAR WEEDS, TILL/PLANT, WATER, KEG/JAR)
    // ========================================================================
    private static bool ExecuteChoreAtTile(GameLocation loc, EstateRecord rec, Vector2 tile, bool playFx)
    {
        int tx = (int)tile.X;
        int ty = (int)tile.Y;

        // A. Object at tile: Weeds or Artisan Machine
        if (loc.objects.TryGetValue(tile, out var obj) && obj != null)
        {
            if (obj.IsWeeds())
            {
                if (Game1.random.NextDouble() < 0.65)
                    SuperChestBridge.DeliverItemToStorageOrPlayer(ItemRegistry.Create("(O)771", 1));
                loc.objects.Remove(tile);
                if (playFx)
                    loc.playSound("cut", tile);
                return true;
            }

            if (rec.ButlerTier >= 2 && rec.AutoManageArtisan &&
                (obj.QualifiedItemId == "(BC)12" || obj.QualifiedItemId == "(BC)15"))
            {
                if (obj.readyForHarvest.Value && obj.heldObject.Value != null)
                {
                    Item output = obj.heldObject.Value;
                    obj.heldObject.Value = null;
                    obj.readyForHarvest.Value = false;
                    obj.MinutesUntilReady = 0;
                    obj.showNextIndex.Value = false;

                    SuperChestBridge.DeliverItemToStorageOrPlayer(output);
                    rec.TotalArtisanProcessedByButler++;
                    if (playFx)
                        loc.playSound("coin", tile);
                    return true;
                }

                if (obj.heldObject.Value == null && obj.MinutesUntilReady <= 0)
                {
                    bool isKeg = obj.QualifiedItemId == "(BC)12";
                    if (SuperChestBridge.TryConsumeBestArtisanInput(isKeg, out SObject? inputOne) && inputOne != null)
                    {
                        bool accepted = false;
                        try
                        {
                            accepted = obj.performObjectDropInAction(inputOne, probe: false, Game1.player);
                        }
                        catch
                        {
                            accepted = false;
                        }

                        if (!accepted && inputOne.Stack > 0)
                        {
                            SuperChestBridge.DeliverItemToStorageOrPlayer(inputOne);
                            return false;
                        }

                        rec.TotalArtisanProcessedByButler++;
                        if (playFx)
                            loc.playSound(isKeg ? "bubbles" : "Ship", tile);
                        return true;
                    }
                }
            }
        }

        // B. HoeDirt at tile
        if (loc.terrainFeatures.TryGetValue(tile, out var tf) && tf is HoeDirt dirt)
        {
            if (dirt.crop != null)
            {
                if (dirt.crop.dead.Value)
                {
                    dirt.destroyCrop(playFx);
                    if (playFx)
                        loc.playSound("scythe", tile);
                    return true;
                }

                if (dirt.readyForHarvest())
                {
                    var collector = new ButlerHarvestCollector(rec, loc, tile);
                    bool harvested;
                    try
                    {
                        harvested = dirt.crop.harvest(tx, ty, dirt, collector, isForcedScytheHarvest: false);
                    }
                    catch
                    {
                        harvested = !dirt.crop.RegrowsAfterHarvest();
                    }

                    if (harvested)
                    {
                        dirt.destroyCrop(playFx);
                    }
                    else if (dirt.crop != null && dirt.readyForHarvest())
                    {
                        CropData? cData = dirt.crop.GetData();
                        int regrowDays = cData?.RegrowDays ?? -1;
                        if (regrowDays > 0)
                        {
                            dirt.crop.fullyGrown.Value = true;
                            dirt.crop.dayOfCurrentPhase.Value = regrowDays;
                            dirt.crop.updateDrawMath(tile);
                        }
                        else
                        {
                            dirt.destroyCrop(playFx);
                        }
                    }

                    if (playFx)
                        loc.playSound("harvest", tile);
                    return true;
                }

                if (!dirt.isWatered())
                {
                    dirt.state.Value = HoeDirt.watered;
                    if (playFx)
                        loc.playSound("wateringCan", tile);
                    return true;
                }

                return false;
            }

            // Empty HoeDirt -> auto-plant if seed available
            if (!loc.objects.ContainsKey(tile))
            {
                string? seedToPlant = ResolveNextSeedIdForLocation(loc, rec, consumeOne: true);
                if (!string.IsNullOrEmpty(seedToPlant))
                {
                    bool planted = dirt.plant(seedToPlant, Game1.player, isFertilizer: false);
                    if (planted)
                    {
                        dirt.state.Value = HoeDirt.watered;
                        if (playFx)
                            loc.playSound("dirtyHit", tile);
                        return true;
                    }

                    // Refund seed cleanly if tile unexpectedly rejected planting
                    SuperChestBridge.DeliverItemToStorageOrPlayer(ItemRegistry.Create("(O)" + seedToPlant, 1));
                }
            }
            return false;
        }

        // C. Untilled fertile plot soil -> till + plant immediately if seed available
        if (CanButlerTillTile(loc, tx, ty))
        {
            string? seedToPlant = ResolveNextSeedIdForLocation(loc, rec, consumeOne: true);
            if (string.IsNullOrEmpty(seedToPlant))
                return false;

            var newDirt = new HoeDirt();
            loc.terrainFeatures.Add(tile, newDirt);
            bool planted = newDirt.plant(seedToPlant, Game1.player, isFertilizer: false);
            if (!planted)
            {
                loc.terrainFeatures.Remove(tile);
                SuperChestBridge.DeliverItemToStorageOrPlayer(ItemRegistry.Create("(O)" + seedToPlant, 1));
                return false;
            }

            newDirt.state.Value = HoeDirt.watered;
            if (playFx)
                loc.playSound("hoeHit", tile);
            return true;
        }

        return false;
    }

    private static string? ResolveNextSeedIdForLocation(GameLocation loc, EstateRecord rec, bool consumeOne)
    {
        string pref = rec.AutoSeedItemId ?? "";
        if (pref.Equals("NONE", StringComparison.OrdinalIgnoreCase))
            return null;

        string? chosen = null;
        if (!string.IsNullOrEmpty(pref) && !pref.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
        {
            if (IsSeedPlantableInLocation(loc, pref) && SuperChestBridge.CountItemAvailable("(O)" + pref) > 0)
                chosen = pref;
        }

        chosen ??= SuperChestBridge.FindBestPlantableSeedInStorage(loc);
        if (string.IsNullOrEmpty(chosen))
            return null;

        if (consumeOne && SuperChestBridge.ConsumeItem("(O)" + chosen, 1) <= 0)
            return null;

        return chosen;
    }

    private static bool IsSeedPlantableInLocation(GameLocation loc, string unqualifiedSeedId)
    {
        if (Game1.cropData == null || !Game1.cropData.TryGetValue(unqualifiedSeedId, out CropData? data) || data == null)
            return false;

        if (loc.IsGreenhouse || loc.SeedsIgnoreSeasonsHere())
            return true;

        return data.Seasons != null && data.Seasons.Contains(loc.GetSeason());
    }

    private static bool CanButlerTillTile(GameLocation loc, int tx, int ty)
    {
        Vector2 v = new(tx, ty);
        if (!loc.isTileOnMap(v) || loc.objects.ContainsKey(v) || loc.terrainFeatures.ContainsKey(v))
            return false;

        if (loc.doesTileHaveProperty(tx, ty, "Diggable", "Back") == null)
            return false;

        // Guard against tilling walkways/lawn outside designated plot soil beds
        if (loc.Name is EstateMapBuilder.MeadowFarmId or EstateMapBuilder.OakWineryId)
        {
            var tile = loc.Map?.GetLayer("Back")?.Tiles[tx, ty];
            if (tile == null || tile.TileIndex != 587)
                return false;
        }
        else if (loc.Name == EstateMapBuilder.RoyalGreenhouseId)
        {
            if (tx is < 4 or > 15 || ty is < 10 or > 19)
                return false;
        }

        return !loc.IsTileBlockedBy(v, CollisionMask.All, CollisionMask.All, useFarmerTile: false);
    }

    // ========================================================================
    // WALKABILITY & SPRITE ANIMATION HELPERS (PORTED FROM ChildGrowUp)
    // ========================================================================
    private static bool IsTileWalkable(GameLocation loc, Point tile)
    {
        Vector2 v = new(tile.X, tile.Y);
        if (!loc.isTileOnMap(v))
            return false;

        const CollisionMask staticMask = (CollisionMask)241; // Characters/Buildings/TerrainFeatures/Objects/Flooring
        if (!loc.IsTileBlockedBy(v, staticMask, staticMask, useFarmerTile: false))
            return true;

        if (loc.objects.TryGetValue(v, out var obj) && obj is Fence fence && fence.isGate.Value)
        {
            const CollisionMask gateIgnore = (CollisionMask)209;
            return loc.isTilePassable(v) && !loc.IsTileOccupiedBy(v, gateIgnore, gateIgnore, useFarmerTile: false);
        }

        return false;
    }

    private static void OpenGateIfPresent(GameLocation loc, Point tile, bool playFx)
    {
        Vector2 v = new(tile.X, tile.Y);
        if (loc.objects.TryGetValue(v, out var obj) && obj is Fence fence && fence.isGate.Value && fence.gatePosition.Value == 0)
        {
            fence.gatePosition.Value = 88;
            if (playFx)
                loc.playSound("doorClose", v);
        }
    }

    private static Point FindNearestWalkableTile(GameLocation loc, Point desired)
    {
        int w = loc.Map?.Layers.Count > 0 ? loc.Map.Layers[0].LayerWidth : 48;
        int h = loc.Map?.Layers.Count > 0 ? loc.Map.Layers[0].LayerHeight : 36;
        desired = new Point(Math.Clamp(desired.X, 1, w - 2), Math.Clamp(desired.Y, 1, h - 2));

        if (IsTileWalkable(loc, desired))
            return desired;

        for (int r = 1; r <= 6; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    Point p = new(Math.Clamp(desired.X + dx, 1, w - 2), Math.Clamp(desired.Y + dy, 1, h - 2));
                    if (IsTileWalkable(loc, p))
                        return p;
                }
            }
        }
        return desired;
    }

    private static void AnimateWalk(NPC butler, int dir, GameTime time)
    {
        if (butler.Sprite == null)
            return;

        switch (dir)
        {
            case 0: butler.Sprite.AnimateUp(time, 0, ""); break;
            case 1: butler.Sprite.AnimateRight(time, 0, ""); break;
            case 2: butler.Sprite.AnimateDown(time, 0, ""); break;
            default: butler.Sprite.AnimateLeft(time, 0, ""); break;
        }
    }

    private static void StopWalkAnimation(NPC butler)
    {
        if (butler.Sprite == null)
            return;

        butler.Sprite.StopAnimation();
        butler.Sprite.faceDirection(butler.FacingDirection);
    }

    private static void FaceTile(NPC butler, Vector2 targetTile)
    {
        Vector2 diff = targetTile - butler.Tile;
        if (Math.Abs(diff.X) > Math.Abs(diff.Y))
            butler.FacingDirection = diff.X >= 0f ? 1 : 3;
        else if (Math.Abs(diff.Y) > 0.01f)
            butler.FacingDirection = diff.Y >= 0f ? 2 : 0;
    }

    private static void ClearDailyBlacklists()
    {
        foreach (var st in RuntimeStates.Values)
        {
            st.FailedTilesToday.Clear();
            st.ClearRoute();
        }
    }
}
