using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Xianxia.Client.Templates;

/// <summary>从客户端向配置的 Chat Completions 接口发一次文本请求。</summary>
internal static class TcaAiClient
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    internal static async Task<string> CompleteAsync(Uri url, string key, string model, string instructions,
        string userMessage, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new StringContent(JsonSerializer.Serialize(new
        {
            model,
            messages = new[]
            {
                new { role = "system", content = instructions },
                new { role = "user", content = userMessage }
            }
        }), Encoding.UTF8, "application/json");

        try
        {
            using var response = await Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new InvalidDataException("AI 接口认证失败，请检查 TcaAiApiKey 和模型权限。");
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"AI 接口返回 HTTP {(int)response.StatusCode}，请检查服务状态。");

            return ReadContent(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidDataException("AI 请求超时，请重试。");
        }
        catch (HttpRequestException)
        {
            throw new InvalidDataException("连接 AI 接口失败，请检查网络和 TcaAiApiUrl。");
        }
    }

    internal static string ReadContent(string body)
    {
        string? text = null;
        try
        {
            using var response = JsonDocument.Parse(body);
            if (response.RootElement.ValueKind == JsonValueKind.Object &&
                response.RootElement.TryGetProperty("choices", out var choices) &&
                choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0 &&
                choices[0].ValueKind == JsonValueKind.Object && choices[0].TryGetProperty("message", out var message) &&
                message.ValueKind == JsonValueKind.Object && message.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
                text = content.GetString()?.Trim();
        }
        catch (JsonException)
        {
            throw new InvalidDataException("AI 接口返回的响应无法解析。");
        }
        if (string.IsNullOrEmpty(text))
            throw new InvalidDataException("AI 回复没有可填写的文本（choices[0].message.content）。");

        int firstLine = text.IndexOf('\n');
        if (firstLine >= 0 && text.EndsWith("\n```", StringComparison.Ordinal))
        {
            string opener = text[..firstLine].TrimEnd();
            if (opener == "```" || opener.Equals("```json", StringComparison.OrdinalIgnoreCase))
                return text[(firstLine + 1)..^3].Trim();
        }
        return text;
    }
}
