using BydShare.Core;
using BydShare.Core.Branding;
using BydShare.Protocol;
using BydShare.Sender.Cast;
using BydShare.Sender.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace BydShare.Sender;

public partial class MainPage : ContentPage
{
    private static readonly (string Label, QualityPreset Value)[] Qualities =
    [
        ("تلقائي", QualityPreset.Auto), ("عالية", QualityPreset.High),
        ("متوازنة", QualityPreset.Balanced), ("توفير", QualityPreset.Saver),
    ];

    private static readonly (string Label, int Minutes)[] AutoStops =
    [
        ("بدون", 0), ("5 دقائق", 5), ("10 دقائق", 10), ("30 دقيقة", 30),
    ];

    private readonly ICastController _cast;
    private readonly ReadinessRow _touchRow = new("touch", "التحكم باللمس");
    private readonly ReadinessRow _notificationRow = new("bell", "الإشعارات");
    private readonly ReadinessRow _overlayRow = new("layers", "الظهور فوق التطبيقات");
    private readonly ReadinessRow _audioRow = new("volume-up", "إذن الصوت");
    private readonly ReadinessRow _batteryRow = new("bolt", "عدم إيقاف التطبيق في الخلفية");
    private readonly ReadinessRow _keepAliveRow = new("layers", "حماية من التنظيف (Xiaomi)");
    private bool _refreshing;

    public MainPage(ICastController cast)
    {
        InitializeComponent();
        _cast = cast;

        QualityPicker.ItemsSource = Qualities.Select(q => q.Label).ToList();
        AutoStopPicker.ItemsSource = AutoStops.Select(a => a.Label).ToList();

        _touchRow.FixClicked += (_, _) => _cast.OpenAccessibilitySettings();
        _notificationRow.FixClicked += (_, _) => _cast.OpenNotificationSettings();
        _overlayRow.FixClicked += (_, _) => _cast.OpenOverlaySettings();
        _audioRow.FixClicked += (_, _) => _cast.RequestAudioPermission();
        _batteryRow.FixClicked += (_, _) => _cast.RequestIgnoreBatteryOptimizations();
        _keepAliveRow.FixClicked += (_, _) => _cast.OpenAutostartSettings();
        foreach (var row in new[] { _touchRow, _notificationRow, _overlayRow, _audioRow, _batteryRow, _keepAliveRow }) ReadinessList.Add(row);

        Refresh();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _cast.StateChanged += OnStateChanged;
        Refresh(); // also re-checks permissions after returning from system settings
    }

    protected override void OnDisappearing()
    {
        _cast.StateChanged -= OnStateChanged;
        base.OnDisappearing();
    }

    private void OnStateChanged() => MainThread.BeginInvokeOnMainThread(Refresh);

    // ---- actions ----

    private void OnToggleClicked(object? sender, EventArgs e)
    {
        if (_cast.State is CastState.WaitingForClient or CastState.Streaming) _cast.Stop();
        else _cast.Start();
    }

    private void OnAppInfoClicked(object? sender, EventArgs e) => _cast.OpenAppInfo();

    private void OnSettingsToggleTapped(object? sender, TappedEventArgs e)
    {
        SettingsPanel.IsVisible = !SettingsPanel.IsVisible;
        SettingsChevron.Glyph = SettingsPanel.IsVisible ? "chevron-up" : "chevron-down";
        SettingsToggleText.Text = SettingsPanel.IsVisible ? "إخفاء" : "عرض";
    }

    private void OnAudioToggled(object? sender, ToggledEventArgs e) { if (!_refreshing) _cast.AudioEnabled = e.Value; }
    private void OnListenToggled(object? sender, ToggledEventArgs e) { if (!_refreshing) _cast.ListenOnLaunch = e.Value; }
    private void OnLandscapeToggled(object? sender, ToggledEventArgs e) { if (!_refreshing) _cast.ForceLandscape = e.Value; }
    private void OnAwakeToggled(object? sender, ToggledEventArgs e) { if (!_refreshing) _cast.KeepAwake = e.Value; }

    private void OnQualityChanged(object? sender, EventArgs e)
    {
        if (!_refreshing && QualityPicker.SelectedIndex >= 0) _cast.Quality = Qualities[QualityPicker.SelectedIndex].Value;
    }

    private void OnAutoStopChanged(object? sender, EventArgs e)
    {
        if (!_refreshing && AutoStopPicker.SelectedIndex >= 0) _cast.AutoStopMinutes = AutoStops[AutoStopPicker.SelectedIndex].Minutes;
    }

    // ---- rendering ----

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            RenderHero();
            RenderConnection();
            RenderReadiness();

