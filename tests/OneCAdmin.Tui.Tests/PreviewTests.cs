using System.Text;
using OneCAdmin.Core.Models;
using OneCAdmin.Core.Platform;
using OneCAdmin.Tui.Ui;
using Xunit;

namespace OneCAdmin.Tui.Tests;

/// <summary>
/// Предпросмотр: реальные экраны и диалоги рендерятся с фиксированным размером окна
/// в %TEMP%\1cadmin_preview\*.ansi (их можно превратить в PNG скриптом tools/ansi2png.ps1
/// и посмотреть глазами). Плюс инварианты: ничего не выходит за ширину окна.
/// </summary>
[Collection("UiSize")]
public class PreviewTests
{
    private const string Ut = "11111111-1111-1111-1111-111111111111";
    private const string Retail = "22222222-2222-2222-2222-222222222222";

    private static readonly Dictionary<string, string> Names = new()
    {
        [Ut] = "UT_TEST_DIV",
        [Retail] = "Retail_23",
    };

    private static ClusterContext Context()
    {
        var platform = new PlatformInstallation(new Version(8, 3, 17, 1549), @"C:\fake\bin");
        var ctx = new ClusterContext(new ClusterConnection
        {
            Name = "DB1",
            AgentHost = "srv-1c",
            AgentPort = 1540,
            PlatformVersion = "8.3.17.1549",
        }, platform, null);
        ctx.ClusterId = "4cc01e06-4109-43b6-b3be-858f428de828";
        ctx.ClusterName = "DB1";
        ctx.SetInfobaseNames(Names);
        return ctx;
    }

    private sealed class FakeSessions(ClusterContext ctx, IReadOnlyList<SessionInfo> sessions) : SessionsScreen(ctx)
    {
        protected override List<SessionInfo> LoadItems() => sessions.OrderBy(s => s.UserName).ToList();
    }

