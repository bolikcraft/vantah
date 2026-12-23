using Vantah.Core.Cli;
using Vantah.Core.Errors;
using Xunit;

public class AppErrorTests
{
    private const string Notice =
        "\n\n> AdGuard VPN v1.9.4 is now available\n" +
        "You can update to the latest version by running `/opt/adguardvpn_cli/adguardvpn-cli update`\n";

    [Fact]
    public void Update_notice_in_stderr_does_not_hide_the_reason_from_stdout()
    {
        var e = AppError.FromCli(new CliResult(16, "To enable `use existing interface`, set a TUN interface name first", Notice), "config");

        Assert.Equal(AppErrorCode.CliOutput, e.Code);
        Assert.Equal("To enable `use existing interface`, set a TUN interface name first", e.Argument);
    }

    [Fact]
    public void Reason_in_stderr_wins_and_loses_the_notice()
    {
        var e = AppError.FromCli(new CliResult(105, "partial output", "value: Value 70000 not in range [0 - 65535]" + Notice), "config");

        Assert.Equal("value: Value 70000 not in range [0 - 65535]", e.Argument);
    }

    [Fact]
    public void Notice_alone_is_still_shown()
    {
        var e = AppError.FromCli(new CliResult(1, "", Notice), "config");

        Assert.Equal(AppErrorCode.CliOutput, e.Code);
        Assert.Contains("is now available", e.Argument);
    }

    [Fact]
    public void No_output_gives_command_failed()
    {
        var e = AppError.FromCli(new CliResult(1, "", ""), "config");

        Assert.Equal(AppErrorCode.CommandFailed, e.Code);
    }
}
