# Piston API

Generated from the Swagger document by `scripts/generate-api-docs.ps1`; do not edit by hand.
Open `/swagger` on a running API to try every endpoint. All owner endpoints need a bearer token
(`POST /api/auth/login`); another owner's data always answers 404. Errors are RFC 7807 ProblemDetails.

## Admin

| Method | Path | What it does | Responses |
|---|---|---|---|
| POST | `/api/admin/makes` |  | 201, 400, 409 |
| DELETE | `/api/admin/makes/{id}` | Cars keep their make and model as text, so deleting a make changes no car. | 204, 404 |
| PUT | `/api/admin/makes/{id}` |  | 204, 404, 409 |
| GET | `/api/admin/service-intervals` |  | 200 |
| POST | `/api/admin/service-intervals` |  | 201, 400 |
| DELETE | `/api/admin/service-intervals/{id}` |  | 204, 404 |
| PUT | `/api/admin/service-intervals/{id}` |  | 200, 404 |
| GET | `/api/admin/users` |  | 200, 403 |

## AdminKnowledge

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/admin/knowledge` |  | 200 |
| POST | `/api/admin/knowledge` | Upload a guide (.pdf, .md, .txt ≤ 5 MB). 202: chunking and embedding run as a background job. | 202, 400 |
| DELETE | `/api/admin/knowledge/{id}` |  | 204, 404 |

## Ai

| Method | Path | What it does | Responses |
|---|---|---|---|
| POST | `/api/ai/chat` | Ask about one car (or all). The answer cites the records and guides it used. | 200, 400, 404, 429 |
| GET | `/api/ai/conversations` |  | 200 |
| GET | `/api/ai/conversations/{id}` |  | 200, 404 |
| POST | `/api/ai/invoices` | Upload an invoice (PDF or photo ≤ 10 MB). 202 + the job; progress arrives over SignalR. | 202, 400, 404 |
| GET | `/api/ai/invoices/{jobId}` | The job and, once completed, the draft to review. | 200, 404 |
| POST | `/api/ai/invoices/{jobId}/confirm` | The owner confirms the (edited) draft: a service record (+ expenses) is created and the invoice attached. | 201, 400, 404, 409 |
| POST | `/api/ai/reindex` | Queues indexing of every record the owner has (e.g. history entered before the AI existed). | 202 |
| GET | `/api/ai/status` | Whether the model and the embedding model are available (the page shows it). | 200 |
| DELETE | `/api/maintenance-schedules/{id}` |  | 204, 404 |
| PUT | `/api/maintenance-schedules/{id}/confirm` | The owner accepts (and may edit) an interval; only then does it raise reminders. | 200, 404 |
| GET | `/api/vehicles/{vehicleId}/insights` | Facts found by the insight rules; explain=true adds the AI's explanation. | 200, 404 |
| GET | `/api/vehicles/{vehicleId}/maintenance-plan` | Due / overdue list from the owner-confirmed intervals (C#); explain=true adds the AI's summary. | 200, 404 |
| POST | `/api/vehicles/{vehicleId}/maintenance-schedules` | An interval typed in by the owner (confirmed at once). | 200, 400 |
| POST | `/api/vehicles/{vehicleId}/maintenance-schedules/suggest` | Adds the suggested intervals (unconfirmed) the car does not have yet. | 200 |
| GET | `/api/vehicles/{vehicleId}/resale-readiness` | What a buyer will look for (C# checks); draft=true adds an AI-written listing text. | 200, 404 |

## Auth

| Method | Path | What it does | Responses |
|---|---|---|---|
| POST | `/api/auth/login` | Sign in with email and password. | 200, 401 |
| POST | `/api/auth/logout` | Sign out: the refresh token is revoked (the short-lived access token simply expires). | 204 |
| GET | `/api/auth/me` | The signed-in user. | 200, 401 |
| PUT | `/api/auth/me` | Edit your own name, city and reseller flag. | 200, 400 |
| POST | `/api/auth/refresh` | Swap a refresh token for a new pair. The old refresh token stops working. | 200, 401 |
| POST | `/api/auth/register` | Create an Owner account. Returns tokens so the app is signed in straight away. | 200, 400, 409 |

## Bookings

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/bookings` | The owner's bookings, optionally for one car and/or touching [from, to). | 200 |
| POST | `/api/bookings` | A new Requested booking. 409 booking_overlap when the days are already held. | 201, 400, 409 |
| GET | `/api/bookings/{id}` |  | 200, 404 |
| POST | `/api/bookings/{id}/agreement` | Generates the agreement and saves it among the booking's documents (open it with the documents download link). | 201 |
| GET | `/api/bookings/{id}/agreement.pdf` | The rental agreement as a PDF download. | 200, 404 |
| POST | `/api/bookings/{id}/cancel` |  | 200, 409 |
| POST | `/api/bookings/{id}/checkout` | Hand the car over; adds an odometer reading (RentalOut) and marks the car Rented. | 200, 409 |
| POST | `/api/bookings/{id}/close` | 409 balance_due while the customer still owes money. | 200, 409 |
| POST | `/api/bookings/{id}/confirm` |  | 200, 409 |
| POST | `/api/bookings/{id}/payments` | Record money received (deposit, rent, extra) or paid back (refund). Returns the updated booking. | 200, 400 |
| POST | `/api/bookings/{id}/return` | Take the car back; adds an odometer reading (RentalReturn) and any extra charges. | 200, 409 |
| GET | `/api/vehicles/{vehicleId}/availability` | Periods in [from, to) held by confirmed or checked-out bookings. | 200 |
| GET | `/api/vehicles/{vehicleId}/rental-settings` | The car's rental settings, or 204 when none have been set. | 200, 204 |
| PUT | `/api/vehicles/{vehicleId}/rental-settings` |  | 200, 400 |

