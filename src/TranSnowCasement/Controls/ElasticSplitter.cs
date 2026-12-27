using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TranSnowCasement.Services;

namespace TranSnowCasement.Controls;

public sealed class ElasticSplitter : GridSplitter
{
    private static readonly DependencyProperty PullProperty = DependencyProperty.Register(
        "Pull", typeof(double), typeof(ElasticSplitter),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    private double Pull => (double)GetValue(PullProperty);
    private Point _last;

    public ElasticSplitter()
    {
        DragStarted += (_, _) => _last = Mouse.GetPosition(Parent as IInputElement);
        DragDelta += (_, _) =>
        {
            var current = Mouse.GetPosition(Parent as IInputElement);
            var delta = ResizeDirection == GridResizeDirection.Columns ? current.X - _last.X : current.Y - _last.Y;
            _last = current;
            if (ThemeService.Motion && delta != 0)
                BeginAnimation(PullProperty, new DoubleAnimation(Pull, Math.Clamp(delta, -6, 6),
                    TimeSpan.FromMilliseconds(55)));
        };
        DragCompleted += (_, _) =>
        {
            if (!ThemeService.Motion) BeginAnimation(PullProperty, null);
            else BeginAnimation(PullProperty, new DoubleAnimation(Pull, 0, TimeSpan.FromMilliseconds(290))
            {
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .7 },
                FillBehavior = FillBehavior.Stop
            });
            InvalidateVisual();
        };
        MouseEnter += (_, _) => InvalidateVisual();
        MouseLeave += (_, _) => InvalidateVisual();
        IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var column = ResizeDirection == GridResizeDirection.Columns;
        double reach = 18 + Math.Abs(Pull);
        Point At(double x, double y) => column ? new(ActualWidth/2 + x, ActualHeight/2 + y)
            : new(ActualWidth/2 + 60 + y, ActualHeight/2 + x);
        var curve = new StreamGeometry();
        using (var ctx = curve.Open())
        {
            ctx.BeginFigure(At(0, -reach), false, false);
            ctx.QuadraticBezierTo(At(Pull * 2, 0), At(0, reach), true, true);
        }
        var hot = IsMouseOver || IsKeyboardFocused || IsDragging;
        var pen = new Pen((Brush)FindResource(hot ? "AppAccentBrush" : "AppStrokeStrongBrush"),
            hot ? 5 - Math.Abs(Pull) * .25 : 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, pen, curve);
    }
}
