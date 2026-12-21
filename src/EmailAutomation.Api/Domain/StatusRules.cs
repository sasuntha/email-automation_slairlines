using System.Text.RegularExpressions;

namespace EmailAutomation.Domain;

public static class StatusRules
{
    private static readonly Dictionary<EmailProcessingStatus, EmailProcessingStatus[]> Email = new()
    {
        [EmailProcessingStatus.Received] = new[] { EmailProcessingStatus.Queued },
        [EmailProcessingStatus.Queued] = new[] { EmailProcessingStatus.Processing },
        [EmailProcessingStatus.Processing] = new[] { EmailProcessingStatus.Classified, EmailProcessingStatus.Ignored, EmailProcessingStatus.Failed, EmailProcessingStatus.ManuallyHandled },
        [EmailProcessingStatus.Classified] = new[] { EmailProcessingStatus.AutoReplyPending, EmailProcessingStatus.PendingHuman, EmailProcessingStatus.Held, EmailProcessingStatus.Failed },
        [EmailProcessingStatus.AutoReplyPending] = new[] { EmailProcessingStatus.AutoReplied, EmailProcessingStatus.PendingHuman, EmailProcessingStatus.Failed, EmailProcessingStatus.ManuallyHandled },
        [EmailProcessingStatus.Failed] = new[] { EmailProcessingStatus.Queued, EmailProcessingStatus.ManuallyHandled },
        [EmailProcessingStatus.Held] = new[] { EmailProcessingStatus.Queued }
    };

    private static readonly Dictionary<CaseStatus, CaseStatus[]> Case = new()
    {
        [CaseStatus.New] = new[] { CaseStatus.Answered, CaseStatus.PendingHuman },
        [CaseStatus.Answered] = new[] { CaseStatus.Reopened, CaseStatus.Closed },
        [CaseStatus.Resolved] = new[] { CaseStatus.Reopened, CaseStatus.Closed },
        [CaseStatus.Reopened] = new[] { CaseStatus.Answered, CaseStatus.PendingHuman },
        [CaseStatus.PendingHuman] = new[] { CaseStatus.InProgress, CaseStatus.OnHold },
        [CaseStatus.InProgress] = new[] { CaseStatus.AwaitingCustomer, CaseStatus.OnHold, CaseStatus.Resolved, CaseStatus.PendingHuman },
        [CaseStatus.OnHold] = new[] { CaseStatus.InProgress, CaseStatus.PendingHuman },
        [CaseStatus.AwaitingCustomer] = new[] { CaseStatus.InProgress, CaseStatus.Resolved, CaseStatus.Reopened, CaseStatus.PendingHuman },
        [CaseStatus.Closed] = Array.Empty<CaseStatus>()
    };

    public static bool CanTransition(EmailProcessingStatus from, EmailProcessingStatus to) =>
        Email.TryGetValue(from, out var allowed) && allowed.Contains(to);

    public static bool CanTransition(CaseStatus from, CaseStatus to) =>
        Case.TryGetValue(from, out var allowed) && allowed.Contains(to);

    public static bool IsOpen(CaseStatus s) => s is not (CaseStatus.Closed or CaseStatus.Resolved);
}

public static class ReferenceNumber
{
    private static readonly Regex Pattern = new(@"(?i)\b([A-Z]{2,5})[\s\-_]?(\d{4})[\s\-_]?(\d{4,8})\b", RegexOptions.Compiled);

    public static string Format(string prefix, int year, long value) => $"{prefix}-{year}-{value:D6}";

    public static bool TryParse(string? text, out string reference)
    {
        reference = "";
        if (string.IsNullOrWhiteSpace(text)) return false;
        var m = Pattern.Match(text);
        if (!m.Success) return false;
        reference = $"{m.Groups[1].Value.ToUpperInvariant()}-{m.Groups[2].Value}-{m.Groups[3].Value.PadLeft(6, '0')}";
        return true;
    }
}

