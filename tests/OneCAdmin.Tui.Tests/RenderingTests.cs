using System.Reflection;
using OneCAdmin.Core.Models;
using OneCAdmin.Core.Platform;
using OneCAdmin.Tui.Ui;
using Xunit;

namespace OneCAdmin.Tui.Tests;

/// <summary>Инварианты отрисовки: все строки рамок и таблиц одинаковой видимой ширины, диалоги ведут себя по клавишам.
/// Общая коллекция с PreviewTests: тесты трогают глобальный UiSize, параллельно с ними запускать нельзя.</summary>
[Collection("UiSize")]
public class RenderingTests
{
    private static DataTable.Column[] Columns =>
    [
        new("", 1),
        new("Пользователь", 8),
        new("База", 6),
        new("Память", 6),
    ];

    private static DataTable SampleTable(int width, int rows = 3) =>
        new(Theme.Header("Кластер") + Theme.Faint(" › Сеансы — 3"),
            Columns,
            Enumerable.Range(0, rows).Select(i => new[] { i == 1 ? "❯" : " ", $"Пользователь {i}", "UT", $"{i * 10}" }).ToList(),
            Theme.Faint("подсказка"), 1, 0, 20, 2, false);

    [Theory]
    [InlineData(80)]
    [InlineData(120)]
    [InlineData(40)]
    public void Table_lines_have_equal_visible_width_and_fit_window(int width)
    {
        var lines = SampleTable(width).Render(width).Split('\n');

        // заголовок экрана, верх, шапка, разделитель, 3 строки, низ, подсказка
        Assert.Equal(9, lines.Length);
        var body = lines.Skip(1).Take(7).ToArray();
        var tableWidth = AnsiText.VisibleLength(body[0]);
        Assert.True(tableWidth <= width - 1, $"таблица шире окна: {tableWidth} > {width - 1}");
        Assert.All(body, line => Assert.Equal(tableWidth, AnsiText.VisibleLength(line)));
        Assert.True(body[0].StartsWith("\x1b[38;2;95;102;118m╭"), body[0]);
        Assert.True(body[^1].Contains('╰'), body[^1]);
    }

    [Fact]
    public void Table_selected_row_has_accent_background()
    {
        var table = SampleTable(100);
        var lines = table.Render(100).Split('\n');

        Assert.Contains("\x1b[48;2;" + Theme.AccentBg + "m", lines[5]); // выбранная строка
        Assert.DoesNotContain("\x1b[48;2;" + Theme.AccentBg + "m", lines[4]);
        Assert.Contains("❯", lines[5]);
    }

    [Fact]
    public void Table_hit_testing_maps_header_and_rows()
    {
        var table = SampleTable(100);
        table.Render(100);

        Assert.Equal(0, table.HitColumn(2, 1));                                   // первая колонка начинается сразу после рамки
        Assert.Equal(1, table.HitColumn(2, table.ColumnRanges[1].Start));
        Assert.Equal(-1, table.HitColumn(2, 0));                                  // сама рамка
        Assert.Equal(-1, table.HitColumn(3, 5));                                  // разделитель — не заголовок
        Assert.Equal(0, table.HitRow(4));
        Assert.Equal(2, table.HitRow(6));
        Assert.Equal(-1, table.HitRow(7)); // нижняя граница
        Assert.Equal(-1, table.HitRow(2)); // заголовок
    }

    [Theory]
    [InlineData(44)]
    [InlineData(70)]
    public void Box_lines_have_equal_visible_width(int width)
    {
        var box = Box.Render("Заголовок", ["строка", "", Theme.Faint("подсказка")], width, Theme.Question);

        Assert.Equal(5, box.Count);
        Assert.All(box, line => Assert.Equal(width, AnsiText.VisibleLength(line)));
        Assert.Contains("╭─", AnsiText.Slice(box[0], 0, 4));
        Assert.Contains("Заголовок", box[0]);
        Assert.Contains("╰", box[^1]);
    }

