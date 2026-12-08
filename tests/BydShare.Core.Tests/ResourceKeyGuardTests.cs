using System.Text.RegularExpressions;
using BydShare.Core.Branding;

namespace BydShare.Core.Tests;

/// <summary>
/// Static guard for the MAUI apps: a missing resource key only fails at runtime (a launch crash on a real phone once),
/// so every key referenced from XAML or code must be declared in that app's App.xaml (or be a Palette colour).
/// </summary>
public class ResourceKeyGuardTests
{
    private static readonly Regex XKey = new("x:Key=\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex XamlRef = new(@"\{(?:StaticResource|DynamicResource)\s+([A-Za-z0-9_.]+)\s*\}", RegexOptions.Compiled);
    private static readonly Regex CodeSetDynamic = new(@"SetDynamicResource\s*\([^;]*?,\s*""([^""]+)""\s*\)", RegexOptions.Compiled);
    private static readonly Regex CodeLookup = new(@"(?:AppStyle|AppResources\.(?:Style|Get))\s*\(\s*""([^""]+)""\s*\)", RegexOptions.Compiled);
    private static readonly Regex LiteralIndexer = new(@"Resources\[\s*""", RegexOptions.Compiled);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "BydShare.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root (BydShare.sln) not found");
    }

    private static IEnumerable<string> Files(string app, string pattern) =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", app), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                        !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    public static IEnumerable<object[]> Apps() => [["BydShare.Sender"], ["BydShare.Receiver"]];

    private static HashSet<string> AppXamlKeys(string app) =>
        XKey.Matches(File.ReadAllText(Path.Combine(RepoRoot(), "src", app, "App.xaml"))).Select(m => m.Groups[1].Value).ToHashSet();

    [Theory]
    [MemberData(nameof(Apps))]
    public void XamlReferences_ResolveToAppXamlKeysOrPaletteColours(string app)
    {
        var known = AppXamlKeys(app).Concat(Palette.Keys).ToHashSet();
        var allKeysDeclaredAnywhereInXaml = Files(app, "*.xaml")
            .SelectMany(f => XKey.Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).ToHashSet();

        int checkedRefs = 0;
        var problems = new List<string>();
        foreach (var file in Files(app, "*.xaml").Where(f => !f.EndsWith("App.xaml")))
        {
            foreach (Match m in XamlRef.Matches(File.ReadAllText(file)))
            {
                checkedRefs++;
                var key = m.Groups[1].Value;
                // page-local resources are fine for XAML references; app-level ones must exist in App.xaml / Palette
                if (!known.Contains(key) && !allKeysDeclaredAnywhereInXaml.Contains(key))
                    problems.Add($"{Path.GetFileName(file)}: {m.Value}");
            }
        }
        Assert.True(checkedRefs > 0, "guard found no XAML resource references: the pattern is probably broken");
        Assert.True(problems.Count == 0, "Unknown resource keys in XAML:\n" + string.Join("\n", problems));
    }

    [Theory]
    [MemberData(nameof(Apps))]
    public void CodeReferences_ResolveToAppXamlKeysOrPaletteColours(string app)
    {
        var known = AppXamlKeys(app).Concat(Palette.Keys).ToHashSet();
        int checkedRefs = 0;
        var problems = new List<string>();
        foreach (var file in Files(app, "*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (var regex in new[] { CodeSetDynamic, CodeLookup })
                foreach (Match m in regex.Matches(text))
                {
                    checkedRefs++;
                    if (!known.Contains(m.Groups[1].Value)) problems.Add($"{Path.GetFileName(file)}: {m.Value}");
                }
        }
        Assert.True(checkedRefs > 0, "guard found no code resource references: the pattern is probably broken");
        Assert.True(problems.Count == 0, "Unknown resource keys in code:\n" + string.Join("\n", problems));
    }

    [Theory]
    [MemberData(nameof(Apps))]
    public void NoLiteralResourceIndexers_AreUsedAnywhere(string app)
    {
        var offenders = Files(app, "*.cs")
            .Where(f => LiteralIndexer.IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .ToList();
        Assert.True(offenders.Count == 0,
            "Indexing a Resources dictionary by a literal key throws KeyNotFoundException when the key is not in that dictionary " +
            "(it crashed the app on launch). Use AppResources.Style/Get instead. Offenders: " + string.Join(", ", offenders));
    }

    [Theory]
    [MemberData(nameof(Apps))]
    public void AppXaml_DeclaresTheSharedStyles(string app)
    {
        var keys = AppXamlKeys(app);
        foreach (var required in new[] { "Heading", "Muted", "Card", "SoftButton" }) Assert.Contains(required, keys);
    }

    [Fact]
    public void GuardCatchesTheOriginalBug()
    {
        Assert.Matches(LiteralIndexer, "Style = (Style)Resources[\"Muted\"]");
        Assert.DoesNotMatch(LiteralIndexer, "Resources[key] = Color.FromArgb(hex)");
    }
}
