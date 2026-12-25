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
        └──── Angular administrator portal ◄─────────────────┴── Microsoft Graph send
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
- **Safety pre-filter** checks automated mail, system senders, suppression and spam before attachments. It recognises List-Unsubscribe and positive X-Autoreply or X-Autorespond headers. The monitored address is ignored. Other internal inquiries, unknown senders and remaining messages flagged by Graph as having attachments require review. Inline images alone may not set that flag. No attachment scanner is installed.
- **Case management**: `SLK-YYYY-NNNNNN` references from an atomic SQL counter, participants with authorisation status, thread matching by reference → conversation ID → In-Reply-To/References → sender+subject fallback, reopen/merge/split, linked cases, and case history.
- **Two-stage AI decision**: structured classification (11 required fields, schema validation, one repair attempt) followed by deterministic FAQ matching with separate classification and match thresholds.
- **Decision engine** records checks, scoring method and safety flags in `ReplyDecisions.ChecksJson`. Urgent and transactional signals override the classifier. Automatic replies require an approved FAQ matching the category, intent and language.
- **Approved answers only**: the exact approved text plus a reference signature is sent. The model never composes customer-facing policy.
- **Safe send** checks the current mode, pause flag, case, category rule and exact approved FAQ row before creating the draft and again before sending. Uncertain sends are checked against Sent Items by immutable ID. They are never automatically resent.
- **Escalation**: routing rules by category/language/priority, SLA due times, claim/assign/reassign history, internal notes, SLA breach detection and priority raise. Escalated messages move to Outlook's `humaninspect` folder; replies sent from Outlook are reconciled into the case and move it to `AwaitingCustomer`.
- **AI service layer**: concurrency cap, requests-per-minute limiter, per-call timeout, retry with backoff, circuit breaker, JSON validation, token/latency/cost logging.
- **Administrator portal**: dashboard, human review queue, cases and case detail with reply/notes/timeline/recipient authorisation, all emails, FAQ editor/approver, automation controls with global and per-category rules, reply-template settings, and operations (health, subscriptions, dead letters, sync failures, AI usage, settings).
- **Audit trail**: case history for lifecycle events, audit log for security and configuration changes.
- **Tests**: unit tests cover classification, safety filtering, reference parsing, PII redaction, status transitions, reply subjects, Gemini providers, and Outlook reply matching.

## Quick start

### Prerequisites

- .NET 8 SDK
- Node.js 22.22.3+ on the 22.x line, 24.15.0+ on the 24.x line, or 26+ and npm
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

The API applies EF Core migrations automatically on startup. For a new database, leave the Graph credentials blank during the first startup so you can verify the automation mode before connecting Outlook. To apply SQL Server migrations manually in a development environment:

```bash
dotnet tool restore
dotnet ef database update --project src/EmailAutomation.Api
```

### 3. Check the mailbox configuration and run the API

For a trial, select **Shadow** in Automation Controls before adding Graph credentials. The mode is stored in the database and survives restarts. With valid credentials, Inbox polling starts even if the webhook URL is empty. Set `Dev__AllowInbound=false` for a connected mailbox.

Use the application client ID and the client secret **value**. Set `Graph__ClientState` to a unique random secret of up to 128 characters. Route a public HTTPS URL ending in `/api/webhooks/microsoft-graph` to the webhook. Keep the development portal and other development routes private.

With an initialized database, run this from the repository root after editing `.env`.

```powershell
dotnet run --project src/EmailAutomation.Api -- --check-config
```

This command checks the database, reports the persisted mode, checks required settings and reads the Inbox folder ID when credentials are present. It exits before migrations, seeding, subscriptions or workers. A nonzero exit means a check failed. A successful check still requires a running app to verify webhook delivery. It does not call the AI model, move mail or send replies.

Start the local API with either command below.

```bash
./scripts/dev-api.sh
# or
dotnet run --project src/EmailAutomation.Api
```

The local launch profile uses Development on `http://127.0.0.1:5099`. Swagger is at `http://127.0.0.1:5099/swagger` in development. For production use the published app or `--no-launch-profile` with production environment and Entra settings.

After the workers start, check `http://127.0.0.1:5099/api/health` for `outlookReady: true`. This requires an active subscription and recent successful delta sync. In Shadow, use a new test email to verify ingestion, classification and the decision history before enabling mailbox changes.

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

In Shadow mode, review the held email and its processing history in the portal. With Graph configured, the same path is driven by webhook notifications and delta reconciliation.

