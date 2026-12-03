# Credit Hours System — teaching staff portal

The web portal for instructors (doctors) and teaching assistants, built with Angular 21 and Angular Material. It
talks to the Credit Hours System API and works in English and Arabic (right-to-left). It is designed for phones
first — attendance is often taken in the classroom — with a bottom navigation bar on small screens and a sidebar
from tablet width up.

This branch (`instructor`) holds only this portal. The API (.NET) is on `main`, the staff admin portal on
`frontend`, and the student portal on `student`.

## What's in it

- **Sign-in** for instructor accounts. Tokens are refreshed automatically when the 15-minute access token
  expires; students and office staff are sent to their own portals.
- **Home**: today's classes, and counts of what is waiting — sections with marks to enter, registrations to
  approve and, for department heads, grade sheets to review.
- **My sections** for the chosen semester, each with:
  - **Students**: the class list.
  - **Attendance**: one week at a time (opens on the current teaching week); tick who was absent and save. Shows
    each student's absence rate and who is barred from the final exam.
  - **Marks**: midterm (10), coursework (20), pre-final (10) and final (60) for every student, checked as you type,
    with a running total. Save as a draft, then **Submit to head**.
- **Timetable**: the instructor's own meetings as a weekly agenda.
- **Advising**: registrations of advisees waiting for approval, grouped by student with their GPA and standing;
  approve, or reject with a reason the student sees. The list of advisees.
- **Grade approvals** (department heads only): the grade sheets of the department's sections; review a submitted
  sheet (totals, average, failing students) and approve it for the registrar, or return it with a comment.
- **Notifications**, with mark as read.

### Teaching assistants

Teaching assistants (instructor rank `TeachingAssistant`) take attendance and enter and save marks, but can't
submit a grade sheet: the Submit button is hidden for them and the API refuses it (403). A lecturer of the section
submits. The rank is read from the instructor's record, so changing it in the admin portal takes effect at the
next sign-in.

## Run it

Requirements: Node.js 22.12 or newer, and the API from the `main` branch running on `https://localhost:44319`
(its `http` launch profile). Keep the branches in separate folders, for example:

```powershell
git clone -b main https://github.com/elazazy424/Credit-Hour-System.git CHS-api
git clone -b instructor https://github.com/elazazy424/Credit-Hour-System.git CHS-instructor
```

Then, in the `CHS-instructor` folder:

```powershell
npm install
npm start
```

Open http://localhost:4202 and sign in with an instructor account from `samples/sample-data.sql` on the `main`
branch, password `Test@12345`:

- `dr.mona` — teaches CSE201 (marks in draft) and advises most sample students;
- `dr.ahmed` — head of CSE, so also sees Grade approvals;
- `dr.laila` — head of Mathematics, with the submitted MTH201 sheet waiting.

The sample data has no teaching assistant. To see the TA view, set an instructor's rank to Teaching assistant in
the admin portal (Instructors page), then sign in as them.

In development, `proxy.conf.json` forwards `/api`, `/odata` and `/health` to the API, so no CORS setup is needed.

> npm 10.9 (bundled with Node 22.14) crashes on this project's dependency tree ("Cannot read properties of null
> (reading 'edgesOut')"). If you see that, install with npm 11: `npx npm@11 install`.

## Tests and build

```powershell
npm test -- --watch=false   # unit tests (Vitest)
npm run build               # production build in dist/instructor-web
```

## Deploying

The build is a static site. Either serve it from the same host as the API (then no CORS is needed), or add the
portal's address to the API's `Cors:AllowedOrigins`. Have the web server send `index.html` for unknown paths so
deep links such as `/sections/12` work.

Tokens are kept in the browser's local storage so a refresh keeps you signed in. That means any script running on
the page could read them, so keep the portal free of third-party scripts and serve it with a strict
Content-Security-Policy.

## Code map

| Folder | Contents |
|---|---|
| `src/app/core` | API client and models, sign-in and token refresh, semester selection, the instructor's profile (rank, departments headed) and unread notifications |
| `src/app/i18n` | English and Arabic texts (`en.ts`, `ar.ts`), the `t` pipe, right-to-left switching |
| `src/app/layout` | The shell: top bar, bottom navigation on phones, sidebar on wider screens |
| `src/app/features` | One folder per page: login, home, sections (with attendance and marks panels), timetable, advising, approvals, notifications |
| `src/app/shared` | Confirmation and comment dialogs, request, time and label helpers |

To add a text, add the key to `en.ts` and `ar.ts` (the build fails if Arabic is missing a key) and use
`{{ 'section.key' | t }}`.