            AudioSwitch.IsToggled = _cast.AudioEnabled;
            ListenSwitch.IsToggled = _cast.ListenOnLaunch;
            QualityPicker.SelectedIndex = Array.FindIndex(Qualities, q => q.Value == _cast.Quality);
            AutoStopPicker.SelectedIndex = Array.FindIndex(AutoStops, a => a.Minutes == _cast.AutoStopMinutes);
            LandscapeSwitch.IsToggled = _cast.ForceLandscape;
            AwakeSwitch.IsToggled = _cast.KeepAwake;
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void RenderHero()
    {
        var state = _cast.State;
        bool projecting = state is CastState.WaitingForClient or CastState.Streaming;
        StatusLabel.Text = _cast.StatusMessage;
        StatusHint.Text = state switch
        {
            CastState.Streaming => "البث يعمل الآن",
            CastState.WaitingForClient => "بانتظار اتصال شاشة السيارة",
            CastState.Listening => "افتح تطبيق الشاشة في السيارة",
            _ => "اضغط «ابدأ البث» للبدء",
        };
        StateIcon.Glyph = state switch
        {
            CastState.Streaming => "check",
            CastState.Listening => "wifi",
            _ => "cast",
        };
        ToggleButton.Text = projecting ? "أوقف البث" : "ابدأ البث";
    }

    private void RenderConnection()
    {
        ConnectionRows.Children.Clear();
        var addresses = _cast.GetLocalAddresses();
        if (addresses.Count == 0)
        {
            ConnectionRows.Add(new Label { Text = "لا يوجد اتصال شبكة — فعّل الهوتسبوت", Style = AppResources.Style("Muted") });
            return;
        }

        var labeled = NetworkLabels.Describe(addresses.Select(NetworkLabels.ParseEntry).OfType<(string, string)>());
        if (labeled.Count == 0)
        {
            ConnectionRows.Add(new Label { Text = "لا يوجد اتصال شبكة — فعّل الهوتسبوت", Style = AppResources.Style("Muted") });
            return;
        }

        foreach (var address in labeled)
        {
            var heading = new Label { Text = address.Label, FontFamily = "PlexSemi", FontSize = 14, Margin = new Thickness(0, 8, 0, 0) };
            heading.SetDynamicResource(Label.TextColorProperty, "Primary");
            ConnectionRows.Add(heading);
            ConnectionRows.Add(CopyRow("عنوان الجوال", $"{address.Ip}:{ProtocolConstants.DefaultPort}"));
            ConnectionRows.Add(CopyRow("نسخة الويب (https)", $"https://{address.Ip}:{ProtocolConstants.WebSecurePort}"));
            ConnectionRows.Add(CopyRow("نسخة الويب (http)", $"http://{address.Ip}:{ProtocolConstants.WebPort}"));
        }
    }

    private void RenderReadiness()
    {
        _touchRow.SetState(_cast.IsAccessibilityEnabled, "مفعّل — يمكن التحكم من الشاشة", "فعّل خدمة BydShare");
        _notificationRow.SetState(_cast.NotificationsEnabled, "مفعّلة — يظهر إشعار البدء", "متوقفة — لن يظهر «اضغط لبدء البث»");
        _overlayRow.SetState(_cast.CanDrawOverlays, "مفعّل", "مطلوب للوضع الأفقي وفتح التطبيقات");
        _audioRow.SetState(_cast.AudioPermissionGranted, "ممنوح — الصوت على الشاشة جاهز", "اسمح بالتسجيل لنقل الصوت");

        _batteryRow.SetState(_cast.IgnoringBatteryOptimizations, "بلا قيود — لن يُوقف النظام التطبيق", "اسمح بالعمل في الخلفية دون قيود البطارية");
        _keepAliveRow.IsVisible = _cast.NeedsKeepAliveGuide;
        if (_cast.NeedsKeepAliveGuide)
            _keepAliveRow.SetNeutral("قفل التطبيق بقائمة التطبيقات الأخيرة + التشغيل التلقائي + البطارية: بلا قيود", "فتح");

        bool touchOk = _cast.IsAccessibilityEnabled;
        RestrictedHint.IsVisible = !touchOk;
        AppInfoButton.IsVisible = !touchOk;
    }

    /// <summary>Label + LTR value + a 48 px copy button that confirms with a check mark.</summary>
    private View CopyRow(string label, string value)
    {
        var icon = new IconView { Glyph = "copy", WidthRequest = 20, HeightRequest = 20, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        icon.SetDynamicResource(IconView.TintProperty, "Primary");

        var button = new Border
        {
            WidthRequest = 48, HeightRequest = 48, StrokeThickness = 0, Content = icon,
            StrokeShape = new RoundRectangle { CornerRadius = 12 }, VerticalOptions = LayoutOptions.Center,
        };
        button.SetDynamicResource(VisualElement.BackgroundColorProperty, "PrimarySoft");
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            await Clipboard.Default.SetTextAsync(value);
            icon.Glyph = "check";
            await Task.Delay(1200);
            icon.Glyph = "copy";
        };
        button.GestureRecognizers.Add(tap);

        var title = new Label { Text = label, Style = AppResources.Style("Muted") };
        var text = new Label { Text = value, FontFamily = "PlexSemi", FontSize = 15, FlowDirection = FlowDirection.LeftToRight, HorizontalTextAlignment = TextAlignment.Start };
        var grid = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 8 };
        grid.Add(new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center, Children = { title, text } }, 0);
        grid.Add(button, 1);
        return grid;
    }
}