## Outlook staff workflow

Only the Administrator role can open the portal and access its data APIs. The Angular shell requests `/api/admin/session` before loading. Development headers are for local testing only. Production requires an authenticated host or sign-in integration that supplies an Entra bearer token to the API. Assign the role only to the designated administrator.

Customer service staff work in the monitored Outlook mailbox. Read and reply from `humaninspect`. The portal has no customer send action, including for administrators. Save replies in the shared mailbox Sent Items for reconciliation. A later authorized follow-up on a case with a human reply continues to human review.

Automation checks the parent folder ID before retrieving a body and at processing and sending boundaries. Only Inbox messages qualify. Body reads, draft creation and folder moves use Inbox-scoped Graph paths. The app may check folder metadata for a previously queued message. It skips content processing and pending moves once the message is outside Inbox. In Shadow mode there are no mailbox moves or automatic replies.

## Configuration reference

| Variable | Purpose |
|---|---|
| `Database__Provider` | `SqlServer` (default) or `Sqlite` |
| `ConnectionStrings__Default` | SQL Server or SQLite connection string |
| `Graph__TenantId`, `Graph__ClientId`, `Graph__ClientSecret` | App registration credentials |
| `Graph__Mailbox` | Monitored mailbox UPN |
| `Graph__NotificationUrl` | Public HTTPS webhook URL |
| `Graph__ClientState` | Unique shared notification secret. Replace the example value. |
| `Automation__AdminAlertsInShadow` | Set to `true` to email the configured administrator after three consecutive inbox sync failures in Shadow. Defaults to `false`. No customer replies, daily digests or folder moves run in Shadow. |
| `Graph__AdminAddress` | Separate Outlook recipient for aggregate digests and sync alerts. Leave blank to disable mail reports. |
| `Ai__Provider` | `AzureOpenAI`, `OpenAI`, `Gemini` or `Rules` |
| `Ai__ApiKey`, `Ai__Endpoint`, `Ai__Deployment`, `Ai__Model` | Provider settings |
| `Ai__EmbeddingModel` | Embedding model for OpenAI or Gemini; set an Azure deployment name when using Azure OpenAI |
| `Auth__Mode` | `Dev` or `EntraId` |
| `Auth__ValidRoles` | Production is locked to `Administrator` in `appsettings.Production.json` |
| `Auth__TenantId`, `Auth__Audience` | Entra ID validation |
| `Storage__Root` | Encrypted object-storage root for original HTML bodies |
| `Dev__AllowInbound` | Allow `/api/dev/inbound` even when Graph is configured |

Outside Shadow mode, with Microsoft Graph configured, escalated messages are moved to the shared mailbox folder `humaninspect`. The default watcher and reconciliation scan the Inbox; before loading a message body, the processor checks its current Graph parent folder and skips anything in `humaninspect`, even if it is notified. Replies sent from that mailbox are checked in Sent Items every minute; matching replies close the escalation, unassign the case, and set it to `AwaitingCustomer`. Ensure agents send from the monitored mailbox and that sent messages are saved to its Sent Items folder.

## FAQ matching: keyword and embedding scoring

Stage 2 requires three distinct meaningful words in the current text and scores only approved FAQs of the classified category, intent and language. Two methods exist; the one used is stored in `FaqMatches.ScoringMethod`.

- **Embedding** (when `Ai__ApiKey` is set and the provider is not `Rules`): the canonical question and every example of an approved FAQ version are embedded **once, when the version is approved** (approved versions are immutable). The incoming email is embedded after PII redaction, and each FAQ scores the best cosine similarity across its questions. Vectors are stored in `FaqEmbeddings` and compared in C#, which works on SQL Server 2019+ and SQLite.
- **Lexical score** uses Jaccard similarity over distinct tokens. This score is for comparison only. Automatic mode sends the inquiry to a human when embeddings are unavailable or incomplete.

For Gemini, set `Ai__Provider=Gemini`, `Ai__Endpoint=https://generativelanguage.googleapis.com/v1beta`, `Ai__Model` to an available Gemini generation model, and `Ai__EmbeddingModel=gemini-embedding-001`. Gemini uses its native `generateContent` and `batchEmbedContents` APIs; OpenAI and Azure OpenAI retain their existing request formats.

Each method has its own threshold, because cosine and keyword scores are on different scales: embedding matches use `Automation__EmbeddingMinSimilarity` / `Automation__EmbeddingMinMargin`; keyword matches keep using `AutomationRules.MinMatchScore`. **The embedding defaults are not calibrated.** Run Shadow mode, compare `MatchScore` with `LexicalScore` on labelled emails, then set them per your measured precision.

