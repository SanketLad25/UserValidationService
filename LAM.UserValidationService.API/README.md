# LAM User Validation Service

## Database setup

1. Configure `ConnectionStrings:UserValidation` and `ConnectionStrings:Hangfire`.
2. Run `LAM.UserValidationService.Infrastructure/Sql/Create_UserValidationJobs.sql`.
3. Confirm the following stored procedures exist:
   - `usp_LA_GetValidUserList_New`
   - `usp_LA_AuthGAL_DetailsFromDB`
   - `usp_LA_Insert_UV_RM_Details`
4. Configure a JWT authority and audience in `appsettings.json`.

This workspace's verified local SQL Server instance is:

```text
Server: localhost\SQL2025VECTOR
Authentication: Windows Authentication
Database: LAMUserValidation
```

Run `LAM.UserValidationService.Infrastructure/Sql/CreateDatabaseAndTracking.sql`
to create the application database and tracking tables.

## Development dummy data

Run `LAM.UserValidationService.Infrastructure/Sql/CreateDummyUserValidationObjects.sql`
to create:

- `LAMDummyEmployees`
- `LAMDummyAdDomainConfiguration`
- `LAMUserValidationEmployeeDetails`
- `usp_LA_GetValidUserList_New`
- `usp_LA_AuthGAL_DetailsFromDB`
- `usp_LA_Insert_UV_RM_Details`

Development mode accepts a dummy bearer token:

```text
Authorization: Bearer dummy
```

Start the dummy validation job:

```powershell
$body = @{ uvSub = 123 } | ConvertTo-Json
Invoke-RestMethod -Method Post `
  -Uri "http://localhost:5080/api/UserValidation/Start" `
  -Headers @{ Authorization = "Bearer dummy" } `
  -ContentType "application/json" `
  -Body $body
```

## Start the API

```powershell
dotnet run --project LAM.UserValidationService.API/LAM.UserValidationService.API.csproj
```

In Development, open Swagger UI at:

```text
http://localhost:5138/swagger
```

In Swagger UI, click **Authorize** and enter `dummy` for local Development
authentication. The API accepts it as `Authorization: Bearer dummy`. Swagger UI
is enabled only in the Development environment.

Start a job:

```text
POST /api/UserValidation/Start
Authorization: Bearer <token>
Content-Type: application/json

{"uvSub":123}
```

Get progress:

```text
GET /api/UserValidation/Status/{jobId}
Authorization: Bearer <token>
```

SignalR:

```text
/hubs/user-validation
```

Call `SubscribeToJob(jobId)` after connecting and listen for
`UserValidationProgress`.
