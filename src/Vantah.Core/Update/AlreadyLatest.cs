using Vantah.Core.Cli;

namespace Vantah.Core.Update;

/// <summary>
/// Правило для кода возврата 17: CLI отдаёт его и для «уже актуально», и для сбоя
/// (например, без сети). Различает их текст ответа.
/// </summary>
internal static class AlreadyLatest
{
    public const int ExitCode = 17;

    /// <summary>
    /// true, если код 17 пришёл с пустым выводом или с текстом «latest version»
    /// без учёта регистра.
    /// </summary>
    public static bool IsLatest(int exitCode, string? output) =>
        exitCode == ExitCode
        && (string.IsNullOrWhiteSpace(output)
            || output.Contains("latest version", StringComparison.OrdinalIgnoreCase));

    /// <summary>Вывод CLI без ANSI-кодов: stderr идёт после stdout.</summary>
    public static string CombinedOutput(CliResult r) =>
        Ansi.Strip(string.IsNullOrWhiteSpace(r.Stderr) ? r.Stdout : $"{r.Stdout}\n{r.Stderr}").Trim();
}
