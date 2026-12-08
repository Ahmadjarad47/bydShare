using Microsoft.Maui.Controls.Shapes;

namespace BydShare.Sender.Controls;

/// <summary>One line of the readiness checklist: icon, title, state text, and a fix button when something is missing.</summary>
public sealed class ReadinessRow : Grid
{
    private readonly IconView _stateIcon = new() { WidthRequest = 20, HeightRequest = 20, VerticalOptions = LayoutOptions.Center };
    private readonly Label _title = new() { FontFamily = "PlexSemi", FontSize = 15, LineBreakMode = LineBreakMode.WordWrap };
    private readonly Label _detail = new() { FontSize = 12, LineBreakMode = LineBreakMode.WordWrap };
    private readonly Button _fix = new()
    {
        Text = "إصلاح", HeightRequest = 44, CornerRadius = 12, FontSize = 13, Padding = new Thickness(14, 0),
        VerticalOptions = LayoutOptions.Center, FontFamily = "PlexSemi",
    };

    public event EventHandler? FixClicked;

    public ReadinessRow(string glyph, string title)
    {
        ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)];
        ColumnSpacing = 12;
        Padding = new Thickness(0, 6);
        MinimumHeightRequest = 56;

        var icon = new IconView { Glyph = glyph, WidthRequest = 22, HeightRequest = 22, VerticalOptions = LayoutOptions.Center };
        icon.SetDynamicResource(IconView.TintProperty, "TextMuted");
        _title.Text = title;
        _title.SetDynamicResource(Label.TextColorProperty, "TextMain");
        _detail.SetDynamicResource(Label.TextColorProperty, "TextMuted");
        _fix.SetDynamicResource(VisualElement.BackgroundColorProperty, "AccentSoft");
        _fix.SetDynamicResource(Button.TextColorProperty, "TextMain");
        _fix.Clicked += (_, e) => FixClicked?.Invoke(this, e);

        var text = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center, Children = { _title, _detail } };
        var trailing = new HorizontalStackLayout { Spacing = 10, VerticalOptions = LayoutOptions.Center, Children = { _stateIcon, _fix } };

        Children.Add(icon); SetColumn((BindableObject)icon, 0);
        Children.Add(text); SetColumn((BindableObject)text, 1);
        Children.Add(trailing); SetColumn((BindableObject)trailing, 2);
    }

    /// <summary>Shows a green check (ok) or an amber alert with a fix button.</summary>
    public void SetState(bool ok, string okText, string fixText)
    {
        _detail.Text = ok ? okText : fixText;
        _stateIcon.Glyph = ok ? "check" : "alert";
        _stateIcon.SetDynamicResource(IconView.TintProperty, ok ? "Success" : "Warning");
        _fix.IsVisible = !ok;
    }
}
