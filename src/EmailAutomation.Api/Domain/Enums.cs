namespace EmailAutomation.Domain;

public enum EmailDirection { In, Out }

public enum EmailProcessingStatus
{
    Received, Queued, Processing, Classified, AutoReplyPending, AutoReplied,
    PendingHuman, Held, Failed, Ignored, ManuallyHandled
}

public enum CaseStatus
{
    New, Answered, PendingHuman, InProgress, AwaitingCustomer, Resolved, Closed, Reopened, OnHold
}

public enum Priority { Urgent, High, Normal, Low }

public enum DecisionType { AutoReply, Escalate, Hold, Ignore }

public enum SendStatus { Pending, DraftCreated, Sending, Sent, SendUnknown, Failed, Cancelled }

public enum ReplyType { Auto, Acknowledgement, Human }

public enum EscalationStatus { Open, Assigned, InProgress, Resolved }

public enum ApprovalStatus { Draft, PendingApproval, Approved, Retired, Rejected }

public enum SyncActionType { FolderMove, Categorise, MarkRead }

public enum SyncStatus { Pending, Done, Retrying, Failed, Skipped }

public enum ScanStatus { Pending, Clean, Quarantined, Unscannable }

public enum ParticipantRole { Sender, Cc, TravelAgent, AuthorisedRepresentative }

public enum AuthorisationStatus { Authorised, CopiedNotAuthorised, Revoked }

public enum AiOperation { Classify, Draft, Embed }

public enum AiOutcome { Success, InvalidOutput, Refused, Throttled, Timeout, ProviderError, CircuitOpen }

public enum AutomationMode { Shadow, HumanApprovedDrafts, Automatic }
