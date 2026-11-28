# Piston — Entity Relationship Diagram

Every table has `Id uuid` (primary key), `CreatedAt` and `UpdatedAt`. Owner data carries
`OwnerId` either directly or through its `VehicleId`. Money is stored in PKR as `numeric(14,2)`; enums as text (e.g. `"ForSale"`).
The schema is created by the EF Core migration `InitialCreate` (Phase 2, `src/Piston.Infrastructure/Persistence/Migrations`).

```mermaid
erDiagram
    AspNetUsers ||--o{ Vehicles : owns
    AspNetUsers ||--o{ Customers : manages
    AspNetUsers ||--o{ Documents : uploads
    AspNetUsers ||--o{ ProcessingJobs : queues
    AspNetUsers ||--o{ AiConversations : starts
    AspNetUsers ||--o{ AuditEvents : performs
    AspNetUsers ||--o{ ProcessedOperations : syncs
    AspNetUsers ||--o{ RefreshTokens : "signed in with"
    VehicleMakes ||--o{ VehicleModels : has

    Vehicles ||--o| VehicleRentalSettings : "rental settings"
    Vehicles ||--o{ OdometerReadings : has
    Vehicles ||--o{ FuelEntries : has
    Vehicles ||--o{ ServiceRecords : has
    Vehicles ||--o{ Expenses : has
    Vehicles ||--o{ Documents : "evidence for"
    Vehicles ||--o{ MaintenanceSchedules : has
    Vehicles ||--o{ RentalBookings : "rented in"
    Vehicles ||--o{ PassportShares : "shared via"

    ServiceRecords ||--o{ ServiceItems : contains
    Customers ||--o{ RentalBookings : books
    RentalBookings ||--o{ RentalPayments : "paid by"

    KnowledgeDocuments ||--o{ KnowledgeChunks : "split into"
    AiConversations ||--o{ AiMessages : contains

    AspNetUsers {
        uuid Id PK
        string Email
        string DisplayName
        string City
        bool IsReseller
    }
    Vehicles {
        uuid Id PK
        uuid OwnerId FK
        string Make
        string Model
        int Year
        string Variant
        string RegistrationNo
        string FuelType
        string Transmission
        string Colour
        int CurrentOdometerKm
        string Status "Owned|InPreparation|ForSale|AvailableForRent|Rented|Sold"
        string PhotoKey
        decimal PurchasePrice
        date PurchaseDate
        string PurchasedFrom
        decimal SalePrice
        date SaleDate
        string SoldTo
    }
    VehicleRentalSettings {
        uuid Id PK
        uuid VehicleId FK "unique"
        decimal DailyRate
        decimal Deposit
        int MinDays
        string Terms
        bool IsActive
    }
    OdometerReadings {
        uuid Id PK
        uuid VehicleId FK
        int ReadingKm
        timestamptz RecordedAt
        string Source "Manual|Fuel|Service|RentalOut|RentalReturn"
        bool IsFlagged
    }
    FuelEntries {
        uuid Id PK
        uuid VehicleId FK
        date Date
        int OdometerKm
        decimal Litres
        decimal TotalPrice
        bool IsFullTank
        string Station
    }
    ServiceRecords {
        uuid Id PK
        uuid VehicleId FK
        date Date
        int OdometerKm
        string Type "Maintenance|Repair|Modification|Inspection"
        string Category
        string Title
        string Description
        string Workshop
        decimal LabourCost
    }
    ServiceItems {
        uuid Id PK
        uuid ServiceRecordId FK
        string PartName
        string Brand
        decimal Quantity
        decimal UnitCost
    }
    Expenses {
        uuid Id PK
        uuid VehicleId FK
        date Date
        string Category
        decimal Amount
        string Description
    }
    Documents {
        uuid Id PK
        uuid OwnerId FK
        uuid VehicleId FK
        string LinkedRecordType
        uuid LinkedRecordId
        string FileName
        string ContentType
        bigint SizeBytes
        string StorageKey
        string DocumentType
        timestamptz UploadedAt
    }
    MaintenanceSchedules {
        uuid Id PK
        uuid VehicleId FK
        string Category
        string Title
        int IntervalKm
        int IntervalMonths
        bool IsOwnerConfirmed
    }
    Customers {
        uuid Id PK
        uuid OwnerId FK
        string FullName
        string Phone
        string Cnic
        string LicenceNo
        string Notes
    }
    RentalBookings {
        uuid Id PK
        uuid VehicleId FK
        uuid CustomerId FK
        date StartDate
        date EndDate
        decimal DailyRate
        decimal Deposit
        string Status "Requested|Confirmed|CheckedOut|Returned|Closed|Cancelled"
        int OdometerOut
        int OdometerIn
        int FuelOut
        int FuelIn
        string ConditionOut
        string ConditionIn
        decimal ExtraCharges
        decimal TotalAmount
    }
    RentalPayments {
        uuid Id PK
        uuid BookingId FK
        date Date
        decimal Amount
        string Method "Cash|BankTransfer|Other"
        string Kind "Deposit|Rent|Extra|Refund"
        string Reference
    }
    PassportShares {
        uuid Id PK
        uuid VehicleId FK
        string TokenHash "SHA-256, unique"
        jsonb IncludedSections
        jsonb IncludedDocumentIds
        timestamptz ExpiresAt
        timestamptz RevokedAt
    }
    ProcessingJobs {
        uuid Id PK
        uuid OwnerId FK
        string Type "InvoiceExtraction|IndexRecord|IndexKnowledgeDoc"
        string Status "Queued|Processing|Completed|Failed"
        jsonb PayloadJson
        jsonb ResultJson
        string Error
        int Attempts
    }
    KnowledgeDocuments {
        uuid Id PK
        string Title
        string Scope "Global|Owner"
        uuid OwnerId FK "nullable"
        uuid VehicleId FK "nullable"
        string Make
        string Model
        string SourceType "Manual|Guide|Invoice|Record"
        uuid SourceId "record or invoice it was made from, nullable"
    }
    KnowledgeChunks {
        uuid Id PK
        uuid DocumentId FK
        uuid OwnerId "nullable"
        uuid VehicleId "nullable"
        int ChunkIndex
        string Content
        int PageNumber
        vector Embedding "vector(384), HNSW cosine"
    }
    AiConversations {
        uuid Id PK
        uuid OwnerId FK
        uuid VehicleId FK "nullable"
        string Title
    }
    AiMessages {
        uuid Id PK
        uuid ConversationId FK
        string Role
        string Content
        jsonb SourcesJson
    }
    ProcessedOperations {
        uuid Id PK
        uuid ClientOperationId "unique"
        uuid OwnerId FK
        uuid ResultId
    }
    AuditEvents {
        uuid Id PK
        uuid UserId FK
        uuid VehicleId
        string EntityType
        uuid EntityId
        string Action
    }
    RefreshTokens {
        uuid Id PK
        uuid UserId FK
        string TokenHash "SHA-256, unique"
        timestamptz ExpiresAt
        timestamptz RevokedAt
        string ReplacedByHash
    }
    VehicleMakes {
        uuid Id PK
        string Name "unique"
    }
    VehicleModels {
        uuid Id PK
        uuid MakeId FK
        string Name
    }
    ServiceIntervalTemplates {
        uuid Id PK
        string Category
        string Title
        int IntervalKm
        int IntervalMonths
    }
```

## Rules the schema supports

- **Ownership:** every owner query filters `OwnerId = current user`; another user's row returns
  404, never 403, so its existence is not leaked.
- **Odometer rollback:** a reading lower than the previous one is saved with `IsFlagged = true`.
- **Booking overlap:** a new `Confirmed`/`CheckedOut` booking is rejected if another such booking
  for the same vehicle has `start < newEnd && newStart < end`.
- **Passport tokens:** only the SHA-256 hash is stored; the raw token exists only in the link/QR.
- **Offline sync:** `ProcessedOperations.ClientOperationId` is unique, so a retried push is applied once.
- **Files** live in Supabase Storage; `Documents` stores only metadata and the `StorageKey`.
- **Refresh tokens:** only the SHA-256 hash is stored; each use revokes the token and links its
  replacement (`ReplacedByHash`). Reusing a revoked token revokes every token of that user.
- **Reference data** (`VehicleMakes`, `VehicleModels`, `ServiceIntervalTemplates`) is seeded at
  start-up and managed by the admin; intervals are copied to a car as "suggested — confirm".
- **Audit trail:** `AuditEvents` has no foreign keys on purpose, so it survives deletes.
