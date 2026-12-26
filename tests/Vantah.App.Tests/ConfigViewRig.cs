using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Vantah.App.Tests.Fakes;
using Vantah.App.ViewModels;
using Vantah.App.Views;
using Vantah.Core.Autostart;
using Vantah.Core.Localization;
using Vantah.Core.State;
using Vantah.Core.Vpn;

namespace Vantah.App.Tests;

/// <summary>
/// Обвязка тестов окна «Настройки». Окно — настоящее служебное (DialogWindow с рамкой по краю
/// контента) и настоящего размера: раскладку строк нужно мерить в том же окне, что видит
/// пользователь. Тумблеры не несут подпись в содержимом, поэтому
/// управление ищут по подписи его строки.
/// </summary>
public static class ConfigViewRig
{
    // Свои временные пути: прогон тестов не должен трогать настоящие ~/.config/vantah/*.
    public static ConfigViewModel Vm(FakeConfigService svc)
    {
        var root = Path.Combine(Path.GetTempPath(), "vantah-tests", Guid.NewGuid().ToString("N"));
        return new ConfigViewModel(
            svc, new AppStateStore(),
            new LanguageStore(Path.Combine(root, "language")),
            new FakeUpdateChecker(), new FakeLogExporter(), () => Task.FromResult<string?>(null),
            new AutoConnectStore(Path.Combine(root, "autoconnect")),
            new AutostartService(Path.Combine(root, "autostart"), "vantah", "vantah"),
            killSwitch: new KillSwitchStore(Path.Combine(root, "killswitch")));
    }

    public static Window Show(ConfigViewModel vm)
    {
        var window = Create(vm, MainWindow.SettingsWidth, MainWindow.SettingsHeight);

        // Скрытая страница не проходит раскладку, поэтому её шаблон не применяется.
        // Содержимое появляется в визуальном дереве, только когда страницу показали.
        // Показываем каждую страницу один раз: тесты ищут элементы по всему дереву.
        foreach (var category in Enum.GetValues<SettingsCategory>())
        {
            vm.SelectedCategory = category;
            window.UpdateLayout();
        }

        vm.SelectedCategory = SettingsCategory.General;
        window.UpdateLayout();
        return window;
    }

    /// <summary>Открытое служебное окно заданного размера с экраном «Настроек».</summary>
    public static Window Create(ConfigViewModel vm, double width, double height)
    {
        var window = new DialogWindow(() => "", new ConfigView { DataContext = vm }, width, height);
        // На Wayland окно рисует шапку само, и она отнимает высоту у содержимого. В headless
        // шапки нет, поэтому её высоту резервируем отступом: тесты мерят то же окно, что
        // видит пользователь на Wayland. На X11 шапка системная, места там больше.
        window.Padding = new Thickness(0, TitleBarHeight(window), 0, 0);
        window.Show();
        return window;
    }

    /// <summary>Высота шапки из темы рамки окна; 0, если тема не найдена.</summary>
    internal static double TitleBarHeight(Window window) =>
        window.TryFindResource("VantahWindowDecorations", out var theme) && theme is ControlTheme found
            ? found.Setters.OfType<Setter>()
                  .Where(s => s.Property == WindowDrawnDecorations.DefaultTitleBarHeightProperty)
                  .Select(s => s.Value).OfType<double>().FirstOrDefault()
            : 0;

    /// <summary>Страница категории — её ScrollViewer.</summary>
    public static ScrollViewer Page(Window window, SettingsCategory category) =>
        window.GetVisualDescendants().OfType<ScrollViewer>().Single(p => p.Name == "Page" + category);

    public static TextBlock Label(Window window, string labelText) =>
        window.GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Classes.Contains("label") && t.Text == labelText);

    /// <summary>Строка настройки с этой подписью.</summary>
    public static Grid Row(Window window, string labelText) =>
        Label(window, labelText).GetVisualAncestors().OfType<Grid>().First(g => g.Classes.Contains("row"));

    /// <summary>Тумблер строки настройки с этой подписью.</summary>
    public static ToggleSwitch Toggle(Window window, string labelText) =>
        Row(window, labelText).GetVisualDescendants().OfType<ToggleSwitch>().Single();

    /// <summary>Справка под подписью строки.</summary>
    public static TextBlock Hint(Window window, string labelText) =>
        Row(window, labelText).GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Classes.Contains("hint"));
}
