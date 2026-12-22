using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Vantah.App.Platform;

/// <summary>
/// Бэкенд Wayland в Avalonia грузит курсоры из темы с жёстким именем «default» и не читает
/// XCURSOR_THEME. Такой темы обычно нет, и остаются чёрно-белые растровые курсоры.
/// Обход: тема пользователя становится доступной под именем «default» через XCURSOR_PATH.
/// </summary>
public static class CursorTheme
{
    private const string PathEnv = "XCURSOR_PATH";
    private const string AliasName = "default";

    private static readonly string[] Roots =
        ["~/.icons", "~/.local/share/icons", "/usr/share/icons", "/usr/share/pixmaps"];

    /// <summary>
    /// Молча ничего не делает, когда XCURSOR_PATH задан или тему найти не вышло:
    /// курсоры останутся растровыми.
    /// </summary>
    public static void AliasUserThemeToDefault(string aliasDir)
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(PathEnv))) return;

        var theme = ReadGnomeTheme();
        var themeDir = FindThemeDirectory(theme, Environment.GetFolderPath);
        if (themeDir is null) return;

        try
        {
            var aliasPath = Path.Combine(aliasDir, AliasName);
            Directory.CreateDirectory(aliasDir);
            // Ссылку пересоздаём при каждом старте: тема могла смениться.
            if (Directory.Exists(aliasPath) || File.Exists(aliasPath)) Directory.Delete(aliasPath);
            Directory.CreateSymbolicLink(aliasPath, themeDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }

        // Нативный setenv, а не Environment.SetEnvironmentVariable: переменную читает libwayland-cursor.
        setenv(PathEnv, aliasDir, overwrite: true);
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int setenv(string name, string value, bool overwrite);

    /// <summary>Вывод <c>gsettings get</c> — имя темы в кавычках. Пустое значение или путь — null.</summary>
    public static string? ParseGSettingsValue(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        var value = output.Trim().Trim('\'');
        return value.Length == 0 || value.Contains(Path.DirectorySeparatorChar) ? null : value;
    }

    /// <summary>Каталог темы с подпапкой cursors; null — темы нет.</summary>
    public static string? FindThemeDirectory(string? theme, Func<Environment.SpecialFolder, string> home)
    {
        if (string.IsNullOrWhiteSpace(theme)) return null;
        var userHome = home(Environment.SpecialFolder.UserProfile);
        foreach (var root in Roots)
        {
            var dir = Path.Combine(root.Replace("~", userHome, StringComparison.Ordinal), theme);
            if (Directory.Exists(Path.Combine(dir, "cursors"))) return dir;
        }
        return null;
    }

    private static string? ReadGnomeTheme()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("gsettings",
                ["get", "org.gnome.desktop.interface", "cursor-theme"])
            {
                RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
            });
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEndAsync();
            return process.WaitForExit(2000) ? ParseGSettingsValue(output.Result) : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }
}
