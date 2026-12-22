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
    /// По умолчанию X11: нативный Wayland ещё не проверен в живом сеансе на текущей Avalonia,
    /// поэтому он включается вручную: <c>VANTAH_BACKEND=wayland</c>.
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
        if (backend != WindowingBackend.Wayland) return configured;

        // AppId обязан совпадать с именем desktop-файла (vantah.desktop): по нему GNOME ищет
        // иконку и имя приложения для дока и переключателя окон. Умолчание Avalonia — имя сборки
        // (Vantah.App), такого файла нет.
        return configured
            .With(new WaylandPlatformOptions { AppId = "vantah" })
            .UseWaylandWithFallback();
    }
}
