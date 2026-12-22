using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace TranSnowCasement.Controls;

public sealed class BrandScale : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double factor = (value as string)?.Split('/').Last() switch
        {
            "siliconcloud.png" => 1.15,
            "deepseek.png" or "ollama.png" => 1.05,
            _ => 1
        };
        if (factor == 1) return Transform.Identity;
        var transform = new ScaleTransform(factor, factor);
        transform.Freeze();
        return transform;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}
