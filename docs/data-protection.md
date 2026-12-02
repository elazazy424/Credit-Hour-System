# Data protection

How the Credit Hours System handles personal and academic data. Use it as input for the university's
privacy notice and for a data-protection impact assessment (DPIA); it is not legal advice.

## What personal data is stored

| Data | Where | Who can see it |
|---|---|---|
| Name, student number, university email | `Students`, `Instructors` | Staff; the student themself; the student's advisor; instructors see their own sections' rosters |
| National ID, date of birth, phone | `Students` | Only staff and the student themself (`GET /students/{id}`). Never in lists, rosters or logs |
| Grades, GPA, standing, attendance | `Enrollments`, `StudentSemesterRecords`, `AttendanceRecords` | Staff, the student, the advisor; instructors for their own sections |
| Holds (financial, disciplinary, ...) | `Holds` | Staff and the student |
| Login: user name, email, password **hash**, lockout | `AspNetUsers` (ASP.NET Identity) | Admins |
| Refresh tokens | `RefreshTokens` | Only a SHA-256 **hash** is stored |
| Notifications | `Notifications` | The user they belong to |
| Audit trail (old and new values of changed records) | `AuditLog` | Registrar and admins |
| API request log (path, status, timing, user id, IP, redacted bodies) | `Logs` | Admins and the Power BI report (API key) |

No passwords are stored in domain tables, and none are ever logged.

## Protections in the code

- **Access control**: every endpoint needs a signed-in user unless marked otherwise. Records are checked per resource:
  a student only reaches their own record, an advisor their advisees, an instructor the sections they teach,
  a department head the grade approvals of their department. See `Authorization/Policies.cs`.
- **Least data in responses**: lists (`StudentDto`) leave out national ID, birth date and phone.
- **Log redaction**: request/response bodies are logged only when JSON and under 64 KB; any field whose name contains
  `password`, `token`, `secret`, `apikey`, `authorization`, `nationalId`, `dateOfBirth` or `phone` is replaced with `***`
  (`Infrastructure/RequestLogging.cs`).
- **Short-lived tokens**: access tokens last 15 minutes. Refresh tokens are single-use; reusing one revokes all of the
  user's sessions. Password reset and role changes also end all sessions.
- **Brute force**: 5 failed logins lock the account for 15 minutes; login/refresh/reset are rate-limited per IP.
- **Secrets** (connection strings, JWT keys, SMTP and API keys) are not in `appsettings.json`. Use user secrets in
  development and environment variables or Azure Key Vault (`KeyVault:Uri`) elsewhere.
- **Transport**: HTTPS with HSTS outside development; security headers on every response; `Cache-Control: no-store`
  for signed-in responses.
- **Integrity**: every change to academic data is written to the audit log with the user, time and, for grade
  corrections after publishing, a mandatory reason.

## What the university must do in operations

1. **Encrypt at rest**: enable Transparent Data Encryption on SQL Server / Azure SQL (on by default in Azure SQL)
   and encrypt backups.
2. **Restrict database access**: the API's database login needs only read/write on its own database; DBAs use
   separate named accounts.
3. **Retention** (set the periods with the registrar and the data-protection officer):
   - `Logs` (request log): suggested 90 days, e.g. a nightly job
     `DELETE FROM Logs WHERE TimeStamp < DATEADD(day, -90, SYSUTCDATETIME())`.
   - `Notifications`: suggested 1 year.
   - `RefreshTokens`: expired tokens older than 7 days are removed automatically at each sign-in of that user;
     a periodic cleanup of all expired tokens is also recommended.
   - `OutboxMessages`: delivered messages can be removed after 30 days.
   - Academic records (enrollments, grades, transcripts) are normally kept permanently by law; do not purge.
4. **Subject access requests**: a student's data can be exported with `GET /students/{id}`, `/transcript`,
   `/enrollments`, `/holds` and the audit trail filtered by `entity=Student&key={id}`.
5. **Corrections**: personal details are corrected with `PUT /students/{id}` (audited); grades only through the
   grade-correction endpoint with a reason.
6. **Erasure**: students with academic history cannot be deleted (the API refuses); legal retention normally
   applies. Applicants with no enrollments can be deleted.
7. **Third parties**: webhooks (LMS, finance) and the optional chatbot send data outside the system. List them in
   the privacy notice; give each webhook a separate secret; do not send personal data to the chatbot provider
   (the chatbot only receives the text the user types).
8. **Breach response**: rotate JWT keys (see `docs/operations.md`), revoke refresh tokens
   (`UPDATE RefreshTokens SET RevokedAt = SYSUTCDATETIME() WHERE RevokedAt IS NULL`), rotate the API keys, and use
   the audit log and request log to find what was accessed.
