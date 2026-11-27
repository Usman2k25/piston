# Phase 4 — Reselling, rentals, passport

## What was built

- **Reselling**: a sale form (price, date, buyer) that marks the car Sold, a profit card per car and a
  portfolio card over all cars (cars in stock / rented / sold, total invested, stock value at cost, rental
  income, sales, realised profit). Purchase details were already part of the car form (Phase 3).
- **Customers**: list, search, add, edit, delete (refused while they have bookings), and a customer page with
  their bookings, total paid and balance due. CNIC and phone are private: they appear on agreements only.
- **Rental settings** per car: daily rate, deposit, minimum days, terms, "available for rent".
- **Bookings**: the state machine `Requested → Confirmed → CheckedOut → Returned → Closed` (or `Cancelled`),
  overlap prevention, check-out and return (odometer, fuel %, notes; return adds extra charges), automatic
  odometer readings (`RentalOut`, `RentalReturn`), photos and PDFs attached to the booking, a payments ledger
  (deposit, rent, extra, refund; cash / bank transfer / other), balance due and deposit held.
- **Rental agreement PDF** (QuestPDF): parties, car, dates, money, hand-over, payments, terms, signature lines.
  "Agreement" on a booking generates it and stores it with the booking's documents.
- **Rental calendar**: a month grid (one row per car, one cell per day) coloured by booking status, plus
  "out on rent", "waiting for confirmation", income this month and "still to collect".
- **Vehicle Passport**: the owner ticks sections (profile, odometer, fuel economy, services, expenses, cost
  totals, chosen documents) and an optional last day. Piston creates a random 256-bit token, stores only its
  SHA-256 hash, and shows the link + QR code once. Buyers open `/p/{token}` without an account and can
  download a PDF with the QR code. Revoke works at once; expired, revoked and unknown links all give 404.
- **Audit events**: booking steps, payments, customers, settings, sale, passport created / viewed / revoked.
- **Tests**: 53 domain, 51 application, 16 architecture, 30 API (all against real Postgres where needed).

No database migration was needed: every table was created in Phase 2.

## Files worth knowing

| File | Why it matters |
|---|---|
| `Domain/Rentals/RentalBooking.cs` | The state machine and the half-open overlap rule (from Phase 2) |
| `Domain/Rentals/RentalLedger.cs` | Money of one booking: income, deposit held, balance due. Refunds come out of the deposit first |
| `Domain/Costs/Portfolio.cs` | `VehiclePosition` (invested, profit) and `Portfolio.Summarise` (realised profit, stock at cost) |
| `Application/Rentals/BookingHandlers.cs` | Create (defaults, min days, overlap), confirm (overlap again), check-out, return, close, cancel, payments, lists, availability |
| `Application/Rentals/AgreementHandlers.cs` | Builds the agreement model, asks `IPdfGenerator`; saves it as a booking document |
| `Application/Rentals/CustomerHandlers.cs` | Customers and rental settings |
| `Application/Reselling/ResellingHandlers.cs` | Sale (refused while a booking holds the car), profit per car, portfolio |
| `Application/Passports/PassportModels.cs` | `PassportToken` (random token, SHA-256 hash), the buyer's view DTOs |
| `Application/Passports/PassportHandlers.cs` | Create, revoke, list, and `PublicPassportBuilder` (only the chosen sections) |
| `Application/Common/Rendering.cs` | Ports `IPdfGenerator`, `IQrCodeGenerator`, `IAppLinks` |
| `Infrastructure/Rendering/QuestPdfGenerator.cs` | Both PDFs (layout only; numbers arrive calculated) |
| `Infrastructure/Rendering/QrCodeGenerator.cs` | `QrCoderGenerator` (PNG) and `AppLinks` (`App:PublicWebUrl`) |
| `Api/Controllers/BookingsController.cs` | Customers + bookings + rental settings + availability |
| `Api/Controllers/PassportsController.cs` | Owner shares and the anonymous `api/public/passports/{token}` |
| `Api/Controllers/ResellingController.cs` | Sale, profit, portfolio |
| `SharedUI/Pages/Rentals.razor`, `Pages/Bookings/BookingDetail.razor` | Calendar + list; one booking's whole life |
| `SharedUI/Components/Rentals/*` | Calendar, booking form/table, rentals and passport tabs, profit and portfolio cards |
| `SharedUI/Pages/PublicPassport.razor`, `Layout/PublicLayout.razor` | What a buyer sees (no sign-in, no menu) |
| `tests/.../RentalsAndPassportTests.cs` | Overlap 409, full rental + profit by hand, isolation, revoke 404 |

## How a request flows

**Check out a booking:**
```
BookingDetail "Record check-out" → BookingsApiClient.CheckOutAsync → POST /api/bookings/{id}/checkout
  → BookingsController.CheckOut → CheckOutBookingHandler
      CheckOutBookingValidator (km ≥ 0, fuel 0–100 %)
      BookingLoader: booking whose car belongs to the caller (else 404)
      car not sold, not already out on another booking (else 409)
      booking.CheckOut(...)                      (Domain: must be Confirmed, else 409)
      VehicleRecordWriter.RecordOdometerAsync    (reading "RentalOut", flag if lower, odometer moves forward)
      vehicle.MarkRentedOut
      VehicleRecordWriter.SaveAsync              (audit + ONE SaveChanges + cost cache cleared)
  ← 200 BookingResponse (with ledger numbers) → page shows "Checked out", car shows "Rented"
```

**Create a booking that clashes:**
```
POST /api/bookings → CreateBookingHandler
  car and customer are mine → rate/deposit from settings → minimum days
  IRentalRepository.ListBlockingBookingsAsync(car, start, end)   (Confirmed/CheckedOut touching the dates)
  RentalBooking.ClashesWithAny → true → Error.Conflict("booking_overlap") → 409 ProblemDetails
```

