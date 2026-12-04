# Phase 7 — Gaps closed, demo data, tests and viva preparation

Render hosting was dropped: the project is demoed locally on the Windows laptop, and phones reach it over Wi-Fi.

## What was built

- **Odometer corrections.** Owners can edit or delete a **manual** reading:
  - `PUT` and `DELETE` `api/records/odometer/{id}` do this, through edit and delete buttons on the odometer panel.
  - Readings created by a fuel fill, service or rental belong to that record, so the API answers 409 for them.
  - Editing a fuel fill or service now **moves the reading it created** (same source, day and km) instead of leaving
    the old value behind. Phase 3 listed that as a limitation.
  - After any correction, `OdometerHistory.Reflag` re-applies the rollback rule to the whole history in time order.
    `Vehicle.ResetOdometer` then sets the car to the highest remaining reading. This is the one place the odometer
    may go down, because the higher value was the mistake.
- **Admin area** (Admin role only):
  - `GET api/admin/users` lists accounts with roles, car counts and lock-out state. It is read-only.
  - Add, edit and delete for **makes/models** (`api/admin/makes`) and **suggested service intervals**
    (`api/admin/service-intervals`), each write audited.
  - Two new pages: *Users* and *Reference data*.
  - Admins still cannot read or change an owner's cars or records. No endpoint does that.
- **Settings page** (it was a placeholder since Phase 1):
  - Profile editing (`PUT api/auth/me`), the API version and AI status, and sign-out.
  - On the phone, the **API server address** is kept in MAUI Preferences, so a real phone on the same Wi-Fi can use
    the API on the laptop. The API's new `lan` launch profile listens on all interfaces.
  - "Clear saved screens" empties the offline cache but keeps pending writes.
- **Demo account.** `DemoDataSeeder` runs on start-up when `Seed:DemoData=true`. It creates `demo@piston.local` with:
  - a Civic bought, serviced and sold at a profit;
  - a Corolla rental with two customers, a closed booking (deposit, rent, extra charge, refund), an upcoming
    booking and a request;
  - a Cultus in preparation.

  Dates are relative to today, so the dashboard always looks current. It runs only once, and it queues IndexRecord
  jobs so the AI can search the demo records.
- **Bug found while testing in the browser.** The Groq model sometimes writes citations as `[​S1]` with an invisible
  zero-width space, so the source chips disappeared. Zero-width characters are now stripped before citations are
  parsed. A regression test covers it.
- **Docs:**
  - `docs/API.md` is generated from Swagger by `scripts/generate-api-docs.ps1` (97 endpoints).
  - `docs/test-results.md`: 261 tests, all passing.
  - `docs/USER_TESTING.md`: tasks, feedback form, fix log.
  - `docs/VIVA.md`: pitch, demo script, feature map, Q&A, backup plan.
  - A `README.md` with how to run everything.
- **Builds:**
  - Android APK: `dotnet publish src/Piston.Mobile -f net10.0-android -c Release -o publish/android`.
  - Windows app: the unpackaged `publish/windows/Piston.Mobile.exe`.

## Files worth knowing

| File | Role |
|---|---|
| `Domain/Records/OdometerReading.cs` | `Correct()`, and `OdometerHistory.Reflag()` (re-flag in time order, return the highest) |
| `Domain/Vehicles/Vehicle.cs` | `ResetOdometer()` next to `ApplyOdometer()` (which still never lowers it) |
| `Application/Records/VehicleRecordWriter.cs` | `Reflag()` and `MoveLinkedReadingAsync()` shared by the handlers |
| `Application/Records/RecordHandlers.cs` | `UpdateOdometerReadingHandler`, `DeleteOdometerReadingHandler` |
| `Application/Admin/AdminHandlers.cs` | Ports `IUserDirectory`, `IReferenceDataEditor`; users, makes and interval handlers |
| `Infrastructure/Identity/UserDirectory.cs` | The admin's user list from Identity's tables |
| `Api/Controllers/AdminController.cs` | `api/admin/*` (class-level `[Authorize(Roles = Admin)]`) |
| `Client/ServerAddress.cs`, `Mobile/Data/PreferencesServerAddress.cs` | Which API the app talks to; fixed on the web, editable on the phone |
| `SharedUI/Pages/Settings.razor`, `Pages/Admin/Users.razor`, `Pages/Admin/ReferenceData.razor` | The new screens |
| `Infrastructure/Persistence/DemoDataSeeder.cs` | The demo account |
| `Application/Ai/AiPrompts.cs` | `ZeroWidth()` regex used before reading citations |

