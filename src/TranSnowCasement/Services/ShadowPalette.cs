using System.Windows.Media;

namespace TranSnowCasement.Services;

public sealed record ShadowOptions(bool Layered = true, int Strength = 100,
    bool Contact = true, bool Key = true, bool Ambient = true)
{
    public ShadowOptions Normalized() => this with { Strength = Math.Clamp(Strength, 0, 160) };
}

// Geometry uses WPF device-independent units (1 DIP = 1 CSS px at 96 dpi).
public sealed class ShadowPalette
{
    public readonly record struct Layer(double Y, double Blur, double Spread, double Alpha, Color Ink)
    {
        public string Css => FormattableString.Invariant(
            $"0 {Y:0.##}px {Blur:0.##}px {Spread:0.##}px rgb({Ink.R} {Ink.G} {Ink.B} / {Alpha * 100:0.##}%)");
    }

    public ShadowOptions Options { get; }
    private readonly Color _ink, _brand;
    private readonly double _factor;
    private static readonly double[] Distances = [0, 1, 2.4, 5, 10];

    public ShadowPalette(ShadowOptions options, bool dark, Color text, Color accent, Color fill, Color deep)
    {
        Options = options.Normalized();
        _factor = dark ? 1.72 : 1;
        _ink = dark ? Mix(Color.FromRgb(1,4,24), deep, .84) : Mix(text, accent, .72);
        _brand = Mix(fill, _ink, dark ? .32 : .74);
    }

    private static Color Mix(Color a, Color b, double ratio)
    {
        byte M(byte x, byte y) => (byte)Math.Round(x * ratio + y * (1 - ratio));
        return Color.FromRgb(M(a.R,b.R), M(a.G,b.G), M(a.B,b.B));
    }

    public Layer[] Layers(int level, bool action = false, bool hover = false)
    {
        if (level is < 1 or > 4 || !Options.Layered) return [];
        var d = action && hover ? 6 : Distances[level];
        var gain = Options.Strength / 100d * _factor * (level == 1 ? .74 : 1);
        var ink = action ? _brand : _ink;
        double Alpha(bool on, double a, bool tinted = false) =>
            on ? gain * a * (action && tinted ? 1.55 : 1) : 0;
        return [
            new(.6+.21*d, .8+.43*d, -.18*d, Alpha(Options.Contact,.095-.003*d), ink),
            new(.9*d, 1.15+1.9*d, -.68*d, Alpha(Options.Key,.078+.006*d,true), ink),
            new(1.95*d, 1.5+4.8*d, -1.14*d, Alpha(Options.Ambient,.046+.009*d,true), ink)
        ];
    }

    public string Css(int level)
    {
        var layers = Layers(level).Where(x => x.Alpha > 0).Select(x => x.Css).ToArray();
        return "box-shadow: " + (layers.Length == 0 ? "none" : string.Join(",\n  ", layers)) + ";";
    }
}
