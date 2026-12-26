using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace TestGeminiAI;

internal sealed class AI : IDisposable
{
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(14) };
    private const string Url = "https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:generateContent";

    public AI()
    {
        var config = new ConfigurationBuilder().AddUserSecrets<AI>(optional: true).Build();
        var key = config["Gemini:ApiKey"] ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Set Gemini:ApiKey with dotnet user-secrets or set GEMINI_API_KEY.");
        http.DefaultRequestHeaders.Add("x-goog-api-key", key);
    }

    public async Task<string?> DecideAsync(string instructions, string observations, CancellationToken token)
    {
        var request = new
        {
            systemInstruction = new { parts = new[] { new { text = instructions } } },
            contents = new[] { new { parts = new[] { new { text = observations } } } },
            generationConfig = new { responseMimeType = "application/json" }
        };
        try
        {
            using var response = await http.PostAsJsonAsync(Url, request, token);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            if (json.RootElement.TryGetProperty("candidates", out var candidates) &&
                candidates.GetArrayLength() > 0 &&
                candidates[0].TryGetProperty("content", out var content) &&
                content.TryGetProperty("parts", out var parts))
            {
                return string.Concat(parts.EnumerateArray()
                    .Where(p => !p.TryGetProperty("thought", out var thought) || thought.ValueKind != JsonValueKind.True)
                    .Select(p => p.TryGetProperty("text", out var text) ? text.GetString() : null));
            }
            Console.Error.WriteLine("Gemini returned no candidate text.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            Console.Error.WriteLine("Gemini request timed out.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Gemini request failed. {ex.Message}");
        }
        return null;
    }

    public void Dispose() => http.Dispose();
}
