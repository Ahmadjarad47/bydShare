namespace BydShare.Core.Branding;

/// <summary>
/// The raad-ui colour tokens (forest green + wheat gold on warm off-white) for the MAUI apps, light and dark.
/// Keys are the resource names used in XAML via DynamicResource.
/// </summary>
public static class Palette
{
    private static readonly Dictionary<string, string> Light = new()
    {
        ["Bg"] = "#F5F4EF", ["Surface"] = "#FFFFFF", ["Surface2"] = "#FAF9F5", ["Border"] = "#E4E0D3",
        ["TextMain"] = "#1C1F1E", ["TextMuted"] = "#5F6662", ["TextSubtle"] = "#8A8F8B",
        ["Primary"] = "#054239", ["OnPrimary"] = "#FFFFFF", ["PrimarySoft"] = "#E1EDEA",
        ["Accent"] = "#B9A779", ["AccentSoft"] = "#EDEBE0",
        ["Success"] = "#2F7A5C", ["SuccessSoft"] = "#E2F1EA",
        ["Warning"] = "#A8741A", ["WarningSoft"] = "#F8EED8",
        ["Danger"] = "#9B2C3A", ["DangerSoft"] = "#F4E3E5",
        ["Hero"] = "#054239", ["OnHero"] = "#F7F6F1", ["HeroAccent"] = "#D9B26F",
    };

    private static readonly Dictionary<string, string> Dark = new()
    {
        ["Bg"] = "#0B1514", ["Surface"] = "#111E1C", ["Surface2"] = "#142321", ["Border"] = "#22332F",
        ["TextMain"] = "#E8ECE9", ["TextMuted"] = "#A3B0AB", ["TextSubtle"] = "#75837E",
        ["Primary"] = "#5A9B8F", ["OnPrimary"] = "#04211E", ["PrimarySoft"] = "#1A302D",
        ["Accent"] = "#C9B98C", ["AccentSoft"] = "#26261F",
        ["Success"] = "#5CB38E", ["SuccessSoft"] = "#17302A",
        ["Warning"] = "#D9A24A", ["WarningSoft"] = "#302717",
        ["Danger"] = "#E07A86", ["DangerSoft"] = "#33191D",
        ["Hero"] = "#054239", ["OnHero"] = "#F7F6F1", ["HeroAccent"] = "#D9B26F",
    };

    public static IReadOnlyDictionary<string, string> For(bool dark) => dark ? Dark : Light;

    public static IReadOnlyCollection<string> Keys => Light.Keys;
}
