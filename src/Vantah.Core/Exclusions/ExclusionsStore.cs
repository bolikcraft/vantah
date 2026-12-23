using Vantah.Core.Config;

namespace Vantah.Core.Exclusions;

public sealed class ExclusionsStore
{
    public ExclusionsStore() { }

    /// <summary>Экспорт в произвольный файл (.vantah/.txt) — newline, нормализовано.</summary>
    public void Export(string path, IEnumerable<string> domains)
    {
        // Каталог выбирает пользователь — его права не поджимаем, только сам файл пишем приватным.
        WriteDomains(path, DomainNormalizer.Normalize(domains));
    }

    /// <summary>Импорт из newline-файла — нормализовано.</summary>
    public IReadOnlyList<string> Import(string path) =>
        DomainNormalizer.Normalize(File.ReadAllLines(path));

    private static void WriteDomains(string path, IReadOnlyList<string> normalized)
    {
        var content = normalized.Count == 0 ? "" : string.Join('\n', normalized) + "\n";
        SecureFile.WriteAllText(path, content, secureDirectory: false);
    }
}
