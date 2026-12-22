using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TranSnowCasement.Services;

namespace TranSnowCasement.Controls;

public enum Elevation { Flat, Low, Panel, Floating, Window, Action, Shell }

// A background-only shadow. Drawing the outline separately keeps text and icons
// out of WPF's effect bitmap, including while the editor scrolls or streams text.
public sealed class DepthBorder : Border
{
    private const FrameworkPropertyMetadataOptions Repaint = FrameworkPropertyMetadataOptions.AffectsRender;
    public static readonly DependencyProperty LevelProperty = DependencyProperty.RegisterAttached(
        nameof(Level), typeof(Elevation), typeof(DepthBorder), new FrameworkPropertyMetadata(Elevation.Flat, Repaint));
    public static Elevation GetLevel(DependencyObject target) => (Elevation)target.GetValue(LevelProperty);
    public static void SetLevel(DependencyObject target, Elevation value) => target.SetValue(LevelProperty, value);
    public Elevation Level { get => GetLevel(this); set => SetLevel(this, value); }

    private static readonly DependencyProperty PaletteProperty = DependencyProperty.Register(
        "Palette", typeof(ShadowPalette), typeof(DepthBorder), new FrameworkPropertyMetadata(null, Repaint));
    public static readonly DependencyProperty HotProperty = DependencyProperty.Register(
        nameof(Hot), typeof(bool), typeof(DepthBorder), new FrameworkPropertyMetadata(false, Repaint));
    public bool Hot { get => (bool)GetValue(HotProperty); set => SetValue(HotProperty, value); }

    public DepthBorder()
    {
        SetResourceReference(PaletteProperty, "AppShadows");
        IsEnabledChanged += (_, _) => InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Level != Elevation.Flat && IsEnabled && !SystemParameters.HighContrast &&
            GetValue(PaletteProperty) is ShadowPalette { Options.Layered: true, Options.Strength: > 0 } palette &&
            RenderSize.Width > 0 && RenderSize.Height > 0)
        {
            var level = Level switch {
                Elevation.Low when Hot => 2,
                Elevation.Action => 3,
                Elevation.Shell => 4,
                _ => (int)Level
            };
            DrawShadow(dc, palette.Layers(level, Level == Elevation.Action, Hot));
        }
        base.OnRender(dc);
    }

    // Equal-probability slices of a normal distribution. Each rounded silhouette
    // integrates one slice. A finite footprint is required on the layered HWND.
    private static readonly double[] Samples = [-1.96,-1.44,-1.15,-.93,-.76,-.60,-.45,-.32,-.19,-.063,
        .063,.19,.32,.45,.60,.76,.93,1.15,1.44,1.96];

    private void DrawShadow(DrawingContext dc, ShadowPalette.Layer[] layers)
    {
        var box = new Rect(RenderSize);
        var radius = Math.Min(CornerRadius.TopLeft, Math.Min(ActualWidth, ActualHeight)/2);
        var outside = box;
        outside.Inflate(70,70);
        dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(outside),
            new RectangleGeometry(box, radius, radius)));
        foreach (var layer in layers)
        {
            if (layer.Alpha <= 0) continue;
            // Compress the falloff at the window edge; controls use the full geometry.
            double scale = Level == Elevation.Shell ? .24 : 1;
            var ink = new SolidColorBrush(layer.Ink) { Opacity = 1 - Math.Pow(1-layer.Alpha, 1d/Samples.Length) };
            ink.Freeze();
            foreach (var q in Samples)
            {
                double grow = scale * (layer.Spread + q * layer.Blur / 2);
                double y = scale * layer.Y;
                if (grow + y <= 0) continue;
                var rect = box;
                rect.Inflate(grow, grow);
                if (rect.IsEmpty) continue;
                rect.Offset(0,y);
                var r = Math.Max(0,radius+grow);
                dc.DrawRoundedRectangle(ink,null,rect,r,r);
            }
        }
        dc.Pop();
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) =>
        new Rect(RenderSize).Contains(hit.HitPoint) ? base.HitTestCore(hit) : null;
}
