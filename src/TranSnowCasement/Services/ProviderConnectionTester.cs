using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TranSnowCasement.Models;

namespace TranSnowCasement.Services
{
    public sealed record ProviderConnectionTestResult(bool IsSuccess, string Message);

    public static class ProviderConnectionTester
    {
        public static async Task<ProviderConnectionTestResult> TestAsync(
            TranslationProviderConfig provider,
            CancellationToken cancellationToken = default,
            HttpClient? httpClient = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Uri.TryCreate(provider.BaseUrl?.Trim(), UriKind.Absolute, out var baseUri)
                || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            {
                return Failed("ProviderTestInvalidUrl");
            }
            var model = provider.Model?.Trim();
            if (string.IsNullOrWhiteSpace(model)) return Failed("DialogProviderModelRequired");
            var isOllama = string.Equals(provider.ProviderType, TranslationProviderTypes.Ollama, StringComparison.OrdinalIgnoreCase);
            if (!isOllama && !string.Equals(provider.ProviderType, TranslationProviderTypes.OpenAiCompatible, StringComparison.OrdinalIgnoreCase))
            {
                return Failed("ProviderTestUnknownType");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var ownsClient = httpClient == null;
            httpClient ??= new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, BuildEndpoint(baseUri, isOllama));
                if (isOllama)
                {
                    request.Content = JsonContent.Create(new { model, prompt = "Reply with OK only.", stream = false });
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(provider.ApiKey))
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", provider.ApiKey.Trim());
                    }
                    request.Content = JsonContent.Create(new
                    {
                        model,
                        messages = new[] { new { role = "user", content = "Reply with OK only." } },
                        stream = false
                    });
                }

                using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    {
                        return new(false, LocalizationService.Format("ProviderTestAuthFailedFormat", (int)response.StatusCode));
                    }
                    if (response.StatusCode == HttpStatusCode.NotFound) return Failed("ProviderTestNotFound");
                    return new(false, LocalizationService.Format("ProviderTestHttpErrorFormat", (int)response.StatusCode));
                }

                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token).ConfigureAwait(false);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return Failed("ProviderTestInvalidResponse");
                if (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
                {
                    return Failed("ProviderTestRemoteError");
                }

                string? content = null;
                if (isOllama)
                {
                    if (root.TryGetProperty("response", out var output) && output.ValueKind == JsonValueKind.String)
                    {
                        content = output.GetString();
                    }
                }
                else if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array
                    && choices.GetArrayLength() > 0 && choices[0].ValueKind == JsonValueKind.Object
                    && choices[0].TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object
                    && message.TryGetProperty("content", out var output) && output.ValueKind == JsonValueKind.String)
                {
                    content = output.GetString();
                }

                timeout.Token.ThrowIfCancellationRequested();
                return string.IsNullOrWhiteSpace(TranslationOutputCleaner.Clean(content, "Reply with OK only."))
                    ? Failed("ProviderTestInvalidResponse")
                    : new(true, LocalizationService.Get("ProviderTestSucceeded"));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return Failed("ProviderTestTimeout");
            }
            catch (JsonException)
            {
                return Failed("ProviderTestInvalidResponse");
            }
            catch (HttpRequestException ex)
            {
                // Never display response bodies, URLs, or exception text that may contain credentials.
                return Failed(ex.HttpRequestError switch
                {
                    HttpRequestError.NameResolutionError => "ProviderTestDnsFailed",
                    HttpRequestError.ConnectionError => "ProviderTestConnectFailed",
                    HttpRequestError.SecureConnectionError => "ProviderTestTlsFailed",
                    HttpRequestError.ProxyTunnelError => "ProviderTestProxyFailed",
                    _ => "ProviderTestNetworkFailed"
                });
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
            {
                return Failed("ProviderTestNetworkFailed");
            }
            finally
            {
                if (ownsClient) httpClient.Dispose();
            }
        }

        private static ProviderConnectionTestResult Failed(string key) => new(false, LocalizationService.Get(key));

        private static Uri BuildEndpoint(Uri baseUri, bool isOllama)
        {
            var endpoint = new UriBuilder(baseUri);
            var path = endpoint.Path.TrimEnd('/');
            if (isOllama)
            {
                if (!path.EndsWith("/api/generate", StringComparison.OrdinalIgnoreCase))
                {
                    if (path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) path = path[..^3];
                    if (path.EndsWith("/api", StringComparison.OrdinalIgnoreCase)) path = path[..^4];
                    path += "/api/generate";
                }
            }
            else if (!path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                path += path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
                    ? "/chat/completions" : "/v1/chat/completions";
            }
            endpoint.Path = path;
            endpoint.Fragment = string.Empty;
            return endpoint.Uri;
        }
    }
}
