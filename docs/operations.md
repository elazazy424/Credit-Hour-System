# Operations

## Configuration

All settings are in `Credit Hours System.Api/appsettings.json` with safe defaults. Supply secrets as environment
variables (`Section__Key`), user secrets in development, or Azure Key Vault (set `KeyVault:Uri`; secret names use
`--` for `:`, e.g. `Jwt--SigningKeys--0--Key`).

| Setting | Required in production | Notes |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | yes | One database for Identity and domain data |
| `Jwt:SigningKeys:0:Id` / `:Key` | yes | Base64, 32+ bytes. The API refuses to start without one outside Development |
| `SeedAdmin:UserName` / `Email` / `Password` | first start | Creates the first admin; remove the password afterwards |
| `Smtp:*` | yes | Without it, emails stay in the outbox and are retried |
| `Academic:*` | review | University name, time zone (e.g. `Africa/Cairo`), advisor approval, attendance bar, GPA thresholds |
| `Cors:AllowedOrigins` | if a browser front end calls the API | |
| `Sso:Authority` / `Sso:Audience` | for SSO | e.g. `https://login.microsoftonline.com/<tenant>/v2.0` and the API's app id |
| `Outbox:Webhooks` | for integrations | `[{ "Url": "...", "Secret": "...", "Events": ["grades.published"] }]` |
| `Integrations:FinanceApiKey` | for the finance system | Sent as `X-Api-Key` to `POST /api/v1/integrations/finance/holds` |
| `Logs:ApiKey` | for Power BI | Sent as `X-Api-Key` to `/odata/Logs` |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | optional | Sends traces and metrics to an OpenTelemetry collector |
| `ForwardedHeaders:Enabled`, `Https:Redirect` | behind a proxy | The Docker image sets them for TLS termination at the proxy |

## Deploying

1. Build the image: `docker build -t credit-hours-api .` (CI builds and scans it).
2. Apply migrations **before** starting the new version, from a build machine:
   `dotnet ef database update --project CHS.DAL --startup-project "Credit Hours System.Api"`,
   or generate a reviewed script: `dotnet ef migrations script --idempotent -o migrate.sql`.
   (`Database:MigrateOnStartup=true` is convenient for development and single-instance setups only.)
3. Probes: liveness `GET /health/live`, readiness `GET /health/ready` (checks the database).
4. Run two or more instances behind the load balancer for registration day. Every instance runs the outbox
   dispatcher; a message can then be delivered twice in rare races, so webhook receivers must ignore repeats of the
   same `X-CHS-Delivery` id.

## Rotating the JWT signing key

1. Add the new key **first** and keep the old one second:
   `Jwt:SigningKeys:0` = new key, `Jwt:SigningKeys:1` = old key. Deploy.
2. New tokens are signed with the new key; tokens signed with the old key keep working.
3. After the access-token lifetime (15 minutes by default) remove the old key and deploy again.
In an emergency (key leaked), replace the key outright and revoke all refresh tokens; everyone signs in again.

## Registration day checklist

- Run `tests/load/registration.js` (k6) against a staging copy with realistic data; check the thresholds pass.
- Scale out the API and the database tier beforehand.
- Check `RateLimits:EnrollBurst` (per-student burst of enroll calls) and `RateLimits:AuthPerMinute`
  (per IP; raise it if many students share a campus NAT address).
- Watch `/health/ready`, error rate and latency in your OpenTelemetry backend.

## Backup and restore

Academic records are the system of record; treat the database as critical.

**Azure SQL**: point-in-time restore is built in (7–35 days). Also set long-term retention
(e.g. weekly backups kept 10 years) and geo-redundant backup storage.

**SQL Server (self-hosted)**, recommended schedule:

| Backup | Frequency | Keep |
|---|---|---|
| Full | Weekly (Sunday night) | 3 months + one per semester permanently |
| Differential | Nightly | 2 weeks |
| Transaction log | Every 15 minutes | 2 weeks |

```sql
ALTER DATABASE CreditHoursSystem SET RECOVERY FULL;
BACKUP DATABASE CreditHoursSystem TO DISK = N'/backup/chs_full.bak' WITH COMPRESSION, CHECKSUM, ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = BackupCert);
BACKUP DATABASE CreditHoursSystem TO DISK = N'/backup/chs_diff.bak' WITH DIFFERENTIAL, COMPRESSION, CHECKSUM;
BACKUP LOG CreditHoursSystem TO DISK = N'/backup/chs_log.trn' WITH COMPRESSION, CHECKSUM;
```

Copy backups off the server (another region or offline storage) and back up the encryption certificate separately.

**Restore** (to a point in time):

```sql
RESTORE DATABASE CreditHoursSystem FROM DISK = N'/backup/chs_full.bak' WITH NORECOVERY, REPLACE;
RESTORE DATABASE CreditHoursSystem FROM DISK = N'/backup/chs_diff.bak' WITH NORECOVERY;
RESTORE LOG CreditHoursSystem FROM DISK = N'/backup/chs_log.trn' WITH STOPAT = '2026-12-01T10:30:00', RECOVERY;
```

**Test restores** every semester: restore to a separate server, start the API against it, check
`/health/ready`, sign in, and open a few transcripts. Recovery objectives to agree with the university:
RPO 15 minutes (log backups), RTO 4 hours.

Before publishing grades for a whole term, take an extra full backup.