## Customers

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/customers` |  | 200 |
| POST | `/api/customers` |  | 201, 400 |
| DELETE | `/api/customers/{id}` | 409 when the customer has bookings (their rental history is kept). | 204, 409 |
| GET | `/api/customers/{id}` | The customer with their bookings, total paid and balance due. | 200, 404 |
| PUT | `/api/customers/{id}` |  | 200, 404 |

## Dashboard

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/dashboard/records` | Fuel, service and expense records of every car: filter (dates, car, kind, category, evidence, text), sort and page. | 200 |
| GET | `/api/dashboard/summary` | Cards (stock, spend, income, profit, maintenance) and the chart data. | 200 |

## Documents

| Method | Path | What it does | Responses |
|---|---|---|---|
| POST | `/api/documents` | Upload a PDF or photo (≤ 10 MB) for a car, optionally attached to one of its records. | 201, 400, 404 |
| DELETE | `/api/documents/{id}` |  | 204, 404 |
| GET | `/api/documents/{id}/download` | A signed link valid for 5 minutes. Only the owner can get one. | 200, 404 |

## Jobs

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/jobs` |  | 200 |
| GET | `/api/jobs/{jobId}` | One job. Someone else's job is 404. | 200, 404 |
| POST | `/api/jobs/demo` | Queues the invoice-reader stub (Phase 5 demo of the queue, retries and live status). 202 + the job. | 202 |

## Passports

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/passports` |  | 200 |
| DELETE | `/api/passports/{id}` | Revokes the link at once; the public page then returns 404. | 204, 404 |
| GET | `/api/vehicles/{vehicleId}/passports` |  | 200 |
| POST | `/api/vehicles/{vehicleId}/passports` |  | 201, 400 |

## PublicPassportAi

| Method | Path | What it does | Responses |
|---|---|---|---|
| POST | `/api/public/passports/{token}/ask` |  | 200, 404, 429 |

