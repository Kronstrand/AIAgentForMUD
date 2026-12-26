using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace TestGeminiAI;

internal sealed class SocketClient : IDisposable
{
    private readonly ClientWebSocket socket = new();
    private readonly Channel<string> messages = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

    public ChannelReader<string> Messages => messages.Reader;

    public async Task ConnectAsync(Uri server, CancellationToken token)
    {
        await socket.ConnectAsync(server, token);
        Console.WriteLine($"Connected to {server}");
        _ = ReceiveAsync(token);
    }

    private async Task ReceiveAsync(CancellationToken token)
    {
        const string end = "$[end]";
        var bytes = new byte[4096];
        var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
        var decoder = Encoding.UTF8.GetDecoder();
        string buffer = "";
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(bytes.AsMemory(), token);
                if (result.MessageType == WebSocketMessageType.Close) break;
                int count = decoder.GetChars(bytes, 0, result.Count, chars, 0, false);
                buffer += new string(chars, 0, count);
                int index;
                while ((index = buffer.IndexOf(end, StringComparison.Ordinal)) >= 0)
                {
                    messages.Writer.TryWrite(buffer[..index]);
                    buffer = buffer[(index + end.Length)..];
                }
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            if (!token.IsCancellationRequested) Console.Error.WriteLine(ex.Message);
        }
        finally
        {
            messages.Writer.TryComplete();
        }
    }

    public Task SendAsync(string command, CancellationToken token) =>
        socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(command)), WebSocketMessageType.Text, true, token);

    public void Dispose() => socket.Dispose();
}
