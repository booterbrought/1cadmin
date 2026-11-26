using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using OneCAdmin.Core.Models;

namespace OneCAdmin.Core.Configuration;

public sealed class AppConfig
{
    public List<ClusterConnection> Clusters { get; set; } = new();
}

public static class ConfigStore
{
    // Source-gen JsonSerializerContext вместо рефлексивного JsonSerializer:
    // иначе IL-триммер вырезает сериализацию и конфиг перестаёт сохраняться.
    // Энкодер атрибутом не выразить — копируем сгенерированные опции и добавляем его.
    private static readonly JsonSerializerOptions JsonOptions = new(AppJsonContext.Default.Options)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static JsonTypeInfo<AppConfig> TypeInfo =>
        (JsonTypeInfo<AppConfig>)JsonOptions.GetTypeInfo(typeof(AppConfig));

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "1cAdmin", "config.json");

    public static AppConfig Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
            return new AppConfig();
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize(json, TypeInfo) ?? new AppConfig();
    }

    public static void Save(AppConfig config, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(config, TypeInfo));
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    // Имена в конфиге могут быть отредактированы руками в любом регистре
    // (в README — "clusters", Save пишет "Clusters"): сопоставляем нечувствительно.
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AppConfig))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
