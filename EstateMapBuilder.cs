using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.GameData.Locations;
using xTile;
using xTile.Dimensions;
using xTile.Layers;
using xTile.Tiles;
using XnaPoint = Microsoft.Xna.Framework.Point;

namespace PelicanMercantileExchange;

public sealed record EstateDef(
    string LocationName,
    string DisplayName,
    int WeeklyRent,
    int BuyoutPrice,
    int ArrivalX,
    int ArrivalY,
    bool IsOutdoors,
    bool IsGreenhouse,
    string Summary
);

public static class EstateMapBuilder
{
    public const string MeadowFarmId = "Custom_PME_MeadowFarm";
    public const string OakWineryId = "Custom_PME_OakWinery";
    public const string RoyalGreenhouseId = "Custom_PME_RoyalGreenhouse";

    public static readonly EstateDef[] AllEstates =
    {
        new(
            MeadowFarmId,
            "晴风河谷农庄",
            25_000,
            650_000,
            24,
            28,
            IsOutdoors: true,
            IsGreenhouse: false,
            "240格规整灌溉沃土 + 河谷水渠，原生支持自动浇水Mod与拖拉机"),
        new(
            OakWineryId,
            "橡木山谷酿造庄园",
            45_000,
            1_200_000,
            24,
            28,
            IsOutdoors: true,
            IsGreenhouse: false,
            "140格果园沃土 + 288格石板酿造工坊广场，可摆两百余口酒桶/罐头瓶"),
        new(
            RoyalGreenhouseId,
            "星露皇家恒温花房",
            75_000,
            1_800_000,
            10,
            21,
            IsOutdoors: false,
            IsGreenhouse: true,
            "皇家大型恒温玻璃花房，无视寒冬四季常春，全年可种上古水果与杨桃")
    };

    public static void RegisterLocations(IDictionary<string, LocationData> data)
    {
        foreach (var def in AllEstates)
        {
            data[def.LocationName] = new LocationData
            {
                DisplayName = def.DisplayName,
                DefaultArrivalTile = new XnaPoint(def.ArrivalX, def.ArrivalY),
                ExcludeFromNpcPathfinding = true,
                CanPlantHere = true,
                CanHaveGreenRainSpawns = def.IsOutdoors,
                MusicDefault = def.IsGreenhouse ? "sweet" : "spring_day_ambient",
                CreateOnLoad = new CreateLocationData
                {
                    MapPath = "Maps/" + def.LocationName,
                    AlwaysActive = true
                }
            };
        }
    }

    public static Map BuildMapForAsset(string assetNameNoLocale)
    {
        if (assetNameNoLocale.Equals("Maps/" + MeadowFarmId, StringComparison.OrdinalIgnoreCase))
            return BuildOutdoorEstateMap(MeadowFarmId, isWineryLayout: false);
        if (assetNameNoLocale.Equals("Maps/" + OakWineryId, StringComparison.OrdinalIgnoreCase))
            return BuildOutdoorEstateMap(OakWineryId, isWineryLayout: true);
        if (assetNameNoLocale.Equals("Maps/" + RoyalGreenhouseId, StringComparison.OrdinalIgnoreCase))
            return BuildRoyalGreenhouseMap();

        throw new InvalidOperationException($"Unknown estate map asset: {assetNameNoLocale}");
    }

