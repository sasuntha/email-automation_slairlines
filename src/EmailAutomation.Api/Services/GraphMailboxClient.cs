using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Azure.Identity;
using EmailAutomation.Configuration;
using Microsoft.Extensions.Options;

namespace EmailAutomation.Services;

public sealed record GraphMessage(
    string Id, string ConversationId, string? InternetMessageId, string? InReplyTo, string? References,
    string FromAddress, string? FromName, string Recipients, string Subject, string BodyHtml,
    DateTime ReceivedDateTime, bool HasAttachments, DateTime? SentDateTime = null,
    string? UniqueHtml = null, string? AutoSubmitted = null, string? Precedence = null,
    string? ListId = null, string? AutoResponseSuppress = null, bool HasAutomaticMailHeader = false);

public sealed record GraphDeltaPage(List<GraphMessage> Messages, string? NextLink, string? DeltaLink);

public sealed class GraphNotConfiguredException : Exception
{
    public GraphNotConfiguredException() : base("Microsoft Graph is not configured. Set Graph__TenantId, Graph__ClientId, Graph__ClientSecret and Graph__Mailbox.") { }
}

public interface IGraphMailboxClient
{
    bool IsConfigured { get; }
    Task SendDigestAsync(string text, CancellationToken ct);
    Task<string> InboxIdAsync(CancellationToken ct);
    Task<string?> GetParentFolderIdAsync(string graphMessageId, CancellationToken ct);
    Task<GraphMessage> GetMessageAsync(string graphMessageId, CancellationToken ct);
    Task<string> CreateReplyDraftAsync(string graphMessageId, string subject, string htmlBody, string[]? to, string[]? cc, string[]? bcc, CancellationToken ct);
    Task SendDraftAsync(string draftMessageId, CancellationToken ct);
    Task<bool> DraftExistsAsync(string draftMessageId, CancellationToken ct);
    Task<GraphMessage?> FindSentAsync(string conversationId, string subjectContains, string recipient, CancellationToken ct);
    Task MoveAsync(string graphMessageId, string destinationFolderId, CancellationToken ct);
    Task<string> EnsureFolderAsync(string displayName, CancellationToken ct);
    Task<GraphDeltaPage> DeltaAsync(string? deltaLink, CancellationToken ct);
    Task<GraphDeltaPage> SentItemsAsync(DateTime since, string? nextLink, CancellationToken ct);
    Task<(string Id, DateTime ExpiresAt)> CreateSubscriptionAsync(CancellationToken ct);
    Task RenewSubscriptionAsync(string subscriptionId, DateTime expiresAt, CancellationToken ct);
}

