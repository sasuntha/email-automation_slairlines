# SriLankan Airlines — AI Email Automation Platform

A working implementation of the **AI-Powered Customer Email Automation System Design v2.2** for the E-Commerce Department.

Microsoft Outlook mail is read through **Microsoft Graph**, classified by an **approved AI provider**, matched against a **versioned, human-approved knowledge base**, and either answered with the exact approved text or escalated to a human with a customer-facing reference number, priority and SLA. Every decision is recorded and auditable.

```
Outlook / Microsoft 365
        │  Graph change notification + scheduled delta reconciliation
        ▼
ASP.NET Core webhook ──► transactional outbox ──► database-backed durable queue
        │                                            │
        ▼                                            ▼
   SQL Server  ◄────── Email processing worker ──────┘
   Cases · Emails · FAQs · Decisions · Audit          │
        ▲                                            ▼
        │                                   AI service layer (limits, retry,
        │                                   circuit breaker, schema validation,
        │                                   token/cost log)
        │                                            │
        └──── Angular staff portal ◄─────────────────┴── Microsoft Graph send
```

## Stack

| Layer | Technology |
|---|---|
| Staff portal | Angular 22 + Angular Material (standalone components, signals) |
| API and workers | ASP.NET Core 8 (minimal APIs, hosted background services) |
| Data access | Entity Framework Core 8 |
| Database | Microsoft SQL Server (SQLite supported for local development) |
| Mailbox | Microsoft Graph API + Microsoft Entra ID (client credentials) |
| AI | Azure OpenAI or OpenAI-compatible API behind one internal service layer |
| Queue | SQL Server transactional outbox + polling workers (durable, idempotent) |
| Auth | Microsoft Entra ID JWT bearer, or a dev role header for local use |
| Docs | Swagger UI at `/swagger` in development |

## What is implemented

- **Webhook ingestion** with `clientState` validation, validation-token handshake, HTTP 202 acknowledgement, and a single database-outage path (returns 500 so Graph retries).
- **Delta reconciliation** of the inbox every five minutes, plus a Graph subscription create/renew worker.
- **Safety pre-filter**: auto-submitted mail, bounces, system senders, the airline's own domain, suppression list, spam verdicts, empty bodies, attachment-only mail and oversized messages are never answered.
- **Case management**: `SLK-YYYY-NNNNNN` references from an atomic SQL counter, participants with authorisation status, thread matching by reference → conversation ID → In-Reply-To/References → sender+subject fallback, reopen/merge/split, linked cases, and case history.
- **Two-stage AI decision**: structured classification (11 required fields, schema validation, one repair attempt) followed by deterministic FAQ matching with separate classification and match thresholds.
- **Decision engine**: nine explicit checks, `ReplyDecisions` with a JSON check record, hard rules for urgent, transactional, sensitive, multi-intent, unsupported-language and attachment-dependent mail.
- **Approved answers only**: the exact approved text plus a reference signature is sent. The model never composes customer-facing policy.
- **Safe send**: `Pending → DraftCreated → Sending → Sent` with `SendUnknown` reconciliation (check draft, then search Sent Items) and one automatic reply per inbound email.
- **Escalation**: routing rules by category/language/priority, SLA due times, claim/assign/reassign history, internal notes, SLA breach detection and priority raise. Escalated messages move to Outlook's `humaninspect` folder; replies sent from Outlook are reconciled into the case and move it to `AwaitingCustomer`.
- **AI service layer**: concurrency cap, requests-per-minute limiter, per-call timeout, retry with backoff, circuit breaker, JSON validation, token/latency/cost logging.
- **Staff portal**: dashboard, human review queue, cases and case detail with reply/notes/timeline/recipient authorisation, all emails, FAQ editor/approver, automation controls with global and per-category rules, reply-template settings, and operations (health, subscriptions, dead letters, sync failures, AI usage, settings).
- **Audit trail**: case history for lifecycle events, audit log for security and configuration changes.
- **Tests**: unit tests cover classification, safety filtering, reference parsing, PII redaction, status transitions, reply subjects, Gemini providers, and Outlook reply matching.

## Quick start

### Prerequisites

- .NET 8 SDK
- Node.js 20+ and npm
- SQL Server 2019+ (or use SQLite for a local demo)
- A Microsoft 365 app registration with `Mail.Read`, `Mail.Send`, `Mail.ReadWrite` (application permissions) restricted to the monitored mailbox
- An approved AI provider key (Azure OpenAI or OpenAI-compatible)

### 1. Configure secrets

```bash
cp .env.example .env
# edit .env: Graph__TenantId, Graph__ClientId, Graph__ClientSecret, Graph__Mailbox,
#            Graph__NotificationUrl, Graph__ClientState, Ai__ApiKey, Ai__Endpoint
```

