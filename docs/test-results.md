# Test results

Full run of `dotnet test Piston.sln` on the Windows development PC, 4 December 2026 (.NET SDK 10.0.401).
The integration tests ran against the real Supabase database: they create accounts ending in `@test.piston` and
delete them afterwards. The local MiniLM embedding model was installed, so the two `[ModelFact]` tests ran too.

| Project | What it checks | Passed | Failed | Skipped | Time |
|---|---|---:|---:|---:|---:|
| `Piston.Domain.Tests` | Formulas (km/L, cost/km, profit, rental income), odometer rollback flags and re-flagging, booking state machine and overlap, passport expiry/revoke, reference data rules | 77 | 0 | 0 | < 1 s |
| `Piston.Application.Tests` | Every handler with fake repositories: ownership (another owner gets "not found"), validation, cache invalidation, odometer corrections, admin reference data, AI drafts not saved before confirmation, citation parsing | 117 | 0 | 0 | < 1 s |
| `Piston.ArchitectureTests` | The dependency rule, checked on compiled assemblies and on the `.csproj` references (Domain → nothing, clients never see Domain/Application/Infrastructure) | 16 | 0 | 0 | 1 s |
| `Piston.Api.IntegrationTests` | Real HTTP → real API → real Postgres: auth and token rotation, owner isolation (404), validation errors, records and costs, rentals overlap, passport revoke, sync idempotency, SignalR, AI endpoints, admin 403, profile edit, odometer correction, demo account | 51 | 0 | 0 | 4 min 18 s |
| **Total** | | **261** | **0** | **0** | |

Re-run it with:

```
dotnet test Piston.sln
```

Without database secrets the integration tests that need Postgres are skipped (not failed), and without the model
file the two embedding tests are skipped; everything else still runs.