    [Fact]
    public void Overlay_keeps_frame_lines_and_centers_dialog()
    {
        var frame = SampleTable(90).Render(90);
        var dialog = new ConfirmDialog("Снять сеанс?", "Сеанс 12", DialogKind.Danger);

        // окно 14 строк: кадр таблицы (9 строк) короче окна, диалог центрируется и выходит за кадр
        var result = DialogOverlay.Apply(frame, dialog, 90, 14).Split('\n');
        var original = frame.Split('\n');

        Assert.Equal(dialog.Top + dialog.Height, result.Length); // кадр дополнен до низа диалога
        Assert.Equal(original[0], result[0]);                    // строки выше диалога не тронуты
        Assert.Contains("Снять сеанс?", result[dialog.Top]);
        // внутри диалога: слева осталась часть таблицы, справа — тоже, ширина не уменьшилась
        var overlaid = result[dialog.Top];
        Assert.True(AnsiText.VisibleLength(overlaid) >= AnsiText.VisibleLength(original[dialog.Top]));
        Assert.Equal(dialog.Width, AnsiText.VisibleLength(AnsiText.Slice(overlaid, dialog.Left, dialog.Left + dialog.Width)));
        // под таблицей диалог продолжается: строки дополнены пробелами слева
        Assert.Equal(dialog.Left, AnsiText.VisibleLength(AnsiText.Slice(result[^1], 0, dialog.Left)));
    }

    [Fact]
    public void ConfirmDialog_options_by_keys_and_mouse()
    {
        var dialog = new ConfirmDialog("Title", "Body");
        Assert.False(dialog.HandleKey(Key(ConsoleKey.UpArrow)));          // переключение не закрывает
        Assert.True(dialog.HandleKey(Key(ConsoleKey.Enter)), "после ↑ выбран вариант 2 — Enter закрывает");
        Assert.False(dialog.Result);

        var yes = new ConfirmDialog("T", "B");
        Assert.True(yes.HandleKey(Key(ConsoleKey.D1)));
        Assert.True(yes.Result);

        var no = new ConfirmDialog("T", "B");
        no.Render(80);
        Assert.True(no.HandleMouse(3, 3)); // строка «1  Да»: рамка + тело + пустая строка
        Assert.True(no.Result);
    }

    [Fact]
    public void SelectDialog_filters_and_selects()
    {
        var items = new[]
        {
            new SelectDialog<string>.Item("ut", "UT_TEST_DIV"),
            new SelectDialog<string>.Item("ret", "Retail_23"),
            new SelectDialog<string>.Item("kam", "Kamin_test"),
        };
        var dialog = new SelectDialog<string>("База", "Информационная база", items);
        Type(dialog, "ret");
        Assert.True(dialog.HandleKey(Key(ConsoleKey.Enter)));
        Assert.Equal("ret", dialog.Result);

        var escaped = new SelectDialog<string>("База", "Информационная база", items);
        Type(escaped, "zzz");
        Assert.False(escaped.HandleKey(Key(ConsoleKey.Escape)), "первый Esc очищает фильтр");
        Assert.Null(escaped.Result);
        Assert.True(escaped.HandleKey(Key(ConsoleKey.Escape)));
        Assert.Null(escaped.Result);

        var miss = new SelectDialog<string>("База", "Информационная база", items);
        Type(miss, "zzz");
        Assert.True(miss.HandleKey(Key(ConsoleKey.Enter)), "ничего не найдено — Enter закрывает без результата");
        Assert.Null(miss.Result);
    }

    [Fact]
    public void TextInputDialog_edits_validates_and_masks_secret()
    {
        var dialog = new TextInputDialog("Порт", "Порт агента", "1540", validate: v => int.TryParse(v, out _) ? null : "Не число")
        {
            Secret = true,
        };
        Assert.False(dialog.HandleKey(Key(ConsoleKey.Backspace)));
        Assert.False(dialog.HandleKey(Key(ConsoleKey.Backspace)));
        Assert.Equal("15", dialog.Value);
        Assert.False(dialog.HandleKey(Text('8')));
        Assert.Equal("158", dialog.Value);

        Type(dialog, "x");
        Assert.False(dialog.HandleKey(Key(ConsoleKey.Enter)), "ошибка валидации не закрывает");
        Assert.Null(dialog.Result);

        Assert.False(dialog.HandleKey(Key(ConsoleKey.Backspace)));
        Assert.True(dialog.HandleKey(Key(ConsoleKey.Enter)));
        Assert.Equal("158", dialog.Result);

        // секрет не показывается в открытом виде
        Assert.DoesNotContain("158", string.Join("\n", dialog.Render(80)));
        Assert.Contains("●●●", string.Join("\n", dialog.Render(80)));
    }

