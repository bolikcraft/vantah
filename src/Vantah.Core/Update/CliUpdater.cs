using Vantah.Core.Cli;

namespace Vantah.Core.Update;

/// <summary>
/// Устанавливает обновление CLI: <c>update -y</c>. Код 0 = обновлено. Код 17 = «уже актуально»
/// по правилу <see cref="AlreadyLatest.IsLatest"/>, иначе — сбой. Остальные коды — сбой.
/// Команда блокирующая (не форкает), при реальном обновлении качает — отсюда длинный таймаут.
/// </summary>
public sealed class CliUpdater(ICliRunner cli) : ICliUpdater
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(180);
    public async Task<UpdateResult> UpdateAsync(CancellationToken ct = default)
    {
        var r = await cli.RunAsync(["update", "-y"], Timeout, ct);
        var output = AlreadyLatest.CombinedOutput(r);
        var outcome = r.ExitCode switch
        {
            0 => UpdateOutcome.Updated,
            AlreadyLatest.ExitCode when AlreadyLatest.IsLatest(AlreadyLatest.ExitCode, output) =>
                UpdateOutcome.AlreadyLatest,
            _ => UpdateOutcome.Failed,
        };
        return new UpdateResult(outcome, output);
    }
}
