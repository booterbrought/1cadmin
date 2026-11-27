using System.Text;
using OneCAdmin.Core.Rac;
using Xunit;

namespace OneCAdmin.Core.Tests;

public class RacOutputParserTests
{
    private const string ClusterListSample = """
        cluster                                   : 4cc01e06-4109-43b6-b3be-858f428de828
        host                                      : mmr
        port                                      : 1541
        name                                      : "Типа кластер"
        expiration-timeout                        : 60
        restart-schedule                          :

        """;

    private const string SessionListSample = """
        session                          : 36d130d8-927d-4fb4-8190-8a62e7845b5e
        session-id                       : 12
        infobase                         : 4f9a457f-a892-4461-806e-e11393a71ef8
        connection                       : 00000000-0000-0000-0000-000000000000
        process                          : 00000000-0000-0000-0000-000000000000
        user-name                        : Непитаев Дмитрий Викторович
        host                             : ts1
        app-id                           : 1CV8
        locale                           : ru_RU
        started-at                       : 2026-09-09T10:24:16
        last-active-at                   : 2026-09-09T20:52:58
        hibernate                        : yes
        blocked-by-dbms                  : 0
        blocked-by-ls                    : 0
        bytes-all                        : 6139582
        db-proc-info                     :

        session                          : 11111111-2222-3333-4444-555555555555
        session-id                       : 13
        infobase                         : 4f9a457f-a892-4461-806e-e11393a71ef8
        user-name                        : Another User
        host                             : srv2
        app-id                           : COMConnector
        locale                           : ru_RU
        started-at                       : 2026-09-10T08:00:00
        last-active-at                   : 2026-09-10T08:05:00
        hibernate                        : no
        blocked-by-dbms                  : 42
        blocked-by-ls                    : 7
        bytes-all                        : 100
        db-proc-info                     :

        """;

    [Fact]
    public void Parses_single_cluster_record()
    {
        var records = RacOutputParser.Parse(ClusterListSample);

        var record = Assert.Single(records);
        Assert.Equal("4cc01e06-4109-43b6-b3be-858f428de828", record["cluster"]);
        Assert.Equal("mmr", record["host"]);
        Assert.Equal("1541", record["port"]);
        Assert.Equal("60", record["expiration-timeout"]);
        Assert.Equal("", record["restart-schedule"]); // пустое значение
    }

    [Fact]
    public void Parses_multiple_session_records_with_cyrillic_and_timestamps()
    {
        var records = RacOutputParser.Parse(SessionListSample);

        Assert.Equal(2, records.Count);

        var first = records[0];
        Assert.Equal("Непитаев Дмитрий Викторович", first["user-name"]);
        Assert.Equal("2026-09-09T10:24:16", first["started-at"]); // двоеточия в значении не ломают разбор
        Assert.Equal("12", first["session-id"]);

        var second = records[1];
        Assert.Equal("13", second["session-id"]);
        Assert.Equal("42", second["blocked-by-dbms"]);
    }

    [Fact]
    public void Ignores_lines_without_key_value_separator()
    {
        var output = "баннерная строка без двоеточия\n\nkey : value\n";

        var records = RacOutputParser.Parse(output);

        var record = Assert.Single(records);
        Assert.Equal("value", record["key"]);
    }

    [Fact]
    public void Unquote_strips_surrounding_quotes()
    {
        Assert.Equal("Типа кластер", RacOutputParser.Unquote("\"Типа кластер\""));
        Assert.Equal("без кавычек", RacOutputParser.Unquote("без кавычек"));
        Assert.Equal("", RacOutputParser.Unquote(""));
    }

    [Fact]
    public void Decodes_oem_cp866_output_of_rac()
    {
        // Реальные байты вывода rac.exe (CP866): "Непитаев Дмитрий Викторович".
        // Фолбэк передаём явно: системный OEM CP зависит от машины (на английской
        // Windows / GitHub-раннерах это 437, на Linux фолбэк — UTF-8).
        byte[] cp866 = [0x8d, 0xa5, 0xaf, 0xa8, 0xe2, 0xa0, 0xa5, 0xa2, 0x20,
                         0x84, 0xac, 0xa8, 0xe2, 0xe0, 0xa8, 0xa9, 0x20,
                         0x82, 0xa8, 0xaa, 0xe2, 0xae, 0xe0, 0xae, 0xa2, 0xa8, 0xe7];

        // CodePagesEncodingProvider.GetEncoding работает без регистрации провайдера
        var cp866Encoding = CodePagesEncodingProvider.Instance.GetEncoding(866)
                            ?? throw new InvalidOperationException("CodePagesEncodingProvider не отдал CP866");
        Assert.Equal("Непитаев Дмитрий Викторович", RacClient.Decode(cp866, cp866Encoding));
        Assert.Equal("utf-8 байты", RacClient.Decode("utf-8 байты"u8.ToArray())); // UTF-8 не ломаем
        Assert.Equal("", RacClient.Decode([]));
    }
}
