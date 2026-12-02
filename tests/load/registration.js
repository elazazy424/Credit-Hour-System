// Registration-day load test (k6: https://k6.io).
//
// Simulates many students signing in, browsing available sections and enrolling at the same time.
// Run against a TEST environment with demo data (never production):
//
//   k6 run -e BASE_URL=http://localhost:8080 -e PASSWORD=<demo password> \
//          -e STUDENTS=20260001,20260002,20260003 tests/load/registration.js
//
// Targets (thresholds below): p95 < 800 ms for browsing, p95 < 1500 ms for enrolling, < 1 % server errors.
// 409 (section full / already enrolled) and 400 (rule not met) are expected answers, not failures.
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate, Trend } from 'k6/metrics';

const BASE = __ENV.BASE_URL || 'http://localhost:8080';
const PASSWORD = __ENV.PASSWORD;
const STUDENTS = (__ENV.STUDENTS || '20260001,20260002,20260003').split(',');

const serverErrors = new Rate('server_errors');
const enrollTime = new Trend('enroll_duration', true);

export const options = {
  scenarios: {
    registration_opens: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: [
        { duration: '30s', target: 50 },   // doors open
        { duration: '2m', target: 300 },   // peak
        { duration: '30s', target: 0 },
      ],
    },
  },
  thresholds: {
    'http_req_duration{name:available}': ['p(95)<800'],
    enroll_duration: ['p(95)<1500'],
    server_errors: ['rate<0.01'],
  },
};

const json = { headers: { 'Content-Type': 'application/json' } };

export function setup() {
  if (!PASSWORD) throw new Error('Set -e PASSWORD=<demo password>');
  const semester = http.get(`${BASE}/health/ready`);
  check(semester, { 'API ready': (r) => r.status === 200 });
}

export default function () {
  const userName = STUDENTS[(__VU - 1) % STUDENTS.length];
  const login = http.post(`${BASE}/api/v1/auth/login`, JSON.stringify({ userName, password: PASSWORD }), json);
  serverErrors.add(login.status >= 500);
  if (!check(login, { 'signed in': (r) => r.status === 200 })) {
    sleep(1);
    return;
  }

  const { accessToken, user } = login.json();
  const auth = { headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${accessToken}` } };

  const current = http.get(`${BASE}/api/v1/semesters/current`, auth);
  serverErrors.add(current.status >= 500);
  if (current.status !== 200) return;
  const semesterId = current.json('id');

  const available = http.get(`${BASE}/api/v1/students/${user.studentId}/available-sections/${semesterId}`,
    { ...auth, tags: { name: 'available' } });
  serverErrors.add(available.status >= 500);
  check(available, { 'sections listed': (r) => r.status === 200 });
  sleep(Math.random() * 2);

  const sections = available.status === 200 ? available.json() : [];
  const choice = sections.find((s) => s.canEnroll) || sections[0];
  if (!choice) return;

  const enroll = http.post(`${BASE}/api/v1/students/${user.studentId}/enrollments`,
    JSON.stringify({ sectionId: choice.section.id }), { ...auth, tags: { name: 'enroll' } });
  enrollTime.add(enroll.timings.duration);
  serverErrors.add(enroll.status >= 500);
  check(enroll, { 'enroll answered': (r) => [201, 400, 403, 409, 429].includes(r.status) });

  sleep(1 + Math.random() * 3);
}
