using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace TranSnowCasement.Services;

internal static class OpenAiChatRequest
{
    public static HttpRequestMessage Create(Uri baseUri, string? apiKey, string model,
        string userPrompt, bool stream, string? systemPrompt = null)
    {
        var user = new { role = "user", content = userPrompt };
        var messages = systemPrompt is null
            ? new[] { user }
            : new[] { new { role = "system", content = systemPrompt }, user };

        // Some models reject explicit sampling values, even on compatible endpoints.
        // Let the model choose its defaults for both connection tests and translations.
        var request = new HttpRequestMessage(HttpMethod.Post, BuildEndpoint(baseUri))
        {
            Content = JsonContent.Create(new { model, messages, stream })
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        return request;
    }

    private static Uri BuildEndpoint(Uri baseUri)
    {
        var endpoint = new UriBuilder(baseUri) { Fragment = string.Empty };
        var path = endpoint.Path.TrimEnd('/');
        if (!path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            // Presets include /v2, /api/v3 and /api/paas/v4 as well as /v1.
            var last = path[(path.LastIndexOf('/') + 1)..];
            var versioned = last.Length > 1 && last[0] is 'v' or 'V' && last[1..].All(char.IsAsciiDigit);
            path += versioned ? "/chat/completions" : "/v1/chat/completions";
        }
        endpoint.Path = path;
        return endpoint.Uri;
    }
}
