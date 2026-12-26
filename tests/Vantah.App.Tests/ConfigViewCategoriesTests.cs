using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vantah.App.Localization;
using Vantah.App.Tests.Fakes;
using Vantah.App.ViewModels;
using Vantah.Core.Localization;
using Vantah.Core.Models;
using Xunit;

namespace Vantah.App.Tests;

/// <summary>
/// Окно «Настройки» по категориям в отрисованном окне: навигация слева, видима одна
/// страница, каждая настройка стоит на своей странице ровно один раз.
/// </summary>
public class ConfigViewCategoriesTests
{
    // Категория, ключ подписи пункта навигации и ключи подписей строк страницы.
    private static readonly (SettingsCategory Category, string NameKey, string[] RowKeys)[] Pages =
    [
        (SettingsCategory.General, LocKeys.Settings_CategoryGeneral,
        [
            LocKeys.Lang_Label, LocKeys.Settings_WindowOpacity,
            LocKeys.Settings_Channel, LocKeys.Settings_CheckAppUpdates,
        ]),
        (SettingsCategory.Connection, LocKeys.Settings_CategoryConnection,
        [
            LocKeys.Settings_Mode, LocKeys.Settings_Protocol, LocKeys.Settings_InterfaceOverride,
            LocKeys.Settings_SocksPort, LocKeys.Settings_SocksHost, LocKeys.Settings_SocksUsername,
            LocKeys.Settings_SocksPassword, LocKeys.Settings_Dns, LocKeys.Settings_ChangeSystemDns,
        ]),
        (SettingsCategory.Tunnel, LocKeys.Settings_CategoryTunnel,
        [
            LocKeys.Settings_Routing, LocKeys.Settings_TunDeviceName, LocKeys.Settings_TunUseExisting,
            LocKeys.Settings_ExclusionsTcpEarlyAck, LocKeys.Settings_ExclusionsPreresolve,
            LocKeys.Settings_ExclusionsPreresolveMax, LocKeys.Settings_ExclusionsScannablePorts,
        ]),
        (SettingsCategory.Startup, LocKeys.Settings_CategoryStartup,
        [
            LocKeys.Settings_AutoConnect, LocKeys.Settings_Autostart, LocKeys.Settings_StartMinimized,
            LocKeys.Settings_KillSwitch, LocKeys.Settings_ConnectionAlerts,
            LocKeys.Settings_ShowNotifications, LocKeys.Settings_ShowHints,
        ]),
        (SettingsCategory.Privacy, LocKeys.Settings_CategoryPrivacy,
        [
            LocKeys.Settings_PostQuantum, LocKeys.Settings_Telemetry, LocKeys.Settings_CrashReporting,
            LocKeys.Settings_DebugLogging, LocKeys.Settings_Logging, LocKeys.Settings_CliLogs,
        ]),
    ];

    private static string[] NavTexts(Window window) =>
        window.GetVisualDescendants().OfType<ListBoxItem>()
            .Select(i => i.GetVisualDescendants().OfType<TextBlock>().Single().Text!).ToArray();

    private static bool IsOnPage(Visual element, SettingsCategory category) =>
        element.GetVisualAncestors().OfType<ScrollViewer>().Any(s => s.Name == "Page" + category);

    [AvaloniaFact]
    public void Navigation_lists_five_categories_in_the_current_language()
    {
        var window = ConfigViewRig.Show(ConfigViewRig.Vm(new FakeConfigService()));

        Assert.Equal(Pages.Select(p => Localizer.Instance[p.NameKey]), NavTexts(window));
    }

    [AvaloniaFact]
    public void Navigation_labels_follow_the_ui_language()
    {
        var window = ConfigViewRig.Show(ConfigViewRig.Vm(new FakeConfigService()));
        var loc = Localizer.Instance;
        var before = loc.Language;
        try
        {
            loc.SetLanguage("ru");

            Assert.Equal(Pages.Select(p => loc[p.NameKey]), NavTexts(window));
        }
        finally { loc.SetLanguage(before); }
    }

    [AvaloniaFact]
    public void Only_the_selected_page_is_visible()
    {
        var vm = ConfigViewRig.Vm(new FakeConfigService());
        var window = ConfigViewRig.Show(vm);

        foreach (var page in Pages)
        {
            vm.SelectedCategory = page.Category;

            foreach (var other in Pages)
                Assert.Equal(other.Category == page.Category,
                    ConfigViewRig.Page(window, other.Category).IsEffectivelyVisible);
        }
    }

    [AvaloniaFact]
    public void Picking_a_category_in_the_navigation_selects_it_in_the_view_model()
    {
        var vm = ConfigViewRig.Vm(new FakeConfigService());
        var window = ConfigViewRig.Show(vm);
        var nav = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "CategoryList");

        nav.SelectedIndex = (int)SettingsCategory.Tunnel;

        Assert.Equal(SettingsCategory.Tunnel, vm.SelectedCategory);

        vm.SelectedCategory = SettingsCategory.Privacy;

