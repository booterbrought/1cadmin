using OneCAdmin.Core.Models;
using Xunit;

namespace OneCAdmin.Core.Tests;

public class ModelsTests
{
    private const string ConnectionSample = """
        connection     : 44c8f6fc-de56-4ec7-8183-c5772092a1d6
        conn-id        : 123
        host           : ts1
        process        : a1307921-9df7-40e9-a4f5-464e8bf310ad
        infobase       : 4f9a457f-a892-4461-806e-e11393a71ef8
        application    : "1CV8"
        connected-at   : 2026-11-25T10:00:21
        session-number : 17
        blocked-by-ls  : 0

        """;

    private const string ProcessSample = """
        process              : a1307921-9df7-40e9-a4f5-464e8bf310ad
        host                 : mmr
        port                 : 1560
        pid                  : 16308
        is-enable            : yes
        running              : yes
        started-at           : 2026-11-16T14:50:24
        use                  : used
        available-perfomance : 100
        capacity             : 1000
        connections          : 3
        memory-size          : 216372
        memory-excess-time   : 0
        selection-size       : 49886
        avg-call-time        : 0.012
        avg-db-call-time     : 0.003

        """;

    private const string ServerSample = """
        server                                    : 860924ad-afeb-421d-8689-00035178ba2c
        agent-host                                : mmr
        agent-port                                : 1540
        port-range                                : 1560:1591
        name                                      : "Центральный сервер"
        using                                     : main
        dedicate-managers                         : none
        infobases-limit                           : 8
        memory-limit                              : 0
        connections-limit                         : 256

        """;

    [Fact]
    public void ConnectionInfo_maps_fields_and_unquotes_application()
    {
        var record = Assert.Single(Rac.RacOutputParser.Parse(ConnectionSample));
        var connection = ConnectionInfo.FromRecord(record);

        Assert.Equal("44c8f6fc-de56-4ec7-8183-c5772092a1d6", connection.Id);
        Assert.Equal("123", connection.ConnId);
        Assert.Equal("a1307921-9df7-40e9-a4f5-464e8bf310ad", connection.ProcessId);
        Assert.Equal("1CV8", connection.Application); // кавычки сняты
        Assert.Equal("17", connection.SessionNumber);
        Assert.Equal(0, connection.BlockedByLs);
    }

    [Fact]
    public void ProcessInfo_parses_numeric_fields()
    {
        var record = Assert.Single(Rac.RacOutputParser.Parse(ProcessSample));
        var process = ProcessInfo.FromRecord(record);

        Assert.Equal(1560, process.Port);
        Assert.Equal(16308, process.Pid);
        Assert.True(process.IsRunning);
        Assert.True(process.IsEnabled);
        Assert.Equal(100, process.AvailablePerformance);
        Assert.Equal(3, process.Connections);
        Assert.Equal(216372, process.MemorySize);
        Assert.Equal(0.012, process.AvgCallTime, 6);
        Assert.Equal(0.003, process.AvgDbCallTime, 6);
    }

    [Fact]
    public void EntityInfo_uses_id_key_and_unquotes_name()
    {
        var record = Assert.Single(Rac.RacOutputParser.Parse(ServerSample));
        var server = EntityInfo.FromRecord(record, "server");

        Assert.Equal("860924ad-afeb-421d-8689-00035178ba2c", server.Id);
        Assert.Equal("Центральный сервер", server.Name);
        Assert.Equal("main", server.Get("using"));
        Assert.Equal("", server.Get("missing"));
    }

    [Fact]
    public void SessionInfo_reads_dbms_durations_and_type_fallback()
    {
        var session = SessionInfo.FromRecord(new Dictionary<string, string>
        {
            ["app-id"] = "1CV8C",
            ["duration-all-dbms"] = "9615",
            ["duration-current-dbms"] = "120",
        });

        Assert.Equal(9615, session.DurationAllDbms);
        Assert.Equal(120, session.DurationCurrentDbms);
        Assert.Equal("1CV8C", session.SessionType); // нет session-type — берём app-id

        var typed = SessionInfo.FromRecord(new Dictionary<string, string>
        {
            ["app-id"] = "1CV8",
            ["session-type"] = "background",
        });
        Assert.Equal("background", typed.SessionType);
    }
}
