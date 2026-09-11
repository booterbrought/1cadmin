namespace OneCAdmin.Core.Models;

using OneCAdmin.Core.Rac;

/// <summary>Кластер серверов из вывода rac.</summary>
public sealed record ClusterInfo
{
    public string Id { get; init; } = "";
    public string Host { get; init; } = "";
    public int Port { get; init; }
    public string Name { get; init; } = "";

    public static ClusterInfo FromRecord(IReadOnlyDictionary<string, string> record) => new()
    {
        Id = record.GetValueOrDefault("cluster", ""),
        Host = record.GetValueOrDefault("host", ""),
        Port = int.TryParse(record.GetValueOrDefault("port"), out var port) ? port : 0,
        Name = RacOutputParser.Unquote(record.GetValueOrDefault("name")),
    };
}
