using System;
using Avalonia;

namespace Vantah.App.Platform;

/// <summary>Какой оконный бэкенд просили запустить.</summary>
public enum WindowingBackend
{
    /// <summary>X11 — под Wayland-сессией это XWayland. Пока значение по умолчанию.</summary>
    X11,

    /// <summary>Нативный Wayland, а если подключиться к композитору не вышло — X11.</summary>
    Wayland,
}

/// <summary>
/// Чтение переменной <c>VANTAH_BACKEND</c>. Переключатель живёт в окружении, а не в
/// vantah.conf: если бэкенд не поднимется, окно настроек уже не открыть, и менять значение
/// придётся вслепую.
/// </summary>
public static class BackendPreference
{
    public const string EnvName = "VANTAH_BACKEND";

    /// <summary>
    /// По умолчанию X11: на нативном Wayland Avalonia 12.1.1 не сообщает композитору app_id,
    /// поэтому окно остаётся без иконки и имени в доке и переключателе окон (их issue #21783,
    /// правка едет в их PR #21982). Как выйдет в релизе Avalonia — умолчанием станет Wayland,
    /// а до тех пор нативный режим включается вручную: <c>VANTAH_BACKEND=wayland</c>.
    /// Неизвестное значение — не повод падать: молча берём умолчание.
    /// </summary>
    public static WindowingBackend Read(Func<string, string?> env) =>
        env(EnvName)?.Trim().ToLowerInvariant() switch
        {
            "wayland" => WindowingBackend.Wayland,
            _ => WindowingBackend.X11,
        };
}

public static class BackendBuilderExtensions
{
    /// <summary>Заменяет голый <c>UsePlatformDetect()</c>: тот на Linux всегда берёт X11.</summary>
    public static AppBuilder UseWindowingBackend(this AppBuilder builder, WindowingBackend backend)
    {
        // UsePlatformDetect зовём всегда и первым: кроме оконной подсистемы (на Linux это X11)
        // он настраивает отрисовку и раскладку текста — без него запуск падает на «No rendering
        // system configured», следом на «No text shaping system».
        var configured = builder.UsePlatformDetect();

        // UseWaylandWithFallback вместо UseWayland: он надстраивается над уже настроенным
        // запасным бэкендом и пробует реальное подключение к композитору, а не наличие
        // WAYLAND_DISPLAY. Значит, просьба про Wayland на X11-сессии не уронит приложение —
        // оно тихо откатится. Голый UseWayland в такой ситуации падает.
        return backend == WindowingBackend.Wayland
            ? configured.UseWaylandWithFallback()
            : configured;
    }
}
