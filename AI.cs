using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace TestGeminiAI
{
    public class AI
    {
        HttpClient httpClient;
        string apiKey;
        string url;


        public AI()
        {
            httpClient = new HttpClient();

            IConfiguration configuration = new ConfigurationBuilder()
                .AddUserSecrets<AI>(optional: true)
                .Build();

            apiKey = configuration["Gemini:ApiKey"]
                ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY")
                ?? throw new InvalidOperationException(
                    "Gemini API key is missing. Set Gemini:ApiKey with dotnet user-secrets or set GEMINI_API_KEY.");
            //url = $"https://generativelanguage.googleapis.com/v1beta/models/gemma-3-27b-it:generateContent?key={apiKey}";
            url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:generateContent?key={apiKey}";
        }

        public async Task<string?> GetResponse(string input)
        {
            var requestBody = new
            {
                contents = new[]
                {
                new
                {
                    parts = new[]
                    {
                        new { text = input }
                    }
                }
            }
            };

            try
            {
                using var response = await httpClient.PostAsJsonAsync(url, requestBody);
                string json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    Console.Error.WriteLine($"Gemini request failed ({(int)response.StatusCode} {response.ReasonPhrase}): {json}");
                    return null;
                }

                using JsonDocument doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("candidates", out var candidates) &&
                    candidates.GetArrayLength() > 0 &&
                    candidates[0].TryGetProperty("content", out var content) &&
                    content.TryGetProperty("parts", out var parts) &&
                    parts.GetArrayLength() > 0 &&
                    parts[0].TryGetProperty("text", out var textElement))
                {
                    return textElement.GetString();
                }

                Console.Error.WriteLine("Gemini returned a successful response without candidate text.");
                return null;
            }
            catch (HttpRequestException ex)
            {
                Console.Error.WriteLine($"Gemini request failed: {ex.Message}");
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Console.Error.WriteLine($"Gemini request timed out or was canceled: {ex.Message}");
                return null;
            }
            catch (JsonException ex)
            {
                Console.Error.WriteLine($"Gemini returned invalid JSON: {ex.Message}");
                return null;
            }
            catch (InvalidOperationException ex)
            {
                Console.Error.WriteLine($"Gemini returned an unexpected response shape: {ex.Message}");
                return null;
            }
        }
    }
}
