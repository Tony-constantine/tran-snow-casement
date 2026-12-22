using System.Windows;
using System.Windows.Media;

namespace TranSnowCasement.Controls;

// Same six fractal silhouettes as the Prism prototype, in its 1600 × 450 crop.
// Build once, then scale frozen geometries on resize without stretching a bitmap.
public sealed class RidgeArt : FrameworkElement
{
    private static readonly Geometry[] Layers = MakeLayers();

    public static readonly DependencyProperty PeakProperty = DependencyProperty.Register(
        nameof(Peak), typeof(Brush), typeof(RidgeArt), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DeepProperty = DependencyProperty.Register(
        nameof(Deep), typeof(Brush), typeof(RidgeArt), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush Peak { get => (Brush)GetValue(PeakProperty); set => SetValue(PeakProperty, value); }
    public Brush Deep { get => (Brush)GetValue(DeepProperty); set => SetValue(DeepProperty, value); }

    private static Geometry[] MakeLayers()
    {
        var random = new Random(483);
        var layers = new Geometry[6];
        for (int i = 0; i < layers.Length; i++)
        {
            var shape = new StreamGeometry();
            using (var ctx = shape.Open())
            {
                void Ridge(double x, double y, double right, double end, double roughness)
                {
                    if (right - x < 5) { ctx.LineTo(new Point(x,y),false,false); return; }
                    var mid = (x + right) / 2;
                    var top = (y + end) / 2 + (random.NextDouble() - .5) * roughness;
                    Ridge(x, y, mid, top, roughness * .57);
                    Ridge(mid, top, right, end, roughness * .57);
                }
                ctx.BeginFigure(new Point(0, 510), true, true);
                double y = -90 + i * 85;
                for (int x = 0; x < 1600; x += 200)
                {
                    var next = -60 + i * 80 + 155 * Math.Sin((x+200) * Math.PI/1600) + (random.NextDouble()-.5)*210;
                    Ridge(x,y,x+200,next,95);
                    y = next;
                }
                ctx.LineTo(new Point(1600,y),false,false);
                ctx.LineTo(new Point(1600,510),false,false);
            }
            shape.Freeze();
            layers[i] = shape;
        }
        return layers;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 1 || ActualHeight < 1 || Opacity == 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(0,-16,ActualWidth,ActualHeight+16),14,14));
        dc.PushTransform(new ScaleTransform(ActualWidth / 1600,ActualHeight / 450));
        for (int i = 0; i < Layers.Length; i++)
        {
            dc.PushOpacity(.45+i*.11);
            dc.DrawGeometry(i < 3 ? Peak : Deep, null, Layers[i]);
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();
    }
}
