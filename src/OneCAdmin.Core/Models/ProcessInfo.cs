namespace OneCAdmin.Core.Models;

/// <summary>Рабочий процесс кластера из вывода rac process list.</summary>
public sealed record ProcessInfo
{
    public string Id { get; init; } = "";
    public string Host { get; init; } = "";
    public int Port { get; init; }
    public int Pid { get; init; }
    public bool IsEnabled { get; init; }
    public bool IsRunning { get; init; }
    public string StartedAt { get; init; } = "";
    public string Use { get; init; } = "";
    public int AvailablePerformance { get; init; }
    public int Capacity { get; init; }
    public int Connections { get; init; }
    public long MemorySize { get; init; }
    public double AvgCallTime { get; init; }
    public double AvgDbCallTime { get; init; }

    public IReadOnlyDictionary<string, string> Raw { get; init; } = new Dictionary<string, string>();

    public static ProcessInfo FromRecord(IReadOnlyDictionary<string, string> record) => new()
    {
        Id = record.GetValueOrDefault("process", ""),
        Host = record.GetValueOrDefault("host", ""),
        Port = Int(record, "port"),
        Pid = Int(record, "pid"),
        IsEnabled = IsYes(record.GetValueOrDefault("is-enable")),
        IsRunning = IsYes(record.GetValueOrDefault("running")),
        StartedAt = record.GetValueOrDefault("started-at", ""),
        Use = record.GetValueOrDefault("use", ""),
        AvailablePerformance = Int(record, "available-perfomance"),
        Capacity = Int(record, "capacity"),
        Connections = Int(record, "connections"),
        MemorySize = Long(record, "memory-size"),
        AvgCallTime = Dbl(record, "avg-call-time"),
        AvgDbCallTime = Dbl(record, "avg-db-call-time"),
        Raw = record,
    };

    private static bool IsYes(string? value) => string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);
    private static int Int(IReadOnlyDictionary<string, string> r, string key) => int.TryParse(r.GetValueOrDefault(key), out var v) ? v : 0;
    private static long Long(IReadOnlyDictionary<string, string> r, string key) => long.TryParse(r.GetValueOrDefault(key), out var v) ? v : 0;
    private static double Dbl(IReadOnlyDictionary<string, string> r, string key) => double.TryParse(r.GetValueOrDefault(key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
}
