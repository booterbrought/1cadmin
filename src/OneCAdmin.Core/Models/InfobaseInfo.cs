namespace OneCAdmin.Core.Models;

/// <summary>Информационная база кластера из вывода rac (summary list / info).</summary>
public sealed record InfobaseInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Descr { get; init; } = "";
    public string Dbms { get; init; } = "";
    public string DbServer { get; init; } = "";
    public string DbName { get; init; } = "";
    public string DbUser { get; init; } = "";
    public string Locale { get; init; } = "";
    public string SecurityLevel { get; init; } = "";
    public string SessionsDeny { get; init; } = "";
    public string ScheduledJobsDeny { get; init; } = "";
    public string LicenseDistribution { get; init; } = "";

    public IReadOnlyDictionary<string, string> Raw { get; init; } =
        new Dictionary<string, string>();

    public static InfobaseInfo FromRecord(IReadOnlyDictionary<string, string> record) => new()
    {
        Id = record.GetValueOrDefault("infobase", ""),
        Name = record.GetValueOrDefault("name", ""),
        Descr = record.GetValueOrDefault("descr", ""),
        Dbms = record.GetValueOrDefault("dbms", ""),
        DbServer = record.GetValueOrDefault("db-server", ""),
        DbName = record.GetValueOrDefault("db-name", ""),
        DbUser = record.GetValueOrDefault("db-user", ""),
        Locale = record.GetValueOrDefault("locale", ""),
        SecurityLevel = record.GetValueOrDefault("security-level", ""),
        SessionsDeny = record.GetValueOrDefault("sessions-deny", ""),
        ScheduledJobsDeny = record.GetValueOrDefault("scheduled-jobs-deny", ""),
        LicenseDistribution = record.GetValueOrDefault("license-distribution", ""),
        Raw = record,
    };
}
