using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace FmEditor.App.Converters;

/// <summary>
/// Färbt Werte wie FMRTE: schwach rot, mäßig orange, gut grün, top blau.
/// Die Stufe ergibt sich aus dem Anteil am Höchstwert (Attribute 1–20, CA/PA 1–200).
/// </summary>
public static class ValueTone
{
    private static readonly IBrush[] Backgrounds =
    [
        Brush("#4A1E22"), Brush("#4A3517"), Brush("#24402C"), Brush("#173A5E"),
    ];

    private static readonly IBrush[] Foregrounds =
    [
        Brush("#FF8A8A"), Brush("#FFC069"), Brush("#8BE3A5"), Brush("#7CC0FF"),
    ];

    /// <summary>Hintergrund; Parameter ist der Höchstwert (z. B. 20 oder 200).</summary>
    public static readonly IValueConverter Background = new SingleConverter(Backgrounds);

    /// <summary>Schriftfarbe; Parameter ist der Höchstwert (z. B. 20 oder 200).</summary>
    public static readonly IValueConverter Foreground = new SingleConverter(Foregrounds);

    /// <summary>Hintergrund aus zwei Bindungen: Wert und Höchstwert.</summary>
    public static readonly IMultiValueConverter BackgroundOfRange = new RangeConverter(Backgrounds);

    /// <summary>Schriftfarbe aus zwei Bindungen: Wert und Höchstwert.</summary>
    public static readonly IMultiValueConverter ForegroundOfRange = new RangeConverter(Foregrounds);

    /// <summary>Stufe 0 (schwach) bis 3 (top), oder -1 wenn kein Wert da ist.</summary>
    public static int Level(double? value, double? maximum)
    {
        if (value is not { } v || maximum is not { } max || max <= 0 || double.IsNaN(v))
        {
            return -1;
        }

        var share = v / max;
        return share switch
        {
            <= 0.25 => 0,
            <= 0.5 => 1,
            <= 0.75 => 2,
            _ => 3,
        };
    }

    private static double? ToDouble(object? value)
    {
        try
        {
            return value is null || ReferenceEquals(value, AvaloniaProperty.UnsetValue)
                ? null
                : System.Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return null;
        }
    }

    private static IBrush Brush(string color) => new ImmutableSolidColorBrush(Color.Parse(color));

    private sealed class SingleConverter(IBrush[] palette) : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            var level = Level(ToDouble(value), ToDouble(parameter));
            return level < 0 ? AvaloniaProperty.UnsetValue : palette[level];
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private sealed class RangeConverter(IBrush[] palette) : IMultiValueConverter
    {
        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
        {
            if (values.Count < 2)
            {
                return null;
            }

            var level = Level(ToDouble(values[0]), ToDouble(values[1]));
            return level < 0 ? AvaloniaProperty.UnsetValue : palette[level];
        }
    }
}