        Assert.Equal((int)SettingsCategory.Privacy, nav.SelectedIndex);
    }

    // Список сбрасывает выделение при потере элементов или в шаблоне: вьюмодель возвращает его
    // уведомлением, хотя категория не менялась.
    [AvaloniaFact]
    public void Navigation_selection_returns_after_the_list_drops_it()
    {
        var vm = ConfigViewRig.Vm(new FakeConfigService());
        var window = ConfigViewRig.Show(vm);
        var nav = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "CategoryList");
        vm.SelectedCategory = SettingsCategory.Tunnel;

        nav.SelectedIndex = -1;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((int)vm.SelectedCategory, nav.SelectedIndex);
    }

    // Опознаём по подписи, а не по порядку в разметке: подпись — то, что видит пользователь.
    [AvaloniaFact]
    public void Every_setting_row_is_on_its_page_exactly_once()
    {
        var window = ConfigViewRig.Show(ConfigViewRig.Vm(new FakeConfigService()));
        var loc = Localizer.Instance;
        // Общее число подписей — тоже: строка без ключа осталась бы незамеченной.
        var allLabels = window.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Classes.Contains("label"));
        Assert.Equal(Pages.Sum(p => p.RowKeys.Length), allLabels);

        foreach (var page in Pages)
            foreach (var key in page.RowKeys)
            {
                var rows = window.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.Classes.Contains("label") && t.Text == loc[key]).ToArray();
                Assert.True(rows.Length == 1, $"{key}: строк {rows.Length}");
                Assert.True(IsOnPage(rows[0], page.Category), $"{key} не на странице {page.Category}");
            }
    }

    // Числа — из разбора текущего окна: 18 тумблеров (с «Режимом работы»), 4 списка, 9 полей.
    // Кнопки проверяет All_own_buttons_still_wired.
    [AvaloniaFact]
    public void The_form_holds_every_control_exactly_once()
    {
        var window = ConfigViewRig.Show(ConfigViewRig.Vm(new FakeConfigService()));
        var all = window.GetVisualDescendants();

        Assert.Equal(18, all.OfType<ToggleSwitch>().Count());
        Assert.Equal(4, all.OfType<ComboBox>().Count());
        // В шаблоне списка есть своё поле ввода: считаем только поля формы.
        Assert.Equal(9, all.OfType<TextBox>().Count(t => !t.GetVisualAncestors().OfType<ComboBox>().Any()));
    }

    // У тумблера больше нет подписи в содержимом: экранный диктор возьмёт имя из этого свойства.
    [AvaloniaFact]
    public void Bare_switches_are_named_for_screen_readers()
    {
        var window = ConfigViewRig.Show(ConfigViewRig.Vm(new FakeConfigService()));

        foreach (var toggle in window.GetVisualDescendants().OfType<ToggleSwitch>())
        {
            var name = AutomationProperties.GetName(toggle);
            var labels = toggle.GetVisualAncestors().OfType<Grid>().First(g => g.Classes.Contains("row"))
                .GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.Classes.Contains("label")).Select(t => t.Text);
            Assert.True(labels.Contains(name), $"тумблер с именем «{name}» вне своей строки");
        }
    }

    // Справка — серой строкой под подписью, а не во всплывающей подсказке.
    [AvaloniaTheory]
    [InlineData(LocKeys.Settings_Channel, LocKeys.Settings_ChannelHelp, SettingsCategory.General)]
    [InlineData(LocKeys.Settings_CheckAppUpdates, LocKeys.Settings_CheckAppUpdatesHelp, SettingsCategory.General)]
    [InlineData(LocKeys.Settings_TunUseExisting, LocKeys.Settings_TunUseExistingHelp, SettingsCategory.Tunnel)]
    [InlineData(LocKeys.Settings_ExclusionsTcpEarlyAck, LocKeys.Settings_ExclusionsTcpEarlyAckHelp, SettingsCategory.Tunnel)]
    [InlineData(LocKeys.Settings_ExclusionsPreresolve, LocKeys.Settings_ExclusionsPreresolveHelp, SettingsCategory.Tunnel)]
    [InlineData(LocKeys.Settings_KillSwitch, LocKeys.Settings_KillSwitchHelp, SettingsCategory.Startup)]
    [InlineData(LocKeys.Settings_ConnectionAlerts, LocKeys.Settings_ConnectionAlertsHelp, SettingsCategory.Startup)]
    [InlineData(LocKeys.Settings_InterfaceOverride, LocKeys.Settings_EmptyIsDefaultHint,
        SettingsCategory.Connection)]
    [InlineData(LocKeys.Settings_Dns, LocKeys.Settings_DnsEmptyHint, SettingsCategory.Connection)]
    [InlineData(LocKeys.Settings_TunDeviceName, LocKeys.Settings_EmptyIsDefaultHint, SettingsCategory.Tunnel)]
    [InlineData(LocKeys.Settings_Logging, LocKeys.Settings_LoggingHelp, SettingsCategory.Privacy)]
    public void Help_is_shown_inside_its_row(string labelKey, string helpKey, SettingsCategory category)
    {
        var vm = ConfigViewRig.Vm(new FakeConfigService());
        var window = ConfigViewRig.Show(vm);
        vm.SelectedCategory = category;

        var hint = ConfigViewRig.Hint(window, Localizer.Instance[labelKey]);

        Assert.Equal(Localizer.Instance[helpKey], hint.Text);
        Assert.True(hint.IsEffectivelyVisible);
    }

    // Справка больше не прячется во всплывающей подсказке: в форме не осталось ни одной.
    // Подсказки висели на кружках «?», поэтому смотрим все элементы формы, а не тумблеры.
    [AvaloniaFact]
    public void Form_carries_no_tooltips()
    {
        var window = ConfigViewRig.Show(ConfigViewRig.Vm(new FakeConfigService()));
        var form = window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "ConfigForm");

        var withTip = form.GetVisualDescendants().OfType<Control>().Where(c => ToolTip.GetTip(c) is not null).ToList();

        Assert.True(withTip.Count == 0, $"подсказка осталась у {withTip.Count} элементов");
    }

    [AvaloniaFact]
    public void Socks_group_is_shown_only_in_socks_mode()
    {
        var vm = ConfigViewRig.Vm(new FakeConfigService(new VpnConfig { Mode = VpnMode.Socks }));
        var window = ConfigViewRig.Show(vm);
        vm.SelectedCategory = SettingsCategory.Connection;
        var header = () => window.GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Classes.Contains("header") && t.Text == Localizer.Instance[LocKeys.Settings_SocksSection]);

        Assert.True(header().IsEffectivelyVisible);

        vm.IsSocksMode = false;

        Assert.False(header().IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Route_script_button_follows_routing_in_the_rendered_tree()
    {
        var vm = ConfigViewRig.Vm(new FakeConfigService());
        var window = ConfigViewRig.Show(vm);
        vm.SelectedCategory = SettingsCategory.Tunnel;
        var button = window.GetVisualDescendants().OfType<Button>()
            .Single(b => (b.Content as string) == Localizer.Instance[LocKeys.Settings_CreateRouteScript]);

        Assert.False(button.IsEffectivelyVisible);

        vm.SelectedRouting = "script";

        Assert.True(button.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task Error_is_visible_on_every_page()
    {
        var vm = ConfigViewRig.Vm(new FakeConfigService());
        var window = ConfigViewRig.Show(vm);
        vm.SocksPort = "70000";

        foreach (var page in Pages)
        {
            vm.SelectedCategory = page.Category;
            await vm.ApplySocksPortCommand.ExecuteAsync(null);

            var shown = window.GetVisualDescendants().OfType<TextBlock>()
                .Any(t => t.Text == vm.Error && t.IsEffectivelyVisible);
            Assert.True(shown, $"{page.Category}: текст ошибки не виден");
        }
    }

    // Тема Fluent подписывает пустой тумблер словами «On» и «Off» на любом языке.
    [AvaloniaFact]
    public void Bare_switches_show_no_default_labels()
    {
        var window = ConfigViewRig.Show(ConfigViewRig.Vm(new FakeConfigService()));

        foreach (var toggle in window.GetVisualDescendants().OfType<ToggleSwitch>())
        {
            Assert.True(string.IsNullOrEmpty(toggle.OnContent as string), $"{toggle.OnContent}");
            Assert.True(string.IsNullOrEmpty(toggle.OffContent as string), $"{toggle.OffContent}");
        }
    }

    // Поле выше соседних элементов управления растягивает строку. Высота поля — как у списка.
    // В TUN скрытая группа SOCKS не проходит раскладку, поэтому поля проверяем и в SOCKS.
    [AvaloniaTheory]
    [InlineData(VpnMode.Tun)]
    [InlineData(VpnMode.Socks)]
    public async Task Text_fields_keep_their_natural_height(VpnMode mode)
    {
        var vm = ConfigViewRig.Vm(new FakeConfigService(new VpnConfig { Mode = mode }));
        var window = ConfigViewRig.Show(vm);
        await vm.LoadTask;
        vm.SelectedCategory = SettingsCategory.Connection;
        window.UpdateLayout();

        var fields = window.GetVisualDescendants().OfType<TextBox>()
            .Where(t => !t.GetVisualAncestors().OfType<ComboBox>().Any());

        Assert.Equal(9, fields.Count());
        Assert.All(fields, t => Assert.True(t.Bounds.Height < 40, $"высота поля {t.Bounds.Height}"));
    }

    [AvaloniaFact]
    public void Export_logs_button_is_on_the_privacy_page()
    {
        var window = ConfigViewRig.Show(ConfigViewRig.Vm(new FakeConfigService()));

        var button = window.GetVisualDescendants().OfType<Button>()
            .Single(b => (b.Content as string) == Localizer.Instance[LocKeys.Settings_ExportLogs]);

        Assert.True(IsOnPage(button, SettingsCategory.Privacy));
    }
}
