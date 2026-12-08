using System.Security.Claims;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using EmailAutomation.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmailAutomation.Endpoints;

public static class CasesEndpoints
{
    public static IEndpointRouteBuilder MapCasesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases").RequireAuthorization("AnyStaff");

        group.MapGet("/", async (string? query, string? status, string? priority, long? categoryId,
            string? assignedTo, AppDbContext db, int page = 1, int pageSize = 20, CancellationToken ct = default) =>
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize == 0 ? 20 : pageSize, 1, 100);
            var q = db.Cases.AsNoTracking().Include(c => c.Category).Include(c => c.Emails).AsQueryable();
            if (!string.IsNullOrWhiteSpace(query))
                q = q.Where(c => c.ReferenceNo.Contains(query) || (c.PrimaryContactEmail != null && c.PrimaryContactEmail.Contains(query)) ||
                                 c.Emails.Any(e => e.Subject.Contains(query) || e.SenderAddress.Contains(query)));
            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<CaseStatus>(status, true, out var st)) q = q.Where(c => c.Status == st);
            if (!string.IsNullOrWhiteSpace(priority) && Enum.TryParse<Priority>(priority, true, out var pr)) q = q.Where(c => c.Priority == pr);
            if (categoryId.HasValue) q = q.Where(c => c.CategoryId == categoryId);
            if (!string.IsNullOrWhiteSpace(assignedTo))
                q = q.Where(c => c.Assignments.Any(a => a.AgentId == assignedTo && a.UnassignedAt == null));

            var total = await q.CountAsync(ct);
            var items = await q.OrderByDescending(c => c.OpenedAt).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(c => new CaseListItem(
                    c.Id, c.ReferenceNo, c.Status.ToString(), c.Priority.ToString(), c.Category != null ? c.Category.Name : null,
                    c.Language, c.OpenedAt, c.SlaDueAt,
                    c.Assignments.Where(a => a.UnassignedAt == null).Select(a => a.AgentId).FirstOrDefault(),
                    c.Assignments.Where(a => a.UnassignedAt == null).Select(a => a.TeamId).FirstOrDefault(),
                    c.Emails.Count, c.Emails.OrderByDescending(e => e.ReceivedAt).Select(e => e.Subject).FirstOrDefault()))
                .ToListAsync(ct);
            return Results.Ok(new Paged<CaseListItem>(items, page, pageSize, total));
        });

        group.MapGet("/{reference}", async (string reference, AppDbContext db, CancellationToken ct) =>
        {
            var c = await db.Cases.AsNoTracking()
                .Include(x => x.Category).Include(x => x.Participants).Include(x => x.History)
                .Include(x => x.Emails).ThenInclude(e => e.Classification).ThenInclude(c => c!.Category)
                .Include(x => x.Assignments).Include(x => x.Notes).Include(x => x.Escalations)
                .FirstOrDefaultAsync(x => x.ReferenceNo == reference || x.Id.ToString() == reference, ct);
            if (c is null) return ApiError.Result("NOT_FOUND", "Case not found.", 404);

            var emailIds = c.Emails.Select(e => e.Id).ToList();
            var decisions = await db.ReplyDecisions.Where(d => emailIds.Contains(d.EmailId)).ToListAsync(ct);
            var matches = await db.FaqMatches.Where(m => emailIds.Contains(m.EmailId)).ToListAsync(ct);
            var replies = await db.OutgoingReplies.Where(r => r.CaseId == c.Id).OrderBy(r => r.CreatedAt).ToListAsync(ct);
            var latest = c.Emails.Where(e => e.Direction == EmailDirection.In).OrderByDescending(e => e.ReceivedAt).FirstOrDefault();

            object? classification = latest?.Classification is null ? null : new
            {
                latest.Classification.Intent,
                latest.Classification.Language,
                latest.Classification.ConfidenceScore,
                Urgency = latest.Classification.Urgency.ToString(),
                CategoryId = latest.Classification.CategoryId,
                Category = latest.Classification.Category != null ? latest.Classification.Category.Name : null
            };
            var latestDecision = decisions.OrderByDescending(d => d.DecidedAt).FirstOrDefault();
            object? decision = latestDecision is null ? null : new
            {
                Decision = latestDecision.Decision.ToString(),
                latestDecision.ReasonCode,
                latestDecision.ChecksJson,
                latestDecision.DecidedAt,
                latestDecision.FaqId,
                latestDecision.FaqVersion
            };
            var latestMatch = matches.OrderByDescending(m => m.MatchedAt).FirstOrDefault();
            object? match = latestMatch is null ? null : new
            {
                latestMatch.FaqId, latestMatch.FaqVersion, latestMatch.MatchScore, latestMatch.MarginToNext, latestMatch.Accepted, latestMatch.FailedStep
            };
            var escalation = c.Escalations.Where(e => e.Status != EscalationStatus.Resolved)
                .Select(e => new { e.Id, e.Team, Priority = e.Priority.ToString(), Status = e.Status.ToString(), e.ReasonCode, e.EscalationReason, e.SlaDueAt, e.SlaBreachedAt })
                .FirstOrDefault();

            return Results.Ok(new CaseDetail(
                c.Id, c.ReferenceNo, c.Status.ToString(), c.Priority.ToString(), c.Category?.Name,
                c.Language, c.OpenedAt, c.ResolvedAt, c.SlaDueAt, c.PossibleDuplicateOf, c.RelatedCaseId, c.Version,
                c.Assignments.Where(a => a.UnassignedAt == null).Select(a => a.AgentId).FirstOrDefault(),
                c.Assignments.Where(a => a.UnassignedAt == null).Select(a => a.TeamId).FirstOrDefault(),
                c.Escalations.Where(e => e.Status != EscalationStatus.Resolved).Select(e => e.EscalationReason).FirstOrDefault(),
                c.ReopenCount,
                c.Participants.Select(p => (object)new { p.Id, p.EmailAddress, p.DisplayName, Role = p.Role.ToString(), Authorisation = p.AuthorisationStatus.ToString(), p.AddedFrom }).ToArray(),
                c.History.OrderByDescending(h => h.Timestamp).Select(h => (object)new { h.Id, h.EventType, h.EntityType, h.PreviousStatus, h.NewStatus, h.ActorType, h.ActorId, h.Reason, h.Timestamp, h.Details }).ToArray(),
                c.Emails.OrderBy(e => e.ReceivedAt).Select(e => (object)new { e.Id, Direction = e.Direction.ToString(), e.Subject, e.SenderAddress, e.Recipients, e.ReceivedAt, Status = e.ProcessingStatus.ToString(), e.IgnoreReason }).ToArray(),
                replies.Select(r => (object)new { r.Id, Type = r.ReplyType.ToString(), Status = r.SendStatus.ToString(), r.Body, r.FaqId, r.FaqVersion, r.CreatedAt, r.SentAt, r.ErrorMessage }).ToArray(),
                c.Notes.OrderByDescending(n => n.CreatedAt).Select(n => (object)new { n.Id, n.AuthorId, n.Body, n.IsInternal, n.CreatedAt }).ToArray(),
                classification, decision, match, escalation));
        });

        group.MapPost("/{id:long}/reply", async (long id, [FromBody] ReplyRequest body, ClaimsPrincipal user,
            AppDbContext db, ResponseOrchestrator responses, AuditService audit, HttpContext http, CancellationToken ct) =>
        {
            var case_ = await db.Cases.Include(c => c.Participants).Include(c => c.Emails).FirstOrDefaultAsync(c => c.Id == id, ct);
            if (case_ is null) return ApiError.Result("NOT_FOUND", "Case not found.", 404);
            if (case_.Status == CaseStatus.Closed) return ApiError.Result("CASE_CLOSED", "A closed case cannot receive a reply. Create a linked case.", 409);
            if (string.IsNullOrWhiteSpace(body.BodyText)) return ApiError.Result("VALIDATION_FAILED", "bodyText is required.", 400);
            if (body.BodyText.Length > 20000) return ApiError.Result("VALIDATION_FAILED", "bodyText is too long.", 400);

            var ifMatch = http.Request.Headers.IfMatch.FirstOrDefault()?.Trim('"', ' ');
            if (string.IsNullOrWhiteSpace(ifMatch))
                return ApiError.Result("VALIDATION_FAILED", "If-Match header is required.", 400);
            if (!long.TryParse(ifMatch, out var version) || version != case_.Version)
                return Results.Json(new { error = new { code = "CONFLICT", message = "The case was modified by someone else.", currentVersion = case_.Version } }, statusCode: 412);

            var idempotencyKey = http.Request.Headers["Idempotency-Key"].FirstOrDefault() ?? body.IdempotencyKey;
            if (string.IsNullOrWhiteSpace(idempotencyKey))
                return ApiError.Result("VALIDATION_FAILED", "Idempotency-Key header or idempotencyKey body field is required.", 400);

            var existing = await db.OutgoingReplies.FirstOrDefaultAsync(r => r.IdempotencyKey == idempotencyKey, ct);
            if (existing is not null)
                return Results.Accepted(null, new { replyId = existing.Id, sendStatus = existing.SendStatus.ToString(), caseStatus = case_.Status.ToString(), rowVersion = case_.Version });

            var latestInbound = case_.Emails.Where(e => e.Direction == EmailDirection.In).OrderByDescending(e => e.ReceivedAt).FirstOrDefault();
            var actor = user.Identity?.Name ?? "unknown";
            var role = user.FindFirst(ClaimTypes.Role)?.Value ?? "";
            var recipients = new List<string>();
            var allowedParticipants = case_.Participants.Where(p => p.AuthorisationStatus == AuthorisationStatus.Authorised)
                .Select(p => p.EmailAddress).ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(body.To))
            {
                foreach (var address in CaseService.SplitAddresses(body.To))
                {
                    if (allowedParticipants.Contains(address)) recipients.Add(address);
                    else if (body.OverrideReason is not null && role is "Supervisor" or "Administrator")
                    {
                        recipients.Add(address);
                        await audit.WriteAsync(actor, "REPLY_RECIPIENT_OVERRIDE", "Case", case_.Id, null, address, null, body.OverrideReason);
                    }
                    else return ApiError.Result("RECIPIENT_NOT_ALLOWED", $"{address} is not an authorised participant.", 403);
                }
            }
            else if (latestInbound is not null && allowedParticipants.Contains(latestInbound.SenderAddress))
            {
                recipients.Add(latestInbound.SenderAddress);
            }
            if (string.IsNullOrWhiteSpace(body.To) && recipients.Count == 0)
                return ApiError.Result("RECIPIENT_NOT_ALLOWED", "No authorised recipient is available for this case.", 403);

            if (!string.IsNullOrWhiteSpace(body.Cc))
                foreach (var address in CaseService.SplitAddresses(body.Cc))
                    if (!allowedParticipants.Contains(address))
                        return ApiError.Result("RECIPIENT_NOT_ALLOWED", $"{address} is not an authorised participant.", 403);
            if (!string.IsNullOrWhiteSpace(body.Bcc))
                foreach (var address in CaseService.SplitAddresses(body.Bcc))
                    if (!allowedParticipants.Contains(address))
                        return ApiError.Result("RECIPIENT_NOT_ALLOWED", $"{address} is not an authorised participant.", 403);

            var ccList = string.IsNullOrWhiteSpace(body.Cc) ? [] : CaseService.SplitAddresses(body.Cc).ToList();
            var bccList = string.IsNullOrWhiteSpace(body.Bcc) ? [] : CaseService.SplitAddresses(body.Bcc).ToList();
            var reply = await responses.QueueHumanReplyAsync(case_, body.BodyText, actor, idempotencyKey,
                new ReplyRecipients(recipients, ccList, bccList).ToJson(), body.ResolveAfterSend, ct);
            await audit.WriteAsync(actor, "HUMAN_REPLY_QUEUED", "Reply", reply.Id, null, case_.ReferenceNo);
            return Results.Accepted(null, new { replyId = reply.Id, sendStatus = reply.SendStatus.ToString(), caseStatus = case_.Status.ToString(), rowVersion = case_.Version });
        });

        group.MapPost("/{id:long}/participants/{participantId:long}/authorise", async (long id, long participantId,
            [FromBody] AuthoriseRequest body, ClaimsPrincipal user, AppDbContext db, HistoryService history, AuditService audit, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body?.Reason)) return ApiError.Result("VALIDATION_FAILED", "reason is required.", 400);
            var actor = user.Identity?.Name ?? "unknown";
            var case_ = await db.Cases.Include(c => c.Participants).FirstOrDefaultAsync(c => c.Id == id, ct);
            if (case_ is null) return ApiError.Result("NOT_FOUND", "Case not found.", 404);
            var participant = case_.Participants.FirstOrDefault(p => p.Id == participantId);
            if (participant is null) return ApiError.Result("NOT_FOUND", "Participant not found.", 404);
            var previous = participant.AuthorisationStatus.ToString();
            participant.AuthorisationStatus = AuthorisationStatus.Authorised;
            await db.SaveChangesAsync(ct);
            await history.CaseAsync(case_.Id, null, "ParticipantAuthorised", previous, AuthorisationStatus.Authorised.ToString(), "User", actor,
                $"Verified identity of {participant.EmailAddress}: {body.Reason}", null, null, entityType: "Participant", entityId: participant.Id);
            await audit.WriteAsync(actor, "PARTICIPANT_AUTHORISED", "Case", case_.Id, previous, AuthorisationStatus.Authorised.ToString(), participant.EmailAddress, body.Reason);
            return Results.Ok(new { participantId, emailAddress = participant.EmailAddress, authorisation = AuthorisationStatus.Authorised.ToString() });
        });

        group.MapPost("/{id:long}/claim", async (long id, ClaimsPrincipal user, AppDbContext db, EscalationService escalations, CancellationToken ct) =>
        {
            var actor = user.Identity?.Name ?? "unknown";
            var escalation = await db.HumanEscalations.FirstOrDefaultAsync(e => e.CaseId == id && e.Status != EscalationStatus.Resolved, ct);
            if (escalation is null) return ApiError.Result("NO_OPEN_ESCALATION", "This case is not in a human queue.", 409);
            try
            {
                var updated = await escalations.ClaimAsync(escalation.Id, actor, ct);
                return Results.Ok(new { escalationId = updated.Id, assignee = actor, status = updated.Status.ToString() });
            }
            catch (InvalidOperationException ex)
            {
                return ApiError.Result("CONFLICT", ex.Message, 409);
            }
        });

        group.MapPost("/{id:long}/assign", async (long id, [FromBody] AssignRequest body, ClaimsPrincipal user,
            AppDbContext db, EscalationService escalations, HistoryService history, AuditService audit, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.AgentId)) return ApiError.Result("VALIDATION_FAILED", "agentId is required.", 400);
            var actor = user.Identity?.Name ?? "unknown";
            var case_ = await db.Cases.Include(c => c.Assignments).FirstOrDefaultAsync(c => c.Id == id, ct);
            if (case_ is null) return ApiError.Result("NOT_FOUND", "Case not found.", 404);
            var escalation = await db.HumanEscalations.FirstOrDefaultAsync(e => e.CaseId == id && e.Status != EscalationStatus.Resolved, ct);
            if (escalation is not null)
            {
                await escalations.AssignAsync(escalation.Id, body.AgentId, actor, ct);
                return Results.Ok(new { assignee = body.AgentId, status = escalation.Status.ToString() });
            }

            foreach (var assignment in case_.Assignments.Where(a => a.UnassignedAt == null))
            {
                assignment.UnassignedAt = DateTime.UtcNow;
                assignment.ChangeReason = "Reassigned";
            }
            db.CaseAssignments.Add(new CaseAssignment { CaseId = id, AgentId = body.AgentId, AssignedAt = DateTime.UtcNow, AssignedBy = actor, ChangeReason = body.Reason });
            if (case_.Status == CaseStatus.PendingHuman) case_.Status = CaseStatus.InProgress;
            await db.SaveChangesAsync(ct);
            await history.CaseAsync(id, null, "Reassigned", null, case_.Status.ToString(), "User", actor, body.Reason, null, body.AgentId);
            await audit.WriteAsync(actor, "CASE_ASSIGNED", "Case", id, null, body.AgentId);
            return Results.Ok(new { assignee = body.AgentId, status = case_.Status.ToString() });
        });

        group.MapPost("/{id:long}/resolve", async (long id, [FromBody] ResolveRequest body, ClaimsPrincipal user,
            CaseService cases, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.ResolutionReason)) return ApiError.Result("VALIDATION_FAILED", "resolutionReason is required.", 400);
            var actor = user.Identity?.Name ?? "unknown";
            try
            {
                await cases.ResolveAsync(id, actor, body.ResolutionReason, ct);
                return Results.Ok(new { status = CaseStatus.Resolved.ToString() });
            }
            catch (InvalidOperationException ex)
            {
                return ApiError.Result(ex.Message == "CASE_HAS_PENDING_MESSAGES" ? "CASE_HAS_PENDING_MESSAGES" : "INVALID_TRANSITION",
                    ex.Message == "CASE_HAS_PENDING_MESSAGES" ? "Inbound messages are still queued for this case." : ex.Message, 409);
            }
        });

        group.MapPost("/{id:long}/reopen", async (long id, ClaimsPrincipal user, AppDbContext db, CaseService cases,
            EscalationService escalations, HistoryService history, CancellationToken ct) =>
        {
            var case_ = await db.Cases.Include(c => c.Emails).FirstOrDefaultAsync(c => c.Id == id, ct);
            if (case_ is null) return ApiError.Result("NOT_FOUND", "Case not found.", 404);
            if (case_.Status == CaseStatus.Closed) return ApiError.Result("CASE_CLOSED", "Closed cases cannot be reopened.", 409);
            if (case_.Status != CaseStatus.Resolved && case_.Status != CaseStatus.Answered)
                return ApiError.Result("INVALID_TRANSITION", $"Cannot reopen a case in {case_.Status}.", 409);
            var actor = user.Identity?.Name ?? "unknown";
            await cases.SetStatusAsync(id, CaseStatus.Reopened, "User", actor, "Reopened by agent", ct);
            var email = case_.Emails.Where(e => e.Direction == EmailDirection.In).OrderByDescending(e => e.ReceivedAt).FirstOrDefault();
            if (email is not null)
                await escalations.EscalateAsync(email, case_, "REOPENED", "Customer replied after resolution.", Priority.High, "User", actor, ct);
            return Results.Ok(new { status = CaseStatus.Reopened.ToString() });
        });

        group.MapPost("/{id:long}/notes", async (long id, [FromBody] NoteRequest body, ClaimsPrincipal user,
            AppDbContext db, HistoryService history, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Body)) return ApiError.Result("VALIDATION_FAILED", "body is required.", 400);
            var case_ = await db.Cases.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (case_ is null) return ApiError.Result("NOT_FOUND", "Case not found.", 404);
            var actor = user.Identity?.Name ?? "unknown";
            db.CaseNotes.Add(new CaseNote { CaseId = id, AuthorId = actor, Body = body.Body, IsInternal = body.IsInternal });
            await db.SaveChangesAsync(ct);
            await history.CaseAsync(id, null, "NoteAdded", null, case_.Status.ToString(), "User", actor,
                body.IsInternal ? "Internal note" : "Customer-visible note", null, body.Body.Length > 500 ? body.Body[..500] : body.Body);
            return Results.Ok(new { saved = true });
        });

        group.MapPost("/{id:long}/merge", async (long id, [FromBody] MergeRequest body, ClaimsPrincipal user,
            AppDbContext db, HistoryService history, AuditService audit, CancellationToken ct) =>
        {
            var actor = user.Identity?.Name ?? "unknown";
            var source = await db.Cases.Include(c => c.Emails).Include(c => c.Participants).FirstOrDefaultAsync(c => c.Id == id, ct);
            var target = await db.Cases.Include(c => c.Participants).FirstOrDefaultAsync(c => c.Id == body.TargetCaseId, ct);
            if (source is null || target is null) return ApiError.Result("NOT_FOUND", "Case not found.", 404);
            if (source.Id == target.Id) return ApiError.Result("VALIDATION_FAILED", "Cannot merge a case into itself.", 400);
            if (source.Status == CaseStatus.Closed) return ApiError.Result("INVALID_TRANSITION", "Source case is closed.", 409);

            foreach (var email in source.Emails) email.CaseId = target.Id;
            foreach (var participant in source.Participants)
                if (!target.Participants.Any(p => p.EmailAddress.Equals(participant.EmailAddress, StringComparison.OrdinalIgnoreCase)))
                    target.Participants.Add(new CaseParticipant { EmailAddress = participant.EmailAddress, DisplayName = participant.DisplayName, Role = participant.Role, AuthorisationStatus = participant.AuthorisationStatus, AddedFrom = "merge" });
            source.Status = CaseStatus.Closed;
            source.RelatedCaseId = target.Id;
            await db.SaveChangesAsync(ct);
            await history.CaseAsync(target.Id, null, "CaseMerged", source.ReferenceNo, target.ReferenceNo, "User", actor, $"Merged {source.ReferenceNo} into {target.ReferenceNo}");
            await history.CaseAsync(source.Id, null, "CaseClosed", source.Status.ToString(), CaseStatus.Closed.ToString(), "User", actor, $"Merged into {target.ReferenceNo}");
            await audit.WriteAsync(actor, "CASE_MERGED", "Case", source.Id, source.ReferenceNo, target.ReferenceNo);
            return Results.Ok(new { merged = true, targetReference = target.ReferenceNo });
        });

        group.MapPost("/{id:long}/split", async (long id, [FromBody] SplitRequest body, ClaimsPrincipal user,
            AppDbContext db, CaseService cases, HistoryService history, AuditService audit, CancellationToken ct) =>
        {
            var actor = user.Identity?.Name ?? "unknown";
            var email = await db.Emails.FirstOrDefaultAsync(e => e.Id == body.EmailId && e.CaseId == id, ct);
            if (email is null) return ApiError.Result("NOT_FOUND", "Email not found on this case.", 404);
            var source = await db.Cases.FirstAsync(c => c.Id == id, ct);
            email.CaseId = null;
            await db.SaveChangesAsync(ct);
            var newCase = await cases.CreateNewAsync(email, ct);
            newCase.RelatedCaseId = source.Id;
            await db.SaveChangesAsync(ct);
            await history.CaseAsync(source.Id, email.Id, "CaseSplit", source.Status.ToString(), source.Status.ToString(), "User", actor, $"Split into {newCase.ReferenceNo}");
            await history.CaseAsync(newCase.Id, email.Id, "CaseCreated", null, CaseStatus.New.ToString(), "User", actor, $"Split from {source.ReferenceNo}");
            await audit.WriteAsync(actor, "CASE_SPLIT", "Case", source.Id, source.ReferenceNo, newCase.ReferenceNo);
            return Results.Ok(new { caseId = newCase.Id, reference = newCase.ReferenceNo });
        });

        return app;
    }
}
