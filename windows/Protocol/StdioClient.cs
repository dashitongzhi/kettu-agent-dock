using System.IO;
using System.Text;
using System.Text.Json;

namespace AgentDock.Protocol;

public sealed class StdioClient : IDisposable
{
    private const int MaxLineBytes = 1024 * 1024;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly StreamWriter _writer;
    private readonly CancellationTokenSource _cts = new();

    public event Action<InboundMessage>? MessageReceived;
    public event Action? EndOfInput;

    public StdioClient()
    {
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        _writer = new StreamWriter(Console.OpenStandardOutput(), utf8NoBom)
        {
            AutoFlush = true,
            NewLine = "\n",
        };
    }

    public void StartReading()
    {
        Task.Run(async () =>
        {
            var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            using var reader = new StreamReader(Console.OpenStandardInput(), utf8NoBom);
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(_cts.Token).ConfigureAwait(false);
                    if (line is null) break;
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    if (Encoding.UTF8.GetByteCount(line) > MaxLineBytes)
                    {
                        LogError("Dropped oversized inbound message (>1 MB).");
                        continue;
                    }
                    try
                    {
                        var msg = JsonSerializer.Deserialize<InboundMessage>(line, JsonDefaults.Options);
                        if (msg is not null && !string.IsNullOrEmpty(msg.Type))
                        {
                            MessageReceived?.Invoke(msg);
                        }
                    }
                    catch (JsonException ex)
                    {
                        LogError($"Invalid JSON line: {ex.Message}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on shutdown.
            }
            catch (Exception ex)
            {
                LogError($"stdin loop error: {ex.Message}");
            }
            finally
            {
                EndOfInput?.Invoke();
            }
        });
    }

    public async Task SendAsync(object payload)
    {
        var json = JsonSerializer.Serialize(payload, JsonDefaults.Options);
        if (Encoding.UTF8.GetByteCount(json) > MaxLineBytes)
        {
            LogError("Skipped oversized outbound message (>1 MB).");
            return;
        }
        await _writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await _writer.WriteLineAsync(json).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public static void LogError(string message)
    {
        try
        {
            Console.Error.WriteLine($"[AgentDock] {message}");
        }
        catch
        {
            // Ignore closed stderr.
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
        _writeLock.Dispose();
        _writer.Dispose();
    }
}
