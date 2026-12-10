using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EmailAutomation.Services;

public sealed record EmbeddingProviderResult(float[][]? Vectors, int InputTokens, string? ErrorCode);

public interface IEmbeddingProvider
{
    bool IsConfigured { get; }
    Task<EmbeddingProviderResult> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct);
}

/// <summary>Used when no AI key is configured (including the local "Rules" provider). Matching falls back to keyword scoring.</summary>
public sealed class NullEmbeddingProvider : IEmbeddingProvider
{
    public bool IsConfigured => false;

    public Task<EmbeddingProviderResult> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct) =>
        Task.FromResult(new EmbeddingProviderResult(null, 0, "NOT_CONFIGURED"));
}

public sealed class OpenAiEmbeddingProvider(HttpClient http, IOptions<AiOptions> options) : IEmbeddingProvider
{
    private AiOptions Options => options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Options.ApiKey) && !string.IsNullOrWhiteSpace(Options.EmbeddingModel);

    public async Task<EmbeddingProviderResult> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct)
    {
        var isAzure = Options.Provider.Equals("AzureOpenAI", StringComparison.OrdinalIgnoreCase);
        var url = isAzure
            ? $"{Options.Endpoint.TrimEnd('/')}/openai/deployments/{Options.EmbeddingDeployment}/embeddings?api-version=2024-06-01"
            : $"{Options.Endpoint.TrimEnd('/')}/embeddings";

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (isAzure) request.Headers.Add("api-key", Options.ApiKey);
        else request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Options.ApiKey);

        object payload = isAzure
            ? new { input = inputs }
            : new { model = Options.EmbeddingModel, input = inputs };
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            return new EmbeddingProviderResult(null, 0, $"HTTP_{(int)response.StatusCode}");

        try
        {
            using var doc = JsonDocument.Parse(body);
            var vectors = new float[inputs.Count][];
            foreach (var item in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                var index = item.GetProperty("index").GetInt32();
                if (index < 0 || index >= vectors.Length) return new EmbeddingProviderResult(null, 0, "BAD_RESPONSE");
                var embedding = item.GetProperty("embedding");
                var vector = new float[embedding.GetArrayLength()];
                var i = 0;
                foreach (var value in embedding.EnumerateArray()) vector[i++] = value.GetSingle();
                vectors[index] = vector;
            }
            if (vectors.Any(v => v is null)) return new EmbeddingProviderResult(null, 0, "BAD_RESPONSE");

            var tokens = doc.RootElement.TryGetProperty("usage", out var usage) && usage.TryGetProperty("prompt_tokens", out var pt)
                ? pt.GetInt32() : 0;
            return new EmbeddingProviderResult(vectors, tokens, null);
        }
        catch (Exception ex) when (ex is JsonException || ex is KeyNotFoundException || ex is InvalidOperationException || ex is FormatException)
        {
            return new EmbeddingProviderResult(null, 0, "BAD_RESPONSE");
        }
    }
}

public sealed class GeminiEmbeddingProvider(HttpClient http, IOptions<AiOptions> options) : IEmbeddingProvider
{
    private AiOptions Options => options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Options.ApiKey) && !string.IsNullOrWhiteSpace(Options.EmbeddingModel);

    public async Task<EmbeddingProviderResult> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct)
    {
        var model = Options.EmbeddingModel.StartsWith("models/", StringComparison.OrdinalIgnoreCase)
            ? Options.EmbeddingModel
            : $"models/{Options.EmbeddingModel}";
        var url = $"{Options.Endpoint.TrimEnd('/')}/{model}:batchEmbedContents";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("x-goog-api-key", Options.ApiKey);
        var payload = new
        {
            requests = inputs.Select(input => new
            {
                model,
                content = new { parts = new[] { new { text = input } } },
                taskType = "SEMANTIC_SIMILARITY"
            })
        };
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            return new EmbeddingProviderResult(null, 0, $"HTTP_{(int)response.StatusCode}");

        try
        {
            using var doc = JsonDocument.Parse(body);
            var embeddings = doc.RootElement.GetProperty("embeddings").EnumerateArray().ToArray();
            if (embeddings.Length != inputs.Count)
                return new EmbeddingProviderResult(null, 0, "BAD_RESPONSE");

            var vectors = embeddings.Select(embedding =>
                embedding.GetProperty("values").EnumerateArray().Select(value => value.GetSingle()).ToArray()).ToArray();
            return new EmbeddingProviderResult(vectors, 0, null);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return new EmbeddingProviderResult(null, 0, "BAD_RESPONSE");
        }
    }
}

public static class VectorMath
{
    public static byte[] ToBytes(float[] vector)
    {
        var bytes = new byte[vector.Length * 4];
        for (var i = 0; i < vector.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * 4, 4), vector[i]);
        return bytes;
    }

    public static float[] FromBytes(byte[] bytes)
    {
        var vector = new float[bytes.Length / 4];
        for (var i = 0; i < vector.Length; i++)
            vector[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i * 4, 4));
        return vector;
    }

    /// <summary>Cosine similarity. Returns 0 for empty, zero-length or different-sized vectors.</summary>
    public static double Cosine(float[] a, float[] b)
    {
        if (a.Length == 0 || a.Length != b.Length) return 0;
        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += (double)a[i] * b[i];
            normA += (double)a[i] * a[i];
            normB += (double)b[i] * b[i];
        }
        if (normA == 0 || normB == 0) return 0;
        return dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }

    /// <summary>Clamps a cosine value to 0..1 and rounds it to the 4 decimals stored in FaqMatches.</summary>
    public static decimal ToScore(double cosine) => (decimal)Math.Round(Math.Clamp(cosine, 0d, 1d), 4);
}

