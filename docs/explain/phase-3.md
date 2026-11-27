# Phase 3 — Vehicles, records, documents, timeline, costs

## What was built

- **Vehicle management**: edit profile (and purchase details), change status, delete (with all its records
  and files), and a photo stored in Supabase Storage and shown through a signed URL.
- **Records**: odometer readings, fuel fills, services with part lines, and expenses. Add, list, edit, delete.
  Fuel and service records also store an odometer reading and move the car's odometer forward.
- **Rollback flag**: a reading lower than the reading before it (at that date) is saved but flagged, never
  lowers the car's odometer, and is left out of "distance driven".
- **Documents**: PDF/photo upload (≤ 10 MB) into the **private** bucket `documents`, attached to the car or to
  one of its records; 5-minute signed download links; delete. Deleting a record keeps its receipts (unattached).
- **Timeline**: one newest-first feed (purchase, readings, fuel, services, expenses, sale) with evidence labels:
  `DocumentSupported` when a receipt is attached, otherwise `OwnerEntered`.
- **Cost intelligence**: total cost (fuel + services + expenses), cost/km, full-to-full km/L, fuel cost/km,
  monthly spend by category, flagged-reading count.
- **Cache**: `CachedCostSummaryService` decorator, key `cost:{ownerId}:{vehicleId}`, 2-minute expiry, cleared
  by every record write through `ICostCacheInvalidator`.
- **UI** (shared by Web and Mobile): vehicle cards, add/edit form with make/model suggestions, and a vehicle
  page with tabs Overview (photo, status, cost card, odometer), Timeline, Fuel, Service, Expenses, Documents.
- **Tests**: 48 domain, 37 application, 16 architecture, 25 API (18 against the real database).

Supabase setup done in this phase: the private bucket `documents` (10 MB limit, PDF and image types only)
was created; it did not exist yet.

## Files worth knowing

| File | Why it matters |
|---|---|
| `Application/Records/VehicleRecordWriter.cs` | The steps every record write shares: owner check, sold check, odometer reading + flag, audit, one save, cache invalidation |
| `Application/Records/RecordHandlers.cs` | One handler per use case (add/update fuel, service, expense; delete; lists) |
| `Application/Records/RecordValidators.cs` | FluentValidation; add and edit share one generic validator per record type |
| `Application/Common/RecordTime.cs` | A record's date → a moment (today = now, earlier days = noon Pakistan time) so readings sort correctly |
| `Application/Costs/CostSummary.cs` | `ICostSummaryService`, `ICostCacheInvalidator`, and `CostSummaryService` (calls the Domain calculators) |
| `Infrastructure/Caching/CachedCostSummaryService.cs` | The caching decorator and the invalidator (IMemoryCache) |
| `Application/Timeline/Timeline.cs` | `TimelineBuilder`: a pure function that merges records into the feed |
| `Application/Documents/DocumentHandlers.cs` | Upload (type/size checks, record must belong to the same car), signed download, delete |
| `Application/Common/Storage.cs` | `IFileStorage` port, accepted file types, `FileStorageUnavailableException` |
| `Infrastructure/Storage/SupabaseFileStorage.cs` | Supabase Storage REST: upload, sign one/many, delete. Server-side secret key only |
| `Application/Vehicles/VehicleModels.cs` | `VehicleDtoMapper` signs every photo of a list in one call |
| `Api/Controllers/RecordsController.cs`, `DocumentsController.cs`, `VehiclesController.cs` | HTTP ↔ handlers only |
| `Api/Middleware/FileStorageExceptionHandler.cs` | Storage down/misconfigured → 503 with a readable message |
| `Client/RecordsApiClient.cs`, `DocumentsApiClient.cs` | Typed clients; multipart upload helper in `PistonApiClient` |
| `SharedUI/Pages/Vehicles/*`, `SharedUI/Components/Vehicles/*` | The screens; `Fmt.cs` formats money, km and errors in one place |
| `tests/.../VehicleHistoryTests.cs` | End to end on Postgres: Civic numbers, cache, isolation, flag, documents |

## How a request flows

**Add fuel (mobile or web):**
```
FuelTab.razor → RecordsApiClient.AddFuelAsync → POST /api/vehicles/{id}/fuel
  → RecordsController.AddFuel → AddFuelEntryHandler
      AddFuelEntryValidator (litres > 0, price > 0, date not in future)
      VehicleRecordWriter.LoadEditableAsync: vehicle by Id AND OwnerId (else 404); sold → DomainException → 409
      new FuelEntry(...)                         (Domain checks its own rules)
      VehicleRecordWriter.RecordOdometerAsync: previous reading at that date → flag if lower; car odometer moves forward only
      VehicleRecordWriter.SaveAsync: audit row + ONE SaveChanges (fuel + reading + vehicle + audit) → invalidate cost:{owner}:{car}
  ← 201 FuelEntryResponse → tab reloads → page reloads the car and the cost card
```

