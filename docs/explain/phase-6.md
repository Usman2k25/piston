# Phase 6 — AI with Semantic Kernel + RAG on Groq

## What was built

One AI subsystem, five features, all following one rule: **C# decides, the AI explains.** Numbers come from
records and calculators, drafts need the owner's confirmation, and every screen still works with the AI off.

- **Vehicle chat** (`/ai`, Chat tab): pick a car (or all cars) and ask. The answer cites its sources as chips
  (`S1` = a record, invoice or guide; hover to read the quoted text) and shows which exact-number functions the
  model called. Conversations are saved and can be reopened.
- **Insights** (car → Insights tab): five `IInsightRule` classes find facts in C# (odometer went backwards, repeated
  repairs, service gap over 6 months, fuel economy down more than 15%, month-on-month cost jump). "Explain with AI"
  turns those facts into friendlier words.
- **Maintenance planner** (car → Maintenance tab): add the suggested intervals (admin templates, unconfirmed), confirm
  the ones that match the manual, or add your own. Due / due soon / overdue by km and months is pure C#
  (`MaintenanceDue`, from Phase 5). The AI only explains; it never sets or changes an interval. Confirmed intervals
  now also feed the dashboard's "maintenance due" card.
- **Invoice reader** (`/ai`, Invoice reader tab): upload a PDF or photo → `InvoiceExtraction` job (live status over
  SignalR) → text (PdfPig for PDFs, the Groq vision model for photos) → the chat model fills a JSON schema →
  `InvoiceDraftBuilder` checks it in C# (numbers, dates, totals, warnings) → the owner edits the draft → "Save as
  service record" creates the real record through the normal handler and attaches the invoice to it.
- **Buyer assistant** (public passport page): a buyer asks questions answered only from what that passport shares
  plus the global guides. **Resale readiness** (car → Insights tab) is the owner side: C# checks (photo, registration,
  service history, invoices attached, gaps, odometer, passport link) with a score, plus an optional AI listing draft.
- **Retrieval (RAG)**: every fuel, service and expense record is indexed by its `IndexRecord` job as one text line
  with the owner and car ids; edits replace it, deletes remove it. Invoices are indexed too. Admin guides (PDF,
  Markdown, text) are chunked (~500 tokens, 50 overlap) and embedded by an `IndexKnowledgeDoc` job.
- **Admin knowledge page** (`/admin/knowledge`, admins only) and three guides written for it in `docs/knowledge/`
  (maintenance basics, used-car inspection checklist, Pakistan transfer documents), labelled as general knowledge.
- **Resilience**: no key / `Ai:Enabled=false` / rate-limited / timed out → a friendly notice and the plain facts or
  matching records. The main model falls back to `Groq:FallbackModel` once. ASP.NET Core rate limiter: 20 AI calls
  per user per minute, 10 per IP for the public assistant (429 with a readable message). Only calls that reach the
  model count: plain insight, plan and readiness lookups (no `?explain` / `?draft`) are never limited.
- **Migration** `AddKnowledgeSource`: `KnowledgeDocuments.SourceId` (which record or invoice a document was made
  from) with an index on (OwnerId, SourceId).
- **Tests**: 71 domain (+10), 102 application (+35), 16 architecture, 44 API (+6). The API tests swap Groq for a
  scripted `TestAiChatService`; search runs on the real Supabase Postgres.

## Files worth knowing