public static class HtmlText
{
    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var s = Regex.Replace(html, @"(?is)<(script|style)[^>]*>.*?</\1>", " ");
        s = Regex.Replace(s, @"(?i)<br\s*/?>", "\n");
        s = Regex.Replace(s, @"(?i)</(p|div|tr|li|h[1-6])>", "\n");
        s = Regex.Replace(s, "<[^>]+>", " ");
        s = System.Net.WebUtility.HtmlDecode(s);
        s = Regex.Replace(s, @"[ \t]+", " ");
        s = Regex.Replace(s, @"(\r?\n\s*){3,}", "\n\n");
        return s.Trim();
    }

    /// <summary>Removes quoted history and signatures without touching the untouched original.</summary>
    public static string Current(Email email) => email.UniqueText ?? StripQuotedHistory(email.BodyText ?? "");

    public static string StripQuotedHistory(string text) => SplitHistory(text).Text;

    private static bool HasQuotedHeaders(string[] lines, int start)
    {
        bool subject = false, timestamp = false;
        for (var i = start; i < Math.Min(start + 7, lines.Length); i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0) continue;
            if (Regex.IsMatch(line, @"(?i)^Subject:\s*.+")) subject = true;
            else if (Regex.IsMatch(line, @"(?i)^(Sent|Date):\s*.+")) timestamp = true;
            else if (!Regex.IsMatch(line, @"(?i)^(To|Cc|Bcc|Reply-To):")) break;
            if (subject && timestamp) return true;
        }
        return false;
    }

    public static (string Text, bool Uncertain) SplitHistory(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var t = lines[i].Trim();
            var header = Regex.IsMatch(t, @"^From:\s*.+", RegexOptions.IgnoreCase) &&
                         HasQuotedHeaders(lines, i + 1);
            if (header || Regex.IsMatch(t, @"(?i)^(On .{5,250} wrote:|-{3,}\s*Original Message\s*-{3,})$"))
            {
                if (kept.All(string.IsNullOrWhiteSpace))
                    return (string.Join("\n", lines.Skip(i + 1)).Trim(), true);
                break;
            }
            if (t.StartsWith(">")) continue;
            if (Regex.IsMatch(t, @"^Sent from my (iPhone|iPad|Android|BlackBerry)", RegexOptions.IgnoreCase)) break;
            kept.Add(lines[i]);
        }
        var current = string.Join("\n", kept).Trim();
        return (current, current.Length < 10 && current != text.Trim());
    }
}

public sealed record SafetyResult(bool Ignore, string? Reason, bool IsAutoGenerated = false, bool IsSuppressed = false)
{
    public bool RequiresHumanReview => Reason is "MISSING_SENDER" or "OWN_DOMAIN" or "ATTACHMENT" or "UNCERTAIN_HISTORY" or "EMPTY_BODY" or "ATTACHMENT_ONLY" or "OVERSIZED";
}

public static class MessageSafety
{
    private static readonly string[] SystemSenders = { "mailer-daemon", "postmaster", "no-reply", "noreply", "newsletter", "bounce" };

