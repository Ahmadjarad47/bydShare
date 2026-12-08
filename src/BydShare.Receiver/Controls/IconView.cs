using BydShare.Core.Branding;
using Microsoft.Maui.Controls.Shapes;

namespace BydShare.Receiver.Controls;

/// <summary>A themeable line icon: a stroke-only vector drawn from <see cref="IconPaths"/> (no font or bitmap).</summary>
public class IconView : ContentView
{
    private static readonly PathGeometryConverter Converter = new();
    private readonly Microsoft.Maui.Controls.Shapes.Path _path = new()
    {
        StrokeThickness = 1.9,
        StrokeLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
        Aspect = Stretch.Uniform,
        Stroke = new SolidColorBrush(Colors.Gray),
    };

    public static readonly BindableProperty GlyphProperty = BindableProperty.Create(
        nameof(Glyph), typeof(string), typeof(IconView), "",
        propertyChanged: (b, _, n) => ((IconView)b).ApplyGlyph((string)n));

    public static readonly BindableProperty TintProperty = BindableProperty.Create(
        nameof(Tint), typeof(Color), typeof(IconView), Colors.Gray,
        propertyChanged: (b, _, n) => ((IconView)b)._path.Stroke = new SolidColorBrush((Color)n));

    public IconView()
    {
        WidthRequest = 22;
        HeightRequest = 22;
        Content = _path;
    }

    /// <summary>Icon name, e.g. "cast" or "home" (see <see cref="IconPaths.Names"/>).</summary>
    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public Color Tint
    {
        get => (Color)GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    private void ApplyGlyph(string name)
    {
        if (!IconPaths.TryGet(name, out var data)) return;
        _path.Data = (Geometry?)Converter.ConvertFromInvariantString(data);
    }
}
