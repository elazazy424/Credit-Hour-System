# Credit Hours System — admin portal

The web portal for registrar and admin staff, built with Angular 21 and Angular Material. It talks to the API in
`Credit Hours System.Api` and works in English and Arabic (right-to-left).

## What's in it

- **Sign-in** for the Admin and Registrar roles. Tokens are refreshed automatically when the 15-minute access token
  expires; students and instructors are turned away.
- **Layout**: a grouped sidebar, a semester selector in the top bar (defaults to the current semester), an
  English/Arabic switch, and **Ctrl+K** search across pages, students and courses.
- **Dashboard**: what needs attention in the chosen semester — grades to publish (with a Publish button), grades
  waiting for the department head, registrations waiting for an advisor, full sections — plus seats filled and
  students on probation or final warning.
- **Courses**: search and filters, create/edit/delete in a side panel, prerequisites and corequisites.
- **Students**: search and filters (program, standing, status), create/edit/delete with the full record.
- The other sidebar pages show a "coming next" placeholder.

## Run it

Requirements: Node.js 22.12 or newer and the API running on `https://localhost:44319` (its `http` launch profile).

```powershell
cd admin-web
npm install
npm start
```

Open http://localhost:4200 and sign in with a staff account, e.g. `registrar` / `Test@12345` from
`samples/sample-data.sql`.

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
| `src/app/features` | Pages: login, dashboard, courses, students |
| `src/app/shared` | Paged list loader, confirmation dialog, placeholder page |

To add a text, add the key to `en.ts` and `ar.ts` (the build fails if Arabic is missing a key) and use
`{{ 'section.key' | t }}`.
