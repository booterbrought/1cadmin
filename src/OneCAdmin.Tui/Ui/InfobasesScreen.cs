using OneCAdmin.Core.Models;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Информационные базы: список (число сеансов, блокировка входа), свойства
/// (редактирование), сеансы базы (S), режим обслуживания (M).
/// </summary>
internal class InfobasesScreen : ListScreen<InfobaseInfo>
{
    private static readonly DataTable.Column[] InfobaseColumns =
    [
        new("", 1),
        new("Имя базы", 8),
        new("Описание", 10, Flex: true),
        new("Сеансы", 6),
    ];

    // rac в списке баз не отдаёт ни параметры СУБД, ни sessions-deny (только infobase/name/descr),
    // поэтому в списке число активных сеансов, собираемое вместе со списком
    protected Dictionary<string, int>? _sessionCounts;

    private readonly ClusterContext _ctx;

    public InfobasesScreen(ClusterContext ctx) => _ctx = ctx;

    protected override DataTable.Column[] Columns => InfobaseColumns;
    protected override string Hint => "[Enter] — свойства · [S] — сеансы базы · [M] — режим обслуживания · [R] — обновить · [Esc] — назад";
    protected override string EmptyText => "— нет информационных баз —";
    protected override string LoadingText => "Загрузка баз…";
    protected override string ItemKey(InfobaseInfo item) => item.Id;

    protected override string ScreenName => "Информационные базы";

    protected override string MakeTitle(int count) =>
        Theme.Header(_ctx.ClusterName) + Theme.Faint($"  › Информационные базы  — {count}");

    protected override List<InfobaseInfo> LoadItems()
    {
        var bases = _ctx.Provider.ListInfobasesAsync(_ctx.ClusterId).GetAwaiter().GetResult();
        _sessionCounts = LoadSessionCounts();
        return bases.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Число активных сеансов по каждой базе; null — сеансы получить не удалось.</summary>
    private Dictionary<string, int>? LoadSessionCounts()
    {
        try
        {
            return _ctx.Provider.ListSessionsAsync(_ctx.ClusterId).GetAwaiter().GetResult()
                .GroupBy(s => s.InfobaseId)
                .ToDictionary(g => g.Key, g => g.Count());
        }
        catch (RacException)
        {
            return null; // счётчик сеансов — вспомогательная колонка, не повод терять список
        }
    }

    protected override string[] ToRow(InfobaseInfo b, bool selected) =>
    [
        selected ? "❯" : " ",
        b.Name,
        b.Descr,
        SessionCount(b.Id),
    ];

    // счётчики получены — отсутствие базы в них означает 0 сеансов
    private string SessionCount(string id) =>
        _sessionCounts is null ? "—" : _sessionCounts.TryGetValue(id, out var count) ? count.ToString() : "0";

    protected override object? SortKey(InfobaseInfo b, int column) => column switch
    {
        1 => b.Name,
        2 => b.Descr,
        3 => _sessionCounts is null ? -1 : _sessionCounts.TryGetValue(b.Id, out var count) ? count : 0,
        _ => b.Name,
    };

    protected override void OnEnter(InfobaseInfo infobase)
    {
        PropertiesScreen editor = null!;
        IReadOnlyDictionary<string, string> Load()
        {
            // пока редактор не создан — диалоги рисуются поверх списка, затем — поверх редактора
            var frame = editor is null ? (Func<string>)RenderFrame : editor.Frame;
            var paint = editor is null ? (Action<string>)Painter.Paint : editor.PaintFrame;
            return InfobaseAccess.Get(_ctx,
                () => _ctx.Provider.GetInfobaseAsync(_ctx.ClusterId, infobase.Id).GetAwaiter().GetResult().Raw,
                frame, paint)!;
        }

        editor = new PropertiesScreen($"База {infobase.Name}", Specs.Infobase, Load,
            changes => _ctx.Provider.UpdateInfobaseAsync(_ctx.ClusterId, infobase.Id, changes).GetAwaiter().GetResult());
        editor.Run();
        Painter.Invalidate();
        Reload(quiet: true);
    }

    protected override void OnKey(InputEvent input, InfobaseInfo? current)
    {
        if (current is null)
            return;
        switch (input.Key)
        {
            case ConsoleKey.S:
                new SessionsScreen(_ctx, current.Id, current.Name).Run();
                Painter.Invalidate();
                break;
            case ConsoleKey.M:
                MaintenanceWizard.Run(_ctx, RenderFrame, Painter.Paint, current.Id);
                Painter.Invalidate();
                Reload(quiet: true);
                break;
        }
    }
}
