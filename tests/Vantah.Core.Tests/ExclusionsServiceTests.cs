using Vantah.Core.Cli;
using Vantah.Core.Exclusions;
using Vantah.Core.Models;
using Vantah.Core.Tests.Fakes;
using Vantah.Core.Vpn; // VpnCommandException
using Xunit;

public class ExclusionsServiceTests
{
    [Fact]
    public async Task Get_runs_show_and_parses()
    {
        var cli = new FakeCliRunner().Enqueue("Exclusions for SELECTIVE mode:\nbank.example\n");
        var svc = new ExclusionsService(cli);

        var snap = await svc.GetAsync();

        Assert.Equal(new[] { "site-exclusions", "show" }, cli.Calls[0]);
        Assert.Equal(SiteExclusionMode.Selective, snap.Mode);
        Assert.Equal("bank.example", Assert.Single(snap.Domains));
    }

    [Fact]
    public async Task Add_passes_domain()
    {
        var cli = new FakeCliRunner();
        var svc = new ExclusionsService(cli);
        await svc.AddAsync("example.com");
        Assert.Equal(new[] { "site-exclusions", "add", "--", "example.com" }, cli.Calls[0]);
    }

    [Fact]
    public async Task Remove_passes_domain()
    {
        var cli = new FakeCliRunner();
        var svc = new ExclusionsService(cli);
        await svc.RemoveAsync("example.com");
        Assert.Equal(new[] { "site-exclusions", "remove", "--", "example.com" }, cli.Calls[0]);
    }

    [Fact]
    public async Task Add_failure_throws_with_stderr()
    {
        var cli = new FakeCliRunner().Enqueue(new CliResult(1, "", "invalid domain"));
        var svc = new ExclusionsService(cli);
        var ex = await Assert.ThrowsAsync<VpnCommandException>(() => svc.AddAsync("nope"));
        Assert.Contains("invalid domain", ex.Message);
    }

    [Fact]
    public async Task SetMode_runs_only_the_mode_command()
    {
        var cli = new FakeCliRunner();
        var svc = new ExclusionsService(cli);

        await svc.SetModeAsync(SiteExclusionMode.Selective);

        var call = Assert.Single(cli.Calls);
        Assert.Equal(new[] { "site-exclusions", "mode", "selective" }, call);
    }

    [Fact]
    public async Task SetMode_failure_throws_with_stderr()
    {
        var cli = new FakeCliRunner().Enqueue(new CliResult(1, "", "mode failed"));
        var svc = new ExclusionsService(cli);

        var ex = await Assert.ThrowsAsync<VpnCommandException>(
            () => svc.SetModeAsync(SiteExclusionMode.Selective));

        Assert.Contains("mode failed", ex.Message);
    }
}
