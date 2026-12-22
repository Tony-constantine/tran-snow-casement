using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TranSnowCasement.Services;

namespace TranSnowCasement.Controls;

// A single non-hit-testable layer between the button background and its content.
public sealed class ButtonLight : FrameworkElement
{
    private Button? _button;
    private readonly RadialGradientBrush _spot = new()
    {
        MappingMode = BrushMappingMode.Absolute, RadiusX = 49, RadiusY = 38,
        GradientStops = { new(Color.FromArgb(86,255,255,255),0), new(Color.FromArgb(30,162,178,255),.58),
            new(Color.FromArgb(0,162,178,255),1) }
    };
    private static readonly LinearGradientBrush Highlight = MakeHighlight();
    private static LinearGradientBrush MakeHighlight()
    {
        var brush = new LinearGradientBrush(Color.FromArgb(53,255,255,255),Color.FromArgb(7,112,130,245),90);
        brush.Freeze();
        return brush;
    }

    public static readonly DependencyProperty PressedProperty = DependencyProperty.Register(
        nameof(Pressed), typeof(bool), typeof(ButtonLight), new PropertyMetadata(false,
            (o, _) => ((ButtonLight)o).Transition()));
    public bool Pressed { get => (bool)GetValue(PressedProperty); set => SetValue(PressedProperty, value); }

    public ButtonLight()
    {
        IsHitTestVisible = false;
        Opacity = 0;
        Loaded += (_, _) =>
        {
            if (TemplatedParent is not Button button || _button != null) return;
            _button = button;
            button.MouseEnter += Hover;
            button.MouseLeave += Hover;
            button.MouseMove += Track;
            button.IsEnabledChanged += EnabledChanged;
            Transition();
        };
        Unloaded += (_, _) =>
        {
            if (_button is not { } button) return;
            button.MouseEnter -= Hover;
            button.MouseLeave -= Hover;
            button.MouseMove -= Track;
            button.IsEnabledChanged -= EnabledChanged;
            _button = null;
        };
    }

    private void Hover(object sender, MouseEventArgs args) => Transition();
    private void EnabledChanged(object sender, DependencyPropertyChangedEventArgs args) => Transition();
    private void Track(object sender, MouseEventArgs args)
    {
        if (!ThemeService.FollowLight || !ThemeService.Motion || Pressed) return;
        _spot.Center = _spot.GradientOrigin = args.GetPosition(this);
        InvalidateVisual();
    }

    private void Transition()
    {
        if (_button == null) return;
        var active = _button.IsEnabled && (_button.IsMouseOver || Pressed);
        var target = active ? 1d : 0d;
        var duration = TimeSpan.FromMilliseconds(Pressed ? 75 : active ? 145 : 175);
        if (VisualTreeHelper.GetParent(this) is Grid { RenderTransform: ScaleTransform scale } frame)
        {
            if (scale.IsFrozen) frame.RenderTransform = scale = scale.Clone();
            double factor = Pressed && ThemeService.Motion ? .965 : 1;
            if (Math.Abs(scale.ScaleX - factor) > .001 || scale.HasAnimatedProperties)
            {
                var zoom = ThemeService.Motion ? new DoubleAnimation(factor, duration)
                    { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } } : null;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, zoom);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);
            }
        }
        if (!ThemeService.Motion)
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = target;
        }
        else if (Opacity != target || HasAnimatedProperties)
        {
            var fade = new DoubleAnimation(Opacity, target, duration) { FillBehavior = FillBehavior.Stop };
            Opacity = target;
            BeginAnimation(OpacityProperty, fade);
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_button == null || ActualWidth < 1 || ActualHeight < 1) return;
        var bounds = new Rect(RenderSize);
        var radius = Math.Min(ActualHeight / 2, _button.Name == "SwapButton" ? 18 : 10);
        dc.DrawRoundedRectangle(Pressed ? BrushesForPress : Highlight, null, bounds, radius, radius);
        if (!Pressed && ThemeService.FollowLight && ThemeService.Motion)
            dc.DrawRoundedRectangle(_spot, null, bounds, radius, radius);
    }
    private static readonly Brush BrushesForPress = new SolidColorBrush(Color.FromArgb(33,22,33,82));
}