    private static Map BuildOutdoorEstateMap(string id, bool isWineryLayout)
    {
        const int W = 48;
        const int H = 36;

        Map townRef = Game1.content.Load<Map>("Maps/Town");
        Map farmRef = Game1.content.Load<Map>("Maps/Farm");

        var map = new Map(id);
        map.Properties["Outdoors"] = "T";
        map.Properties["Warp"] = "23 35 Town 48 57 24 35 Town 48 57 25 35 Town 48 57";

        TileSheet townSrc = townRef.GetTileSheet("Town")
            ?? townRef.TileSheets.First(ts => ts.ImageSource != null && ts.ImageSource.Contains("town", StringComparison.OrdinalIgnoreCase));
        TileSheet farmSrc = farmRef.GetTileSheet("untitled tile sheet")
            ?? farmRef.TileSheets.First(ts => ts.ImageSource != null && ts.ImageSource.Contains("outdoorsTileSheet", StringComparison.OrdinalIgnoreCase));

        TileSheet townSheet = CloneTileSheet(townSrc, map, "Town");
        TileSheet farmSheet = CloneTileSheet(farmSrc, map, "Outdoors");
        map.AddTileSheet(townSheet);
        map.AddTileSheet(farmSheet);

        var layerSize = new Size(W, H);
        var tileSize = new Size(Game1.tileSize, Game1.tileSize);
        var back = new Layer("Back", map, layerSize, tileSize);
        var buildings = new Layer("Buildings", map, layerSize, tileSize);
        var front = new Layer("Front", map, layerSize, tileSize);
        var paths = new Layer("Paths", map, layerSize, tileSize);
        map.AddLayer(back);
        map.AddLayer(buildings);
        map.AddLayer(front);
        map.AddLayer(paths);

        // Verified vanilla indices from Maps/Town, Maps/Farm & Maps/BusStop:
        // farmSheet (Maps\spring_outdoorsTileSheet): #175 lush grass, #587 clean diggable dirt,
        // #1229 deep blue water, #384/#359 horizontal wooden fence, #386 vertical wooden fence, #435/#410 signpost.
        // townSheet (Maps\spring_town): #768 clean stone cobblestone plaza tile.
        const int grassBaseIdx = 175;
        int patioIdx = ExtractStaticTileIndex(townRef, "Back", 48, 57, townSrc, fallbackIdx: 768);
        const int soilIdx = 587;
        const int waterIdx = 1229;

        // 1. Base Grass fill across entire 48x36 outdoor map (on farmSheet / spring_outdoorsTileSheet)
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                var t = new StaticTile(back, farmSheet, BlendMode.Alpha, grassBaseIdx);
                if (x == 0 || x == W - 1 || y == 0 || (y == H - 1 && x is < 23 or > 25))
                    t.Properties["Passable"] = "F";
                back.Tiles[x, y] = t;
            }
        }

        void SetWater(int x, int y)
        {
            var t = new StaticTile(back, farmSheet, BlendMode.Alpha, waterIdx);
            t.Properties["Water"] = "T";
            t.Properties["WaterSource"] = "T";
            back.Tiles[x, y] = t;
        }

        void SetSoil(int x, int y)
        {
            var t = new StaticTile(back, farmSheet, BlendMode.Alpha, soilIdx);
            t.Properties["Diggable"] = "T";
            back.Tiles[x, y] = t;
        }

        void SetPath(int x, int y)
        {
            back.Tiles[x, y] = new StaticTile(back, townSheet, BlendMode.Alpha, patioIdx);
        }

        if (!isWineryLayout)
        {
            // ---- Layout 1: MeadowFarm (48x36, 240 Diggable Crop Tiles + Stone-Rimmed Canal) ----
            for (int y = 4; y <= 7; y++)
                for (int x = 10; x <= 37; x++)
                    SetPath(x, y);
            for (int y = 5; y <= 6; y++)
                for (int x = 11; x <= 36; x++)
                    SetWater(x, y);

            // Stone walkways dividing 4 neat 10x6 plots + center aisle + arrival plaza to south gate (23..25, 35)
            for (int x = 11; x <= 36; x++)
            {
                SetPath(x, 8);
                SetPath(x, 15);
                SetPath(x, 22);
            }
            for (int y = 8; y < H; y++)
            {
                SetPath(23, y);
                SetPath(24, y);
                SetPath(25, y);
            }
            for (int y = 25; y <= 30; y++)
                for (int x = 20; x <= 28; x++)
                    SetPath(x, y);

            // 4 x (10x6) fertile plots = 240 diggable tiles
            int[] plotStartX = { 12, 26 };
            int[] plotStartY = { 9, 16 };
            foreach (int sx in plotStartX)
                foreach (int sy in plotStartY)
                    for (int y = sy; y < sy + 6; y++)
                        for (int x = sx; x < sx + 10; x++)
                            SetSoil(x, y);
        }
        else
        {
            // ---- Layout 2: OakWinery (48x36, 140 Soil Tiles Left + 288 Stone Artisan Courtyard Right) ----
            for (int y = 4; y <= 7; y++)
                for (int x = 20; x <= 28; x++)
                    SetPath(x, y);
            for (int y = 5; y <= 6; y++)
                for (int x = 21; x <= 27; x++)
                    SetWater(x, y);

            // Left orchard/vineyard fertile field: x=10..19 (10) * y=9..22 (14) = 140 tiles
            for (int y = 9; y <= 22; y++)
                for (int x = 10; x <= 19; x++)
                    SetSoil(x, y);

            // Center & Right grand stone artisan courtyard: x=20..37 (18) * y=8..23 (16) = 288 flat stone tiles
            for (int y = 8; y <= 23; y++)
                for (int x = 20; x <= 37; x++)
                    SetPath(x, y);

            // South arrival plaza & path to South Exit Gate (23..25, 35)
            for (int y = 24; y < H; y++)
                for (int x = 21; x <= 27; x++)
                    SetPath(x, y);
        }

        // 2. Inset Wooden Perimeter Fence (x=8..39, y=3..32) with 3-tile South Gate (x=23..25, y=32)
        for (int x = 8; x <= 39; x++)
        {
            buildings.Tiles[x, 3] = new StaticTile(buildings, farmSheet, BlendMode.Alpha, 384);
            front.Tiles[x, 2] = new StaticTile(front, farmSheet, BlendMode.Alpha, 359);
            if (x is < 23 or > 25)
            {
                buildings.Tiles[x, 32] = new StaticTile(buildings, farmSheet, BlendMode.Alpha, 384);
                front.Tiles[x, 31] = new StaticTile(front, farmSheet, BlendMode.Alpha, 359);
            }
        }
        for (int y = 4; y <= 31; y++)
        {
            buildings.Tiles[8, y] = new StaticTile(buildings, farmSheet, BlendMode.Alpha, 386);
            buildings.Tiles[39, y] = new StaticTile(buildings, farmSheet, BlendMode.Alpha, 386);
        }

        // 3. Outdoor Wooden Estate Signpost at (21, 27)
        front.Tiles[21, 26] = new StaticTile(front, farmSheet, BlendMode.Alpha, 410);
        var signTile = new StaticTile(buildings, farmSheet, BlendMode.Alpha, 435);
        signTile.Properties["Action"] = $"PelicanExchange_EstateSign {id}";
        buildings.Tiles[21, 27] = signTile;

        return map;
    }

    private static Map BuildRoyalGreenhouseMap()
    {
        Map src = Game1.content.Load<Map>("Maps/Greenhouse");
        var map = new Map(RoyalGreenhouseId);

        // Copy map properties
        foreach (var kv in src.Properties)
            map.Properties[kv.Key] = kv.Value;

        map.Properties["IsGreenhouse"] = "T";

        // Rewrite all warp exit destinations back to Pelican Town square (48, 57)
        if (src.Properties.TryGetValue("Warp", out var warpProp) && warpProp != null)
        {
            string[] tokens = warpProp.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var rewritten = new List<string>();
            for (int i = 0; i + 4 < tokens.Length; i += 5)
            {
                rewritten.Add(tokens[i]);
                rewritten.Add(tokens[i + 1]);
                rewritten.Add("Town");
                rewritten.Add("48");
                rewritten.Add("57");
            }
            if (rewritten.Count > 0)
                map.Properties["Warp"] = string.Join(' ', rewritten);
        }

        // Deep-clone all TileSheets
        var sheetMap = new Dictionary<TileSheet, TileSheet>();
        foreach (TileSheet ts in src.TileSheets)
        {
            TileSheet cloned = CloneTileSheet(ts, map, ts.Id);
            map.AddTileSheet(cloned);
            sheetMap[ts] = cloned;
        }

        // Also add Town seasonal tilesheet so we can place the estate wooden signpost inside the entrance
        Map townRef = Game1.content.Load<Map>("Maps/Town");
        TileSheet townSrc = townRef.GetTileSheet("Town")
            ?? townRef.TileSheets.First(ts => ts.ImageSource != null && ts.ImageSource.Contains("town", StringComparison.OrdinalIgnoreCase));
        TileSheet? townSheet = map.GetTileSheet("Town");
        if (townSheet == null)
        {
            townSheet = CloneTileSheet(townSrc, map, "Town");
            map.AddTileSheet(townSheet);
        }

        // Deep-clone all Layers & Tiles
        foreach (Layer srcLayer in src.Layers)
        {
            var dstLayer = new Layer(srcLayer.Id, map, srcLayer.LayerSize, srcLayer.TileSize);
            foreach (var kv in srcLayer.Properties)
                dstLayer.Properties[kv.Key] = kv.Value;

            for (int y = 0; y < srcLayer.LayerHeight; y++)
            {
                for (int x = 0; x < srcLayer.LayerWidth; x++)
                {
                    Tile? srcTile = srcLayer.Tiles[x, y];
                    if (srcTile == null)
                        continue;

                    Tile dstTile;
                    if (srcTile is AnimatedTile anim)
                    {
                        var frames = anim.TileFrames
                            .Select(f => new StaticTile(dstLayer, sheetMap[f.TileSheet], f.BlendMode, f.TileIndex))
                            .ToArray();
                        dstTile = new AnimatedTile(dstLayer, frames, anim.FrameInterval);
                    }
                    else
                    {
                        dstTile = new StaticTile(dstLayer, sheetMap[srcTile.TileSheet], srcTile.BlendMode, srcTile.TileIndex);
                    }

                    foreach (var p in srcTile.Properties)
                        dstTile.Properties[p.Key] = p.Value;

                    dstLayer.Tiles[x, y] = dstTile;
                }
            }

            map.AddLayer(dstLayer);
        }

        // Place estate signpost on an open floor tile near entrance
        Layer? bldgLayer = map.GetLayer("Buildings");
        Layer? frontLayer = map.GetLayer("Front");
        Layer? backLayer = map.GetLayer("Back");
        if (bldgLayer != null && frontLayer != null && backLayer != null)
        {
            int[] tryX = { 8, 12, 7, 13, 6 };
            foreach (int sx in tryX)
            {
                if (sx >= 1 && sx < bldgLayer.LayerWidth - 1 &&
                    bldgLayer.Tiles[sx, 21] == null &&
                    backLayer.Tiles[sx, 21] != null)
                {
                    frontLayer.Tiles[sx, 20] = new StaticTile(frontLayer, townSheet, BlendMode.Alpha, 23);
                    var signTile = new StaticTile(bldgLayer, townSheet, BlendMode.Alpha, 55);
                    signTile.Properties["Action"] = $"PelicanExchange_EstateSign {RoyalGreenhouseId}";
                    bldgLayer.Tiles[sx, 21] = signTile;
                    break;
                }
            }
        }

        return map;
    }

    private static TileSheet CloneTileSheet(TileSheet src, Map dstMap, string id)
    {
        var copy = new TileSheet(id, dstMap, src.ImageSource, src.SheetSize, src.TileSize);
        copy.Margin = src.Margin;
        copy.Spacing = src.Spacing;

        foreach (var p in src.Properties)
            copy.Properties[p.Key] = p.Value;

        for (int idx = 0; idx < src.TileCount; idx++)
        {
            var idxProps = src.TileIndexProperties[idx];
            if (idxProps == null)
                continue;

            foreach (var p in idxProps)
                copy.TileIndexProperties[idx][p.Key] = p.Value;
        }

        return copy;
    }

    private static int ExtractStaticTileIndex(Map map, string layerName, int x, int y, TileSheet expectedSheet, int fallbackIdx)
    {
        Layer? layer = map.GetLayer(layerName);
        if (layer == null || x < 0 || y < 0 || x >= layer.LayerWidth || y >= layer.LayerHeight)
            return fallbackIdx;

        Tile? t = layer.Tiles[x, y];
        if (t != null && t.TileSheet == expectedSheet)
            return t.TileIndex;

        return fallbackIdx;
    }
}
