using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace OneCAdmin.Core.Rac;

/// <summary>Запущенный экземпляр ras.exe, привязанный к агенту кластера. Владеет временем жизни процесса.</summary>
public sealed class RasGateway : IDisposable
{
    private readonly Process _process;
    private readonly StringBuilder _output = new();

    private RasGateway(Process process, string address)
    {
        _process = process;
        Address = address;
    }

    /// <summary>Адрес сервера администрирования для rac, например "localhost:16450".</summary>
    public string Address { get; }

    public string CapturedOutput => _output.ToString();

    /// <summary>Запускает ras.exe в режиме cluster и дожидается готовности порта.</summary>
    public static RasGateway Start(string rasExePath, string agentHost, int agentPort)
    {
        var localPort = FindFreePort();
        var psi = new ProcessStartInfo(rasExePath)
        {
            Arguments = $"cluster \"{agentHost}:{agentPort}\" --port={localPort}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        var process = Process.Start(psi)
            ?? throw new InvalidOperationException($"Не удалось запустить {rasExePath}");

        var gateway = new RasGateway(process, $"localhost:{localPort}");

        // ras печатает баннер/ошибки в stdout; копим их для диагностики,
        // не блокируя пайплайн.
        _ = Task.Run(() =>
        {
            try
            {
                string? line;
                while ((line = process.StandardOutput.ReadLine()) is not null)
                {
                    lock (gateway._output) gateway._output.AppendLine(line);
                }
            }
            catch { /* процесс завершён — не важно */ }
        });
        _ = Task.Run(() =>
        {
            try
            {
                string? line;
                while ((line = process.StandardError.ReadLine()) is not null)
                {
                    lock (gateway._output) gateway._output.AppendLine(line);
                }
            }
            catch { }
        });

        if (!WaitForPort(localPort, TimeSpan.FromSeconds(15)))
        {
            string output;
            lock (gateway._output) output = gateway._output.ToString();
            if (process.HasExited)
                output += $"\n(process exited with code {process.ExitCode})";
            gateway.Dispose();
            throw new RacException($"ras.exe не открыл порт {localPort}. Вывод:\n{output}");
        }

        return gateway;
    }

    public void Dispose()
    {
        try
        {
            if (!_process.HasExited)
                _process.Kill(entireProcessTree: true);
        }
        catch
        {
            // процесс мог завершиться сам
        }
        _process.Dispose();
    }

    private static int FindFreePort()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static bool WaitForPort(int port, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var client = new TcpClient();
                client.Connect(System.Net.IPAddress.Loopback, port);
                return true;
            }
            catch
            {
                Thread.Sleep(200);
            }
        }
        return false;
    }
}