| File | Why it matters |
|---|---|
| `Domain/Insights/InsightRules.cs` | `IInsightRule` + five rules + `InsightEngine` (Open/Closed: a new insight is a new class) |
| `Application/Ai/AiPorts.cs` | Ports: `IAiChatService`, `IEmbeddingService`, `IVectorSearch`, `IDocumentTextExtractor`, `IKnowledgeRepository`, `IAiConversationRepository` |
| `Application/Ai/AiPrompts.cs` | Every system prompt in one place; source numbering and citation parsing; the no-AI fallback text |
| `Application/Ai/ChatHandlers.cs` | `AskAiHandler` (RAG chat), conversations, status, re-index |
| `Application/Ai/VehicleDataTools.cs` | The C# functions the model may call (`GetCostSummary`, `GetLastService`, `GetFuelStats`), bound to one owner's car |
| `Application/Ai/Knowledge.cs` | `TextChunker`, `KnowledgeIndexer`, `KnowledgeRetriever` |
| `Application/Ai/VehicleAdviceHandlers.cs` | Insights, maintenance planner (+ confirm/suggest), resale readiness |
| `Application/Ai/InvoiceDraft.cs`, `InvoiceHandlers.cs` | Defensive JSON → draft; the job handler; upload and confirm use cases |
| `Application/Ai/BuyerAndKnowledgeHandlers.cs` | Buyer assistant, `PassportText`, admin guide upload / index job / list / delete |
| `Application/Jobs/JobHandlers.cs` | `IndexRecordJobHandler` now embeds and stores (replaces/removes) the record's chunk |
| `Infrastructure/Ai/GroqChatService.cs` | Semantic Kernel kernel with the OpenAI connector pointed at Groq; `VehicleDataPlugin`; fallback model; friendly errors |
| `Infrastructure/Ai/OnnxEmbeddingService.cs` | MiniLM via ONNX Runtime + `BertTokenizer`, mean pooling, unit length |
| `Infrastructure/Ai/PgVectorSearch.cs` | Cosine top-k with the owner/global filter; full-text fallback |
| `Infrastructure/Ai/TextExtractors.cs` | PDF (PdfPig), plain text/Markdown, photo (vision model) |
| `Api/Controllers/AiController.cs` | Owner AI endpoints, public ask, admin knowledge |
| `Api/Http/RateLimits.cs` | The two rate-limit policies |
| `SharedUI/Components/Ai/*`, `Components/Vehicles/MaintenanceTab.razor`, `InsightsTab.razor`, `Pages/Admin/Knowledge.razor` | The screens |
| `scripts/download-model.ps1` / `.sh` | Fetch the embedding model (also run inside the Docker build) |

## How a request flows

**"When was my last oil change?" about the Civic:**
```
ChatPanel → AiApiClient.AskAsync → POST /api/ai/chat (rate limit "ai": 20/min per user)
  → AiController → AskAiHandler
      car loaded by Id AND OwnerId (else 404, no model call)
      KnowledgeRetriever: OnnxEmbeddingService.EmbedAsync(question) → 384 numbers
        → PgVectorSearch: chunks of THIS owner's Civic + global guides, ORDER BY embedding <=> question LIMIT 6
          (no model file → full-text: to_tsvector @@ to_tsquery('oil | change'))
      context = car summary + cost numbers (ICostSummaryService, cached) + "[S1] Service 12 Sep 2026: Oil change: …"
      GroqChatService (Semantic Kernel): system prompt "answer only from context, cite [S#]" + history + context
          model may call VehicleData.get_last_service("oil") → VehicleDataTools (C#, same owner's car) → exact text
      ← "Your last oil change was on 12 Sep 2026 at 78,200 km [S1]."
      keep only cited sources → save user + assistant messages (sources as JSON) → one SaveChanges
  ← 200 { answer, sources:[S1 …], toolsUsed:["GetLastService"], aiUsed:true }
AI off / 429 from Groq → same response with aiUsed:false, a notice, and the matching sources listed in the answer.
```

**Invoice → record:**
```
POST /api/ai/invoices (multipart) → QueueInvoiceHandler → UploadDocumentHandler (owner, not sold, ≤10 MB, Supabase)
  → ProcessingJob InvoiceExtraction saved → channel → 202 { job }        SignalR: JobQueued
JobWorker → JobRunner → InvoiceExtractionJobHandler                     SignalR: JobProcessing
  storage.DownloadAsync → PdfTextExtractor (PdfPig) | PhotoTextExtractor (vision model)
  → chat model (JSON mode, InvoiceExtraction prompt) → InvoiceDraftBuilder (C# checks + warnings)
  → invoice text indexed as owner knowledge (cites "Invoice …" in chat later)
  → job.ResultJson = draft (NO record yet)                               SignalR: JobCompleted
InvoiceReader screen → GET /api/ai/invoices/{job} → owner edits → POST …/confirm
  → ConfirmInvoiceHandler: validate all → AddServiceRecordHandler (normal rules, audit, index job)
  → invoice document linked to the new service ("document supported") → job marked confirmed (second confirm = 409)
```

## Decisions to be able to defend