Existing approved FAQs need embeddings once: `POST /api/faqs/embeddings/backfill` (administrator). New approvals index themselves. If you change `Ai__EmbeddingModel`, run the backfill again; rows for the old model are ignored.

Local SQLite databases use `EnsureCreated`. For an existing SQLite installation, keep the old file and point development at a fresh database file or migrate its columns manually. SQL Server uses `MailSafety`. See [upgrade instructions](database/sql/README.md).

## Operating modes

1. **Shadow** records proposed decisions and holds inquiries locally. It does not create Outlook folders, move messages, create drafts, send replies or send digests. Graph subscriptions, reading, AI calls and database writes still occur. Messages observed in Shadow remain ineligible for automatic sending after a mode change.
2. **Human review** (`HumanApprovedDrafts`) routes inquiries to `humaninspect`. Staff compose and send replies in Outlook.
3. **Automatic** requires global Automatic mode and an enabled Automatic rule for the category and language. The pause flag blocks new sends. A request already submitted to Graph cannot be recalled by pausing.

### Mailbox rollout and recovery

- Upgrading an existing database preserves its automation mode. Verify that it is in Shadow before connecting a mailbox. The MailSafety migration changes processing metadata, reply tracking and reference counters. Existing FAQ questions, answers and embedding vectors do not need rebuilding when only the classifier model changes.
- Optional live diagnostic for this refund dataset: set `$env:MAIL_TEST_GEMINI_FAQ="1"` and run `dotnet test --filter FullyQualifiedName~LiveFaqTests`. This uses Gemini quota and sends two synthetic questions plus category and intent names. It reads the SQL knowledge tables, writes temporary records to in-memory SQLite and never connects to Outlook. The expected outcomes depend on the configured Refunds rules and the two sample questions. Unset the variable after testing.


- Use a dedicated test mailbox first. Configure the public HTTPS endpoint `/api/webhooks/microsoft-graph` and Entra credentials. Production requires separate `Auth__TenantId` and `Auth__Audience` values and `Auth__Mode=EntraId`.
- The first configured inbox sync persists `graph.goLiveUtc` in `SystemSettings`. Earlier mail is skipped. The new `graph.inboxDeltaV2` cursor is stored between pages. Keep one mailbox per database and do not reset the boundary during recovery. Review existing queued work before upgrading.
- The Graph client hydrates individual messages for `uniqueBody` and Internet headers. The original body remains available. Ambiguous stripped history and short queries cannot trigger automatic replies. Test with representative Outlook, Gmail, mobile, Sinhala and Tamil messages.
- `/api/health` reports `outlookReady` from credentials, webhook configuration, subscription status and a recent successful delta run. It does not test sending permissions. A degraded status is expected for offline development.
- Run [the Shadow review query](database/sql/shadow_review.sql). Compare predicted FAQ IDs to independently labelled messages, including cases requiring a human. Measure false automatic replies by language and intent. Tune embedding similarity and margin on a development sample, then verify on a separate sample before enabling a category.
- A daily digest includes ignored counts by reason, open and urgent escalations, stalled replies and failed moves. After three consecutive delta failures a critical log is emitted and the next operations sweep attempts an earlier report if configured. Monitor logs separately because an Outlook outage can also prevent digest delivery.
- A missing message (HTTP 404 on its parent folder lookup) is marked `GRAPH_MESSAGE_NOT_FOUND`. Routine folder checks stop for that item while the human case stays open. Review missing messages in Outlook and the portal. Permission, throttling and server errors remain retryable.
- A sweep checks pending-human mail in batches and requeues missing moves. After 15 minutes, abandoned drafts and unconfirmed sends are cancelled locally and escalated. Check **Sent Items and Drafts** before a manual response. A created Outlook draft may remain after cancellation. A cancelled send with uncertain delivery may already have reached the customer.
- Replaying a failed message recomputes the FAQ match and decision while preserving audit history. A prior automatic reply record blocks a second automatic reply.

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
- [ ] Keep attachment review manual until the airline-approved scanner is integrated.
- [ ] Agree numeric go-live thresholds (incorrect auto-reply rate, precision per category/language, latency, burst, RPO/RTO) before the pilot.
- [ ] Run Shadow mode, then human review, then automatic replies for low-risk categories only.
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
