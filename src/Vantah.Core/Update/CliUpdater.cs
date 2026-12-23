using Vantah.Core.Cli;

namespace Vantah.Core.Update;

/// <summary>
/// Устанавливает обновление CLI: <c>update -y</c>. Код 0 = обновлено. Код 17 = «уже актуально»,
/// только если вывод пуст или содержит «latest version»: тот же код CLI отдаёт и при сбое
/// (например, без сети), тогда это сбой. Остальные коды — сбой. Команда блокирующая
/// (не форкает), при реальном обновлении качает — отсюда длинный таймаут.
/// </summary>
public sealed class CliUpdater(ICliRunner cli) : ICliUpdater
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(180);
    private const int AlreadyLatestExitCode = 17;

    public async Task<UpdateResult> UpdateAsync(CancellationToken ct = default)
    {
        var r = await cli.RunAsync(["update", "-y"], Timeout, ct);
        var output = Ansi.Strip(string.IsNullOrWhiteSpace(r.Stderr) ? r.Stdout : $"{r.Stdout}\n{r.Stderr}").Trim();
        var outcome = r.ExitCode switch
        {
            0 => UpdateOutcome.Updated,
            AlreadyLatestExitCode when string.IsNullOrWhiteSpace(output)
                || output.Contains("latest version", StringComparison.OrdinalIgnoreCase) =>
                UpdateOutcome.AlreadyLatest,
            _ => UpdateOutcome.Failed,
        };
        return new UpdateResult(outcome, output);
    }
}
