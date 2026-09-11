namespace OneCAdmin.Core.Models;

/// <summary>Параметры подключения к кластеру (хранятся в config.json).</summary>
public sealed record ClusterConnection
{
    public string Name { get; init; } = "";
    public string AgentHost { get; init; } = "localhost";
    public int AgentPort { get; init; } = 1540;
    /// <summary>Версия платформы, которой соответствует сервер (для выбора ras.exe).</summary>
    public string PlatformVersion { get; init; } = "";
    public string? ClusterUser { get; init; }
    public string? ClusterPassword { get; init; }
    /// <summary>Администратор информационной базы — нужен для просмотра/изменения свойств баз.</summary>
    public string? InfobaseUser { get; init; }
    public string? InfobasePassword { get; init; }
}
