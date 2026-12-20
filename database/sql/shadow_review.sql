-- Read only. Join EmailId to independent reviewer labels in an approved environment.
SELECT e.Id AS EmailId, e.ReceivedAt, e.ProcessingStatus, e.IgnoreReason,
       c.Language, c.Intent, c.ConfidenceScore, m.FaqId, m.FaqVersion,
       m.ScoringMethod, m.MatchScore, m.LexicalScore, m.MarginToNext, m.ThresholdApplied,
       m.FailedStep, d.Decision AS ProposedDecision, d.ReasonCode, d.ChecksJson
FROM dbo.Emails AS e
LEFT JOIN dbo.EmailClassifications AS c ON c.EmailId = e.Id
OUTER APPLY (SELECT TOP (1) * FROM dbo.ReplyDecisions WHERE EmailId = e.Id ORDER BY DecidedAt DESC, Id DESC) AS d
OUTER APPLY (SELECT TOP (1) * FROM dbo.FaqMatches WHERE EmailId = e.Id
             AND (d.Id IS NULL OR MatchedAt <= d.DecidedAt) ORDER BY MatchedAt DESC, Id DESC) AS m
WHERE e.ObservationOnly = 1
ORDER BY e.ReceivedAt DESC, e.Id DESC;
