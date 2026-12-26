namespace TestGeminiAI;

internal static class Program
{
    static async Task Main()
    {
        var profile = AgentProfile.WitchWithHandsomeHusband;
        var server = new Uri("ws://127.0.0.1:4123/ws");
        // var server = new Uri("ws://fireandashes.duckdns.org:4123/ws");

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        try
        {
            using var ai = new AI();
            using var client = new SocketClient();
            await client.ConnectAsync(server, stop.Token);
            await new Agent(profile, ai).RunAsync(client, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (System.Net.WebSockets.WebSocketException ex)
        {
            Console.Error.WriteLine($"Game connection closed. {ex.Message}");
        }
    }
}