## PublicPassports

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/public/passports/{token}` |  | 200, 404 |
| GET | `/api/public/passports/{token}/pdf` | Printable PDF of the same passport, with its QR code. | 200, 404 |

## Records

| Method | Path | What it does | Responses |
|---|---|---|---|
| DELETE | `/api/records/{type}/{recordId}` | type = fuel, services or expenses. Attached documents stay on the car, unattached. | 204, 404 |
| PUT | `/api/records/expenses/{recordId}` |  | 200 |
| PUT | `/api/records/fuel/{recordId}` |  | 200 |
| DELETE | `/api/records/odometer/{readingId}` | Delete a manual reading. The rest are re-flagged and the car's odometer becomes the highest one left. | 204, 404, 409 |
| PUT | `/api/records/odometer/{readingId}` | Fix a manual reading (typo). Readings made by a fuel, service or rental record return 409: edit that record. | 200, 404, 409 |
| PUT | `/api/records/services/{recordId}` |  | 200 |
| GET | `/api/vehicles/{vehicleId}/expenses` |  | 200 |
| POST | `/api/vehicles/{vehicleId}/expenses` |  | 201, 400 |
| GET | `/api/vehicles/{vehicleId}/fuel` |  | 200 |
| POST | `/api/vehicles/{vehicleId}/fuel` |  | 201, 400 |
| GET | `/api/vehicles/{vehicleId}/odometer` |  | 200 |
| POST | `/api/vehicles/{vehicleId}/odometer` | A reading lower than the previous one is saved but flagged (IsFlagged = true). | 201 |
| GET | `/api/vehicles/{vehicleId}/services` |  | 200 |
| POST | `/api/vehicles/{vehicleId}/services` |  | 201, 400 |

## ReferenceData

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/reference/makes` |  | 200 |

## Reselling

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/portfolio` | Total invested, sold, realised profit, rental income and stock value at cost. | 200 |
| GET | `/api/vehicles/{vehicleId}/profit` |  | 200 |
| POST | `/api/vehicles/{vehicleId}/sale` | Marks the car Sold (its history becomes read-only). 409 while a booking holds the car. | 200, 409 |

## Sync

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/sync/pull` | Cars changed since since (all if omitted), all car ids, and the dashboard summary. | 200 |
| POST | `/api/sync/push` | Applies the operations in order. Each result says Applied, Duplicate (applied by an earlier push, same ResultId), Conflict (server data changed, e.g. the car was sold) or Rejected (invalid). 200 for any valid batch. | 200 |

## System

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/system/info` | Name, version and environment of the API. | 200 |

## Vehicles

| Method | Path | What it does | Responses |
|---|---|---|---|
| GET | `/api/vehicles` |  | 200 |
| POST | `/api/vehicles` |  | 201, 400 |
| DELETE | `/api/vehicles/{id}` | Deletes the car with all its records and files. | 204, 404 |
| GET | `/api/vehicles/{id}` | One car. Returns 404 both when it does not exist and when it belongs to someone else. | 200, 404 |
| PUT | `/api/vehicles/{id}` | Edit the profile. 409 when the car is sold (its history is read-only). | 200, 400, 404, 409 |
| GET | `/api/vehicles/{id}/cost-summary` | Total cost, cost/km, fuel economy and monthly spend (cached for 2 minutes, cleared by any record change). | 200 |
| GET | `/api/vehicles/{id}/documents` |  | 200 |
| PUT | `/api/vehicles/{id}/photo` | Upload the car's photo (JPEG, PNG, WebP or HEIC, up to 10 MB). The response carries a signed PhotoUrl. | 200, 400 |
| PUT | `/api/vehicles/{id}/status` | Owned, InPreparation, ForSale or AvailableForRent. Sold and Rented come from a sale and a booking. | 200, 409 |
| GET | `/api/vehicles/{id}/timeline` | Every record of the car, newest first, with evidence labels. | 200 |

_97 endpoints._

SignalR hub: `/hubs/notifications` (JWT in the `access_token` query string). Events: `JobQueued`,
`JobProcessing`, `JobCompleted`, `JobFailed`, `RecordSynced`, `BookingChanged`, `DashboardChanged`.
