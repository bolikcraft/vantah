using Vantah.Core.Cli;
using Vantah.Core.Errors;
using Vantah.Core.Models;
using Vantah.Core.Vpn; // VpnCommandException

namespace Vantah.Core.Exclusions;

public sealed class ExclusionsService(ICliRunner cli) : IExclusionsService
{
    private static readonly TimeSpan QuickTimeout = TimeSpan.FromSeconds(15);

    public async Task<ExclusionsSnapshot> GetAsync(CancellationToken ct = default)
    {
        var r = await cli.RunAsync(["site-exclusions", "show"], QuickTimeout, ct);
        if (!r.Ok) throw new VpnCommandException(AppError.FromCli(r, "site-exclusions show"));
        return ExclusionsParser.Parse(r.Stdout);
    }

    public async Task AddAsync(string domain, CancellationToken ct = default)
    {
        // `--` — терминатор опций: домен всегда трактуется как позиционный аргумент,
        // даже если строка начинается с «-» (проверено на adguardvpn-cli v1.7.13).
        var r = await cli.RunAsync(["site-exclusions", "add", "--", domain], QuickTimeout, ct);
        if (!r.Ok) throw new VpnCommandException(AppError.FromCli(r, new AppError(AppErrorCode.AddDomainFailed, domain)));
    }

    public async Task RemoveAsync(string domain, CancellationToken ct = default)
    {
        var r = await cli.RunAsync(["site-exclusions", "remove", "--", domain], QuickTimeout, ct);
        if (!r.Ok) throw new VpnCommandException(AppError.FromCli(r, new AppError(AppErrorCode.RemoveDomainFailed, domain)));
    }

    public async Task SetModeAsync(SiteExclusionMode to, CancellationToken ct = default)
    {
        var r = await cli.RunAsync(["site-exclusions", "mode", to.ToCliArg()], QuickTimeout, ct);
        if (!r.Ok) throw new VpnCommandException(AppError.FromCli(r, new AppError(AppErrorCode.ModeSwitchFailed, to.ToCliArg())));
    }
}