- **Why RAG and not "send all records"?** A car can have hundreds of records; sending only the closest few keeps
  prompts small (free tier), fast, and makes sources citable. Exact totals do not depend on retrieval: they come from
  `ICostSummaryService` and the VehicleData functions.
- **Where is the security boundary?** In the search filter and in the handlers, not in the prompt. `PgVectorSearch`
  only returns global chunks or chunks whose `OwnerId` is the caller; every handler loads the car by Id AND OwnerId
  first. The buyer assistant searches globals only and builds its context from `PublicPassportBuilder`, so data the
  owner did not share is never loaded at all. Prompt text cannot widen what was loaded.
- **Why local embeddings?** Groq has no embeddings API; MiniLM is free, private, offline and small (384 numbers fits
  the `vector(384)` column and HNSW index from Phase 2). Without the model file the app does not break: full-text search.
- **Why does the model never create records?** Invoices are messy and models can invent numbers. The draft is parsed
  defensively, re-added in C#, and shown with warnings; only the owner's confirm creates the record, through the same
  handler as a hand-typed service. A test checks nothing is saved before confirm.
- **Retries vs fallback.** If the model is busy, the invoice job throws and the queue retries (2 s, 4 s); the last
  attempt falls back to an empty draft so the owner is never stuck. A failed attempt indexes nothing, because the
  job runner saves even after a failure, so indexing happens last.
- **Interchangeable parts (Liskov/Dependency Inversion).** Tests replace `IAiChatService`, `IEmbeddingService` and
  `IVectorSearch` with fakes; the API tests replace only the model and still use real Postgres search.
- **Prompts in one file.** `AiPrompts` keeps all instructions together so they can be read and changed in one place.

## Likely viva questions

1. **Where is Semantic Kernel used?** `GroqChatService` builds a kernel with `AddOpenAIChatCompletion(model, client)`
   where the OpenAI client's endpoint is `https://api.groq.com/openai/v1`. Function calling: `VehicleDataPlugin` with
   `[KernelFunction]` methods and `FunctionChoiceBehavior.Auto()`.

2. **Explain RAG in your app.** Index: records/invoices/guides → text chunks → MiniLM embeddings → `KnowledgeChunks.Embedding`
   (pgvector, HNSW cosine). Retrieve: embed the question → nearest chunks filtered by owner/car/global. Generate: the
   model answers only from those chunks plus C# numbers and cites `[S#]`; the UI shows the cited chunks as sources.

3. **How do you stop one owner's records reaching another owner's answer?** The WHERE clause in `PgVectorSearch.Allowed`
   (OwnerId = caller, or Scope = Global) and ownership checks in every handler. Tests: `Another_owners_records_never_reach_the_prompt`
   (application) and `The_chat_cites_the_owners_indexed_record_and_never_another_owners` (API, real Postgres).

4. **What happens if Groq is down or the key is missing?** `IsEnabled` is false or `AiUnavailableException` is thrown;
   handlers return the facts / matching records with a notice. Tests `With_the_ai_off_…` and `A_rate_limited_model_…`.

5. **Can the AI change a maintenance interval?** No. Intervals come from the owner (confirmed) or admin templates
   (unconfirmed, never alarm); due dates are `MaintenanceDue` in C#. Test `The_ai_explains_only_confirmed_intervals_and_cannot_change_them`.

6. **How is a re-edited or deleted record kept in sync with the AI's search?** Every write (including deletes) queues an
   `IndexRecord` job; it removes the old document with the same `SourceId` and adds the new one, or only removes it if
   the record is gone. Tests `…is_replaced_when_reindexed` and `A_deleted_record_loses_its_chunk`.

7. **How do you protect the free tier?** ASP.NET Core rate limiter (`Http/RateLimits.cs`): fixed window per user id for
   owners and per IP for the public assistant; explanations only run on request (`?explain=true`). Test `Too_many_ai_calls_in_a_minute_get_429`.

8. **Where is SOLID in this phase?** S: `TextChunker` only splits, `InvoiceDraftBuilder` only checks, `PgVectorSearch` only
   searches. O: `IInsightRule`, `IDocumentTextExtractor`, `IJobHandler`. L: fakes for chat/embeddings/search. I: six small AI
   ports instead of one "AI service". D: handlers depend on the ports; `AddInfrastructure` wires SK, ONNX and pgvector.
