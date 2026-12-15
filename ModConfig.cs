using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace PelicanMercantileExchange;

public sealed class ModConfig
{
    public bool EnableMod { get; set; } = true;
    public KeybindList OpenExchangeKey { get; set; } = KeybindList.Parse("N");
    public bool AllowHotkeyAnywhere { get; set; } = true;
    public bool RedUpGreenDown { get; set; } = true; // 国内习惯：红涨绿跌（关闭则为绿涨红跌）
    public float MarketVolatilityScale { get; set; } = 1.0f; // 波动幅度系数 0.5 ~ 2.0
    public float DumpingSensitivity { get; set; } = 1.0f; // 倾销压价敏感度 0.0 ~ 2.0
    public bool ShowMorningMarketToast { get; set; } = true;
    public bool EnableTownSignTickerBubble { get; set; } = true;
}

public interface IGenericModConfigMenuApi
{
    void Register(IManifest mod, Action reset, Action save, bool titleScreenOnly = false);
    void AddSectionTitle(IManifest mod, Func<string> text, Func<string>? tooltip = null);
    void AddParagraph(IManifest mod, Func<string> text);
    void AddBoolOption(IManifest mod, Func<bool> getValue, Action<bool> setValue, Func<string> name, Func<string>? tooltip = null, string? fieldId = null);
    void AddNumberOption(IManifest mod, Func<float> getValue, Action<float> setValue, Func<string> name, Func<string>? tooltip = null, float? min = null, float? max = null, float? interval = null, Func<float, string>? formatValue = null, string? fieldId = null);
    void AddKeybindList(IManifest mod, Func<KeybindList> getValue, Action<KeybindList> setValue, Func<string> name, Func<string>? tooltip = null, string? fieldId = null);
}
