using System.IO;
using Vantah.App.Platform;
using Xunit;

public class CursorThemeTests
{
    [Theory]
    [InlineData("'Bibata-Modern-Classic'\n", "Bibata-Modern-Classic")]
    [InlineData("Adwaita", "Adwaita")]
    [InlineData("", null)]
    [InlineData("   \n", null)]
    [InlineData("'../etc'\n", null)]
    public void GSettings_output_is_parsed(string output, string? expected)
    {
        Assert.Equal(expected, CursorTheme.ParseGSettingsValue(output));
    }

    // Каталог без cursors — не тема: libwayland не нашёл бы в нём ни одного курсора.
    [Fact]
    public void Theme_is_found_only_with_cursors_subfolder()
    {
        using var home = new TempDir();
        Directory.CreateDirectory(home.Combine(".local/share/icons/MyTheme/cursors"));
        Directory.CreateDirectory(home.Combine(".icons/EmptyTheme"));

        Assert.Equal(home.Combine(".local/share/icons/MyTheme"),
            CursorTheme.FindThemeDirectory("MyTheme", _ => home.Combine("")));
        Assert.Null(CursorTheme.FindThemeDirectory("EmptyTheme", _ => home.Combine("")));
        Assert.Null(CursorTheme.FindThemeDirectory("Missing", _ => home.Combine("")));
        Assert.Null(CursorTheme.FindThemeDirectory(null, _ => home.Combine("")));
    }

    private sealed class TempDir : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), "vantah-cursor-" + Guid.NewGuid().ToString("N"));

        public string Combine(string relative) => System.IO.Path.Combine(_path, relative);

        public void Dispose()
        {
            if (Directory.Exists(_path)) Directory.Delete(_path, true);
        }
    }
}