    [Fact]
    public void MessageDialog_closes_on_enter_and_click()
    {
        var message = new MessageDialog("Ошибка", "Не удалось подключиться к агенту", DialogKind.Danger);
        message.Render(80);
        Assert.True(message.HandleKey(Key(ConsoleKey.Enter)));

        var other = new MessageDialog("Готово", "Сохранено", DialogKind.Success);
        DialogOverlay.Apply("кадр", other, 80, 24); // геометрия рамки заполняется при отрисовке оверлея
        Assert.True(other.HandleMouse(1, 1));
        Assert.False(other.HandleMouse(-5, 1)); // клик мимо рамки
    }

    [Fact]
    public void AnsiText_measures_and_cuts_by_visible_columns()
    {
        const string colored = "\x1b[1mAB\x1b[0mCD";
        Assert.Equal(4, AnsiText.VisibleLength(colored));
        Assert.Equal("\x1b[1mAB\x1b[0mC", AnsiText.Slice(colored, 0, 3));
        Assert.Equal(7, AnsiText.VisibleLength(AnsiText.PadRight(colored, 7)));
        Assert.Equal(3, AnsiText.VisibleLength(AnsiText.Trunc(colored, 3))); // «AB…»
        Assert.Equal(new[] { "aa bb", "cc" }, AnsiText.Wrap("aa bb cc", 5));
    }

    [Fact]
    public void DataTable_windows_rows_and_maps_hits_to_absolute_rows()
    {
        var columns = new DataTable.Column[] { new("", 1), new("Имя", 10, Flex: true) };
        var rows = Enumerable.Range(0, 52)
            .Select(i => new[] { i == 42 ? "❯" : " ", $"user-{i:00}" })
            .ToList();
        var table = new DataTable("T", columns, rows, "hint", selected: 42, firstVisible: 20, visibleCount: 32, sortColumn: null, sortDesc: false);

        var lines = table.Render(100).Split('\n');
        Assert.Equal(38, lines.Length); // заголовок + рамка(2) + шапка + разделитель + 32 строки + низ + подсказка
        var body = lines.Skip(4).Take(32).ToArray();
        Assert.Contains("user-20", body[0]);
        Assert.Contains("user-51", body[^1]);
        var highlighted = Assert.Single(body, l => l.Contains("\x1b[48;2;" + Theme.AccentBg + "m"));
        Assert.Contains("user-42", highlighted);
        Assert.Equal(42, table.HitRow(4 + (42 - 20))); // клик по выделенной строке
        Assert.Equal(20, table.HitRow(4));             // первая видимая
        Assert.Equal(-1, table.HitRow(4 + 32));        // ниже окна
    }

    internal sealed class FakeSessionList(ClusterContext ctx, List<SessionInfo> items) : SessionsScreen(ctx)
    {
        protected override List<SessionInfo> LoadItems() => items;
    }

