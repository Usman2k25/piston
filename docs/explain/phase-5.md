# Phase 5 — Dashboard, queue, SignalR, offline sync

## What was built

- **Dashboard** (web and phone, one shared page): six cards (cars in stock / rented / sold, spend this month vs
  last month, rental income, realised profit, stock value at cost, maintenance due), a stacked bar chart of
  monthly spend by category (all cars, last 6 months), a fuel economy chart (km/L per car), an "upcoming
  maintenance" list, a background-jobs card, and a **records table** of every fuel, service and expense record
  across all cars: filter by date range, car, type, category, evidence and text; sort by any column; paged on
  the server; the total of all matching rows is shown above it.
- **Queue**: `ChannelJobQueue` (an in-memory `System.Threading.Channels` channel of job ids) + `JobWorker`
  (`BackgroundService` in the API). Every job is a `ProcessingJobs` row first, so nothing is lost on restart:
  at start-up the worker puts interrupted (`Processing`) jobs back to `Queued` and re-enqueues everything
  unfinished. Up to 3 attempts, with a 2 s then 4 s backoff.
  - `IndexRecord` jobs: every new or edited fuel/service/expense record queues one (saved in the **same**
    transaction as the record). In Phase 5 it builds the searchable text line; Phase 6 adds the embedding.
  - Invoice job **stub** (`POST /api/jobs/demo`): waits a few seconds and can fail its first N attempts on
    purpose, to demonstrate the queue, retries and live status. It never creates records.
- **SignalR**: `NotificationsHub` at `/hubs/notifications` (JWT required; browsers send it as `?access_token=`),
  `SignalRNotificationPublisher` sends to `Clients.User(ownerId)` only. Events: `JobQueued`, `JobProcessing`,
  `JobCompleted`, `JobFailed`, `DashboardChanged`, `BookingChanged`, `RecordSynced`. The client
  `NotificationService` reconnects on its own; the app-bar chip shows Live / Reconnecting / Offline, the number
  of changes waiting to sync and the latest job's status. The dashboard reloads (debounced) on any change, so
  a fuel fill typed on the phone appears on the web dashboard within a second.
- **Offline (mobile)**: SQLite `LocalStore` (`CachedResponses` + `PendingOperations`), MAUI connectivity.
  - Reads: `OfflineCacheHandler` sits in every authenticated HttpClient. Online it saves each GET's JSON;
    offline (or when the server is unreachable) it answers from that copy. Pages need no changes. A banner
    says "showing data saved at …".
  - Writes: the add-fuel / service / expense / odometer forms call `OfflineRecordWriter`. Offline, the
    operation is queued with a **client operation id** (a GUID created once). When the network returns,
    `SyncService` pushes the queue to `POST /api/sync/push`; the server applies each id once
    (`ProcessedOperations`), and refused operations stay visible with the server's reason until dismissed.
    After a push it pulls a fresh snapshot (`GET /api/sync/pull`) into the cache.
  - Web: online-only (its service worker caches the app shell, not data); `NoLocalStore` turns the offline
    parts off, so web forms call the API directly as before.
- **Tests**: 61 domain, 67 application, 16 architecture, 38 API (8 new: sync idempotency, conflict, pull, the
  worker with a retry, index jobs, SignalR reaches only its owner, hub needs a token, dashboard totals and filters).

No database migration was needed: `ProcessingJobs`, `ProcessedOperations` and `MaintenanceSchedules` were
created in Phase 2.

## Files worth knowing