In PowerShell, use `Copy-Item .env.example .env` instead of `cp`.

`.env` is git-ignored. It is loaded from the repository root at startup; real environment variables take precedence over `.env`.

For a local demo without SQL Server or AI keys, set:

```dotenv
Database__Provider=Sqlite
ConnectionStrings__Default=Data Source=db/email-automation.db
Ai__Provider=Rules
```

The rules classifier is deterministic and intended only for local pipeline testing. It is not a substitute for the approved model.

### 2. Create the database

The API applies EF Core migrations automatically on startup. To apply them manually:

```bash
dotnet tool restore
dotnet ef database update --project src/EmailAutomation.Api
```

### 3. Run the API

```bash
./scripts/dev-api.sh
# or
dotnet run --project src/EmailAutomation.Api
```

The API listens on `http://127.0.0.1:5099`. Swagger is at `http://127.0.0.1:5099/swagger` in development.

### 4. Run the portal

```bash
cd client
npm install
npm start
```

Open `http://127.0.0.1:4200`. The local portal opens directly as its single Administrator; no sign-in or role selection is needed. The dev role header is for local use only, and the portal binds to loopback. Keep the API's `Auth__Mode=EntraId` authorization enabled in production.

### 5. Exercise the workflow locally

With Graph unconfigured, the dev ingestion endpoint accepts a synthetic message:

```bash
curl -X POST http://127.0.0.1:5099/api/dev/inbound \
  -H 'Content-Type: application/json' \
  -d '{"sender":"passenger@example.com","subject":"Baggage allowance","body":"How much luggage can I bring?","recipients":"reservations@srilankan.com"}'
```

Watch it become a case, get classified, matched and escalated in the portal. With Graph configured, the same path is driven by webhook notifications and delta reconciliation.

## Configuration reference

| Variable | Purpose |
|---|---|
| `Database__Provider` | `SqlServer` (default) or `Sqlite` |
| `ConnectionStrings__Default` | SQL Server or SQLite connection string |
| `Graph__TenantId`, `Graph__ClientId`, `Graph__ClientSecret` | App registration credentials |
| `Graph__Mailbox` | Monitored mailbox UPN |
| `Graph__NotificationUrl` | Public HTTPS webhook URL |
| `Graph__ClientState` | Shared notification secret |
| `Ai__Provider` | `AzureOpenAI`, `OpenAI`, `Gemini` or `Rules` |
| `Ai__ApiKey`, `Ai__Endpoint`, `Ai__Deployment`, `Ai__Model` | Provider settings |
| `Ai__EmbeddingModel` | Embedding model for OpenAI or Gemini; set an Azure deployment name when using Azure OpenAI |
| `Auth__Mode` | `Dev` or `EntraId` |
| `Auth__ValidRoles` | Production is locked to `Administrator` in `appsettings.Production.json` |
| `Auth__TenantId`, `Auth__Audience` | Entra ID validation |
| `Storage__Root` | Encrypted object-storage root for original HTML bodies |
| `Dev__AllowInbound` | Allow `/api/dev/inbound` even when Graph is configured |

With Microsoft Graph configured, escalated messages are moved to the shared mailbox folder `humaninspect`. The default watcher and reconciliation scan the Inbox; before loading a message body, the processor checks its current Graph parent folder and skips anything in `humaninspect`, even if it is notified. Replies sent from that mailbox are checked in Sent Items every minute; matching replies close the escalation, unassign the case, and set it to `AwaitingCustomer`. Ensure agents send from the monitored mailbox and that sent messages are saved to its Sent Items folder.

## FAQ matching: keyword and embedding scoring

Stage 2 scores the email against the approved FAQs of the classified category and language. Two methods exist; the one used is stored in `FaqMatches.ScoringMethod`.

- **Embedding** (when `Ai__ApiKey` is set and the provider is not `Rules`): the canonical question and every example of an approved FAQ version are embedded **once, when the version is approved** (approved versions are immutable). The incoming email is embedded after PII redaction, and each FAQ scores the best cosine similarity across its questions. Vectors are stored in `FaqEmbeddings` and compared in C#, which works on SQL Server 2019+ and SQLite.
- **Keyword overlap** (fallback): the original scorer. It is used when no AI key is configured, when the embedding call fails, or when any eligible FAQ has no stored embeddings for the current model. Scores of the two methods are never mixed in one ranking.

