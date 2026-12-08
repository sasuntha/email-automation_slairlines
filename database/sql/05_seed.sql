/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   05_seed.sql — reference data the application expects at startup.

   Idempotent. The two FAQ entries are SAMPLE content with no policy facts so the
   workflow can be exercised end-to-end; replace them with airline-approved
   answers before enabling automation beyond shadow mode (design §7.5, §20).
   ============================================================================ */

/* ------------------------------------------------------------------ *\
   Categories (design §7.2)
\* ------------------------------------------------------------------ */

INSERT INTO dbo.Categories ([Name], [Description], [IsActive], [ReplyAllAllowed], [CreatedAt])
SELECT v.[Name], v.[Description], 1, 0, SYSUTCDATETIME()
FROM (VALUES
    (N'Baggage',              N'Baggage allowance and excess baggage questions'),
    (N'Excess Baggage',       N'Purchasing additional baggage'),
    (N'Flight Changes',       N'Changing travel dates or flights'),
    (N'Refunds',              N'Refund process and status'),
    (N'Booking Confirmation', N'Confirmation delivery and booking lookup'),
    (N'Seat Selection',       N'Seat selection and seating requests'),
    (N'Special Assistance',   N'Assistance at the airport and medical requests'),
    (N'Other',                N'Questions outside approved categories')
) AS v([Name], [Description])
WHERE NOT EXISTS (SELECT 1 FROM dbo.Categories AS c WHERE c.[Name] = v.[Name]);
GO

/* ------------------------------------------------------------------ *\
   Outlook folders (design §5.4)
\* ------------------------------------------------------------------ */

INSERT INTO dbo.OutlookFolders ([FolderName], [GraphFolderId], [Purpose], [IsActive])
SELECT v.[FolderName], NULL, v.[Purpose], 1
FROM (VALUES
    (N'Automated Responses', N'Automated'),
    (N'Human Support',       N'HumanSupport'),
    (N'Urgent',              N'Urgent'),
    (N'Ignored',             N'Ignored'),
    (N'Failed',              N'Failed')
) AS v([FolderName], [Purpose])
WHERE NOT EXISTS (SELECT 1 FROM dbo.OutlookFolders AS f WHERE f.[Purpose] = v.[Purpose]);
GO

/* ------------------------------------------------------------------ *\
   Escalation routing rules — evaluated in SortOrder, first match wins (§5.7)
\* ------------------------------------------------------------------ */

INSERT INTO dbo.EscalationRoutingRules ([CategoryId], [LanguageCode], [Priority], [SenderType], [TeamId], [SortOrder], [IsActive])
SELECT NULL, NULL, N'Urgent', NULL, N'Duty Team', 1, 1
WHERE NOT EXISTS (SELECT 1 FROM dbo.EscalationRoutingRules WHERE [TeamId] = N'Duty Team' AND [SortOrder] = 1);

INSERT INTO dbo.EscalationRoutingRules ([CategoryId], [LanguageCode], [Priority], [SenderType], [TeamId], [SortOrder], [IsActive])
SELECT (SELECT [Id] FROM dbo.Categories WHERE [Name] = N'Refunds'), NULL, NULL, NULL, N'Refunds', 10, 1
WHERE NOT EXISTS (SELECT 1 FROM dbo.EscalationRoutingRules WHERE [TeamId] = N'Refunds' AND [SortOrder] = 10);

INSERT INTO dbo.EscalationRoutingRules ([CategoryId], [LanguageCode], [Priority], [SenderType], [TeamId], [SortOrder], [IsActive])
SELECT (SELECT [Id] FROM dbo.Categories WHERE [Name] = N'Special Assistance'), NULL, NULL, NULL, N'Special Assistance', 11, 1
WHERE NOT EXISTS (SELECT 1 FROM dbo.EscalationRoutingRules WHERE [TeamId] = N'Special Assistance' AND [SortOrder] = 11);

INSERT INTO dbo.EscalationRoutingRules ([CategoryId], [LanguageCode], [Priority], [SenderType], [TeamId], [SortOrder], [IsActive])
SELECT (SELECT [Id] FROM dbo.Categories WHERE [Name] = N'Flight Changes'), NULL, NULL, NULL, N'Booking Support', 12, 1
WHERE NOT EXISTS (SELECT 1 FROM dbo.EscalationRoutingRules WHERE [TeamId] = N'Booking Support' AND [SortOrder] = 12);

INSERT INTO dbo.EscalationRoutingRules ([CategoryId], [LanguageCode], [Priority], [SenderType], [TeamId], [SortOrder], [IsActive])
SELECT NULL, NULL, NULL, NULL, N'Customer Service', 999, 1
WHERE NOT EXISTS (SELECT 1 FROM dbo.EscalationRoutingRules WHERE [TeamId] = N'Customer Service' AND [SortOrder] = 999);
GO

/* ------------------------------------------------------------------ *\
   System settings — defaults; tune with the business (§16.4, §20)
\* ------------------------------------------------------------------ */

