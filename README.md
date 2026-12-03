# Credit Hours System — admin portal

The web portal for registrar and admin staff, built with Angular 21 and Angular Material. It talks to the Credit
Hours System API and works in English and Arabic (right-to-left).

This branch (`frontend`) holds only the portal. The API (.NET) is on the `main` branch of the same repository.

## What's in it

- **Sign-in** for the Admin and Registrar roles. Tokens are refreshed automatically when the 15-minute access token
  expires; students and instructors are turned away.
- **Layout**: a grouped sidebar, a semester selector in the top bar (defaults to the current semester), an
  English/Arabic switch, and **Ctrl+K** search across pages, students and courses.
- **Dashboard**: what needs attention in the chosen semester — grades to publish (with a Publish button), grades
  waiting for the department head, registrations waiting for an advisor, full sections — plus seats filled and
  students on probation or final warning.
- **Catalog**: faculties, departments (with the head of department), programs with their study plan (courses by
  level, mandatory or elective), and courses with prerequisites and corequisites.
- **Scheduling**: semesters with their registration window and deadlines; rooms; sections of the chosen semester
  with seats, weekly meetings (room and instructor clashes are refused by the API) and the class list; a weekly
  timetable for the whole semester, one room or one instructor.
- **People**: students (search by program, standing, status; full record) and instructors.
- **Grades**: sections of the semester by grade status, the grade sheet, publishing approved grades, returning
  grades to the instructor with a comment, and correcting a published grade with a reason.
- **Users and roles** (Admin only): create accounts and give them a role; Student and Instructor accounts are
  linked to their record.
- **Audit log**: every change to the academic data, filtered by record type and ID, with old and new values.

Every list opens a side panel to create or edit. Pages link to each other, e.g. `/sections?edit=12`,
`/timetable?room=3`, `/programs?department=1`, `/audit?entity=Section&key=12`.

## Run it

Requirements: Node.js 22.12 or newer, and the API from the `main` branch running on `https://localhost:44319`
(its `http` launch profile). Keep the two branches in separate folders, for example:

```powershell
git clone -b main https://github.com/elazazy424/Credit-Hour-System.git CHS-api
git clone -b frontend https://github.com/elazazy424/Credit-Hour-System.git CHS-admin
```

Then, in the `CHS-admin` folder:

```powershell
npm install
npm start
```

Open http://localhost:4200 and sign in with a staff account, e.g. `registrar` / `Test@12345` from
`samples/sample-data.sql` on the `main` branch.

In development, `proxy.conf.json` forwards `/api`, `/odata` and `/health` to the API, so no CORS setup is needed.

> npm 10.9 (bundled with Node 22.14) crashes on this project's dependency tree ("Cannot read properties of null
> (reading 'edgesOut')"). If you see that, install with npm 11: `npx npm@11 install`.

## Tests and build

```powershell
npm test -- --watch=false   # unit tests (Vitest)
npm run build               # production build in dist/admin-web
```

## Deploying

The build is a static site. Either serve it from the same host as the API (then no CORS is needed), or add the
portal's address to the API's `Cors:AllowedOrigins`. Have the web server send `index.html` for unknown paths so
deep links such as `/students?edit=3` work.

Tokens are kept in the browser's local storage so a refresh keeps you signed in. That means any script running on
the page could read them, so keep the portal free of third-party scripts and serve it with a strict
Content-Security-Policy.

## Code map

| Folder | Contents |
|---|---|
| `src/app/core` | API client and models, sign-in and token refresh, semester selection, notifications |
| `src/app/i18n` | English and Arabic texts (`en.ts`, `ar.ts`), the `t` pipe, right-to-left switching |
| `src/app/layout` | Sidebar shell, navigation list, Ctrl+K palette |
| `src/app/features` | One folder per page: login, dashboard, catalog, scheduling, people, grades, users, audit |
| `src/app/shared` | Paged list loader, confirmation dialog, request and time helpers |

To add a text, add the key to `en.ts` and `ar.ts` (the build fails if Arabic is missing a key) and use
`{{ 'section.key' | t }}`.
