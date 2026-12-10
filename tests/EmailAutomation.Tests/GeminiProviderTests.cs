using System.Net;
using System.Text;
using System.Text.Json;
using EmailAutomation.Configuration;
using EmailAutomation.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace EmailAutomation.Tests;

public class GeminiProviderTests
{
    [Fact]
    public async Task ClassificationUsesGeminiGenerateContentApi()
    {
        string? requestUrl = null;
        string? apiKey = null;
        string? requestBody = null;
        using var http = new HttpClient(new StubHandler(async (request, ct) =>
        {
            requestUrl = request.RequestUri!.ToString();
            apiKey = request.Headers.GetValues("x-goog-api-key").Single();
            requestBody = await request.Content!.ReadAsStringAsync(ct);
            return JsonResponse("""
                {"candidates":[{"content":{"parts":[{"text":"{\"category\":\"Baggage\"}"}]}}],
                 "usageMetadata":{"promptTokenCount":12,"candidatesTokenCount":34}}
                """);
        }));
        var options = Options.Create(new AiOptions
        {
            ApiKey = "test-key",
            Endpoint = "https://generativelanguage.googleapis.com/v1beta",
            Model = "gemini-test"
        });

        var result = await new GeminiClassificationProvider(http, options)
            .ClassifyAsync("system prompt", "customer message", CancellationToken.None);

        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-test:generateContent", requestUrl);
        Assert.Equal("test-key", apiKey);
        Assert.Equal("{\"category\":\"Baggage\"}", result.Json);
        Assert.Equal(12, result.InputTokens);
        Assert.Equal(34, result.OutputTokens);
        using var body = JsonDocument.Parse(requestBody!);
        Assert.Equal("system prompt", body.RootElement.GetProperty("system_instruction").GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Equal("customer message", body.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Equal("application/json", body.RootElement.GetProperty("generationConfig").GetProperty("responseMimeType").GetString());
    }

    [Fact]
    public async Task EmbeddingUsesGeminiBatchEmbedContentsApi()
    {
        string? requestUrl = null;
        string? apiKey = null;
        string? requestBody = null;
        using var http = new HttpClient(new StubHandler(async (request, ct) =>
        {
            requestUrl = request.RequestUri!.ToString();
            apiKey = request.Headers.GetValues("x-goog-api-key").Single();
            requestBody = await request.Content!.ReadAsStringAsync(ct);
            return JsonResponse("""
                {"embeddings":[{"values":[0.1,0.2]},{"values":[0.3,0.4]}]}
                """);
        }));
        var options = Options.Create(new AiOptions
        {
            ApiKey = "test-key",
            Endpoint = "https://generativelanguage.googleapis.com/v1beta",
            EmbeddingModel = "gemini-embedding-001"
        });

        var result = await new GeminiEmbeddingProvider(http, options)
            .EmbedAsync(new[] { "question", "example" }, CancellationToken.None);

        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-embedding-001:batchEmbedContents", requestUrl);
        Assert.Equal("test-key", apiKey);
        Assert.Null(result.ErrorCode);
        Assert.Equal(new[] { 0.1f, 0.2f }, result.Vectors![0]);
        Assert.Equal(new[] { 0.3f, 0.4f }, result.Vectors[1]);
        using var body = JsonDocument.Parse(requestBody!);
        var requests = body.RootElement.GetProperty("requests");
        Assert.Equal(2, requests.GetArrayLength());
        Assert.Equal("models/gemini-embedding-001", requests[0].GetProperty("model").GetString());
        Assert.Equal("question", requests[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Equal("SEMANTIC_SIMILARITY", requests[0].GetProperty("taskType").GetString());
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
