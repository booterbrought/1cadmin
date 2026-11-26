namespace OneCAdmin.Core.Models;

/// <summary>Сущность с произвольным набором полей (сервер, кластер, блокировка): всё лежит в Raw.</summary>
public sealed record EntityInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public IReadOnlyDictionary<string, string> Raw { get; init; } = new Dictionary<string, string>();

    public string Get(string key) => Raw.GetValueOrDefault(key, "");

    public static EntityInfo FromRecord(IReadOnlyDictionary<string, string> record, string idKey, string nameKey = "name") => new()
    {
        Id = Rac.RacOutputParser.Unquote(record.GetValueOrDefault(idKey, "")),
        Name = Rac.RacOutputParser.Unquote(record.GetValueOrDefault(nameKey, "")),
        Raw = record,
    };
}