    public static SafetyResult Evaluate(Email email, string? mailbox, ISet<string> suppressed)
    {
        var sender = email.SenderAddress.Trim().ToLowerInvariant();
        var local = sender.Split('@')[0];
        var domain = sender.Contains('@') ? sender[(sender.IndexOf('@') + 1)..] : "";

        if (sender == "" || domain == "") return new SafetyResult(true, "MISSING_SENDER");
        if (sender.Equals(mailbox, StringComparison.OrdinalIgnoreCase)) return new SafetyResult(true, "SELF", true);
        if (email.IsAutoGenerated || (!string.IsNullOrWhiteSpace(email.AutoSubmitted) &&
             !email.AutoSubmitted.Split(';')[0].Trim().Equals("no", StringComparison.OrdinalIgnoreCase)) ||
            email.Precedence?.ToLowerInvariant() is "bulk" or "list" or "junk" ||
            !string.IsNullOrWhiteSpace(email.ListId) ||
            (!string.IsNullOrWhiteSpace(email.AutoResponseSuppress) &&
             !email.AutoResponseSuppress.Equals("None", StringComparison.OrdinalIgnoreCase)) ||
            Regex.IsMatch(email.Subject ?? "", @"(?i)\b(out of (the )?office|automatic reply|auto-reply|delivery status notification|undeliverable|failure notice|returned mail)\b"))
            return new SafetyResult(true, "AUTO_GENERATED", true);

        if (SystemSenders.Contains(local))
            return new SafetyResult(true, "SYSTEM_SENDER", true);

        if (suppressed.Contains(sender) || (!string.IsNullOrEmpty(domain) && suppressed.Contains(domain)))
            return new SafetyResult(true, "SUPPRESSION_LIST", false, true);

        if (!string.IsNullOrWhiteSpace(email.SpamVerdict) && !email.SpamVerdict.Equals("Clean", StringComparison.OrdinalIgnoreCase))
            return new SafetyResult(true, "SPAM_" + email.SpamVerdict.ToUpperInvariant());

        var mailboxDomain = mailbox?.Split('@').Last();
        if (!string.IsNullOrWhiteSpace(mailboxDomain) && domain.Equals(mailboxDomain, StringComparison.OrdinalIgnoreCase))
            return new SafetyResult(true, "OWN_DOMAIN");

        if (email.HasAttachments)
            return new SafetyResult(true, string.IsNullOrWhiteSpace(email.BodyText) ? "ATTACHMENT_ONLY" : "ATTACHMENT");

        if (string.IsNullOrWhiteSpace(HtmlText.ToPlainText(email.BodyText)))
            return new SafetyResult(true, "EMPTY_BODY");

        if (email.UniqueText is null && HtmlText.SplitHistory(email.BodyText ?? "").Uncertain)
            return new SafetyResult(true, "UNCERTAIN_HISTORY");

        if ((email.BodyText?.Length ?? 0) > 200_000)
            return new SafetyResult(true, "OVERSIZED");

        return new SafetyResult(false, null);
    }
}

public static class PiiRedaction
{
    private static readonly Regex CardRegex = new(@"\b(?:\d[ -]?){13,19}\b", RegexOptions.Compiled);

    public static (string Text, bool Applied) Redact(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return ("", false);
        var applied = false;
        var result = CardRegex.Replace(text, m =>
        {
            var digits = Regex.Replace(m.Value, @"\D", "");
            if (digits.Length is < 13 or > 19 || !Luhn(digits)) return m.Value;
            applied = true;
            return "**** **** **** " + digits[^4..];
        });
        return (result, applied);
    }

    private static bool Luhn(string digits)
    {
        var sum = 0;
        var alternate = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var n = digits[i] - '0';
            if (alternate) { n *= 2; if (n > 9) n -= 9; }
            sum += n;
            alternate = !alternate;
        }
        return sum % 10 == 0;
    }
}


public static class DefaultIntents
{
    public static readonly Dictionary<string, string[]> ByCategory = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Baggage"] = new[] { "Baggage Allowance", "Baggage Tracking", "Damaged Baggage", "Unknown" },
        ["Excess Baggage"] = new[] { "Excess Baggage Purchase", "Unknown" },
        ["Flight Changes"] = new[] { "Change Booking", "Flight Schedule", "Unknown" },
        ["Refunds"] = new[] { "Refund Request", "Refund Status", "Unknown" },
        ["Booking Confirmation"] = new[] { "Booking Confirmation", "Unknown" },
        ["Seat Selection"] = new[] { "Seat Selection", "Unknown" },
        ["Special Assistance"] = new[] { "Special Assistance", "Unknown" },
        ["Other"] = new[] { "Contact Details", "Unknown" }
    };

    public static HashSet<string> All() => ByCategory.Values.SelectMany(x => x).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