| File | Why it matters |
|---|---|
| `Domain/Maintenance/MaintenanceDue.cs` | Due / due soon / overdue by km or months, whichever first (pure C#) |
| `Domain/Jobs/ProcessingJob.cs` | Job state machine; `Requeue` for jobs interrupted by a restart |
| `Application/Jobs/JobPorts.cs` | `IJobRepository`, `IJobQueue`, `IJobHandler` (one class per job type) |
| `Application/Jobs/JobRunner.cs` | `JobScheduler` (add before save, enqueue after) and `JobRunner` (one attempt, retry decision, recovery) |
| `Application/Jobs/JobHandlers.cs` | `IndexRecordJobHandler`, `InvoiceExtractionStubHandler`, job queries, demo command |
| `Application/Common/Notifications.cs` | `INotificationPublisher` port and its event records |
| `Application/Records/VehicleRecordWriter.cs` | Now also: add the index job to the same save, enqueue it, push `DashboardChanged` |
| `Application/Dashboard/DashboardHandlers.cs` | Summary (reuses portfolio + cached cost summaries), `RecordTable` (pure filter/sort/page) |
| `Application/Sync/SyncHandlers.cs` | `PushSyncHandler` (exactly-once), `PullSyncHandler` |
| `Infrastructure/Jobs/ChannelJobQueue.cs` | The channel; delayed enqueue for backoff |
| `Infrastructure/Persistence/Repositories/Phase5Repositories.cs` | Jobs, processed operations, maintenance schedules |
| `Api/Workers/JobWorker.cs` | Recovery at start-up, then the read loop |
| `Api/Hubs/NotificationsHub.cs`, `SignalRNotificationPublisher.cs` | Hub, `sub` claim as SignalR user, publisher |
| `Api/Auth/AuthenticationSetup.cs` | Accepts `?access_token=` only on `/hubs` |
| `Client/Realtime/NotificationService.cs` | SignalR client, auto-reconnect plus a 15 s retry loop, C# events |
| `Client/Offline/OfflineCacheHandler.cs` | Read-through cache in the HttpClient pipeline |
| `Client/Offline/SyncService.cs` | The queue, push/pull, conflicts; `OfflineRecordWriter` for the forms |
| `Mobile/Data/LocalStore.cs`, `MauiConnectivity.cs` | SQLite tables and network events (the only MAUI-specific parts) |
| `SharedUI/Pages/Dashboard.razor`, `Components/Dashboard/*` | Cards, charts, records table, jobs card |
| `SharedUI/Components/ApiStatusChip.razor`, `OfflineBanner.razor` | Live chip; offline / pending / conflict banner |

## How a request flows

**Fuel added on the phone appears on the web dashboard:**
```
Phone FuelTab "Save" → OfflineRecordWriter → (online) SyncService.SendNowAsync → POST /api/sync/push [op id G]
  → SyncController → PushSyncHandler
      G in ProcessedOperations? no → add marker G (not saved yet)
      AddFuelEntryHandler (same validation and ownership as online) → VehicleRecordWriter.SaveAsync
          audit + IndexRecord job row + marker + fuel row → ONE SaveChanges (one transaction)
          cost cache cleared → job id onto the channel → JobQueued pushed
          DashboardChanged pushed to Clients.User(owner)  ─────────────►  web tab: NotificationService
      marker.ResultId = fuel id → save                                    → Dashboard waits 0.7 s, reloads
  ← 200 { Applied, ResultId }                                               summary + records table
JobWorker: channel → JobRunner: Processing (pushed) → IndexRecordJobHandler → Completed (pushed)
```

**Airplane mode:**
```
Offline: FuelTab → OfflineRecordWriter → SyncService.QueueAsync → SQLite PendingOperations (id G)
         lists still show the last saved data (OfflineCacheHandler), banner "1 change waiting"
Network back → MauiConnectivity.Changed(true) → SyncService.SyncNowAsync → POST /api/sync/push [G]
         Applied → removed from the queue → GET /api/sync/pull → cache refreshed
If the answer is lost and the phone sends G again → marker found → Duplicate (same ResultId), no second row.
```

## Decisions to be able to defend

- **Two halves of the queue.** The table is the truth (durable, retryable, visible); the channel is only a fast
  doorbell for the worker. Losing the channel on restart costs nothing because recovery re-reads the table.
- **The job row is saved in the same transaction as the record.** A record can never exist without its index
  job, and a job can never point to a record that was rolled back. The channel is written only after the commit.
- **Exactly once = idempotency key + same transaction.** The marker is added before the add-handler runs, so the
  handler's single `SaveChanges` stores the record and the marker together. A crash leaves either both or neither.
  Two different owners cannot share a key: someone else's key is refused without revealing anything.
- **Offline only adds; edits and deletes need a connection.** Adding is safe to apply later. An edit made offline
  could overwrite a newer change made elsewhere, so instead of building a merge, the app keeps edits online-only.
  "Conflict" therefore means the server's data moved on (car sold or deleted, a rule now fails); the user sees
  the reason and dismisses the item.
- **The phone uses the sync endpoint even when online.** If the connection drops after the server saved the
  record, the phone queues the same operation id and the retry is a harmless Duplicate, not a second fill.
- **Caching at the HttpClient level** means the pages do not know about offline at all (Open/Closed).
  Keys include the user id, so two accounts on one phone never mix.
- **Notifications are fire-and-forget.** A failed push is logged, never fails the request; screens also reload
  after a reconnect in case they missed something.
- **The records table filters in memory** in C# (`RecordTable`), which is unit-tested and plenty fast for a
  person with a few cars. A dealer with thousands of records would move these filters into the SQL query.
- **Maintenance reminders only use owner-confirmed intervals.** Suggested templates never raise alarms; Phase 6
  adds the screen to confirm them (the card says "nothing due" until then).

## Likely viva questions

1. **Where is the queue and what happens if the API restarts mid-job?**
   `ChannelJobQueue` (Infrastructure) + `JobWorker` (Api). Jobs are rows in `ProcessingJobs`. At start-up
   `JobRunner.RecoverAsync` turns `Processing` back into `Queued` (`ProcessingJob.Requeue`) and re-enqueues all
   unfinished jobs. Test: `Recovery_requeues_interrupted_jobs_and_returns_everything_still_to_do`.

2. **How are retries done?**
   A handler that throws fails the attempt (`ProcessingJob.Fail`). If attempts < 3 the worker enqueues the id
   again after `JobRunner.Backoff` (2 s, 4 s). API test `A_queued_job_is_run_by_the_worker_and_retried_after_a_failure`
   shows Completed after 2 attempts.

3. **How does SignalR know which browser belongs to which user?**
   The hub is `[Authorize]`; the JWT arrives as `?access_token=` (WebSockets cannot send headers) and is
   accepted only on `/hubs`. `SubjectUserIdProvider` maps the `sub` claim to the SignalR user, and the publisher
   sends to `Clients.User(ownerId)`. Test `Adding_fuel_pushes_DashboardChanged_to_that_owner_only`.

4. **Prove that an offline entry is saved exactly once.**
   `An_offline_entry_pushed_twice_is_saved_exactly_once` (API, real Postgres): the same operation pushed twice
   gives Applied then Duplicate with the same record id, and the car has one fuel entry. The unique index on
   `ProcessedOperations.ClientOperationId` is the database-level guarantee.

5. **What does the phone show when offline?**
   The last data it saw online (SQLite `CachedResponses`, served by `OfflineCacheHandler`), with a banner saying
   when it was saved. New fuel/service/expense/odometer entries are queued and counted on the status chip.

6. **What if the car was sold while the phone was offline?**
   The add-handler refuses (sold cars are read-only), the push returns `Conflict` with the reason, and the phone
   shows it in red until the user dismisses it. Test `An_offline_entry_for_a_car_sold_meanwhile_comes_back_as_a_conflict`.

7. **Where are the SOLID principles in this phase?**
   S: `JobRunner` runs one attempt, `JobWorker` only loops, `RecordTable` only filters. O: a new job type is a new
   `IJobHandler` class (registered by reflection). L: fake queue / publisher / repositories replace the real ones
   in tests. I: `IJobQueue`, `IJobRepository`, `INotificationPublisher`, `ILocalStore`, `IConnectivity` are small
   and separate. D: Application depends on those ports; the API wires SignalR and the channel.

8. **Why is the dashboard fast enough without new tables?**
   It reuses what exists: the portfolio (profit, income) and each car's cost summary, which is cached for 2
   minutes and cleared by every write. No numbers are stored twice, so they can never disagree.