/// <summary>
/// Creates embeddings. FAQ embeddings are written when a version is approved (approved versions are immutable);
/// the incoming email is embedded once per match. All calls are logged in AiProcessingLogs.
/// A failure never throws to the caller: it returns null and the matcher falls back to keyword scoring.
/// </summary>
public class EmbeddingService(AppDbContext db, IEmbeddingProvider provider, IOptions<AiOptions> options, ILogger<EmbeddingService> logger)
{
    public const string PromptVersion = "embedding-v1";
    private const int MaxFaqTextLength = 1000;

    private AiOptions Options => options.Value;

    public bool IsConfigured => provider.IsConfigured;
    public string Model => Options.EmbeddingModel;

    public async Task<float[]?> EmbedEmailAsync(Email email, CancellationToken ct)
    {
        var body = HtmlText.StripQuotedHistory(HtmlText.ToPlainText(email.BodyText));
        var (redacted, applied) = PiiRedaction.Redact($"{email.Subject}\n{body}");
        if (redacted.Length > Options.MaxInputCharacters) redacted = redacted[..Options.MaxInputCharacters];
        if (string.IsNullOrWhiteSpace(redacted)) return null;

        var vectors = await EmbedAsync(new[] { redacted }, email.Id, applied, ct);
        return vectors?[0];
    }

    /// <summary>Embeds the canonical question and examples of one FAQ version, replacing any rows stored for the current model.</summary>
    public async Task<int> IndexQuestionAsync(FaqQuestion faq, CancellationToken ct)
    {
        if (!IsConfigured) return 0;

        var examples = await db.FaqExamples.Where(e => e.QuestionId == faq.Id).Select(e => e.ExampleText).ToListAsync(ct);
        var texts = new[] { faq.CanonicalQuestion }.Concat(examples)
            .Select(t => t.Trim())
            .Where(t => t.Length > 0)
            .Select(t => t.Length > MaxFaqTextLength ? t[..MaxFaqTextLength] : t)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (texts.Count == 0) return 0;

        var vectors = await EmbedAsync(texts, null, false, ct);
        if (vectors is null) return 0;

        var old = await db.FaqEmbeddings.Where(e => e.QuestionId == faq.Id && e.Model == Model).ToListAsync(ct);
        db.FaqEmbeddings.RemoveRange(old);
        for (var i = 0; i < texts.Count; i++)
        {
            db.FaqEmbeddings.Add(new FaqEmbedding
            {
                QuestionId = faq.Id, SourceText = texts[i], Model = Model,
                Dimensions = vectors[i].Length, Vector = VectorMath.ToBytes(vectors[i])
            });
        }
        await db.SaveChangesAsync(ct);
        return texts.Count;
    }

    /// <summary>Embeds every approved, active FAQ version that has no embeddings for the current model. Returns how many versions were indexed.</summary>
    public async Task<int> BackfillAsync(CancellationToken ct)
    {
        if (!IsConfigured) return 0;
        var model = Model;
        var indexed = db.FaqEmbeddings.Where(e => e.Model == model).Select(e => e.QuestionId);
        var pending = await db.FaqQuestions
            .Where(q => q.ApprovalStatus == ApprovalStatus.Approved && q.IsActive && !indexed.Contains(q.Id))
            .ToListAsync(ct);

        var done = 0;
        foreach (var faq in pending)
            if (await IndexQuestionAsync(faq, ct) > 0) done++;
        return done;
    }

    private async Task<float[][]?> EmbedAsync(IReadOnlyList<string> texts, long? emailId, bool redacted, CancellationToken ct)
    {
        if (!provider.IsConfigured || texts.Count == 0) return null;

        var started = Stopwatch.GetTimestamp();
        EmbeddingProviderResult? result = null;
        var outcome = AiOutcome.ProviderError;
        string? error = null;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var retryable = true;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Options.TimeoutSeconds));
            try
            {
                result = await provider.EmbedAsync(texts, timeout.Token);
                if (result.ErrorCode is null) { outcome = AiOutcome.Success; error = null; break; }
                error = result.ErrorCode;
                outcome = AiOutcome.ProviderError;
                if (result.ErrorCode is "HTTP_400" or "HTTP_401" or "HTTP_403" or "BAD_RESPONSE") retryable = false;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && (ex is HttpRequestException || ex is TaskCanceledException || ex is TimeoutException))
            {
                var timedOut = ex is TaskCanceledException || ex is TimeoutException;
                error = timedOut ? "TIMEOUT" : "PROVIDER_ERROR";
                outcome = timedOut ? AiOutcome.Timeout : AiOutcome.ProviderError;
            }

            if (!retryable || attempt == 2) break;
            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt + 1)), ct);
        }

        var tokens = result?.InputTokens ?? 0;
        db.AiProcessingLogs.Add(new AiProcessingLog
        {
            EmailId = emailId, Operation = AiOperation.Embed, ModelName = Options.EmbeddingModel,
            PromptVersion = PromptVersion, InputTokens = tokens, OutputTokens = 0,
            EstimatedCost = tokens / 1_000_000m * Options.EmbeddingPricePerMillion,
            LatencyMs = (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            Outcome = outcome, ErrorCode = error?.Length > 80 ? error[..80] : error, RedactionApplied = redacted
        });
        await db.SaveChangesAsync(ct);

        if (outcome != AiOutcome.Success || result?.Vectors is null)
        {
            logger.LogWarning("Embedding request failed ({Error}); keyword matching will be used instead", error);
            return null;
        }
        return result.Vectors;
    }
}
