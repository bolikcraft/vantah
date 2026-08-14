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

    /// <summary>
    /// Вызывать только после открытия окна: до этого платформенного хэндла ещё нет и X11
    /// неотличим от Wayland.
    /// </summary>
    public static string Describe(TopLevel topLevel) =>
        topLevel.TryGetPlatformHandle()?.HandleDescriptor == X11HandleDescriptor
            ? X11Name
            : WaylandName;
}
