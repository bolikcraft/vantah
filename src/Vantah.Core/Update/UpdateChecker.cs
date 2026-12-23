using Vantah.Core.Cli;
using Vantah.Core.Errors;
using Vantah.Core.Vpn;

namespace Vantah.Core.Update;

/// <summary>
/// Проверяет обновление CLI через <c>check-update</c>. Установку НЕ делает.
/// Код 17 по правилу <see cref="AlreadyLatest.IsLatest"/> — «актуально» без версии.
/// Другой ненулевой код бросает <see cref="VpnCommandException"/>: вызывающие оставляют
/// показ баннера прежним.
/// </summary>
public sealed class UpdateChecker(ICliRunner cli) : IUpdateChecker
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public async Task<UpdateStatus> CheckAsync(CancellationToken ct = default)
    {
        var r = await cli.RunAsync(["check-update"], Timeout, ct);
        if (AlreadyLatest.IsLatest(r.ExitCode, AlreadyLatest.CombinedOutput(r)))
            return new UpdateStatus(IsLatest: true, LatestVersion: null);
        if (!r.Ok) throw new VpnCommandException(AppError.FromCli(r, "check-update"));
        return UpdateCheckParser.Parse(r.Stdout);
    }
}