For Gemini, set `Ai__Provider=Gemini`, `Ai__Endpoint=https://generativelanguage.googleapis.com/v1beta`, `Ai__Model` to an available Gemini generation model, and `Ai__EmbeddingModel=gemini-embedding-001`. Gemini uses its native `generateContent` and `batchEmbedContents` APIs; OpenAI and Azure OpenAI retain their existing request formats.

Each method has its own threshold, because cosine and keyword scores are on different scales: embedding matches use `Automation__EmbeddingMinSimilarity` / `Automation__EmbeddingMinMargin`; keyword matches keep using `AutomationRules.MinMatchScore`. **The embedding defaults are not calibrated.** Run Shadow mode, compare `MatchScore` with `LexicalScore` on labelled emails, then set them per your measured precision.

Existing approved FAQs need embeddings once: `POST /api/faqs/embeddings/backfill` (administrator). New approvals index themselves. If you change `Ai__EmbeddingModel`, run the backfill again; rows for the old model are ignored.

Local SQLite databases are created with `EnsureCreated`, so delete `db/email-automation.db` to pick up the new table and columns. SQL Server is upgraded by the `AddFaqEmbeddings` migration (or `database/sql/09_faq_embeddings.sql` for DBA-managed schemas).

## Operating modes

1. **Shadow** — classify, match and record recommendations; never send. Use this to measure accuracy on live mail.
2. **Human-approved drafts** — prepare a draft for an agent; a person approves the exact text before it is sent.
3. **Automatic** — send approved text only when every policy check passes. Enable per category after measured precision on a labelled set.

The global **kill switch** pauses every not-yet-sent reply immediately, including replies already queued. The per-category switch takes effect for every pending decision.

## Outgoing replies and case actions

- **Automatic reply template.** Automated replies are wrapped in the HTML template stored in the runtime setting `reply.htmlTemplate` (Operations page → "Reply email template", or `PUT /api/settings/reply.htmlTemplate`, admin only). Use `{{body}}` where the answer content goes and `{{reference}}` for the case reference number. Leave it empty to use the built-in plain wrapper. The reference number, threading headers (`In-Reply-To`/`References`) and automated-reply disclaimer are included.
- **Human replies.** Staff send customer replies from the monitored shared mailbox in Outlook. Sent Items reconciliation links qualifying replies to cases. The portal does not send human replies; the legacy `POST /api/cases/{id}/reply` endpoint returns `410 Gone`.
- **Inbound Cc.** Cc'd addresses are captured from the To/Cc/Bcc of the inbound message and recorded as case participants with status "copied, not authorised". Being copied alone never authorises an address; an agent must authorise it on the case.
- **Case actions.** Claim, assign and resolve remain available in the portal as administrative state changes; they do not send mail.

## API surface

| Area | Endpoints |
|---|---|
| Ingestion | `POST /api/webhooks/microsoft-graph`, `POST /api/dev/inbound` |
| Cases | `GET /api/cases`, `GET /api/cases/{reference}`, `POST /api/cases/{id}/claim`, `/assign`, `/resolve`, `/reopen`, `/notes`, `/merge`, `/split`, `/participants/{participantId}/authorise` |
| Emails | `GET /api/emails`, `GET /api/emails/{id}`, `POST /api/emails/{id}/reprocess`, `GET /api/replies/{id}` |
| Escalations | `GET /api/escalations`, `POST /api/escalations/{id}/claim`, `/assign`, `/resolve` |
| Knowledge | `GET/POST /api/faqs`, `PUT /api/faqs/{id}`, `POST /api/faqs/{id}/approve`, `/retire`, `GET/PUT /api/categories` |
| Automation | `GET/PUT /api/admin/automation/rules`, `POST /api/admin/automation/pause`, `/resume`, `/mode` |
| Operations | `GET /api/health`, `/api/ai/usage`, `/api/queue/dead-letter`, `/api/operations/subscriptions`, `/api/operations/sync-failures`, `/api/analytics/summary`, `/api/settings` |
| Suppression | `GET/POST/DELETE /api/suppression` |
| Feedback | `POST /api/feedback` |

Production API access is restricted to the Entra ID `Administrator` app role. Case claim, assignment and resolution update case state only. The removed portal-reply endpoint returns `410 Gone`; send customer replies from Outlook.

## Database

The migrations are in `src/EmailAutomation.Api/Data/Migrations`. The initial migration creates 32 base tables; `20261208090000_AddFaqEmbeddings` adds `FaqEmbeddings` and embedding-match metadata, bringing the model to 33 tables. Together they cover cases, participants, history, emails, attachments, categories, knowledge documents, immutable FAQ versions/examples/embeddings, templates, classifications, AI logs, FAQ matches, decisions, outgoing replies, escalations, assignments, notes, processing attempts, outbox, suppression, feedback, Outlook folders, automation rules, settings, reference counters, webhook subscriptions, audit, inbox dedupe, routing rules and sync actions.

