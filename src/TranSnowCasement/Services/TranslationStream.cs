using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using TranSnowCasement.Models;

namespace TranSnowCasement.Services;

internal static class TranslationStream
{
    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object payload,
        CancellationToken token)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
        return await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token);
    }

    // Only report final-answer text. Never persist a partial translation on disconnect.
    public static async Task<string> ReadAsync(HttpContent body, bool ollama, TranslationRequest request,
        CancellationToken token)
    {
        using var reader = new StreamReader(await body.ReadAsStreamAsync(token), Encoding.UTF8);
        var buffer = new StringBuilder();
        // Never preview an ambiguous prefix: a model can emit free text and
        // only later send </think>. Dedicated thinking fields are never appended.
        var separateChannel = false;
        long last = Environment.TickCount64 - 55;
        while (await reader.ReadLineAsync(token) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (!ollama)
            {
                if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                line = line[5..].Trim();
                if (line == "[DONE]") return buffer.ToString();
                if (line.Length == 0) continue;
            }
            using var chunk = JsonDocument.Parse(line);
            var root = chunk.RootElement;
            if (root.TryGetProperty("error", out var error)) throw new InvalidDataException(error.ToString());
            if (ollama)
            {
                if (root.TryGetProperty("thinking", out var thinking) && thinking.ValueKind == JsonValueKind.String
                    && !string.IsNullOrEmpty(thinking.GetString())) separateChannel = true;
                if (root.TryGetProperty("response", out var part)) buffer.Append(part.GetString());
                if (root.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True)
                    return buffer.ToString();
            }
            else
            {
                if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0) continue;
                var choice = choices[0];
                if (choice.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object)
                {
                    if ((delta.TryGetProperty("reasoning_content", out var reasoning) || delta.TryGetProperty("reasoning", out reasoning))
                        && reasoning.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(reasoning.GetString()))
                        separateChannel = true;
                    if (delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                        buffer.Append(content.GetString());
                }
                if (choice.TryGetProperty("finish_reason", out var finish) && finish.ValueKind == JsonValueKind.String)
                {
                    if (finish.GetString() == "stop") return buffer.ToString();
                    throw new InvalidDataException("译文未完整生成，停止原因为 " + finish.GetString());
                }
            }
            if (buffer.Length > 0 && Environment.TickCount64 - last >= 55)
            {
                last = Environment.TickCount64;
                var preview = TranslationOutputCleaner.Clean(buffer.ToString(), request.SourceText, out var passedReasoning);
                if ((separateChannel || passedReasoning) && preview.Length > 0 && !preview.Contains('<')) request.Preview?.Invoke(preview);
            }
        }
        throw new EndOfStreamException("连接意外中断，未保存不完整译文。");
    }
}