    /// <summary>Регрессия: в конце длинного списка окно оставалось полным, а таблица
    /// сжималась (двойная нарезка ListScreen+DataTable) и выделение пропадало.</summary>
    [Fact]
    public void Sessions_screen_keeps_full_viewport_when_scrolled_to_end()
    {
        UiSize.Set(120, 40); // MaxRows = 32
        try
        {
            var ctx = new ClusterContext(new ClusterConnection { Name = "DB1", AgentHost = "srv", AgentPort = 1540 },
                new PlatformInstallation(new Version(8, 3, 17, 1549), @"C:\fake\bin"), null);
            ctx.ClusterName = "DB1";
            var items = Enumerable.Range(0, 52).Select(i => SessionInfo.FromRecord(new Dictionary<string, string>
            {
                ["session"] = $"00000000-0000-0000-0000-{i:000000000000}",
                ["session-id"] = i.ToString(),
                ["user-name"] = $"user-{i:00}",
            })).ToList();
            SessionsScreen screen = new FakeSessionList(ctx, items);

            var t = typeof(ListScreen<SessionInfo>);
            t.GetField("Items", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(screen, items);
            t.GetField("Selected", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(screen, 51);
            t.GetField("_scroll", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(screen, 19);

            var frame = (string)t.GetMethod("RenderFrame", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(screen, null)!;
            var lines = frame.Split('\n');

            Assert.Equal(38, lines.Length); // окно осталось полным, а не 52 − scroll
            Assert.Contains("user-20", frame);              // первая видимая строка
            Assert.Contains("user-51", frame);              // последняя (выбранная)
            Assert.DoesNotContain("user-19", frame);        // выше окна — не рисуется
            var selected = Assert.Single(lines, l => l.Contains("\x1b[48;2;" + Theme.AccentBg + "m"));
            Assert.Contains("user-51", selected);
            Assert.Contains("❯", selected);
        }
        finally
        {
            UiSize.Set(120, 30);
        }
    }

    /// <summary>Регрессия: ввод в диалоге перекрашивал кадр только при закрытии —
    /// печатаемый текст «не появлялся», реагировал лишь Esc.</summary>
    [Fact]
    public void DialogHost_repaints_frame_after_each_keypress()
    {
        var dialog = new TextInputDialog("Блокировка сеансов", "Код разрешения", "12");
        string Frame() => DialogOverlay.Apply("экран", dialog, 80, 20);
        var paints = new List<string>();
        var keys = new Queue<InputEvent>([
            new InputEvent(InputKind.Key, ConsoleKey.A, 'a', 0, 0),
            new InputEvent(InputKind.Key, ConsoleKey.B, 'b', 0, 0),
            new InputEvent(InputKind.Key, ConsoleKey.Enter, '\r', 0, 0),
        ]);

        DialogHost.Show(dialog, paints.Add, Frame, () => "экран", () => keys.Dequeue());

        Assert.Equal("12ab", dialog.Result);
        Assert.Equal(4, paints.Count); // начальный кадр + после каждой клавиши + финальный
        Assert.Contains("12a", paints[1]);
        Assert.Contains("12ab", paints[2]);
        Assert.Equal("экран", paints[3]); // после закрытия — кадр без диалога
    }

    /// <summary>Регрессия: окно подробностей было высотой с видимый срез — при прокрутке
    /// секций (пустая строка + заголовок) рамка прыгала вверх-вниз.</summary>
    [Fact]
    public void Properties_dialog_keeps_fixed_height_while_scrolling()
    {
        var rows = new List<PropertiesDialog.Row> { PropertiesDialog.Row.Section("Сеанс") };
        for (var i = 0; i < 30; i++)
            rows.Add(PropertiesDialog.Row.Field($"поле-{i}", i.ToString()));
        rows.Add(PropertiesDialog.Row.Section("Нагрузка"));
        rows.Add(PropertiesDialog.Row.Field("Память", "1 ГБ"));

        var dialog = new PropertiesDialog("Сеанс 17: user", rows);
        var t = dialog.GetType();
        var scroll = t.GetField("_scroll", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var render = t.GetMethod("Render", BindingFlags.Public | BindingFlags.Instance)!;

        scroll.SetValue(dialog, 0);
        var atTop = ((System.Collections.Generic.List<string>)render.Invoke(dialog, [80])!).Count;

        scroll.SetValue(dialog, 20); // внутри среза секция — высота не должна измениться
        var scrolled = ((System.Collections.Generic.List<string>)render.Invoke(dialog, [80])!).Count;

        Assert.Equal(atTop, scrolled);
    }

    [Fact]
    public void DataTable_shows_scrollbar_only_when_scrollable()
    {
        var columns = new[] { new DataTable.Column("", 1), new DataTable.Column("Имя", 12, Flex: true) };
        var rows = Enumerable.Range(0, 52).Select(i => new[] { " ", $"user-{i:00}" }).ToList();

        var scrolled = new DataTable("T", columns, rows, "hint", selected: 0, firstVisible: 0, visibleCount: 20, sortColumn: null, sortDesc: false);
        var lines = scrolled.Render(100).Split('\n');
        var body = lines[1..^1]; // всё, кроме заголовка и подсказки — одинаковой ширины
        Assert.All(body, l => Assert.Equal(AnsiText.VisibleLength(body[0]), AnsiText.VisibleLength(l)));
        Assert.Contains("┬───╮", lines[1]); // рамка с рельсовым сегментом
        Assert.Contains("█", lines[5]); // бегунок в видимой части

        var fit = new DataTable("T", columns, rows.Take(10).ToList(), "hint", selected: 0, firstVisible: 0, visibleCount: 20, sortColumn: null, sortDesc: false);
        var fitLines = fit.Render(100).Split('\n');
        Assert.DoesNotContain("█", string.Join("\n", fitLines)); // влезает — рельсы нет
    }

    [Fact]
    public void Hint_markup_highlights_key_tokens()
    {
        var hint = Theme.Hint("[R] — обновить · [Esc] — назад");
        Assert.Contains(Theme.Header("R"), hint);
        Assert.Contains(Theme.Header("Esc"), hint);
        Assert.Contains(Theme.Faint(" — обновить · "), hint);
        Assert.Contains(Theme.Faint(" — назад"), hint);
        Assert.Contains(Theme.Faint("[R — обновить"), Theme.Hint("[R — обновить")); // незакрытая скобка
    }

    [Theory]
    [InlineData(90)]
    [InlineData(100)]
    [InlineData(105)]
    [InlineData(110)]
    [InlineData(114)]
    [InlineData(115)]
    [InlineData(116)]
    [InlineData(117)]
    [InlineData(118)]
    [InlineData(119)]
    [InlineData(120)]
    [InlineData(125)]
    [InlineData(132)]
    [InlineData(140)]
    public void Sessions_table_fits_window_at_every_width(int windowWidth) => RunSessionsScrolled(windowWidth, 26);

    private static void RunSessionsScrolled(int windowWidth, int height)
    {
        UiSize.Set(windowWidth, height);
        try
        {
            var ctx = new ClusterContext(new ClusterConnection { Name = "DB1", AgentHost = "srv", AgentPort = 1540 },
                new PlatformInstallation(new Version(8, 3, 17, 1549), @"C:\fake\bin"), null);
            ctx.ClusterName = "DB1";
            var items = Enumerable.Range(0, 70).Select(i => SessionInfo.FromRecord(new Dictionary<string, string>
            {
                ["session"] = $"00000000-0000-0000-0000-{i:000000000000}",
                ["session-id"] = i.ToString(),
                ["user-name"] = $"u{i:00}",
                ["host"] = "ts1",
                ["memory-total"] = "11000000",
            })).ToList();
            SessionsScreen screen = new FakeSessionList(ctx, items);

            var t = typeof(ListScreen<SessionInfo>);
            t.GetField("Items", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(screen, items);
            t.GetField("Selected", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(screen, 69);

            var frame = (string)t.GetMethod("RenderFrame", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(screen, null)!;
            var lines = frame.Split('\n');

            // ни одна строка кадра не шире окна — иначе painter обрежет её с «…»
            Assert.All(lines, l => Assert.True(AnsiText.VisibleLength(l) <= UiSize.Width - 1,
                $"ширина {windowWidth}: строка {AnsiText.VisibleLength(l)} > {UiSize.Width - 1}: [{AnsiText.Slice(l, 0, 200)}]"));
            Assert.Contains("u69", lines[^3]); // выбранная (последняя) строка видна
        }
        finally
        {
            UiSize.Set(120, 30);
        }
    }

    [Fact]
    public void Scroll_rail_thumb_reaches_track_end_at_full_scroll()
    {
        Assert.Equal(Theme.Header("█"), UiText.ScrollRailGlyph(30, 16, 14, 14, 13)); // доскроллили — бегунок в конце
        Assert.Equal(Theme.Header("█"), UiText.ScrollRailGlyph(30, 0, 14, 14, 0));   // в начале — в начале
        Assert.Equal(Theme.Faint("│"), UiText.ScrollRailGlyph(30, 0, 14, 14, 13));
    }

    [Fact]
    public void MapChar_treats_del_as_backspace()
    {
        Assert.Equal(ConsoleKey.Backspace, Interactive.MapChar('\x7f')); // многие терминалы шлют DEL
        Assert.Equal(ConsoleKey.Backspace, Interactive.MapChar('\b'));
        Assert.Equal(ConsoleKey.Enter, Interactive.MapChar('\r'));
    }

    /// <summary>Русская раскладка: хоткеи работают по физическому расположению клавиш.</summary>
    [Fact]
    public void MapChar_maps_russian_layout_to_qwerty_keys()
    {
        Assert.Equal(ConsoleKey.R, Interactive.MapChar('к'));
        Assert.Equal(ConsoleKey.R, Interactive.MapChar('К'));
        Assert.Equal(ConsoleKey.D, Interactive.MapChar('в'));
        Assert.Equal(ConsoleKey.S, Interactive.MapChar('ы'));
        Assert.Equal(ConsoleKey.M, Interactive.MapChar('ь'));
        Assert.Equal(ConsoleKey.Q, Interactive.MapChar('й'));
        Assert.Equal(ConsoleKey.None, Interactive.MapChar('ё')); // вне хоткеев — остаётся текстом
    }

    [Fact]
    public void Properties_dialog_renders_sections_and_fields()
    {
        var dialog = new PropertiesDialog("Блокировка",
        [
            PropertiesDialog.Row.Section("Блокировка"),
            PropertiesDialog.Row.Field("База / описание", "Retail_23"),
            PropertiesDialog.Row.Field("Соединение", "5cf4ae24-7b11"),
            PropertiesDialog.Row.Section("Прочее"),
            PropertiesDialog.Row.Field("channel", "1"),
        ]);

        var text = string.Join("\n", dialog.Render(80));
        Assert.Contains("Retail_23", text);
        Assert.Contains(Theme.Header("Прочее"), text);
        Assert.Contains("channel", text);
    }

    [Fact]
    public void Properties_screen_applies_all_changes_in_one_batch()
    {
        var saved = new List<IReadOnlyDictionary<string, string>>();
        var info = new Dictionary<string, string> { ["name"] = "\"Локальный\"", ["expiration-timeout"] = "60" };
        var screen = new PropertiesScreen("Кластер", Specs.Cluster, () => info, changes => saved.Add(changes));
        var t = screen.GetType();

        t.GetField("_info", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(screen, info);
        var pending = new Dictionary<string, string> { ["name"] = "Прод", ["expiration-timeout"] = "120" };
        t.GetField("_pending", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(screen, pending);

        var ok = (bool)t.GetMethod("ApplyBatch", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(screen, [new Dictionary<string, string>(pending)])!;

        Assert.True(ok);
        Assert.Single(saved);
        Assert.Equal("Прод", saved[0]["name"]);           // все правки ушли одной командой
        Assert.Equal("120", saved[0]["expiration-timeout"]);
        Assert.Empty((IReadOnlyDictionary<string, string>)t.GetField("_pending",
            BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(screen)!);
    }

    [Fact]
    public void Properties_screen_marks_pending_rows_without_cursor_symbol()
    {
        UiSize.Set(120, 40);
        try
        {
            var info = new Dictionary<string, string> { ["name"] = "\"Локальный\"", ["host"] = "db1" };
            var screen = new PropertiesScreen("Кластер", Specs.Cluster, () => info, _ => { });
            var t = screen.GetType();
            t.GetField("_info", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(screen, info);
            t.GetField("_pending", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(screen,
                new Dictionary<string, string> { ["name"] = "Прод" });

            var frame = (string)t.GetMethod("RenderFrame", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(screen, [null])!;

            Assert.Contains("•", frame);            // маркер несохранённой правки
            Assert.Contains("Прод", frame);          // новое значение показывается сразу
            Assert.DoesNotContain("❯", frame);       // курсорный символ убран, выделение — цветом
        }
        finally
        {
            UiSize.Set(120, 30);
        }
    }

    [Fact]
    public void Painter_erases_tail_when_frame_shrinks()
    {
        var stdout = new StringWriter();
        var original = Console.Out;
        Console.SetOut(stdout);
        try
        {
            UiSize.Set(80, 20);
            var painter = new ScreenPainter();
            painter.Paint(string.Join("\n", Enumerable.Range(0, 19).Select(i => $"строка-{i}")));

            stdout.GetStringBuilder().Clear();
            painter.Paint("короткий кадр");
            var emitted = stdout.ToString();

            Assert.Contains("короткий кадр", emitted);
            // строки за пределами нового кадра стёрты позиционированием + \x1b[K
            Assert.Contains("\x1b[2;1H", emitted);
            Assert.Contains("\x1b[K", emitted);
            Assert.DoesNotContain("строка-1", emitted);
        }
        finally
        {
            Console.SetOut(original);
            UiSize.Set(120, 30);
        }
    }

    private static InputEvent Key(ConsoleKey key) => new(InputKind.Key, key, '\0', 0, 0);
    private static InputEvent Text(char ch) => new(InputKind.Key, ConsoleKey.None, ch, 0, 0);

    /// <summary>Печатает текст по одному символу (так клавиши приходят в VT-режиме).</summary>
    private static void Type(Dialog dialog, string text)
    {
        foreach (var ch in text)
            Assert.False(dialog.HandleKey(Text(ch)));
    }
}
