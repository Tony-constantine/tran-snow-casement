using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using TranSnowCasement.Services;

namespace TranSnowCasement.Controls;

public sealed class PanelLight : FrameworkElement
{
    private UIElement? _host;
    private Point? _center;

    public PanelLight()
    {
        Loaded += (_, _) =>
        {
            if (Parent is not UIElement host || _host != null) return;
            _host = host;
            host.MouseMove += Track;
            host.MouseLeave += ClearLight;
        };
        Unloaded += (_, _) =>
        {
            if (_host == null) return;
            _host.MouseMove -= Track;
            _host.MouseLeave -= ClearLight;
            _host = null;
            _center = null;
        };
    }

    private void Track(object sender, MouseEventArgs e)
    {
        if (!ThemeService.FollowLight || !ThemeService.Motion) { ClearLight(sender, e); return; }
        _center = e.GetPosition(this);
        InvalidateVisual();
    }

    private void ClearLight(object sender, MouseEventArgs e)
    {
        if (!_center.HasValue) return;
        _center = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_center is not Point center || TryFindResource("AppAccentBrush") is not SolidColorBrush accent) return;
        var color = accent.Color;
        color.A = 16;
        var brush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute, Center = center, GradientOrigin = center,
            RadiusX = 235, RadiusY = 235
        };
        brush.GradientStops.Add(new GradientStop(color, 0));
        color.A = 0;
        brush.GradientStops.Add(new GradientStop(color, 1));
        dc.DrawRoundedRectangle(brush, null, new Rect(RenderSize), 15, 15);
    }
}
