using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Vantah.Core.Models;
using Vantah.Core.State;
using static Vantah.App.Tests.StatusViewTestRig;
using Xunit;

namespace Vantah.App.Tests;

public class StatusViewCliWarningsTests
{
    [AvaloniaFact]
    public void Warnings_are_rendered_under_the_exclusions_line()
    {
        var (vm, store) = MakeStatusVm();
        var window = Show(vm);
        store.Set(s => s with { Connection = ConnectionState.Connected, CliWarnings = ["first", "second"] });
        Render(window);

        var block = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == "first\nsecond");
        Assert.Equal(TextWrapping.Wrap, block.TextWrapping);
        Assert.True(vm.HasCliWarnings);
    }

    [AvaloniaFact]
    public void No_warnings_means_no_block()
    {
        var (vm, store) = MakeStatusVm();
        var window = Show(vm);
        store.Set(s => s with { Connection = ConnectionState.Connected });
        Render(window);

        Assert.False(vm.HasCliWarnings);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == "");
    }
}