## How a request flows: correcting a typo

1. The owner clicks the pencil on a manual reading and saves 60,900. `RecordsApiClient.UpdateOdometerAsync` sends
   `PUT /api/records/odometer/{id}`.
2. `RecordsController.UpdateOdometer` passes the request to `UpdateOdometerReadingHandler`.
3. The handler validates the input and loads the reading.
4. `VehicleRecordWriter.LoadEditableAsync` loads its car by Id **and** owner (another owner gets 404) and refuses a
   sold car (409).
5. A non-manual reading gets 409 `linked_reading`.
6. The handler loads the car's whole history (tracked), calls `reading.Correct(...)`, then `writer.Reflag(vehicle,
   history)`.
7. `writer.SaveAsync` writes the change and the audit row in one save, clears the cost cache and sends
   `DashboardChanged`. The API returns 200 with the reading.

## Decisions to be able to defend

- **Only manual readings are editable directly.** A fuel fill's reading must match the fill. Letting both change
  separately would let them disagree, so the record owns its reading.
- **Re-flag the whole history, not just neighbours.** A car has at most a few hundred readings, so recomputing them
  all is cheap and obviously correct. Patching only neighbours is easy to get wrong.
- **A separate `IReferenceDataEditor` port** instead of adding writes to `IReferenceDataRepository`: forms only need
  reads, and the fakes for existing tests didn't have to change (interface segregation).
- **Demo data through domain constructors and methods**, not raw SQL, so it obeys the same rules (sale after
  purchase, booking states, rollback flags). An integration test checks the demo history has no false flags.
- **The phone's API address is read once at start-up.** The typed HttpClients are built with it, and changing it live
  would need every client rebuilt. Restarting the app is simple and easy to explain.

## Not done / limits

- The five real testers are filled in by hand (`docs/USER_TESTING.md`).
- Opening a QR code on a phone needs the PWA served from the laptop (README, "Serve the PWA from the API") and the
  `lan` profile. There is no public URL because hosting was dropped.
- Offline mode on a real phone (airplane mode) was not clicked through in this phase. Sync idempotency is covered by
  the integration test.
- The admin pages are covered by integration tests (403 for owners, admin round-trip), not by a recorded click-through.

## Likely viva questions

1. **Why can't I edit the reading that a fuel fill created?** Because it belongs to the fill. Edit the fill, and its
   reading moves with it, so they can never disagree.
2. **After deleting a reading, why can the odometer go down?** `ApplyOdometer` never lowers it, because a lower new
   reading is suspicious. A deleted or corrected reading is different: the owner says the higher value was wrong, so
   `ResetOdometer` takes the highest value left.
3. **Can the admin see my car?** No. `api/admin/users` shows only how many cars a user has. No admin endpoint loads
   owner records, and every owner query still filters by `OwnerId`.
4. **How is the demo account kept from being created twice?** It checks whether the email exists first. An
   integration test runs it twice and expects `true` then `false`.
5. **How does a phone talk to the API without hosting?** The API runs with the `lan` profile on the laptop. The phone
   gets the laptop's Wi-Fi address in Settings, and the Android manifest allows plain HTTP.
6. **What bug did testing find?** Invisible zero-width spaces inside `[S1]` broke the citation regex, so source
   chips disappeared. Fixed by stripping them first. There's a test with the exact string.