**Cost summary:**
```
GET /api/vehicles/{id}/cost-summary → GetCostSummaryHandler (ownership) → ICostSummaryService
  = CachedCostSummaryService: hit → return; miss → CostSummaryService → FuelEconomyCalculator + CostCalculator → cache 2 min
```
`CalculatedAt` in the response shows whether a value came from the cache (the card shows the time).

**Upload a receipt:**
```
DocumentsTab (InputFile) → DocumentsApiClient.UploadAsync (multipart) → POST /api/documents
  → UploadDocumentHandler: type/size, car is mine, record belongs to that car
  → IFileStorage.UploadAsync → Supabase Storage "documents/{owner}/{car}/{random}.pdf"
  → Documents row saved (if the save fails, the file is deleted again)
Open → GET /api/documents/{id}/download → 5-minute signed URL → opened in a new tab
```

## Decisions to be able to defend

- **Signed URLs instead of streaming files through the API**: the bucket is private; the API proves ownership,
  then hands out a link that dies after 5 minutes (photos: 1 hour). No public URL ever exists.
- **Random storage file names**: the user's file name is kept in the row for display but never becomes a
  storage path (no path tricks, no personal data in keys).
- **Readings are flagged against the reading *before that date*, not the newest reading**, so entering an old
  history in any order does not raise false rollback alarms.
- **Deleting a record leaves its odometer reading and its receipts**: readings are history; receipts are
  evidence and should not disappear by accident.
- **A sold car is read-only** (`Vehicle.EnsureEditable`): its passport and profit must not change after the sale.
- **Ids are created in C#, so EF is told they are never generated** (`ValueGeneratedNever`). Without it, a part
  line added while editing a service would be treated as an existing row (UPDATE instead of INSERT).
- **Storage failures are 503, not 500**: the rest of the app keeps working and the user sees why.

## Likely viva questions

1. **Where is the cache, and how do you know it is invalidated?**
   `CachedCostSummaryService` wraps `CostSummaryService` (decorator, same interface). Every record write goes
   through `VehicleRecordWriter.SaveAsync`, which calls `ICostCacheInvalidator.Invalidate` after saving. The test
   `Cost_summary_is_cached_until_a_record_changes` shows the same `CalculatedAt` twice, then a new one after a write.

2. **Why is the owner id part of the cache key?**
   So a cached summary can never be served to another user, even if a vehicle id were guessed. Ownership is also
   checked before the cache is asked at all.

3. **How is km/L calculated, and what about partial fills?**
   Full-to-full: from one full tank to the next, litres = everything added after the first full fill up to and
   including the next full fill; km = odometer difference. Partial fills before the first full tank are ignored;
   intervals with ≤ 0 km are skipped. Example from the tests: 600 km on 20 + 25 L = 13.33 km/L.

4. **What stops someone attaching their receipt to my fuel entry?**
   The handler loads the car with `Id AND OwnerId = caller`, then checks the record's `VehicleId` equals that car.
   Anything else is 404. Test: `A_document_cannot_be_attached_to_a_record_of_another_car`.

5. **How does a file get from the phone to Supabase without the phone knowing the Supabase key?**
   The phone uploads to our API (multipart, bearer token). Only the API holds the secret key (user-secrets / env
   vars) and calls Supabase Storage. Clients only ever see short-lived signed URLs.

6. **Where is Single Responsibility visible in this phase?**
   Calculators only calculate (Domain), `CostSummaryService` only gathers records and calls them, the decorator
   only caches, `SupabaseFileStorage` only talks HTTP to Storage, controllers only translate HTTP.

7. **What does "Document supported" mean, and what does it not mean?**
   At least one uploaded document is attached to that record. It means "there is evidence", not that Piston has
   verified it; the timeline and (Phase 4) passport present records as owner-supplied.

8. **What happens when a lower odometer reading is entered?**
   `OdometerReading.Record` sets `IsFlagged`; `Vehicle.ApplyOdometer` refuses to go backwards; the reading is
   still stored (it may be real evidence of a rollback), shown with a warning, and excluded from distance.

## Not done / carried forward

- Sale form and profit card: Phase 4 (reselling). The API refuses `Sold` as a hand-set status (409).
- Editing a fuel/service record does not rewrite its stored odometer reading (only moves the car forward).
- Documents cannot be re-attached to another record after upload (delete and upload again).
- Dashboard cards and charts use these numbers in Phase 5; a richer monthly chart comes there.
- Mobile (MAUI) builds with the same screens; this phase was clicked through in the Web app only.
