using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmailAutomation.Services;

public class EscalationService(AppDbContext db, SettingsService settings, HistoryService history, AuditService audit, OutlookSyncService sync)
{
    public async Task EscalateAsync(Email email, Case case_, string reasonCode, string reason,
        Priority priority, string actorType = "System", string? actorId = null, CancellationToken ct = default)
    {
        if (email.ObservationOnly || await settings.IsShadowAsync())
        {
            email.ObservationOnly = true;
            email.ProcessingStatus = EmailProcessingStatus.Held;
            email.ProcessingLeaseExpiresAt = null;
            await db.SaveChangesAsync(ct);
            await history.CaseAsync(case_.Id, email.Id, "ShadowReview", null, "Held", actorType, actorId,
                reasonCode, email.CorrelationId, reason, entityType: "Email", entityId: email.Id);
            return;
        }
        var team = await ResolveTeamAsync(case_, priority, ct);
        var due = DateTime.UtcNow.AddMinutes(await settings.SlaMinutesAsync(priority));

        var escalation = new HumanEscalation
        {
            CaseId = case_.Id, EmailId = email.Id, Team = team, Priority = priority,
            Status = EscalationStatus.Open, ReasonCode = reasonCode, EscalationReason = reason,
            SlaDueAt = due, CreatedAt = DateTime.UtcNow
        };
        db.HumanEscalations.Add(escalation);
        // Stage both records before the first SaveChanges, including any case transition.
        sync.StageFolderMove(email.Id, "HumanInspect");

        if (email.ProcessingStatus is not (EmailProcessingStatus.Ignored or EmailProcessingStatus.Failed or EmailProcessingStatus.Held or EmailProcessingStatus.ManuallyHandled))
        {
            email.ProcessingStatus = EmailProcessingStatus.PendingHuman;
            email.ProcessingLeaseExpiresAt = null;
        }

        if (case_.Status is CaseStatus.New or CaseStatus.Answered or CaseStatus.Reopened or CaseStatus.InProgress or CaseStatus.AwaitingCustomer)
            await SetCaseStatusAsync(case_, CaseStatus.PendingHuman, actorType, actorId, reason, ct);
        await db.SaveChangesAsync(ct);
        await history.CaseAsync(case_.Id, email.Id, "Escalated", case_.Status.ToString(), CaseStatus.PendingHuman.ToString(),
            actorType, actorId, $"{reasonCode}: {reason}", email.CorrelationId,
            $"Team {team}; SLA due {due:u}; priority {priority}", entityType: "Escalation", entityId: escalation.Id);
    }

    public async Task<HumanEscalation> ClaimAsync(long escalationId, string agentId, CancellationToken ct)
    {
        var escalation = await db.HumanEscalations.Include(e => e.Case).FirstAsync(e => e.Id == escalationId, ct);
        var hasActive = await db.CaseAssignments.AnyAsync(a => a.CaseId == escalation.CaseId && a.UnassignedAt == null, ct);
        if (hasActive) throw new InvalidOperationException("CASE_ALREADY_ASSIGNED");
        if (escalation.Status == EscalationStatus.Resolved) throw new InvalidOperationException("ESCALATION_RESOLVED");

        var assignment = new CaseAssignment { CaseId = escalation.CaseId, AgentId = agentId, TeamId = escalation.Team, AssignedBy = agentId };
        db.CaseAssignments.Add(assignment);
        escalation.Status = EscalationStatus.Assigned;
        await db.SaveChangesAsync(ct);

        if (escalation.Case.Status is CaseStatus.PendingHuman or CaseStatus.Reopened)
            await SetCaseStatusAsync(escalation.Case, CaseStatus.InProgress, "User", agentId, "Claimed from queue", ct);

        await history.CaseAsync(escalation.CaseId, null, "Assigned", null, CaseStatus.InProgress.ToString(),
            "User", agentId, "Agent claimed the case", null, $"Team {escalation.Team}", assignment.Id);
        return escalation;
    }

    public async Task AssignAsync(long escalationId, string agentId, string supervisorId, CancellationToken ct)
    {
        var escalation = await db.HumanEscalations.Include(e => e.Case).FirstAsync(e => e.Id == escalationId, ct);
        var current = await db.CaseAssignments.Where(a => a.CaseId == escalation.CaseId && a.UnassignedAt == null).ToListAsync(ct);
        foreach (var assignment in current)
        {
            assignment.UnassignedAt = DateTime.UtcNow;
            assignment.ChangeReason = "Reassigned";
        }
        var next = new CaseAssignment { CaseId = escalation.CaseId, AgentId = agentId, TeamId = escalation.Team, AssignedBy = supervisorId, ChangeReason = "Reassigned" };
        db.CaseAssignments.Add(next);
        escalation.Status = EscalationStatus.Assigned;
        await db.SaveChangesAsync(ct);

        if (escalation.Case.Status is CaseStatus.PendingHuman or CaseStatus.Reopened)
            await SetCaseStatusAsync(escalation.Case, CaseStatus.InProgress, "User", supervisorId, "Assigned by supervisor", ct);
        await history.CaseAsync(escalation.CaseId, null, "Reassigned", null, escalation.Case.Status.ToString(),
            "User", supervisorId, $"Assigned to {agentId}", null, null, next.Id);
        await audit.WriteAsync(supervisorId, "ESCALATION_ASSIGNED", "Escalation", escalationId, null, agentId);
    }

    public async Task MarkBreachesAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var overdue = await db.HumanEscalations.Include(e => e.Case)
            .Where(e => e.Status != EscalationStatus.Resolved && e.SlaDueAt < now && e.SlaBreachedAt == null)
            .ToListAsync(ct);
        foreach (var escalation in overdue)
        {
            escalation.SlaBreachedAt = now;
            if (escalation.Priority != Priority.Urgent)
                escalation.Priority = escalation.Priority switch
                {
                    Priority.Low => Priority.Normal,
                    Priority.Normal => Priority.High,
                    Priority.High => Priority.Urgent,
                    _ => escalation.Priority
                };
            escalation.Case.SlaDueAt = now;
            escalation.Case.Priority = escalation.Priority;
            await history.CaseAsync(escalation.CaseId, null, "SlaBreached", null, escalation.Case.Status.ToString(),
                "System", null, "Service-level target breached", null, $"New priority {escalation.Priority}");
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<string> ResolveTeamAsync(Case case_, Priority priority, CancellationToken ct)
    {
        var rules = await db.EscalationRoutingRules.Where(r => r.IsActive).OrderBy(r => r.SortOrder).ToListAsync(ct);
        foreach (var rule in rules)
        {
            if (rule.CategoryId.HasValue && rule.CategoryId != case_.CategoryId) continue;
            if (!string.IsNullOrWhiteSpace(rule.LanguageCode) && !rule.LanguageCode.Equals(case_.Language, StringComparison.OrdinalIgnoreCase)) continue;
            if (rule.Priority.HasValue && rule.Priority != priority) continue;
            return rule.TeamId;
        }
        return "Customer Service";
    }

    private async Task SetCaseStatusAsync(Case case_, CaseStatus to, string actorType, string? actorId, string? reason, CancellationToken ct)
    {
        var from = case_.Status;
        if (from == to) return;
        if (!StatusRules.CanTransition(from, to)) return;
        case_.Status = to;
        await db.SaveChangesAsync(ct);
        await history.CaseAsync(case_.Id, null, "StatusChanged", from.ToString(), to.ToString(), actorType, actorId, reason,
            null, null, entityType: "Case", entityId: case_.Id);
    }
}
