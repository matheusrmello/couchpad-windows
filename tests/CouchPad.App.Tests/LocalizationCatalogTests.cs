using System.Text.Json;

namespace CouchPad.App.Tests;

public sealed class LocalizationCatalogTests
{
    [Fact]
    public void Portuguese_and_english_catalogs_have_matching_nonempty_entries()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Localization");
        var pt = Load(Path.Combine(directory, "Strings.pt-BR.json"));
        var en = Load(Path.Combine(directory, "Strings.en.json"));
        Assert.Equal(pt.Keys.Order(StringComparer.Ordinal), en.Keys.Order(StringComparer.Ordinal));
        Assert.All(pt, item => Assert.False(string.IsNullOrWhiteSpace(item.Value), item.Key));
        Assert.All(en, item => Assert.False(string.IsNullOrWhiteSpace(item.Value), item.Key));
    }

    [Fact]
    public void Catalogs_have_the_expected_key_count()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Localization");
        var pt = Load(Path.Combine(directory, "Strings.pt-BR.json"));
        var en = Load(Path.Combine(directory, "Strings.en.json"));

        // 243 da 1.0.38 menos as 8 chaves do card removido e as 2 da galeria de
        // chips, mais as 12 do hero Aurora.
        Assert.Equal(245, pt.Count);
        Assert.Equal(245, en.Count);
    }

    private static Dictionary<string, string> Load(string path) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
        ?? throw new InvalidDataException("Localization catalog is empty.");
}