INSERT INTO dbo.SystemSettings ([Key], [Value], [UpdatedBy], [UpdatedAt])
SELECT v.[Key], v.[Value], N'seed', SYSUTCDATETIME()
FROM (VALUES
    (N'automation.mode',            N'Shadow'),   -- Shadow | HumanApprovedDrafts | Automatic
    (N'automation.paused',          N'false'),    -- global kill switch
    (N'knowledgebase.version',      N'1'),        -- FAQ cache invalidation counter (§7.14)
    (N'reference.prefix',           N'SLK'),
    (N'sla.Urgent.minutes',         N'30'),
    (N'sla.High.minutes',           N'240'),
    (N'sla.Normal.minutes',         N'480'),
    (N'sla.Low.minutes',            N'1440'),
    (N'reply.daily.limit',          N'3'),
    (N'reopen.window.days',         N'14'),
    (N'max.delivery.count',         N'5'),
    (N'budget.monthly.usd',         N'500'),
    (N'retention.emails.days',      N'730'),
    (N'retention.attachments.days', N'730'),
    (N'retention.ai_logs.days',     N'400'),
    (N'retention.audit.days',       N'2555'),
    (N'retention.legal_hold',       N'false')
) AS v([Key], [Value])
WHERE NOT EXISTS (SELECT 1 FROM dbo.SystemSettings AS s WHERE s.[Key] = v.[Key]);
GO

/* ------------------------------------------------------------------ *\
   Automation rules — one per category and language, all disabled (§7.7).
   Enable per category only after measured precision on labelled data.
\* ------------------------------------------------------------------ */

INSERT INTO dbo.AutomationRules ([CategoryId], [QuestionId], [LanguageCode], [AutoReplyEnabled],
                                 [MinClassificationConfidence], [MinMatchScore], [Mode],
                                 [UpdatedBy], [UpdatedAt], [Version])
SELECT c.[Id], NULL, N'en', 0, 0.90, 0.80, N'Shadow', N'seed', SYSUTCDATETIME(), 0
FROM dbo.Categories AS c
WHERE NOT EXISTS (SELECT 1 FROM dbo.AutomationRules AS r
                  WHERE r.[CategoryId] = c.[Id] AND r.[LanguageCode] = N'en');
GO

/* ------------------------------------------------------------------ *\
   Sample approved FAQs (§7.14) — replace with approved airline content
\* ------------------------------------------------------------------ */

DECLARE @baggage bigint = (SELECT [Id] FROM dbo.Categories WHERE [Name] = N'Baggage');
DECLARE @other   bigint = (SELECT [Id] FROM dbo.Categories WHERE [Name] = N'Other');

IF NOT EXISTS (SELECT 1 FROM dbo.FaqQuestions WHERE [CanonicalQuestion] = N'What is my baggage allowance?')
BEGIN
    INSERT INTO dbo.FaqQuestions
        ([FaqId], [Version], [CategoryId], [Intent], [CanonicalQuestion], [ApprovedAnswer],
         [LanguageCode], [RequiredInformation], [ApprovalStatus], [EffectiveFrom], [IsActive],
         [CreatedBy], [CreatedAt])
    VALUES
        (1, 1, @baggage, N'Baggage Allowance', N'What is my baggage allowance?',
         N'Thank you for contacting SriLankan Airlines. Baggage allowance depends on your route, cabin class and fare type. Please check your booking confirmation or contact our reservations team with your booking reference so we can confirm the exact allowance for your ticket.',
         N'en', N'["route","cabin","fare type"]', N'Approved', SYSUTCDATETIME(), 1, N'seed', SYSUTCDATETIME());

    DECLARE @fq1 bigint = (SELECT [Id] FROM dbo.FaqQuestions WHERE [CanonicalQuestion] = N'What is my baggage allowance?');
    INSERT INTO dbo.FaqExamples ([QuestionId], [ExampleText], [LanguageCode])
    VALUES (@fq1, N'how much luggage can I bring', N'en');
END
GO

DECLARE @other2 bigint = (SELECT [Id] FROM dbo.Categories WHERE [Name] = N'Other');

IF NOT EXISTS (SELECT 1 FROM dbo.FaqQuestions WHERE [CanonicalQuestion] = N'How can I contact SriLankan Airlines?')
BEGIN
    INSERT INTO dbo.FaqQuestions
        ([FaqId], [Version], [CategoryId], [Intent], [CanonicalQuestion], [ApprovedAnswer],
         [LanguageCode], [ApprovalStatus], [EffectiveFrom], [IsActive], [CreatedBy], [CreatedAt])
    VALUES
        (2, 1, @other2, N'Contact Details', N'How can I contact SriLankan Airlines?',
         N'Thank you for contacting SriLankan Airlines. You can reach our customer relations team through the contact details published on our official website. Please quote your case reference when you write so we can help you faster.',
         N'en', N'Approved', SYSUTCDATETIME(), 1, N'seed', SYSUTCDATETIME());

    DECLARE @fq2 bigint = (SELECT [Id] FROM dbo.FaqQuestions WHERE [CanonicalQuestion] = N'How can I contact SriLankan Airlines?');
    INSERT INTO dbo.FaqExamples ([QuestionId], [ExampleText], [LanguageCode])
    VALUES (@fq2, N'what is your phone number', N'en'),
           (@fq2, N'how do I contact customer service', N'en');
END
GO
