namespace OneCAdmin.Core.Models;

/// <summary>Сеанс информационной базы из вывода rac session list.</summary>
public sealed record SessionInfo
{
    public string Id { get; init; } = "";          // session (GUID)
    public string SessionNumber { get; init; } = ""; // session-id (номер)
    public string InfobaseId { get; init; } = "";
    public string UserName { get; init; } = "";
    public string Host { get; init; } = "";
    public string AppId { get; init; } = "";
    public string Locale { get; init; } = "";
    public string StartedAt { get; init; } = "";
    public string LastActiveAt { get; init; } = "";
    public bool Hibernate { get; init; }
    public long BlockedByDbms { get; init; }
    public long BlockedByLs { get; init; }
    public long BytesAll { get; init; }
    public long MemoryTotal { get; init; }
    /// <summary>Байт передано из СУБД за всё время соединения (dbms-bytes-all).</summary>
    public long DbmsBytesAll { get; init; }
    /// <summary>Суммарное время захвата СУБД сеансом, мс (duration-all-dbms).</summary>
    public long DurationAllDbms { get; init; }
    /// <summary>Время захвата СУБД текущим вызовом, мс (duration-current-dbms).</summary>
    public long DurationCurrentDbms { get; init; }

    public IReadOnlyDictionary<string, string> Raw { get; init; } =
        new Dictionary<string, string>();

    /// <summary>
    /// Тип сеанса: в новых rac есть поле session-type (user/background/...),
    /// в старых — только код приложения (app-id).
    /// </summary>
    public string SessionType
    {
        get
        {
            if (Raw.TryGetValue("session-type", out var type) && !string.IsNullOrEmpty(type))
                return type;
            return AppId;
        }
    }

    public static SessionInfo FromRecord(IReadOnlyDictionary<string, string> record) => new()
    {
        Id = record.GetValueOrDefault("session", ""),
        SessionNumber = record.GetValueOrDefault("session-id", ""),
        InfobaseId = record.GetValueOrDefault("infobase", ""),
        UserName = record.GetValueOrDefault("user-name", ""),
        Host = record.GetValueOrDefault("host", ""),
        AppId = record.GetValueOrDefault("app-id", ""),
        Locale = record.GetValueOrDefault("locale", ""),
        StartedAt = record.GetValueOrDefault("started-at", ""),
        LastActiveAt = record.GetValueOrDefault("last-active-at", ""),
        Hibernate = string.Equals(record.GetValueOrDefault("hibernate"), "yes", StringComparison.OrdinalIgnoreCase),
        BlockedByDbms = ParseLong(record.GetValueOrDefault("blocked-by-dbms")),
        BlockedByLs = ParseLong(record.GetValueOrDefault("blocked-by-ls")),
        BytesAll = ParseLong(record.GetValueOrDefault("bytes-all")),
        MemoryTotal = ParseLong(record.GetValueOrDefault("memory-total")),
        DbmsBytesAll = ParseLong(record.GetValueOrDefault("dbms-bytes-all")),
        DurationAllDbms = ParseLong(record.GetValueOrDefault("duration-all-dbms")),
        DurationCurrentDbms = ParseLong(record.GetValueOrDefault("duration-current-dbms")),
        Raw = record,
    };

    private static long ParseLong(string? value) =>
        long.TryParse(value, out var result) ? result : 0;
}
