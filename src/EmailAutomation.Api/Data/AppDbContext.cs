using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmailAutomation.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<EmailCategory> Categories => Set<EmailCategory>();
    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();
    public DbSet<FaqQuestion> FaqQuestions => Set<FaqQuestion>();
    public DbSet<FaqExample> FaqExamples => Set<FaqExample>();
    public DbSet<FaqEmbedding> FaqEmbeddings => Set<FaqEmbedding>();
    public DbSet<AnswerTemplate> AnswerTemplates => Set<AnswerTemplate>();
    public DbSet<Case> Cases => Set<Case>();
    public DbSet<CaseParticipant> CaseParticipants => Set<CaseParticipant>();
    public DbSet<CaseHistory> CaseHistory => Set<CaseHistory>();
    public DbSet<Email> Emails => Set<Email>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<EmailThread> EmailThreads => Set<EmailThread>();
    public DbSet<EmailClassification> EmailClassifications => Set<EmailClassification>();
    public DbSet<AiProcessingLog> AiProcessingLogs => Set<AiProcessingLog>();
    public DbSet<FaqMatch> FaqMatches => Set<FaqMatch>();
    public DbSet<ReplyDecision> ReplyDecisions => Set<ReplyDecision>();
    public DbSet<OutgoingReply> OutgoingReplies => Set<OutgoingReply>();
    public DbSet<HumanEscalation> HumanEscalations => Set<HumanEscalation>();
    public DbSet<CaseAssignment> CaseAssignments => Set<CaseAssignment>();
    public DbSet<CaseNote> CaseNotes => Set<CaseNote>();
    public DbSet<ProcessingAttempt> ProcessingAttempts => Set<ProcessingAttempt>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<SenderSuppression> SenderSuppressions => Set<SenderSuppression>();
    public DbSet<CustomerFeedback> CustomerFeedback => Set<CustomerFeedback>();
    public DbSet<OutlookFolder> OutlookFolders => Set<OutlookFolder>();
    public DbSet<AutomationRule> AutomationRules => Set<AutomationRule>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<ReferenceCounter> ReferenceCounters => Set<ReferenceCounter>();
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();
    public DbSet<EscalationRoutingRule> EscalationRoutingRules => Set<EscalationRoutingRule>();
    public DbSet<OutlookSyncAction> OutlookSyncActions => Set<OutlookSyncAction>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<Enum>().HaveConversion<string>().HaveMaxLength(40);
        b.Properties<decimal>().HavePrecision(18, 4);
    }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        var isSqlServer = Database.ProviderName?.Contains("SqlServer") == true;

        mb.Entity<EmailCategory>(e =>
        {
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
        });

        mb.Entity<FaqQuestion>(e =>
        {
            e.HasIndex(x => new { x.FaqId, x.Version, x.LanguageCode }).IsUnique();
            e.HasIndex(x => new { x.CategoryId, x.LanguageCode, x.IsActive });
            e.Property(x => x.ApprovedAnswer).IsRequired();
        });

        mb.Entity<FaqExample>(e => e.HasIndex(x => new { x.QuestionId, x.LanguageCode }));

        mb.Entity<FaqEmbedding>(e =>
        {
            e.HasIndex(x => new { x.QuestionId, x.Model });
            e.HasOne<FaqQuestion>().WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<Case>(e =>
        {
            e.HasIndex(x => x.ReferenceNo).IsUnique();
            e.HasIndex(x => new { x.Status, x.Priority, x.SlaDueAt });
            e.HasIndex(x => x.PrimaryContactEmail);
        });

        mb.Entity<CaseParticipant>(e =>
        {
            e.HasIndex(x => x.EmailAddress);
            e.HasIndex(x => x.CaseId);
        });

        mb.Entity<CaseHistory>(e =>
        {
            e.HasIndex(x => new { x.CaseId, x.Timestamp });
            e.HasIndex(x => x.CorrelationId);
        });

        mb.Entity<Email>(e =>
        {
            e.HasIndex(x => new { x.MailboxKey, x.ImmutableId }).IsUnique();
            e.HasIndex(x => new { x.MailboxKey, x.GraphMessageId }).IsUnique();
            e.HasIndex(x => x.InternetMessageId);
            e.HasIndex(x => x.ConversationId);
            e.HasIndex(x => new { x.ProcessingStatus, x.ProcessingLeaseExpiresAt });
            e.HasIndex(x => x.ReceivedAt);
            e.Property(x => x.BodyText).HasColumnType(isSqlServer ? "nvarchar(max)" : "TEXT");
        });

        mb.Entity<EmailClassification>(e =>
        {
            e.HasIndex(x => x.EmailId).IsUnique();
            e.HasIndex(x => x.CategoryId);
        });

        mb.Entity<OutgoingReply>(e =>
        {
            e.HasIndex(x => x.IdempotencyKey).IsUnique();
            e.HasIndex(x => x.EmailId);
            e.HasIndex(x => x.SendStatus);
        });

        mb.Entity<HumanEscalation>(e =>
        {
            e.HasIndex(x => new { x.Team, x.Status, x.Priority, x.SlaDueAt });
            e.HasIndex(x => x.EmailId);
        });

        mb.Entity<CaseAssignment>(e =>
        {
            e.HasIndex(x => new { x.AgentId, x.UnassignedAt });
            e.HasIndex(x => x.CaseId);
        });

        mb.Entity<ProcessingAttempt>(e => e.HasIndex(x => x.EmailId));

        mb.Entity<OutboxMessage>(e => e.HasIndex(x => new { x.PublishedAt, x.CreatedAt }));

        mb.Entity<SenderSuppression>(e => e.HasIndex(x => x.AddressOrDomain).IsUnique());

        mb.Entity<OutlookFolder>(e => e.HasIndex(x => x.Purpose).IsUnique());

        mb.Entity<AutomationRule>(e =>
        {
            e.HasIndex(x => new { x.CategoryId, x.LanguageCode });
            e.HasIndex(x => x.QuestionId);
        });

        mb.Entity<SystemSetting>(e => e.HasKey(x => x.Key));

        mb.Entity<ReferenceCounter>(e =>
        {
            e.HasKey(x => x.Year);
            e.Property(x => x.Year).ValueGeneratedNever();
        });

        mb.Entity<InboxMessage>(e =>
        {
            e.HasKey(x => new { x.MessageId, x.Handler });
        });

        mb.Entity<OutlookSyncAction>(e =>
        {
            e.HasIndex(x => new { x.EmailId, x.Status });
        });

        mb.Entity<AuditLog>(e => e.HasIndex(x => new { x.EntityType, x.EntityId, x.Timestamp }));

        mb.Entity<FaqMatch>(e => e.HasIndex(x => x.EmailId));
        mb.Entity<ReplyDecision>(e => e.HasIndex(x => x.EmailId));
        mb.Entity<CaseNote>(e => e.HasIndex(x => x.CaseId));
        mb.Entity<EmailThread>(e => e.HasIndex(x => x.ConversationId).IsUnique());
        mb.Entity<CustomerFeedback>(e => e.HasIndex(x => x.ReplyId));

        if (isSqlServer)
        {
            mb.Entity<OutgoingReply>().ToTable(t => t.HasCheckConstraint(
                "CK_OutgoingReplies_SendStatus", "[SendStatus] IN ('Pending','DraftCreated','Sending','Sent','SendUnknown','Failed','Cancelled')"));
            mb.Entity<AiProcessingLog>().ToTable(t => t.HasCheckConstraint(
                "CK_AiProcessingLogs_Operation", "[Operation] IN ('Classify','Draft','Embed')"));
            mb.Entity<ReplyDecision>().ToTable(t => t.HasCheckConstraint("CK_ReplyDecisions_ChecksJson", "ISJSON([ChecksJson]) = 1"));
            mb.Entity<OutboxMessage>().ToTable(t => t.HasCheckConstraint("CK_OutboxMessages_Payload", "ISJSON([Payload]) = 1"));
            mb.Entity<FaqQuestion>().ToTable(t => t.HasCheckConstraint("CK_FaqQuestions_Applicability", "[ApplicabilityConditions] IS NULL OR ISJSON([ApplicabilityConditions]) = 1"));
            mb.Entity<FaqQuestion>().ToTable(t => t.HasCheckConstraint("CK_FaqQuestions_Required", "[RequiredInformation] IS NULL OR ISJSON([RequiredInformation]) = 1"));
        }

        mb.Entity<Case>().HasOne(c => c.Category).WithMany().HasForeignKey(c => c.CategoryId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<Email>().HasOne(x => x.Case).WithMany(c => c.Emails).HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<CaseHistory>().HasOne(x => x.Case).WithMany(c => c.History).HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<CaseParticipant>().HasOne(x => x.Case).WithMany(c => c.Participants).HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<CaseAssignment>().HasOne(x => x.Case).WithMany(c => c.Assignments).HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<CaseNote>().HasOne(x => x.Case).WithMany(c => c.Notes).HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<HumanEscalation>().HasOne(x => x.Case).WithMany(c => c.Escalations).HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OutgoingReply>().HasOne(x => x.Case).WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<OutgoingReply>().HasOne(x => x.Email).WithMany().HasForeignKey(x => x.EmailId).OnDelete(DeleteBehavior.Restrict);
    }
}
