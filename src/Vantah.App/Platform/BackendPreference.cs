using System;
using Avalonia;

namespace Vantah.App.Platform;

/// <summary>Какой оконный бэкенд просили запустить.</summary>
public enum WindowingBackend
{
    /// <summary>X11 — под Wayland-сессией это XWayland.</summary>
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
    /// Явные значения — <c>wayland</c> и <c>x11</c>. Без значения и при опечатке берём
    /// Wayland, если сеанс его предоставляет, иначе X11. Опечатка — не повод падать:
    /// переменную правят вслепую, из автозапуска.
    /// </summary>
    public static WindowingBackend Read(Func<string, string?> env, bool waylandAvailable) =>
        env(EnvName)?.Trim().ToLowerInvariant() switch
        {
            "wayland" => WindowingBackend.Wayland,
            "x11" => WindowingBackend.X11,
            _ => waylandAvailable ? WindowingBackend.Wayland : WindowingBackend.X11,
        };

    /// <summary>
    /// Признак Wayland-сеанса — непустое <c>WAYLAND_DISPLAY</c>. Реальное подключение
    /// к композитору проверяет <see cref="A:Avalonia.AppBuilderDesktopExtensions.UseWaylandWithFallback"/>
    /// и при неудаче откатывается на X11.
    /// </summary>
    public static bool IsWaylandAvailable(Func<string, string?> env) =>
        !string.IsNullOrWhiteSpace(env("WAYLAND_DISPLAY"));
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
