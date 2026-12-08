using BydShare.Core.Branding;

namespace BydShare.Core.Tests;

public class IconPathsTests
{
    [Fact]
    public void EveryIcon_IsAnSvgPath_StartingWithAMoveTo()
    {
        Assert.NotEmpty(IconPaths.Names);
        foreach (var name in IconPaths.Names)
            Assert.StartsWith("M", IconPaths.Get(name));
    }

    [Theory]
    [InlineData("back")]
    [InlineData("home")]
    [InlineData("apps")]
    [InlineData("volume-up")]
    [InlineData("volume-down")]
    [InlineData("keyboard")]
    [InlineData("settings")]
    [InlineData("copy")]
    [InlineData("check")]
    [InlineData("alert")]
    public void IconsUsedByTheUi_Exist(string name) => Assert.True(IconPaths.TryGet(name, out _));

    [Fact]
    public void UnknownIcon_ThrowsWithItsName()
    {
        var ex = Assert.Throws<KeyNotFoundException>(() => IconPaths.Get("nope"));
        Assert.Contains("nope", ex.Message);
        Assert.False(IconPaths.TryGet("nope", out _));
    }

    [Fact]
    public void Paths_UseOnlyCharactersValidInSvgPathData()
    {
        foreach (var name in IconPaths.Names)
            Assert.Matches(@"^[MmLlHhVvCcSsQqTtAaZz0-9eE\s,.\-]+$", IconPaths.Get(name));
    }
}

public class PaletteTests
{
    [Fact]
    public void LightAndDark_DefineTheSameKeys() =>
        Assert.Equal(Palette.For(false).Keys.OrderBy(k => k), Palette.For(true).Keys.OrderBy(k => k));

    [Fact]
    public void EveryValue_IsAHexColour()
    {
        foreach (var dark in new[] { false, true })
            foreach (var (key, value) in Palette.For(dark))
                Assert.Matches("^#[0-9A-Fa-f]{6}$", value);
    }

    [Fact]
    public void HeroStaysForestGreen_InBothThemes() =>
        Assert.Equal(Palette.For(false)["Hero"], Palette.For(true)["Hero"]);

    [Theory]
    [InlineData("Bg")]
    [InlineData("Surface")]
    [InlineData("TextMain")]
    [InlineData("Primary")]
    [InlineData("Accent")]
    [InlineData("Danger")]
    public void KeysUsedByTheUi_Exist(string key) => Assert.Contains(key, Palette.Keys);
}

public class IconPathsSharedWithWebTests
{
    [Fact]
    public void CSharpIconTable_MatchesTheWebJson()
    {
        var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "icon-paths.json"))).RootElement;
        var web = json.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);

        Assert.Equal(web.Keys.OrderBy(k => k), IconPaths.Names.OrderBy(k => k));
        foreach (var (name, path) in web) Assert.Equal(path, IconPaths.Get(name));
    }
}
