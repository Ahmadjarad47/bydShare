namespace BydShare.Core.Branding;

/// <summary>
/// Line icons (Lucide style: 24x24 box, stroke about 1.9, round caps) as SVG path data. One source for the two
/// MAUI apps; the web app keeps the same set in <c>web/src/app/shared/icons.ts</c>.
/// </summary>
public static class IconPaths
{
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["back"] = "M5 12h14M12 5l7 7-7 7",
        ["home"] = "M3 11l9-8 9 8M5 10v10h5v-6h4v6h5V10",
        ["apps"] = "M3 3h7v7H3zM14 3h7v7h-7zM14 14h7v7h-7zM3 14h7v7H3z",
        ["volume-down"] = "M11 5L6 9H2v6h4l5 4V5zM15.5 8.5a5 5 0 0 1 0 7",
        ["volume-up"] = "M11 5L6 9H2v6h4l5 4V5zM15.5 8.5a5 5 0 0 1 0 7M18.5 5.5a9 9 0 0 1 0 13",
        ["keyboard"] = "M2 6h20v12H2zM6 10h.01M10 10h.01M14 10h.01M18 10h.01M7 14h10",
        ["fullscreen"] = "M8 3H5a2 2 0 0 0-2 2v3M21 8V5a2 2 0 0 0-2-2h-3M3 16v3a2 2 0 0 0 2 2h3M16 21h3a2 2 0 0 0 2-2v-3",
        ["settings"] = "M4 21v-7M4 10V3M12 21v-9M12 8V3M20 21v-5M20 12V3M1 14h6M9 8h6M17 16h6",
        ["close"] = "M18 6L6 18M6 6l12 12",
        ["copy"] = "M8 8h12v12H8zM4 16V4h12",
        ["check"] = "M20 6L9 17l-5-5",
        ["alert"] = "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20zM12 8v4M12 16h.01",
        ["cast"] = "M2 8V6a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-6M2 12a9 9 0 0 1 8 8M2 16a5 5 0 0 1 4 4M2 20h.01",
        ["wifi"] = "M5 12.55a11 11 0 0 1 14 0M8.5 16.05a6 6 0 0 1 7 0M12 20h.01M1.42 9a16 16 0 0 1 21.16 0",
        ["phone"] = "M7 2h10a1 1 0 0 1 1 1v18a1 1 0 0 1-1 1H7a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1zM12 18h.01",
        ["play"] = "M6 3l14 9-14 9V3z",
        ["stop"] = "M6 6h12v12H6z",
        ["bell"] = "M18 8a6 6 0 0 0-12 0c0 7-3 9-3 9h18s-3-2-3-9M13.73 21a2 2 0 0 1-3.46 0",
        ["layers"] = "M12 2L2 7l10 5 10-5-10-5zM2 17l10 5 10-5M2 12l10 5 10-5",
        ["touch"] = "M18 11V6a2 2 0 0 0-4 0M14 10V4a2 2 0 0 0-4 0v2M10 10.5V6a2 2 0 0 0-4 0v8M18 8a2 2 0 1 1 4 0v6a8 8 0 0 1-8 8h-2c-2.8 0-4.5-.86-5.99-2.34l-3.6-3.6a2 2 0 0 1 2.83-2.82L7 15",
        ["link"] = "M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71",
        ["bolt"] = "M13 2L3 14h9l-1 8 10-12h-9l1-8z",
        ["chevron-down"] = "M6 9l6 6 6-6",
        ["chevron-up"] = "M18 15l-6-6-6 6",
    };

    public static IReadOnlyCollection<string> Names => Paths.Keys;

    public static string Get(string name) =>
        Paths.TryGetValue(name, out var path) ? path : throw new KeyNotFoundException($"Unknown icon '{name}'");

    public static bool TryGet(string name, out string path) => Paths.TryGetValue(name, out path!);
}
