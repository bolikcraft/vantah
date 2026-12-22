using Avalonia.Controls;

namespace Vantah.App.Platform;

/// <summary>
/// Какой оконный бэкенд реально поднялся. Публичного API для этого в Avalonia нет
/// (AvaloniaUI/Avalonia#21898), и мейнтейнер советует ровно этот приём: у X11-окна есть
/// платформенный хэндл с описателем «XID», у Wayland-окна хэндла нет.
/// </summary>
public static class WindowingBackendProbe
{
    private const string X11HandleDescriptor = "XID";

    public const string X11Name = "X11";
    public const string WaylandName = "Wayland";
    public const string DrawnFrameClass = "drawn-frame";

    /// <summary>
    /// Класс окна для стилей: рамку приложение рисует само только на Wayland, на X11 её рисует
    /// менеджер окон. Скругление углов и отступы под свою рамку включены только у такого окна.
    /// </summary>
    public static void MarkDrawnFrame(Window window)
    {
        if (Describe(window) == WaylandName)
            window.Classes.Add(DrawnFrameClass);
    }

    /// <summary>
    /// Вызывать только после открытия окна: до этого платформенного хэндла ещё нет и X11
    /// неотличим от Wayland.
    /// </summary>
    public static string Describe(TopLevel topLevel) =>
        topLevel.TryGetPlatformHandle()?.HandleDescriptor == X11HandleDescriptor
            ? X11Name
            : WaylandName;
}
