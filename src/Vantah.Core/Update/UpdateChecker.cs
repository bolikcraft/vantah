using Vantah.Core.Cli;
using Vantah.Core.Errors;
using Vantah.Core.Vpn;

namespace Vantah.Core.Update;

/// <summary>
/// Проверяет обновление CLI через <c>check-update</c>. Установку НЕ делает.
/// Ненулевой код возврата бросает <see cref="VpnCommandException"/>: вызывающие оставляют
/// показ баннера прежним.
/// </summary>
public sealed class UpdateChecker(ICliRunner cli) : IUpdateChecker
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public async Task<UpdateStatus> CheckAsync(CancellationToken ct = default)
    {
        var r = await cli.RunAsync(["check-update"], Timeout, ct);
        if (!r.Ok) throw new VpnCommandException(AppError.FromCli(r, "check-update"));
        return UpdateCheckParser.Parse(r.Stdout);
    }
}