Key constraints:

- Unique `(MailboxKey, ImmutableId)` and `(MailboxKey, GraphMessageId)` prevent duplicate ingestion.
- Unique `ReferenceNo`, `IdempotencyKey`, `(FaqId, Version, LanguageCode)`.
- JSON columns are validated with `ISJSON` check constraints on SQL Server.
- `datetime2` UTC timestamps, `decimal(5,4)` scores, `rowversion`-style `Version` concurrency tokens on cases, emails, replies, escalations, assignments and FAQ drafts.

## Security and safety

- The model has no tools and cannot call Graph, refunds or booking systems. Its output is untrusted input validated against a fixed schema.
- Email content is delimited as untrusted data in the prompt; instructions inside it are ignored.
- Card numbers are masked before AI calls and logs. Health and special-assistance content is human-only.
- The portal never renders raw email HTML; only plain text is shown.
- Portal customer replies are disabled. Sent Items replies are linked to cases only when sent from the monitored mailbox and matched to an authorised participant; mailbox access policy controls who can send.
- Automatic replies contain only approved generic text and the reference number — never booking or personal details.
- Secrets belong in `.env` (local) or Key Vault (production), never in Angular or source control.

## Production checklist

- [ ] Register the app in Entra ID; grant `Mail.Read`, `Mail.Send`, `Mail.ReadWrite`; restrict it to the monitored mailbox with RBAC for Applications or an application access policy.
- [ ] Publish the webhook over HTTPS, set `Graph__NotificationUrl`, and verify the validation handshake and `clientState`.
- [ ] Confirm Graph custom-header support in a test mailbox; the send reconciler falls back to draft ID + Sent Items search.
- [ ] Run with `ASPNETCORE_ENVIRONMENT=Production`; `appsettings.Production.json` selects Entra ID and the Administrator role only. Set `Auth__TenantId` and `Auth__Audience`; startup fails closed if production auth is misconfigured. Enforce MFA and conditional access.
- [ ] Point `Storage__Root` at encrypted object storage and set retention/legal-hold rules.
- [ ] Integrate the airline-approved attachment malware scanner; unscanned or suspicious attachments already block automation.
- [ ] Agree numeric go-live thresholds (incorrect auto-reply rate, precision per category/language, latency, burst, RPO/RTO) before the pilot.
- [ ] Run shadow mode, then human-approved drafts, then automatic replies for low-risk categories only.
- [ ] Integrate Entra ID browser sign-in (MSAL) before staff rollout. Production builds omit the development role header and cannot call authenticated APIs until this is configured.

## Known limitations in this build

- The durable queue is implemented as a SQL Server outbox plus polling workers. It preserves the required at-least-once, idempotent semantics without an external broker; Azure Service Bus or RabbitMQ can replace the publisher without changing the processing contract.
- SQLite is supported for local development only. Production uses SQL Server.
- The deterministic rules classifier is a development fallback, not an approved AI provider.
- Attachment malware scanning is a lifecycle and policy hook (`ScanStatus`), not an integrated scanner.
- RAG/composed answers are deliberately not used for automatic replies; the system sends Option A approved text, as recommended in the design.
- Local development uses a dev role header. Production rejects Dev auth and non-Administrator roles; Entra ID JWT validation is implemented server-side, but MSAL browser sign-in remains required before portal rollout.

## Production SQL schema

A complete, idempotent MS SQL Server deployment lives in `database/sql/` (also packaged in the source zip): tables, CHECK constraints, business-rule filtered unique indexes, reference-number procedure, sweeps (`usp_RequeueExpiredLeases`, `usp_MarkSlaBreaches`, `usp_CloseStaleCases`, `usp_RetentionCleanup`), reporting views, roles and seed data. See `database/sql/README.md` for the two deployment paths (EF-managed or DBA-managed).

## Project layout

```
src/EmailAutomation.Api/
  Domain/          enums, entities, status and reference rules
  Data/            EF Core context, migration, seed
database/sql/      production MS SQL Server DDL (see database/sql/README.md)
  Configuration/   strongly typed options
  Services/        Graph, AI, cases, FAQ, decisions, escalation, send, sync, inbox
  Workers/         outbox publisher, email processor, reply sender, sweeps
  Endpoints/       minimal API groups and DTOs
client/src/app/
  core/            HTTP client, auth, guards, interceptor
  layout/          navigation shell
  pages/           dashboard, queue, cases, case detail, emails, FAQs, automation, operations
  shared/          KPI card, bar chart, status helpers
tests/             xUnit tests for the safety-critical rules
```
