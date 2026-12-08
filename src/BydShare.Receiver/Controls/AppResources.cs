namespace BydShare.Receiver.Controls;

/// <summary>
/// The only sanctioned way to read an app-level resource from code. A page's own Resources dictionary does not
/// contain the styles declared in App.xaml, and indexing it by key throws KeyNotFoundException,
/// which crashed the app on launch once. <c>TryGetValue</c> on the application dictionary is safe and returns null
/// when the key is missing. (ResourceKeyGuardTests fails the build on any literal-key indexer on a Resources dictionary.)
/// </summary>
public static class AppResources
{
    public static Style? Style(string key) => Get(key) as Style;

    public static object? Get(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true ? value : null;
}
