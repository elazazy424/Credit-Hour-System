# Credit Hours System

A REST API for a university credit-hour system: academic structure and catalog, semesters and timetables,
student registration with all the academic rules, the grade approval workflow, academic standing, transcripts
and degree audits. Built with ASP.NET Core 10, EF Core 10 and SQL Server.

## Features

**Academic structure**
- Faculties → departments (with a head) → programs with study plans (mandatory/elective courses, recommended level)
- Courses with any number of prerequisites and corequisites (loops are rejected)
- Semesters with an academic calendar: registration window, add/drop and withdraw deadlines
- Rooms with capacity; sections with weekly meetings — room, instructor and section clashes are rejected,
  and the room must fit the section

**Registration**
- One call checks everything and says why: student status, holds, registration window, duplicates, retakes,
  prerequisites/corequisites, credit-hour limit by GPA (21/18/15/12; first semester 18, graduating semester 21;
  summer 9/6), retake rules, timetable and final-exam clashes (exams last 2 hours), seats, suspended semesters,
  hours passed a course needs (e.g. 66 for summer training), "Math 2" first for science-track students,
  cancelled sections
- Minimum load of 9 hours in a regular semester (only the hours left when graduating); the board can make an exception
- Not registering in the first two weeks of a regular semester gives an academic warning and no study that semester,
  unless the board accepts an excuse
- Sections with a minimum number of students (the registrar cancels small ones and their students are told),
  face-to-face or hybrid teaching (60–70% face to face), and online or on-campus finals
- Seats are taken with one atomic update, so a section is never oversold under load
- Optional advisor approval; waitlists with automatic promotion when a seat frees up
- Drop before the add/drop deadline, withdraw with **W** before the withdraw deadline (not below 9 hours);
  later withdrawals by the registrar give W with an accepted excuse, otherwise F
- Holds (financial, disciplinary, ...) that block registration; the finance system can set them through an API

**Grades and records**
- Workflow: instructor draft → submit → department head approves (or returns) → registrar publishes → locked.
  Teaching assistants take attendance and enter marks; a lecturer of the section submits
- Corrections after publishing need a reason and are recorded in the audit log
- Marks out of 100: final 60, midterm 20, and 20 of continuous assessment (or 10 plus a 10-mark practical exam
  in practical courses); letters A+ (97%) … D (60%), F below 60%
- Weekly attendance over 15 weeks; under 75% bars the student from the final (F, or I if the board accepts an excuse)
- A final missed with an excuse brought within 2 days: I with 60% of the coursework marks (at most 2 a semester),
  otherwise W; the make-up final counts with the original coursework and must be sat by the end of the next
  academic year, or the I becomes W (checked daily)
- Pass/fail courses (P/NP), e.g. summer training: outside the GPA and the hours passed, but required to graduate
- Retakes: a failed course is capped at B+, then C+, then D+; improvement retakes are limited (9 hours, levels,
  GPA rules); the best attempt counts once
- Levels by hours passed (32/66/102); academic warnings for regular semesters below 2.00 (not the first or summer);
  dismissal after 6 warnings, or 4 in a row at level 1 (6 above); the board's final chance at 80% of the hours
- Board decisions recorded by the registrar: prerequisite waivers, suspensions (at most 4 semesters),
  semester withdrawals, minimum-load exceptions, excuses for not registering, courses transferred after academic
  clearing (not after 75% of the hours), at most 2 program changes
- Study period: at least 7 regular semesters to graduate; dismissal after 20 (suspensions not counted)
- Overall rating from the GPA (Excellent 3.5+, Very good 3+, Good 2.5+, Pass 2+, Weak 1+, Very weak) each semester
  and at graduation; honours (Very good in every level, within 4 years, never failed or barred) and the
  graduates' ranking by GPA
- Auditing students take courses without a degree (no warnings)
- Transcript and enrollment certificate as PDF; degree audit against the study plan

**Platform**
- `/api/v1/...` with URL versioning, paging, ProblemDetails errors, Swagger with XML docs
- JWT access tokens (15 min) + rotating refresh tokens with reuse detection; signing-key rotation;
  optional university SSO (Entra ID / OIDC) token exchange
- Role and resource policies: a student sees only their record, an advisor their advisees, an instructor
  their sections, a department head their department's grade approvals
- Audit trail of every change; API request log (secrets and personal IDs redacted) for the Power BI report
  via `/odata/Logs`
- In-app notifications and emails; webhooks to LMS/finance systems through a transactional outbox (HMAC-signed)
- Bulk import of students and courses from CSV/Excel (validated, all-or-nothing, dry run)
- Health checks, OpenTelemetry traces/metrics, rate limits, security headers, Azure Key Vault support
- Docker and docker-compose; GitHub Actions CI (tests, SQL Server tests in Docker, vulnerable packages,
  image scan), CodeQL and Dependabot; k6 registration-day load test

## Projects

| Project | Contents |
|---|---|
| `CHS.DAL` | Entities, `AppDbContext` (Identity + domain in one database), audit interceptor, migrations |
| `CHS.BLL` | Business services, academic policies (grading, hour limits, standing, attendance), DTOs |
| `Credit Hours System.Api` | Controllers (`Controllers/V1`), authorization, middleware, background workers, startup |
| `CHS.Tests` | Policy, service, API (in-memory) and SQL Server (Testcontainers) tests |

The web portals are Angular apps on their own branches of this repository:

