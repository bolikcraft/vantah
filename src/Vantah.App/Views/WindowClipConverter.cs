using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Vantah.App.Views;

/// <summary>
/// Геометрия обрезки контента окна по скруглённым углам.
/// </summary>
public sealed class WindowClipConverter : IMultiValueConverter
{
    public static readonly WindowClipConverter Instance = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var bounds = values.Count > 0 && values[0] is Rect r ? r : new Rect(0, 0, 1, 1);
        var state = values.Count > 1 && values[1] is WindowState s ? s : WindowState.Normal;
        // Развёрнутое окно прижато к краям экрана: скругление оставило бы в углах прозрачные вырезы.
        var radius = state == WindowState.Maximized
            ? 0
            : double.Parse(parameter?.ToString() ?? "0", CultureInfo.InvariantCulture);
        // Контент и фон окна лежат ниже шапки. Скруглять у них только нижние углы нельзя
        // (радиус у фигуры один на все четыре), поэтому верх фигуры вынесен за видимую область:
        // там его закрывает шапка, а под её линией угол остаётся прямым.
        return new RectangleGeometry
        {
            Rect = new Rect(0, -radius, bounds.Width, bounds.Height + radius),
            RadiusX = radius,
            RadiusY = radius,
        };
    }
}
