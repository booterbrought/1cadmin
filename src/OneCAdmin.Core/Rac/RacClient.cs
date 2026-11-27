using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OneCAdmin.Core.Rac;

/// <summary>Ошибка выполнения команды rac (включая ошибки соединения с кластером).</summary>
public sealed class RacException : Exception
{
    public RacException(string message) : base(message) { }
}

/// <summary>Обёртка над rac.exe: запускает процесс и возвращает разобранный вывод.</summary>
public sealed class RacClient
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(120);

    // rac пишет в OEM-кодировку консоли Windows (CP866 на русской системе),
    // поэтому читаем сырые байты: сначала пробуем UTF-8 (на Linux rac всегда
    // в UTF-8 локали), при невалидной последовательности — OEM-кодировку системы.
    private static readonly UTF8Encoding Utf8Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly string _racPath;

    static RacClient()
    {
        // OEM-кодировки (CP866 и т.п.) в .NET Core доступны через CodePagesEncodingProvider
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public RacClient(string racPath) => _racPath = racPath;

    /// <summary>Выполняет команду, например "session list --cluster=&lt;id&gt;". Адрес ras подставляется первым аргументом.</summary>
    public async Task<string> RunAsync(string rasAddress, string arguments, CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo(_racPath)
        {
            Arguments = $"\"{rasAddress}\" {arguments}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException($"Не удалось запустить {_racPath}");

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(DefaultTimeout);

        var stdoutTask = ReadAllBytes(process.StandardOutput.BaseStream, timeoutCts.Token);
        var stderrTask = ReadAllBytes(process.StandardError.BaseStream, timeoutCts.Token);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            throw new RacException($"Превышен таймаут выполнения rac ({DefaultTimeout.TotalSeconds} с): {arguments}");
        }

        var stdout = Decode(await stdoutTask);
        var stderr = Decode(await stderrTask);

        if (process.ExitCode != 0)
            throw new RacException($"rac завершился с кодом {process.ExitCode}: {Combine(stdout, stderr)}");

        if (stdout.TrimStart().StartsWith("Ошибка", StringComparison.Ordinal))
            throw new RacException(Combine(stdout, stderr));

        return stdout;
    }

    internal static string Decode(byte[] bytes) => Decode(bytes, CreateFallbackEncoding());

    /// <summary>Декодирует с явным фолбэком — для тестов: системный OEM CP зависит
    /// от машины (на английской Windows это 437, не 866), поэтому тест CP866-ветки
    /// не должен опираться на окружение.</summary>
    internal static string Decode(byte[] bytes, Encoding fallback)
    {
        if (bytes.Length == 0)
            return string.Empty;
        try
        {
            return Utf8Strict.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return fallback.GetString(bytes);
        }
    }

    private static async Task<byte[]> ReadAllBytes(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    private static string Combine(string stdout, string stderr)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(stdout)) parts.Add(stdout.Trim());
        if (!string.IsNullOrWhiteSpace(stderr)) parts.Add(stderr.Trim());
        return string.Join("\n", parts);
    }

    private static Encoding CreateFallbackEncoding()
    {
        if (!OperatingSystem.IsWindows())
            return new UTF8Encoding(false); // на Linux fallback не нужен — вывод в UTF-8

        return Encoding.GetEncoding((int)GetOemCodePage());
    }

    [DllImport("kernel32.dll", EntryPoint = "GetOEMCP")]
    private static extern uint GetOemCodePage();
}