public class GraphMailboxClient(HttpClient http, IOptions<GraphOptions> options) : IGraphMailboxClient
{
    private readonly GraphOptions _options = options.Value;
    private ClientSecretCredential? _credential;
    private string? _accessToken;
    private DateTime _tokenExpiry = DateTime.MinValue;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private readonly Dictionary<string, string> _folderIds = new(StringComparer.OrdinalIgnoreCase);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.TenantId) &&
                                !string.IsNullOrWhiteSpace(_options.ClientId) &&
                                !string.IsNullOrWhiteSpace(_options.ClientSecret) &&
                                !string.IsNullOrWhiteSpace(_options.Mailbox);

    private string Base => _options.BaseUrl.TrimEnd('/');
    private string Mailbox => Uri.EscapeDataString(_options.Mailbox);

    private async Task<string> TokenAsync(CancellationToken ct)
    {
        if (_accessToken is not null && DateTime.UtcNow < _tokenExpiry) return _accessToken;
        await _tokenLock.WaitAsync(ct);
        try
        {
            if (_accessToken is not null && DateTime.UtcNow < _tokenExpiry) return _accessToken;
            _credential ??= new ClientSecretCredential(_options.TenantId, _options.ClientId, _options.ClientSecret);
            var token = await _credential.GetTokenAsync(new Azure.Core.TokenRequestContext(new[] { _options.Scopes }), ct);
            _accessToken = token.Token;
            _tokenExpiry = token.ExpiresOn.UtcDateTime.AddMinutes(-2);
            return _accessToken;
        }
        finally { _tokenLock.Release(); }
    }

    private async Task<HttpRequestMessage> RequestAsync(HttpMethod method, string url, CancellationToken ct)
    {
        if (!IsConfigured) throw new GraphNotConfiguredException();
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(ct));
        request.Headers.Add("Prefer", "IdType=\"ImmutableId\"");
        return request;
    }

    private static string MailboxPath(string mailbox) => $"/users/{mailbox}";

    private string? inboxId;

    public async Task<string> InboxIdAsync(CancellationToken ct)
    {
        if (inboxId is not null) return inboxId;
        using var request = await RequestAsync(HttpMethod.Get, $"{Base}{MailboxPath(Mailbox)}/mailFolders/inbox?$select=id", ct);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var id = doc.RootElement.GetProperty("id").GetString();
        if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("INBOX_ID_UNKNOWN");
        return inboxId = id;
    }

    public async Task<string?> GetParentFolderIdAsync(string graphMessageId, CancellationToken ct)
    {
        var url = $"{Base}{MailboxPath(Mailbox)}/messages/{Uri.EscapeDataString(graphMessageId)}?$select=parentFolderId";
        using var request = await RequestAsync(HttpMethod.Get, url, ct);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Graph GET message folder failed ({(int)response.StatusCode})", null, response.StatusCode);
        var root = JsonDocument.Parse(body).RootElement;
        return root.TryGetProperty("parentFolderId", out var folder) ? folder.GetString() : null;
    }

    public async Task<GraphMessage> GetMessageAsync(string graphMessageId, CancellationToken ct)
    {
        var url = $"{Base}{MailboxPath(Mailbox)}/mailFolders/inbox/messages/{Uri.EscapeDataString(graphMessageId)}" +
                  "?$select=id,uniqueBody,internetMessageHeaders,conversationId,internetMessageId,from,toRecipients,ccRecipients,bccRecipients,subject,body,receivedDateTime,hasAttachments";
        using var request = await RequestAsync(HttpMethod.Get, url, ct);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Graph GET message failed ({(int)response.StatusCode}): {body}");
        var doc = JsonDocument.Parse(body).RootElement;
        return Map(doc);
    }

    public async Task<string> CreateReplyDraftAsync(string graphMessageId, string subject, string htmlBody, string[]? to, string[]? cc, string[]? bcc, CancellationToken ct)
    {
        var url = $"{Base}{MailboxPath(Mailbox)}/mailFolders/inbox/messages/{Uri.EscapeDataString(graphMessageId)}/createReply";
        using var request = await RequestAsync(HttpMethod.Post, url, ct);
        request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Graph createReply failed ({(int)response.StatusCode}): {body}");
        var draft = JsonDocument.Parse(body).RootElement.GetProperty("id").GetString()!;

        var patchUrl = $"{Base}{MailboxPath(Mailbox)}/messages/{Uri.EscapeDataString(draft)}";
        using var patch = await RequestAsync(HttpMethod.Patch, patchUrl, ct);
        var payload = new Dictionary<string, object>
        {
            ["subject"] = subject,
            ["body"] = new { contentType = "HTML", content = htmlBody }
        };
        if (to is { Length: > 0 }) payload["toRecipients"] = to.Select(a => new { emailAddress = new { address = a } }).ToArray();
        if (cc is { Length: > 0 }) payload["ccRecipients"] = cc.Select(a => new { emailAddress = new { address = a } }).ToArray();
        if (bcc is { Length: > 0 }) payload["bccRecipients"] = bcc.Select(a => new { emailAddress = new { address = a } }).ToArray();
        patch.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var patched = await http.SendAsync(patch, ct);
        if (!patched.IsSuccessStatusCode)
        {
            var error = await patched.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"Graph patch draft failed ({(int)patched.StatusCode}): {error}");
        }
        return draft;
    }

    public async Task SendDraftAsync(string draftMessageId, CancellationToken ct)
    {
        var url = $"{Base}{MailboxPath(Mailbox)}/messages/{Uri.EscapeDataString(draftMessageId)}/send";
        using var request = await RequestAsync(HttpMethod.Post, url, ct);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.Accepted)
        {
            var error = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"Graph send failed ({(int)response.StatusCode}): {error}");
        }
    }

    public async Task<bool> DraftExistsAsync(string draftMessageId, CancellationToken ct)
    {
        try
        {
            var url = $"{Base}{MailboxPath(Mailbox)}/messages/{Uri.EscapeDataString(draftMessageId)}?$select=id";
            using var request = await RequestAsync(HttpMethod.Get, url, ct);
            using var response = await http.SendAsync(request, ct);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
    }

    public async Task<GraphMessage?> FindSentAsync(string conversationId, string subjectContains, string recipient, CancellationToken ct)
    {
        var url = $"{Base}{MailboxPath(Mailbox)}/mailFolders/sentitems/messages" +
                  $"?$filter=conversationId eq '{conversationId.Replace("'", "''")}'&$top=25" +
                  "&$select=id,conversationId,internetMessageId,from,toRecipients,ccRecipients,subject,body,receivedDateTime,hasAttachments";
        using var request = await RequestAsync(HttpMethod.Get, url, ct);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return null;
        var body = await response.Content.ReadAsStringAsync(ct);
        var root = JsonDocument.Parse(body).RootElement;
        foreach (var element in root.GetProperty("value").EnumerateArray())
        {
            var message = Map(element);
            if (message.Subject.Contains(subjectContains, StringComparison.OrdinalIgnoreCase) &&
                CaseService.SplitAddresses(message.Recipients).Contains(recipient, StringComparer.OrdinalIgnoreCase))
                return message;
        }
        return null;
    }

    public async Task MoveAsync(string graphMessageId, string destinationFolderId, CancellationToken ct)
    {
        var url = $"{Base}{MailboxPath(Mailbox)}/mailFolders/inbox/messages/{Uri.EscapeDataString(graphMessageId)}/move";
        using var request = await RequestAsync(HttpMethod.Post, url, ct);
        request.Content = new StringContent(JsonSerializer.Serialize(new { destinationId = destinationFolderId }), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"Graph move failed ({(int)response.StatusCode}): {error}");
        }
    }

    public async Task<string> EnsureFolderAsync(string displayName, CancellationToken ct)
    {
        if (_folderIds.TryGetValue(displayName, out var cached)) return cached;
        var url = $"{Base}{MailboxPath(Mailbox)}/mailFolders?$top=100&$select=id,displayName";
        using var request = await RequestAsync(HttpMethod.Get, url, ct);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Graph list folders failed ({(int)response.StatusCode}): {body}");
        foreach (var folder in JsonDocument.Parse(body).RootElement.GetProperty("value").EnumerateArray())
        {
            if (folder.GetProperty("displayName").GetString()?.Equals(displayName, StringComparison.OrdinalIgnoreCase) == true)
            {
                var id = folder.GetProperty("id").GetString()!;
                _folderIds[displayName] = id;
                return id;
            }
        }
        var createUrl = $"{Base}{MailboxPath(Mailbox)}/mailFolders";
        using var create = await RequestAsync(HttpMethod.Post, createUrl, ct);
        create.Content = new StringContent(JsonSerializer.Serialize(new { displayName }), Encoding.UTF8, "application/json");
        using var created = await http.SendAsync(create, ct);
        var createdBody = await created.Content.ReadAsStringAsync(ct);
        if (!created.IsSuccessStatusCode) throw new HttpRequestException($"Graph create folder failed ({(int)created.StatusCode}): {createdBody}");
        var newId = JsonDocument.Parse(createdBody).RootElement.GetProperty("id").GetString()!;
        _folderIds[displayName] = newId;
        return newId;
    }

    public async Task<GraphDeltaPage> DeltaAsync(string? deltaLink, CancellationToken ct)
    {
        var url = string.IsNullOrWhiteSpace(deltaLink)
            ? $"{Base}{MailboxPath(Mailbox)}/mailFolders/inbox/messages/delta?$select=id,receivedDateTime&$top=50"
            : deltaLink;
        using var request = await RequestAsync(HttpMethod.Get, url, ct);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Graph delta failed ({(int)response.StatusCode}): {body}", null, response.StatusCode);
        var root = JsonDocument.Parse(body).RootElement;
        return ParsePage(root);
    }

    internal static GraphDeltaPage ParsePage(JsonElement root)
    {
        var messages = new List<GraphMessage>();
        if (root.TryGetProperty("value", out var value))
            foreach (var element in value.EnumerateArray())
                if (!element.TryGetProperty("@removed", out _) && element.TryGetProperty("id", out _)) messages.Add(Map(element));
        string? next = root.TryGetProperty("@odata.nextLink", out var n) ? n.GetString() : null;
        string? delta = root.TryGetProperty("@odata.deltaLink", out var d) ? d.GetString() : null;
        return new GraphDeltaPage(messages, next, delta);
    }

    public async Task<GraphDeltaPage> SentItemsAsync(DateTime since, string? nextLink, CancellationToken ct)
    {
        var sentSince = Uri.EscapeDataString(since.ToUniversalTime().ToString("O"));
        var url = string.IsNullOrWhiteSpace(nextLink)
            ? $"{Base}{MailboxPath(Mailbox)}/mailFolders/sentitems/messages?$filter=sentDateTime%20ge%20{sentSince}&$orderby=sentDateTime%20asc&$select=id,conversationId,internetMessageId,from,toRecipients,ccRecipients,bccRecipients,subject,body,receivedDateTime,sentDateTime,hasAttachments&$top=50"
            : nextLink;
        using var request = await RequestAsync(HttpMethod.Get, url, ct);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Graph Sent Items query failed ({(int)response.StatusCode}): {body}");
        var root = JsonDocument.Parse(body).RootElement;
        return ParsePage(root);
    }

    public async Task<(string Id, DateTime ExpiresAt)> CreateSubscriptionAsync(CancellationToken ct)
    {
        var expires = DateTime.UtcNow.AddHours(Math.Min(_options.SubscriptionLifetimeHours, 72));
        var inboxResource = $"{MailboxPath(Mailbox)}/mailFolders/inbox/messages";
        var resource = string.IsNullOrWhiteSpace(_options.SubscriptionResource)
            ? inboxResource
            : _options.SubscriptionResource;
        if (!Uri.UnescapeDataString(resource.TrimStart('/'))
                .Equals(Uri.UnescapeDataString(inboxResource.TrimStart('/')), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("GRAPH_SUBSCRIPTION_RESOURCE_MUST_BE_MAILBOX_INBOX");

        var url = $"{Base}/subscriptions";
        using var request = await RequestAsync(HttpMethod.Post, url, ct);
        var payload = new
        {
            changeType = "created",
            notificationUrl = _options.NotificationUrl,
            resource,
            lifecycleNotificationUrl = _options.NotificationUrl,
            clientState = _options.ClientState,
            expirationDateTime = expires.ToString("o"),
            latestSupportedTlsVersion = "v1_2"
        };
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Graph subscription failed ({(int)response.StatusCode}): {body}");
        var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetString()!;
        return (id, expires);
    }

    public async Task RenewSubscriptionAsync(string subscriptionId, DateTime expiresAt, CancellationToken ct)
    {
        var url = $"{Base}/subscriptions/{Uri.EscapeDataString(subscriptionId)}";
        using var request = await RequestAsync(HttpMethod.Patch, url, ct);
        request.Content = new StringContent(JsonSerializer.Serialize(new { expirationDateTime = expiresAt.ToString("o") }), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"Graph renew subscription failed ({(int)response.StatusCode}): {error}");
        }
    }

    public async Task SendDigestAsync(string text, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, $"{Base}{MailboxPath(Mailbox)}/sendMail", ct);
        request.Content = System.Net.Http.Json.JsonContent.Create(new
        {
            message = new
            {
                subject = "Email automation operations report",
                body = new { contentType = "Text", content = text },
                toRecipients = new[] { new { emailAddress = new { address = _options.AdminAddress } } }
            },
            saveToSentItems = false
        });
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    internal static GraphMessage Map(JsonElement e)
    {
        string Address(JsonElement element, string property)
        {
            if (!element.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null) return "";
            var parts = new List<string>();
            foreach (var recipient in value.EnumerateArray())
            {
                var address = recipient.GetProperty("emailAddress").GetProperty("address").GetString();
                if (!string.IsNullOrWhiteSpace(address)) parts.Add(address);
            }
            return string.Join("; ", parts);
        }
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var automatic = false;
        if (e.TryGetProperty("internetMessageHeaders", out var values) && values.ValueKind == JsonValueKind.Array)
        {
            foreach (var header in values.EnumerateArray())
            {
                if (!header.TryGetProperty("name", out var key) || !header.TryGetProperty("value", out var value)) continue;
                var name = key.GetString()?.Trim() ?? "";
                var text = value.GetString()?.Trim() ?? "";
                headers.TryAdd(name, text);
                // Inspect every occurrence, without storing unsubscribe URLs or their tokens.
                if (name.Equals("List-Unsubscribe", StringComparison.OrdinalIgnoreCase))
                    automatic |= text.Length > 0;
                if (name.Equals("X-Autoreply", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("X-Autorespond", StringComparison.OrdinalIgnoreCase))
                    automatic |= text.Split(';')[0].Trim().ToLowerInvariant() is not ("" or "no" or "false" or "0" or "off" or "none");
            }
        }

        string? Sender(string property) =>
            e.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object &&
            from.TryGetProperty("emailAddress", out var address) && address.ValueKind == JsonValueKind.Object &&
            address.TryGetProperty(property, out var field) ? field.GetString() : null;
        return new GraphMessage(
            e.GetProperty("id").GetString() ?? "",
            e.TryGetProperty("conversationId", out var c) ? c.GetString() ?? "" : "",
            e.TryGetProperty("internetMessageId", out var im) ? im.GetString() : null,
            headers.GetValueOrDefault("In-Reply-To"), headers.GetValueOrDefault("References"),
            Sender("address") ?? "", Sender("name"),
            Address(e, "toRecipients") + (e.TryGetProperty("ccRecipients", out var cc) && cc.GetArrayLength() > 0 ? "; " + Address(e, "ccRecipients") : "")
                + (e.TryGetProperty("bccRecipients", out var bcc) && bcc.GetArrayLength() > 0 ? "; " + Address(e, "bccRecipients") : ""),
            e.TryGetProperty("subject", out var s) ? s.GetString() ?? "" : "",
            e.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.Object && b.TryGetProperty("content", out var bodyText) ? bodyText.GetString() ?? "" : "",
            DateTime.TryParse(e.TryGetProperty("receivedDateTime", out var r) ? r.GetString() : null, out var received) ? received.ToUniversalTime() : DateTime.MinValue,
            e.TryGetProperty("hasAttachments", out var ha) && ha.GetBoolean(),
            DateTime.TryParse(e.TryGetProperty("sentDateTime", out var sent) ? sent.GetString() : null, out var sentAt) ? sentAt.ToUniversalTime() : null,
            e.TryGetProperty("uniqueBody", out var unique) && unique.ValueKind == JsonValueKind.Object &&
                unique.TryGetProperty("content", out var content) ? content.GetString() : null,
            headers.GetValueOrDefault("Auto-Submitted"), headers.GetValueOrDefault("Precedence"),
            headers.GetValueOrDefault("List-Id"), headers.GetValueOrDefault("X-Auto-Response-Suppress"), automatic);
    }
}

public class NullGraphMailboxClient : IGraphMailboxClient
{
    public bool IsConfigured => false;
    public Task SendDigestAsync(string text, CancellationToken ct) => throw new GraphNotConfiguredException();
    public Task<string> InboxIdAsync(CancellationToken ct) => throw new GraphNotConfiguredException();
    public Task<string?> GetParentFolderIdAsync(string graphMessageId, CancellationToken ct) => throw new GraphNotConfiguredException();
    public Task<GraphMessage> GetMessageAsync(string graphMessageId, CancellationToken ct) => throw new GraphNotConfiguredException();
    public Task<string> CreateReplyDraftAsync(string graphMessageId, string subject, string htmlBody, string[]? to, string[]? cc, string[]? bcc, CancellationToken ct) => throw new GraphNotConfiguredException();
    public Task SendDraftAsync(string draftMessageId, CancellationToken ct) => throw new GraphNotConfiguredException();
    public Task<bool> DraftExistsAsync(string draftMessageId, CancellationToken ct) => Task.FromResult(false);
    public Task<GraphMessage?> FindSentAsync(string conversationId, string subjectContains, string recipient, CancellationToken ct) => Task.FromResult<GraphMessage?>(null);
    public Task MoveAsync(string graphMessageId, string destinationFolderId, CancellationToken ct) => throw new GraphNotConfiguredException();
    public Task<string> EnsureFolderAsync(string displayName, CancellationToken ct) => throw new GraphNotConfiguredException();
    public Task<GraphDeltaPage> DeltaAsync(string? deltaLink, CancellationToken ct) => Task.FromResult(new GraphDeltaPage(new(), null, null));
    public Task<GraphDeltaPage> SentItemsAsync(DateTime since, string? nextLink, CancellationToken ct) => Task.FromResult(new GraphDeltaPage(new(), null, null));
    public Task<(string Id, DateTime ExpiresAt)> CreateSubscriptionAsync(CancellationToken ct) => throw new GraphNotConfiguredException();
    public Task RenewSubscriptionAsync(string subscriptionId, DateTime expiresAt, CancellationToken ct) => throw new GraphNotConfiguredException();
}