    private sealed class FakeInfobases(ClusterContext ctx, IReadOnlyList<InfobaseInfo> bases) : InfobasesScreen(ctx)
    {
        protected override List<InfobaseInfo> LoadItems()
        {
            _sessionCounts = new Dictionary<string, int> { [Ut] = 7, [Retail] = 3 };
            return bases.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    private sealed class FakeLocks(ClusterContext ctx, IReadOnlyList<EntityInfo> locks) : LocksScreen(ctx)
    {
        protected override List<EntityInfo> LoadItems() => locks.ToList();
    }

    private static List<SessionInfo> Sessions()
    {
        var names = new[] { "Асланов Руслан", "Вагапова Евгения Николаевна", "Горюнова М. В.", "Дансорулова Саня", "Еркошуян А.А.", "Завьяр И13микророганов", "Касыр Суза-Батора", "Непитаев Дмитрий Викторович", "polinomtsd10", "mm" };
        var list = new List<SessionInfo>();
        for (var i = 0; i < names.Length; i++)
        {
            list.Add(SessionInfo.FromRecord(new Dictionary<string, string>
            {
                ["session"] = Guid.NewGuid().ToString(),
                ["session-id"] = (12 + i).ToString(),
                ["infobase"] = i % 3 == 0 ? Retail : Ut,
                ["user-name"] = names[i],
                ["host"] = i % 2 == 0 ? "ts1" : "tsr",
                ["app-id"] = i % 4 == 0 ? "1CV8" : "1CV8C",
                ["started-at"] = $"2026-11-25T0{8 + i % 2}:{10 + i}:22",
                ["last-active-at"] = $"2026-11-25T10:2{i % 10}:{30 + i}",
                ["hibernate"] = i % 5 == 0 ? "yes" : "no",
                ["blocked-by-dbms"] = i == 4 ? "1" : "0",
                ["memory-total"] = (150_000_000 + i * 7_654_321).ToString(),
                ["duration-current-dbms"] = (i * 1234).ToString(),
            }));
        }
        return list;
    }

    private static string Directory_() => Path.Combine(Path.GetTempPath(), "1cadmin_preview");

    private static void Save(string name, string frame)
    {
        Directory.CreateDirectory(Directory_());
        File.WriteAllText(Path.Combine(Directory_(), name + ".ansi"), frame, new UTF8Encoding(false));
    }

    private static void AssertFits(string frame)
    {
        foreach (var line in frame.Split('\n'))
            Assert.True(AnsiText.VisibleLength(line) <= UiSize.Width, $"строка шире окна ({AnsiText.VisibleLength(line)} > {UiSize.Width}): {AnsiText.Slice(line, 0, 60)}");
    }

    [Fact]
    public void Render_previews()
    {
        UiSize.Set(132, 30);
        var ctx = Context();
        var sessions = new FakeSessions(ctx, Sessions());

        typeof(ListScreen<SessionInfo>).GetMethod("Reload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(sessions, new object[] { true });
        var frame = sessions.Frame();
        AssertFits(frame);
        Save("01_sessions", frame);

        var hub = new HubScreen(ctx);
        AssertFits(hub.Render());
        Save("02_hub", hub.Render());

        var confirm = DialogOverlay.Apply(frame, new ConfirmDialog("Снять сеанс?",
            "Сеанс 17: Асланов Руслан\nUT_TEST_DIV · 1CV8 · ts1 · начат 25.11 09:22", DialogKind.Danger, "Снять", "Отмена"), UiSize.Width, UiSize.Height);
        AssertFits(confirm);
        Save("03_confirm_over_sessions", confirm);

        var input = DialogOverlay.Apply(frame, new TextInputDialog("Блокировка сеансов — Retail_23", "Длительность, часов (0 — бессрочно)", "1"), UiSize.Width, UiSize.Height);
        AssertFits(input);
        Save("04_input_over_sessions", input);

        var select = DialogOverlay.Apply(frame, new SelectDialog<string>("Регламентные задания", "На время блокировки",
            [new("off", "Разрешить"), new("on", "Запретить")]), UiSize.Width, UiSize.Height);
        AssertFits(select);
        Save("05_select_over_sessions", select);

        var maintenance = DialogOverlay.Apply(frame, new ConfirmDialog("Установить блокировку?",
            "База:                  Retail_23\nНачало:                25.11.2026 12:40\nОкончание:             25.11.2026 13:40\nРегламентные задания:  разрешены\nКод разрешения:        —\n\nСообщение: Идёт обслуживание информационной базы. Вход временно запрещён.",
            DialogKind.Question, "Установить", "Отмена"), UiSize.Width, UiSize.Height);
        AssertFits(maintenance);
        Save("06_maintenance_summary", maintenance);

        var error = DialogOverlay.Apply(frame, new MessageDialog("Не удалось подключиться",
            "Ни одна установленная платформа не подошла к агенту srv-1c:1540.\n\nПроверьте адрес и доступность порта, права администратора кластера (E — изменить).",
            DialogKind.Danger), UiSize.Width, UiSize.Height);
        AssertFits(error);
        Save("07_error_over_sessions", error);

        // подробности сеанса: реальный PropertiesDialog с секциями (Enter в списке сеансов)
        var detailSession = Sessions().First(s => s.BlockedByDbms > 0);
        var details = DialogOverlay.Apply(frame,
            new PropertiesDialog($"Сеанс {detailSession.SessionNumber}: {detailSession.UserName}", sessions.Details(detailSession)),
            UiSize.Width, UiSize.Height);
        AssertFits(details);
        Save("13_session_details", details);

        var info = new Dictionary<string, string>
        {
            ["infobase"] = Retail,
            ["name"] = "Retail_23",
            ["descr"] = "Розница 2.3, основной",
            ["dbms"] = "MSSQLServer",
            ["db-server"] = "sql-prod-01",
            ["db-name"] = "Retail_23",
            ["db-user"] = "sa",
            ["db-pwd"] = "",
            ["locale"] = "ru_RU",
            ["security-level"] = "0",
            ["sessions-deny"] = "off",
            ["scheduled-jobs-deny"] = "off",
            ["license-distribution"] = "allow",
            ["permission-code"] = "",
            ["denied-message"] = "",
        };
        var propertiesScreen = new PropertiesScreen("База Retail_23", Specs.Infobase, () => info, _ => { });
        typeof(PropertiesScreen).GetMethod("Reload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(propertiesScreen, null);
        var properties = propertiesScreen.Frame();
        Assert.Contains("Розница 2.3", properties);
        AssertFits(properties);
        Save("08_properties", properties);

        // список баз: число сеансов (rac параметры СУБД и sessions-deny в списке не отдаёт)
        var bases = new List<InfobaseInfo>
        {
            new() { Id = Retail, Name = "Retail_23", Descr = "Розница 2.3, основной" },
            new() { Id = Ut, Name = "UT_TEST_DIV", Descr = "Тестовый контур разработки" },
            new() { Id = "33333333-3333-3333-3333-333333333333", Name = "Архив_БУ", Descr = "" },
        };
        var infobases = new FakeInfobases(ctx, bases);
        typeof(ListScreen<InfobaseInfo>).GetMethod("Reload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(infobases, new object[] { true });
        var infobasesFrame = infobases.Frame();
        Assert.Contains("7", infobasesFrame);
        Assert.Contains("3", infobasesFrame);
        AssertFits(infobasesFrame);
        Save("11_infobases", infobasesFrame);

        // блокировки: база (старый rac), описание от 8.3.27 и служебная
        var locks = new FakeLocks(ctx,
        [
            EntityInfo.FromRecord(new Dictionary<string, string>
            {
                ["object"] = Retail,
                ["infobase"] = Retail,
                ["connection"] = "44444444-4444-4444-4444-444444444444",
                ["session"] = "55555555-5555-5555-5555-555555555555",
                ["locked"] = "yes",
                ["descr"] = "",
            }, "object"),
            EntityInfo.FromRecord(new Dictionary<string, string>
            {
                ["connection"] = "66666666-6666-6666-6666-666666666666",
                ["session"] = "77777777-7777-7777-7777-777777777777",
                ["locked"] = "yes",
                ["descr"] = "\"Соединение(retail23,db1,1434,1538)\"",
            }, "object"),
            EntityInfo.FromRecord(new Dictionary<string, string>
            {
                ["connection"] = "88888888-8888-8888-8888-888888888888",
                ["session"] = "99999999-9999-9999-9999-999999999999",
                ["locked"] = "yes",
                ["descr"] = "",
            }, "object"),
        ]);
        typeof(ListScreen<EntityInfo>).GetMethod("Reload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(locks, new object[] { true });
        var locksFrame = locks.Frame();
        Assert.Contains("Retail_23", locksFrame);
        Assert.Contains("Соединение(retail23,db1,1434,1538)", locksFrame);
        Assert.Contains("(служебная)", locksFrame);
        AssertFits(locksFrame);
        Save("12_locks", locksFrame);

        // широкое окно: свободное место получает колонка «Пользователь», имена видны целиком
        UiSize.Set(170, 30);
        var wide = new FakeSessions(ctx, Sessions());
        typeof(ListScreen<SessionInfo>).GetMethod("Reload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(wide, new object[] { true });
        var wideFrame = wide.Frame();
        AssertFits(wideFrame);
        Assert.Contains("Вагапова Евгения Николаевна", wideFrame);
        Save("10_sessions_wide", wideFrame);

        // узкое окно: таблица должна сжаться, а не вылезти
        UiSize.Set(80, 20);
        var narrow = new FakeSessions(ctx, Sessions());
        typeof(ListScreen<SessionInfo>).GetMethod("Reload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(narrow, new object[] { true });
        var narrowFrame = narrow.Frame();
        AssertFits(narrowFrame);
        Save("09_sessions_narrow", narrowFrame);
    }
}

internal static class ListScreenExtensions
{
    /// <summary>Кадр экрана-списка (RenderFrame защищён — достаём через рефлексию для предпросмотра).</summary>
    public static string Frame<T>(this ListScreen<T> screen) =>
        (string)typeof(ListScreen<T>).GetMethod("RenderFrame", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(screen, null)!;
}
