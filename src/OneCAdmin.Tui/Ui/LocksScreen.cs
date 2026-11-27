using OneCAdmin.Core.Models;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Блокировки кластера (просмотр) и «режим обслуживания» — установка/снятие блокировки
/// начала сеансов базы с сообщением и кодом разрешения.
/// </summary>
internal class LocksScreen : ListScreen<EntityInfo>
{
    private static readonly DataTable.Column[] LockColumns =
    [
        new("", 1),
        new("База / описание", 16, Flex: true),
        new("Соединение", 10),
        new("Сеанс", 10),
        new("Установлена", 11),
    ];

    private readonly ClusterContext _ctx;

    public LocksScreen(ClusterContext ctx) => _ctx = ctx;

    protected override DataTable.Column[] Columns => LockColumns;
    protected override string Hint => "[Enter] — подробности · [M] — режим обслуживания · [R] — обновить · [Esc] — назад";
    protected override string EmptyText => "— нет блокировок —";
    protected override string LoadingText => "Загрузка блокировок…";

    protected override string ScreenName => "Блокировки";

    protected override string MakeTitle(int count) =>
        Theme.Header(_ctx.ClusterName) + Theme.Faint($"  › Блокировки  — {count}");

    protected override string ItemKey(EntityInfo item) => item.Get("object") + item.Get("session") + item.Get("connection");

    protected override List<EntityInfo> LoadItems()
    {
        var locks = _ctx.Provider.ListLocksAsync(_ctx.ClusterId).GetAwaiter().GetResult().ToList();
        _ctx.RefreshInfobaseNames();
        // блокировки баз вперёд, служебные блокировки менеджера — в конец
        return locks
            .OrderBy(l => UiText.ShortGuid(l.Get("object")) == "—" ? 1 : 0)
            .ThenByDescending(l => l.Get("locked"))
            .ToList();
    }

    protected override string[] ToRow(EntityInfo l, bool selected) =>
    [
        selected ? "❯" : " ",
        MainText(l),
        UiText.ShortGuid(l.Get("connection")),
        UiText.ShortGuid(l.Get("session")),
        UiText.FormatTime(l.Get("locked")),
    ];

    /// <summary>
    /// <summary>Главное в строке — описание блокировки: в 8.3.24+ rac в lock list не отдаёт
    /// объект и пишет описание вида «Соединение(retail23,db1,…)». Для старых версий —
    /// имя базы по object, иначе служебная блокировка.</summary>
    private string MainText(EntityInfo l)
    {
        var descr = RacOutputParser.Unquote(l.Get("descr"));
        if (descr.Length > 0)
            return descr;
        return UiText.ShortGuid(l.Get("object")) == "—" ? "(служебная)" : _ctx.InfobaseName(l.Get("object"));
    }

    protected override object? SortKey(EntityInfo l, int column) => column switch
    {
        1 => MainText(l),
        2 => l.Get("connection"),
        3 => l.Get("session"),
        4 => l.Get("locked"),
        _ => l.Get("locked"),
    };

    protected override void OnEnter(EntityInfo item)
    {
        var rows = new List<PropertiesDialog.Row> { PropertiesDialog.Row.Section("Блокировка") };
        Add(rows, "База / описание", MainText(item));
        Add(rows, "Соединение", UiText.ValueOrDash(item.Get("connection")));
        Add(rows, "Сеанс", UiText.ValueOrDash(item.Get("session")));
        Add(rows, "Установлена", UiText.FormatTime(item.Get("locked")));
        Add(rows, "Описание", RacOutputParser.Unquote(item.Get("descr")));
        UiText.AppendExtraFields(rows, item.Raw,
            new HashSet<string>(StringComparer.Ordinal) { "connection", "session", "locked", "descr", "object", "infobase" });
        Show(new PropertiesDialog("Блокировка", rows));
    }

    private static void Add(List<PropertiesDialog.Row> rows, string label, string value)
    {
        if (!string.IsNullOrEmpty(value))
            rows.Add(PropertiesDialog.Row.Field(label, value));
    }

    protected override void OnKey(InputEvent input, EntityInfo? current)
    {
        if (input.Key == ConsoleKey.M)
        {
            var infobaseId = current is not null && UiText.ShortGuid(current.Get("object")) != "—" ? current.Get("object") : null;
            MaintenanceWizard.Run(_ctx, RenderFrame, Painter.Paint, infobaseId);
            Painter.Invalidate();
            Reload(quiet: true);
        }
    }
}
