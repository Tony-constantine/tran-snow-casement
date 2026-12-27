using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using TranSnowCasement.Services;

namespace TranSnowCasement.Controls;

/// <summary>Two moving foci in a 13 × 5 matrix. No animation work while hidden.</summary>
public sealed class GenerationDots : FrameworkElement
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(33)
    };

    public GenerationDots()
    {
        Width = 156;
        Height = 60;
        _timer.Tick += (_, _) => { if (!ThemeService.Motion) _timer.Stop(); InvalidateVisual(); };
        IsVisibleChanged += (_, _) => Refresh();
        Loaded += (_, _) => Refresh();
        Unloaded += (_, _) => _timer.Stop();
    }

    public void Refresh()
    {
        _timer.IsEnabled = IsVisible && IsLoaded && ThemeService.Motion;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var accent = (Brush)FindResource("AppAccentBrush");
        var t = ThemeService.Motion ? Environment.TickCount64 * .004 : 0;
        var x = 56 * Math.Sin(t * .7);
        var y = 17 * Math.Cos(t * 1.1);
        var x2 = 47 * Math.Sin(2 - t * 1.2);
        var y2 = 24 * Math.Cos(1.5 + t * .8);
        static double Glow(double a, double b) =>
            Math.Pow(Math.Max(0, 1 - Math.Sqrt(a * a + b * b) / 64), 1.4);
        for (var i = -6; i <= 6; i++)
        for (var j = -2; j <= 2; j++)
        {
            var level = Math.Min(1, Glow(i * 12 - x, j * 12 - y) + .75 * Glow(i * 12 - x2, j * 12 - y2));
            var radius = 1.85 + 2 * level;
            dc.PushOpacity(.18 + .78 * level);
            dc.DrawEllipse(accent, null, new Point(78 + 12 * i, 30 + 12 * j), radius, radius);
            dc.Pop();
        }
    }
}
