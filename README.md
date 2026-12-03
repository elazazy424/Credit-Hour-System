# Credit Hours System — student portal

The web portal for students, built with Angular 21 and Angular Material. It talks to the Credit Hours System API
and works in English and Arabic (right-to-left). It is designed for phones first: a bottom navigation bar on small
screens, a sidebar from tablet width up.

This branch (`student`) holds only the student portal. The API (.NET) is on `main`, the staff admin portal on
`frontend`, and the portal for instructors and teaching assistants on `instructor`.

## What's in it

- **Sign-in** for student accounts. Tokens are refreshed automatically when the 15-minute access token expires;
  staff and instructor accounts are sent to their own portals.
- **Home**: GPA, credit hours and academic standing; active holds; registration status and hours for the chosen
  semester; today's classes; unread notifications.
- **Registration**: registered hours against the limit, add/drop and withdraw deadlines, my courses (with the
  advisor's approval status and comment) and Drop; available sections with seats and meeting times, Enroll — or
  the API's reasons why not — Enroll as a retake for a passed course, and the waitlist (join, position, leave);
  the enrollment certificate as PDF.
- **Timetable**: the week as an agenda, one block per teaching day, today highlighted.
- **Transcript**: every semester with grades, semester and cumulative GPA and standing; download as PDF.
- **Degree audit**: credit hours and elective hours against the study plan, GPA against the graduation minimum,
  what is still needed, and each mandatory and elective course with its status.
- **Notifications**, with mark as read.

The semester picker in the top bar drives Home, Registration and Timetable, and defaults to the current semester.

## Run it

Requirements: Node.js 22.12 or newer, and the API from the `main` branch running on `https://localhost:44319`
(its `http` launch profile). Keep the branches in separate folders, for example:

```powershell
git clone -b main https://github.com/elazazy424/Credit-Hour-System.git CHS-api
git clone -b student https://github.com/elazazy424/Credit-Hour-System.git CHS-student
```

Then, in the `CHS-student` folder:

```powershell
npm install
npm start
```

Open http://localhost:4201 and sign in with a student account from `samples/sample-data.sql` on the `main`
branch, e.g. `20240001` / `Test@12345` (registration for Spring 2027 is open in that data).

In development, `proxy.conf.json` forwards `/api`, `/odata` and `/health` to the API, so no CORS setup is needed.

> npm 10.9 (bundled with Node 22.14) crashes on this project's dependency tree ("Cannot read properties of null
> (reading 'edgesOut')"). If you see that, install with npm 11: `npx npm@11 install`.

## Tests and build

```powershell
npm test -- --watch=false   # unit tests (Vitest)
npm run build               # production build in dist/student-web
```

## Deploying

The build is a static site. Either serve it from the same host as the API (then no CORS is needed), or add the
portal's address to the API's `Cors:AllowedOrigins`. Have the web server send `index.html` for unknown paths so
deep links such as `/registration` work.

Tokens are kept in the browser's local storage so a refresh keeps you signed in. That means any script running on
the page could read them, so keep the portal free of third-party scripts and serve it with a strict
Content-Security-Policy.

## Code map

| Folder | Contents |
|---|---|
| `src/app/core` | API client and models, sign-in and token refresh, semester selection, the student's profile and unread notifications |
| `src/app/i18n` | English and Arabic texts (`en.ts`, `ar.ts`), the `t` pipe, right-to-left switching |
| `src/app/layout` | The shell: top bar, bottom navigation on phones, sidebar on wider screens |
| `src/app/features` | One folder per page: login, home, registration, timetable, transcript, audit, notifications |
| `src/app/shared` | Confirmation dialog, request, time, label and download helpers |

To add a text, add the key to `en.ts` and `ar.ts` (the build fails if Arabic is missing a key) and use
`{{ 'section.key' | t }}`.
