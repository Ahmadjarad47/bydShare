using Microsoft.Maui.Controls.Shapes;

namespace BydShare.Receiver.Controls;

/// <summary>A car-sized (at least 64 px) control-bar button: line icon above a short label.</summary>
public sealed class BarButton : Border
{
    private readonly IconView _icon = new() { WidthRequest = 26, HeightRequest = 26, HorizontalOptions = LayoutOptions.Center };
    private readonly Label _caption = new() { FontSize = 12, HorizontalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.NoWrap };

    public event EventHandler? Clicked;

    public BarButton()
    {
        MinimumWidthRequest = 72;
        HeightRequest = 68;
        Padding = new Thickness(8, 8);
        StrokeThickness = 0;
        BackgroundColor = Colors.Transparent;
        StrokeShape = new RoundRectangle { CornerRadius = 22 };

        _icon.SetDynamicResource(IconView.TintProperty, "OnHero");
        _caption.SetDynamicResource(Label.TextColorProperty, "OnHero");
        Content = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center, Children = { _icon, _caption } };

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => Clicked?.Invoke(this, EventArgs.Empty);
        GestureRecognizers.Add(tap);
    }

    public string Glyph { get => _icon.Glyph; set => _icon.Glyph = value; }

    public string Caption { get => _caption.Text; set => _caption.Text = value; }
}