**A buyer opens a passport:**
```
/p/{token} (PublicPassport.razor, [AllowAnonymous]) → PublicPassportApiClient (no bearer token)
  → GET /api/public/passports/{token} → GetPublicPassportHandler → PublicPassportBuilder
      SHA-256(token) → PassportShares.TokenHash lookup → IsActive(now)? (not revoked, not expired) else 404
      load only the ticked sections; documents get 1-hour signed URLs
      audit "Viewed"
  ← 200 PublicPassportResponse (sections not shared are null)
```

## Decisions to be able to defend

- **Only the token's hash is stored.** A leaked database cannot be turned into working links, which is why
  the link is shown once. Losing it means creating a new link (and revoking the old one). The token is 32
  random bytes, so guessing is hopeless; there is no sequential id in the URL.
- **Expired, revoked and unknown tokens all return the same 404.** Nobody can tell whether a link ever existed.
- **The overlap rule is checked twice**: when a booking is created (against confirmed / active bookings) and
  again when it is confirmed, because two overlapping *requests* may both exist; only one can be confirmed.
- **Dates are half-open** `[start, return)`: a car returned on the 4th can go out again on the 4th.
- **Refunds come out of the deposit first.** Returning a deposit is not lost income. Only a refund larger
  than the deposits reduces rental income. (Phase 2's formula subtracted every refund; Phase 4 fixed that and
  the test now shows a full deposit refund leaves income unchanged.)
- **Closing a booking means "settled"**: refused (409 `balance_due`) while the customer still owes money.
- **A car with confirmed or active bookings cannot be sold**, and a sold car's payments cannot change, so a
  realised profit stays what it was on the day of the sale.
- **The passport never shows** purchase price, rentals, customers or the owner's identity, whatever is ticked.
  Records are labelled "Owner entered" or "Document supported", with a notice that Piston has not verified them.
- **PDF and QR are ports** (`IPdfGenerator`, `IQrCodeGenerator`): Application decides what goes in, Infrastructure
  draws it. Tests use fakes; swapping QuestPDF would touch one class.
- **The agreement is stored as a document** instead of only streamed: it then opens on any device (web or
  phone) through the same signed-URL flow as receipts, and it stays as evidence with the booking.
- **Bookings → Customers is `RESTRICT`** (a renter with history cannot be deleted). Postgres checks it before
  the account → cars → bookings cascade finishes, so deleting a whole test account first removes its
  bookings (`DatabaseApiFactory`). A `NO ACTION` constraint was tried and does not help with two cascade paths.

## Likely viva questions

1. **How do you stop double bookings?**
   `RentalBooking.ClashesWithAny` (Domain) compares half-open ranges against bookings that hold the car
   (Confirmed or CheckedOut). The handler asks the repository only for those bookings in the date range. Tests:
   `Overlapping_a_confirmed_booking_is_a_conflict_but_back_to_back_is_fine` (application) and
   `Booking_overlap_is_rejected_and_back_to_back_is_allowed` (API, real Postgres).

2. **What happens to the car during a rental?**
   Check-out writes a `RentalOut` odometer reading and sets the car to Rented; return writes `RentalReturn`
   and sets it to AvailableForRent. The readings go through the same `VehicleRecordWriter` as fuel and
   services, so rollback flags, the odometer and the cost cache behave the same way.

3. **Show how profit is calculated.**
   `VehiclePosition.Profit` = sale price + rental income − (purchase price + running costs). Running costs come
   from the cached cost summary; rental income from each booking's `RentalLedger`. Example from the API test:
   3,200,000 + 29,000 − 3,000,000 − 50,000 = 179,000.

4. **Why is the passport token hashed, and what does a revoke do?**
   Only SHA-256(token) is stored, like a password. Revoke sets `RevokedAt`; `IsActive` then returns false and the
   public endpoint answers 404 (test `A_passport_is_public_until_revoked_then_404`, also the PDF endpoint).

5. **What can a buyer see?**
   Only the sections the owner ticked, plus the car's name. Never the purchase price, rentals, customers or
   owner details; documents only if chosen, through 1-hour signed links. Every record carries an evidence label.

6. **Where are the SOLID principles in this phase?**
   S: `QuestPdfGenerator` only draws, `RentalLedger` only adds up money. O: a new passport section is a new
   enum value plus one block in `PublicPassportBuilder`. L: fakes replace the PDF, QR and repositories in tests.
   I: `IPdfGenerator`, `IQrCodeGenerator`, `IAppLinks` are separate small ports. D: handlers depend on
   those ports; `AddInfrastructure` wires QuestPDF and QRCoder.

7. **How is the rental income different from money received?**
   Deposits are held money, not income. Rent and extras are income; a refund first returns deposit, and only
   the part beyond the deposits counts as refunded rent. Balance due = total charged − income.

8. **Why can't you delete a customer?**
   Their bookings are rental history (and evidence). The handler returns 409 and the database constraint
   (`RESTRICT`) enforces the same rule if anything else tried.

## Not done / carried forward

- `BookingChanged` SignalR event: Phase 5 (as planned).
- QR on a real phone: needs the deployed URL (Phase 7); locally the link points to `localhost:5090`.
- Agreement PDFs and passport PDFs were checked on Web (Chrome); the MAUI apps were built, not clicked through.
- A booking's dates cannot be edited after creation (cancel and create a new one).
- Owner-side "resale readiness" and the buyer AI assistant belong to Phase 6.
- QuestPDF needs fonts in the Linux Docker image; check it in Phase 8 (the Community licence is set in code).
