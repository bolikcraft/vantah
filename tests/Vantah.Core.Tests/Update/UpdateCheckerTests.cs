using Vantah.Core.Cli;
using Vantah.Core.Errors;
using Vantah.Core.Tests.Fakes;
using Vantah.Core.Update;
using Vantah.Core.Vpn;
using Xunit;

public class UpdateCheckerTests
{
    [Fact]
    public async Task Runs_check_update_and_parses()
    {
        var cli = new FakeCliRunner().Enqueue("You are using the latest version");
        var checker = new UpdateChecker(cli);

        var s = await checker.CheckAsync();

        Assert.Equal(new[] { "check-update" }, cli.Calls[0]);
        Assert.True(s.IsLatest);
    }

    [Fact]
    public async Task Nonzero_exit_throws_the_cli_error()
    {
        var cli = new FakeCliRunner().Enqueue(new CliResult(1, "", "network error"));

        var ex = await Assert.ThrowsAsync<VpnCommandException>(() => new UpdateChecker(cli).CheckAsync());

        Assert.Contains("network error", ex.Message);
    }

    [Fact]
    public async Task Exit_17_unable_to_check_throws_the_cli_error()
    {
        var cli = new FakeCliRunner().Enqueue(new CliResult(17, "", "Unable to check for updates"));

        var ex = await Assert.ThrowsAsync<VpnCommandException>(() => new UpdateChecker(cli).CheckAsync());

        Assert.Contains("Unable to check for updates", ex.Message);
        Assert.Equal(AppErrorCode.CliOutput, ex.Error.Code);
        Assert.Equal("Unable to check for updates", ex.Error.Argument);
    }

    [Fact]
    public async Task Exit_17_with_the_latest_notice_means_latest()
    {
        var cli = new FakeCliRunner().Enqueue(new CliResult(17, "You are using the latest version", ""));

        var s = await new UpdateChecker(cli).CheckAsync();

        Assert.True(s.IsLatest);
        Assert.Null(s.LatestVersion);
    }

    [Fact]
    public async Task Exit_17_with_empty_output_means_latest()
    {
        var cli = new FakeCliRunner().Enqueue(new CliResult(17, "", ""));

        var s = await new UpdateChecker(cli).CheckAsync();

        Assert.True(s.IsLatest);
    }
}
