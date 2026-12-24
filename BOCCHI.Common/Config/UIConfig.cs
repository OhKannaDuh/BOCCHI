using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Genesis;
using Dalamud.Plugin;
using Newtonsoft.Json;
using Ocelot.Config;
using Ocelot.Config.Fields;
using Ocelot.Config.Renderers.Enum;
using Ocelot.Services.Translation;

namespace BOCCHI.Common.Config;

public enum UILanguage
{
    Automatic = 0,
    English = 1,
    Japanese = 2,
    Korean = 3,
    ChineseSimplified = 4,
    ChineseTraditional = 5,
    German = 6,
    French = 7,
}

public static class UILanguageExtensions
{
    extension(UILanguage language)
    {
        public string TranslationCode(string dalamudLanguage) => language switch
        {
            UILanguage.Automatic => FromDalamud(dalamudLanguage),
            UILanguage.Japanese => "jp",
            UILanguage.Korean => "ko",
            UILanguage.ChineseSimplified => "zh",
            UILanguage.ChineseTraditional => "tw",
            UILanguage.German => "de",
            UILanguage.French => "fr",
            _ => "en"
        };
    }

    public static string FromDalamud(string dalamudLanguage) => dalamudLanguage switch
    {
        "ja" => "jp",
        "ko" or "zh" or "tw" or "de" or "fr" => dalamudLanguage,
        _ => "en"
    };
}

public class UILanguageDisplay(ITranslator<UILanguageDisplay> translator) : IEnumDisplay<UILanguage>
{
    public string Display(UILanguage value) => value switch
    {
        UILanguage.Automatic => translator.T("config.ui.fields.language.options.automatic"),
        UILanguage.Japanese => "Japanese",
        UILanguage.Korean => "Korean",
        UILanguage.ChineseSimplified => "Chinese (Simplified)",
        UILanguage.ChineseTraditional => "Chinese (Traditional)",
        UILanguage.German => "German",
        UILanguage.French => "French",
        _ => "English"
    };
}

public class UILanguageFilter(IDalamudPluginInterface plugin) : IEnumFilter<UILanguage>
{
    private readonly HashSet<UILanguage> shipped = Enum.GetValues<UILanguage>()
        .Where(l => Directory.Exists(Path.Combine(plugin.AssemblyLocation.DirectoryName!, "Translations", l.TranslationCode(string.Empty))))
        .ToHashSet();

    public bool Filter(UILanguage value) =>
        value is UILanguage.Automatic or UILanguage.English
        || (shipped.Contains(value) && CanDraw(SampleText(value)));

    private static string SampleText(UILanguage value) => value switch
    {
        UILanguage.Japanese => "日本語 設定 言語",
        UILanguage.Korean => "한국어 설정 언어",
        UILanguage.ChineseSimplified => "简体中文 设置 语言 自动",
        UILanguage.ChineseTraditional => "繁體中文 說 這 們 裡",
        UILanguage.French => "Français",
        _ => string.Empty
    };

    private static unsafe bool CanDraw(string text)
    {
        ImFontPtr font = ImGui.GetFont();
        foreach (char character in text)
        {
            if (character > 0x7F && font.FindGlyphNoFallback(character) == null)
            {
                return false;
            }
        }

        return true;
    }
}

[Serializable]
[ConfigGroup("ux", GroupOrder = 30, Heading = "plugin", Icon = FontAwesomeIcon.Desktop)]
public class UIConfig : IAutoConfig
{
    [EnumSelect<UILanguage, UILanguageDisplay, UILanguageFilter>(Order = 0, Section = "general")]
    public UILanguage Language { get; set; } = UILanguage.Automatic;

    [Checkbox(Order = 1, Section = "general")]
    public bool OpenOnOccultCrescentEntry { get; set; } = false;

    [Checkbox(Order = 3, Section = "trackers")]
    public bool ShowExperienceTracker { get; set; } = true;

    [JsonIgnore]
    public bool ShowExperienceTrackerGraph => ShowTrackerGraphs;

    [Checkbox(Order = 5, Section = "trackers")]
    public bool ShowCurrencyTracker { get; set; } = true;

    [Checkbox(Order = 6, Section = "trackers")]
    public bool ShowTrackerGraphs { get; set; } = false;

    [JsonIgnore]
    public bool ShowCurrencyTrackerGraph => ShowTrackerGraphs;

    [Checkbox(Order = 7, Section = "trackers")]
    public bool ShowActiveTreasureTracker { get; set; } = true;

    [Checkbox(Order = 2, Section = "general")]
    public bool ShowRewardIcons { get; set; } = true;

    [JsonIgnore]
    public bool ShowDemiatmaDrops => ShowRewardIcons;

    [JsonIgnore]
    public bool ShowNoteDrops => ShowRewardIcons;

    [JsonIgnore]
    public bool ShowSoulShardDrops => ShowRewardIcons;

    [Checkbox(Order = 2, Section = "general")]
    public bool ShowBuffSection { get; set; } = true;

    [Checkbox(Order = 2, Section = "general")]
    public bool ShowBocchiChatPrefix { get; set; } = true;

    public bool UseDalamudTheme
    {
        get => Theme.UseDalamudTheme;
        set => Theme.UseDalamudTheme = value;
    }

    public ThemeChoice SelectedTheme
    {
        get => Theme.Choice;
        set => Theme.Choice = value;
    }

    public bool AnyEventDropsEnabled => ShowDemiatmaDrops || ShowNoteDrops || ShowSoulShardDrops;
}
