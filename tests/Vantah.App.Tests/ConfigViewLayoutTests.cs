using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vantah.App.Localization;
using Vantah.App.Tests.Fakes;
using Vantah.App.ViewModels;
using Vantah.App.Views;
using Vantah.Core.Localization;
using Vantah.Core.Models;
using Xunit;

namespace Vantah.App.Tests;

/// <summary>
/// Раскладка окна «Настройки» в настоящем окне: в окне по умолчанию страницы не
/// прокручиваются, в минимальном — ни одна подпись не обрезается.
/// </summary>
public class ConfigViewLayoutTests
{
    private static ConfigViewModel Vm(VpnMode mode) =>
        ConfigViewRig.Vm(new FakeConfigService(new VpnConfig { Mode = mode }));

    private static Window Show(ConfigViewModel vm) => ConfigViewRig.Show(vm);

    public static TheoryData<string> DefaultSizeLanguages()
    {
        var data = new TheoryData<string>();
        data.Add("en");
        data.Add("ru");
        return data;
    }

    public static TheoryData<string> EveryLanguage()
    {
        var data = new TheoryData<string>();
        foreach (var code in CultureSelector.Supported) data.Add(code);
        return data;
    }

    private static async Task WithLanguage(string code, Func<Task> body)
    {
        var before = Localizer.Instance.Language;
        Localizer.Instance.SetLanguage(code);
        Dispatcher.UIThread.RunJobs();
        try { await body(); }
        finally
        {
            // Localizer — синглтон на весь тест-хост: не вернём язык — протечёт в соседей.
            Localizer.Instance.SetLanguage(before);
            Dispatcher.UIThread.RunJobs();
        }
    }

    // Окно одно на все категории, поэтому высоту подбирают по самой высокой странице.
    [AvaloniaTheory]
    [MemberData(nameof(DefaultSizeLanguages))]
    public Task No_page_scrolls_in_the_default_window(string code) => WithLanguage(code, async () =>
    {
        var failures = new List<string>();
        foreach (var mode in new[] { VpnMode.Tun, VpnMode.Socks })
        {
            var vm = Vm(mode);
            var window = Show(vm);
            await vm.LoadTask;
            Dispatcher.UIThread.RunJobs();

            // Без шапки замер льстит: на Wayland она отнимает высоту у содержимого.
            Assert.True(ConfigViewRig.TitleBarHeight(window) > 0, "высота шапки не найдена в теме рамки");

            foreach (SettingsCategory category in Enum.GetValues<SettingsCategory>())
            {
                vm.SelectedCategory = category;
                window.UpdateLayout();
                var page = ConfigViewRig.Page(window, category);
                if (page.Extent.Height > page.Viewport.Height + 0.5)
                    failures.Add($"{code}/{mode}/{category}: содержимое {page.Extent.Height:0} " +
                                 $"выше окна {page.Viewport.Height:0}");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    });

    // Внутри поля шириной 220 px для текста остаётся 200 px. Более длинная подсказка
    // обрезается, а раскладка этого не видит.
    [AvaloniaTheory]
    [MemberData(nameof(EveryLanguage))]
    public Task Field_placeholders_fit_their_fields(string code) => WithLanguage(code, () =>
    {
        // Шрифт берём у настоящего поля: у блока вне дерева он другой.
        var field = Show(Vm(VpnMode.Tun)).GetVisualDescendants()
            .OfType<TextBox>()
            .First(t => t.PlaceholderText == Localizer.Instance[LocKeys.Settings_DnsPlaceholder]);

        var keys = new[]
        {
            LocKeys.Settings_InterfacePlaceholder, LocKeys.Settings_TunDeviceNamePlaceholder,
            LocKeys.Settings_DnsPlaceholder,
        };
        var failures = keys
            .Select(k => (Key: k, Width: Measure(field, Localizer.Instance[k])))
            .Where(x => x.Width > 200)
            .Select(x => $"{code}/{x.Key}: подсказка «{Localizer.Instance[x.Key]}» " +
                         $"шириной {x.Width:0} px");

        Assert.True(failures.Count() == 0, string.Join("\n", failures));

        return Task.CompletedTask;
    });

    private static double Measure(TextBox field, string text)
    {
        var block = new TextBlock
            { Text = text, FontSize = field.FontSize, FontFamily = field.FontFamily };
        block.Measure(Size.Infinity);
        return block.DesiredSize.Width;
    }

    // В минимальном окне колонка подписи узкая: поле с кнопкой не должны выталкивать её в ноль.
    // Подписи переносятся, поэтому LayoutOverflow их не видит — ширину подписи проверяем отдельно.
    // 120 px — это примерно 18 символов: уже не столбик по одному слову.
    [AvaloniaTheory]
    [MemberData(nameof(EveryLanguage))]
    public Task Nothing_is_clipped_in_the_minimum_window(string code) => WithLanguage(code, async () =>
    {
        var failures = new List<string>();
        foreach (var mode in new[] { VpnMode.Tun, VpnMode.Socks })
        {
            var vm = Vm(mode);
            var window = ConfigViewRig.Create(vm, MainWindow.SettingsMinWidth, MainWindow.SettingsMinHeight);
            await vm.LoadTask;

            foreach (SettingsCategory category in Enum.GetValues<SettingsCategory>())
            {
                vm.SelectedCategory = category;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                failures.AddRange(LayoutOverflow.Find(window).Select(c => $"{code}/{mode}/{category}: {c}"));
                failures.AddRange(window.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.Classes.Contains("label") && t.IsEffectivelyVisible && t.Bounds.Width < 120)
                    .Select(t => $"{code}/{mode}/{category}: подпись «{t.Text}» сжата до {t.Bounds.Width:0} px"));
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    });
}
