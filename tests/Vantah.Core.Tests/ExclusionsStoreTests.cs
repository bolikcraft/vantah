using Vantah.Core.Exclusions;
using Xunit;

public class ExclusionsStoreTests
{
    private static string TempDir() =>
        Path.Combine(Path.GetTempPath(), $"vantah-excl-{Guid.NewGuid():N}");

    [Fact]
    public void Export_then_Import_roundtrips()
    {
        var dir = TempDir();
        var file = Path.Combine(dir, "list.vantah");
        try
        {
            Directory.CreateDirectory(dir);
            var store = new ExclusionsStore();
            store.Export(file, new[] { "x.com", "y.com" });
            Assert.Equal(new[] { "x.com", "y.com" }, store.Import(file));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
