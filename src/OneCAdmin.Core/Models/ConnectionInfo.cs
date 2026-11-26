namespace OneCAdmin.Core.Models;

/// <summary>Соединение с рабочим процессом из вывода rac connection list.</summary>
public sealed record ConnectionInfo
{
    public string Id { get; init; } = "";
    public string ConnId { get; init; } = "";
    public string Host { get; init; } = "";
    public string ProcessId { get; init; } = "";
    public string InfobaseId { get; init; } = "";
    public string Application { get; init; } = "";
    public string ConnectedAt { get; init; } = "";
    public string SessionNumber { get; init; } = "";
    public long BlockedByLs { get; init; }
    public long BlockedByDbms { get; init; }

    public IReadOnlyDictionary<string, string> Raw { get; init; } = new Dictionary<string, string>();

    public static ConnectionInfo FromRecord(IReadOnlyDictionary<string, string> record) => new()
    {
        Id = record.GetValueOrDefault("connection", ""),
        ConnId = record.GetValueOrDefault("conn-id", ""),
        Host = record.GetValueOrDefault("host", ""),
        ProcessId = record.GetValueOrDefault("process", ""),
        InfobaseId = record.GetValueOrDefault("infobase", ""),
        Application = Rac.RacOutputParser.Unquote(record.GetValueOrDefault("application", "")),
        ConnectedAt = record.GetValueOrDefault("connected-at", ""),
        SessionNumber = record.GetValueOrDefault("session-number", ""),
        BlockedByLs = long.TryParse(record.GetValueOrDefault("blocked-by-ls"), out var ls) ? ls : 0,
        BlockedByDbms = long.TryParse(record.GetValueOrDefault("blocked-by-dbms"), out var dbms) ? dbms : 0,
        Raw = record,
    };
}
