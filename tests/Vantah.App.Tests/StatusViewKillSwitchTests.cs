using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Vantah.App.Localization;
using Vantah.Core.Models;
using Vantah.Core.State;
using Xunit;
using static Vantah.App.Tests.StatusViewTestRig;

namespace Vantah.App.Tests;

public class StatusViewKillSwitchTests
{
    [AvaloniaFact]
    public void Reconnect_line_is_shown_while_the_flag_is_set()
    {
        var (vm, store) = MakeStatusVm();
        var window = Show(vm);
        store.Set(s => s with { Connection = ConnectionState.Disconnected, KillSwitchReconnecting = true });
        Render(window);

        var line = window.GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.IsEffectivelyVisible && t.Text == Localizer.Instance[LocKeys.Status_KillSwitchReconnecting]);
        Assert.Equal(TextWrapping.Wrap, line.TextWrapping);
        Assert.True(vm.KillSwitchReconnecting);
    }

    [AvaloniaFact]
    public void Reconnect_line_is_hidden_without_the_flag()
    {
        var (vm, store) = MakeStatusVm();
        var window = Show(vm);
        store.Set(s => s with { Connection = ConnectionState.Disconnected });
        Render(window);

        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), t =>
            t.IsEffectivelyVisible && t.Text == Localizer.Instance[LocKeys.Status_KillSwitchReconnecting]);
    }
}