| Branch | Portal |
|---|---|
| `admin-dashboard-frontend` | Admin portal for registrar and admin staff |
| `student-frontend` | Student portal: registration, timetable, transcript, degree audit |
| `instructor-frontend` | Instructors and teaching assistants: attendance, marks, advising, department-head grade approvals |

## Run locally

### With Docker

```powershell
Copy-Item .env.example .env   # then fill in the values
docker compose up --build
```

Open http://localhost:8080/swagger. Demo data is loaded; demo logins (`registrar`, `head`, `lecturer`,
`20260001`…`20260003`) use `DEMO_PASSWORD`, and `admin` uses `ADMIN_PASSWORD`.

### With the .NET SDK

Requirements: .NET 10 SDK and SQL Server (LocalDB, Express or Docker).

```powershell
cd "Credit Hours System.Api"
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.;Database=CreditHoursSystem;Trusted_Connection=True;TrustServerCertificate=True"
dotnet user-secrets set "SeedAdmin:UserName" "admin"
dotnet user-secrets set "SeedAdmin:Password" "<a strong password>"
dotnet user-secrets set "Seed:DemoPassword" "<password for the demo accounts>"
dotnet run
```

In Development the database is migrated and demo data is added on startup, and a temporary JWT key is used
if none is configured. Then:

1. `POST /api/v1/auth/login` with the admin account, and paste the `accessToken` into Swagger's **Authorize**.
2. `POST /api/v1/auth/refresh` with the `refreshToken` when the access token expires.

### Sample data

The `samples` folder has SQL Server scripts for a development database (every login uses the password `Test@12345`):

- `sample-data.sql`: a small university with data in every table. See its header for how to load it.
- `bylaw-scenarios.sql`: run after `sample-data.sql`. It adds a student (or section) for each bylaw rule, such as
  minimum load, incompletes, pass/fail courses, study period, not registering, honours and the ranking, transfers,
  small sections and exam clashes. Its header lists what to try for each rule and the result to expect.
  The script is generated by `CHS.Tests/BylawScenarioScriptTests.cs`, which also checks every scenario.
  After changing a scenario there, run that test with `CHS_UPDATE_SAMPLES=1` to rewrite the script.
- `cys-program.sql`: run after `sample-data.sql` (with or without `bylaw-scenarios.sql`). It adds the CYS bylaw's
  Cyber Security program: 135 hours in six requirement groups, its courses and prerequisites, the suggested study
  plan and the summer training, plus two students for the program's rules (transfers from the semester system,
  levels set once a year, honours, the two-part graduation project). It is generated by `CHS.Tests/CysProgramTests.cs`
  from `CHS.BLL/Programs/CysProgram.cs`, the same definition the API's demo data (`Seed:DemoData`) uses.
- `clear-data.sql`: deletes all data so you can load the scripts again.

### Tests

```powershell
dotnet test CHS.Tests
```

The SQL Server test runs when Docker is available (always in CI) and is skipped otherwise.

## Main endpoints

| Area | Endpoints |
|---|---|
| Auth | `POST auth/login`, `auth/refresh`, `auth/logout`, `auth/forgot-password`, `auth/reset-password`, `auth/sso/exchange`, `GET auth/me` |
| Users (admin) | `GET/POST users`, `POST users/roles`, `GET roles` |
| Catalog | `faculties`, `departments`, `programs` (+ `/study-plan`), `courses` (+ `/requisites`, `/import`) |
| Scheduling | `semesters` (+ `/current`), `rooms`, `sections` (+ `/meetings`, `/roster`, `/waitlist`) |
| Registration | `students/{id}/available-sections/{semesterId}`, `students/{id}/registration/{semesterId}`, `POST/DELETE students/{id}/enrollments`, `students/{id}/waitlist`, `enrollments/pending-approval`, `enrollments/{id}/decision` |
| Grades | `sections/{id}/grades` (GET/PUT), `/grades/submit`, `/approve`, `/return`, `/publish`, `sections/{id}/attendance`, `enrollments/{id}/grade-correction` |
| Records | `students/{id}/transcript`, `/transcript.pdf`, `/enrollment-certificate/{semesterId}`, `/degree-audit`, `/holds`, `students/import` |
| Board decisions | `enrollments/{id}/late-withdrawal`, `/absence-excuse`, `/missed-final`, `/makeup-final`, `incompletes/expire`, `students/{id}/semester-withdrawal`, `/prerequisite-waivers`, `/suspensions`, `/final-chance`, `/transfer-credits`, `/minimum-load-exceptions`, `/non-registration-warnings` |
| Registrar | `semesters/{id}/non-registration-warnings`, `semesters/{id}/under-minimum-load`, `sections/{id}/cancel`, `programs/{id}/ranking` |
| Other | `instructors` (+ `/timetable`, `/advisees`), `notifications`, `audit`, `chatbot`, `integrations/finance/holds`, `/odata/Logs`, `/health/live`, `/health/ready` |

All routes are under `/api/v1/` except OData and health.

## Documentation

- [docs/operations.md](docs/operations.md) — configuration, deployment, key rotation, registration day, backup and restore
- [docs/data-protection.md](docs/data-protection.md) — personal data, protections, retention, subject requests
- `tests/load/registration.js` — k6 load test for registration day

## Power BI

`IntegrationWithPowerBI/LogsIntegration.pbix` reads `/odata/Logs` with the `X-Api-Key` header set to `Logs:ApiKey`.
