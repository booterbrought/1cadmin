namespace OneCAdmin.Core.Models;

/// <summary>
/// «Режим обслуживания» информационной базы: блокировка начала сеансов (и, опционально,
/// регламентных заданий) на interval с сообщением и кодом разрешения.
/// </summary>
public sealed record MaintenanceSettings
{
    public required string InfobaseId { get; init; }
    /// <summary>false — снять блокировку.</summary>
    public bool DenySessions { get; init; } = true;
    public bool DenyScheduledJobs { get; init; }
    /// <summary>Начало и конец интервала блокировки; null — бессрочно.</summary>
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public string Message { get; init; } = "";
    /// <summary>Код разрешения: знающие его могут войти вопреки блокировке.</summary>
    public string PermissionCode { get; init; } = "";
}
