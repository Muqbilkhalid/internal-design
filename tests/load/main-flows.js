// B5 M3 t3: k6 load test of the main flows. STAGING ONLY (http://localhost:5300).
// Prepare: node tests/load/seed.mjs   (writes the accounts file outside the repo)
// Run:     k6 run -e DATA=%TEMP%\qa-p8m3-load.json [-e PROFILE=smoke|load|spike] tests/load/main-flows.js
//   PROFILE=smoke  1 VU, 20 s (check the script)       PROFILE=load (default) ramp to 50 VUs 1 min, 3 min steady, 30 s down
//   PROFILE=spike  ramp 10 s to 100 VUs, 40 s hold, 10 s down
// Tokens/passwords come from the seed file (DATA), never from this repo. Sign-in is rate limited by design: 429 is counted apart.
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter } from 'k6/metrics';

const data = JSON.parse(open(__ENV.DATA));
// -e API=http://localhost:5310 targets a temporary API on the STAGING database (p8 M6: production rate limits).
const API = __ENV.API || data.api;
if (!['http://localhost:5300', 'http://localhost:5310'].includes(API)) throw new Error('staging only');
const PROFILE = __ENV.PROFILE || 'load';
const signin429 = new Counter('signin_rate_limited');

const stages = {
  smoke: [{ duration: '20s', target: 1 }],
  load: [{ duration: '1m', target: 50 }, { duration: '3m', target: 50 }, { duration: '30s', target: 0 }],
  spike: [{ duration: '10s', target: 100 }, { duration: '40s', target: 100 }, { duration: '10s', target: 0 }],
}[PROFILE];

export const options = {
  stages,
  // 429 from sign-in is expected (rate limit) and is not an error
  thresholds: {
    'http_req_failed{expected_response:true}': ['rate<0.01'],
    'http_req_failed{type:list}': ['rate<0.01'],
    'http_req_failed{type:detail}': ['rate<0.01'],
    'http_req_duration{type:list}': ['p(95)<2000'],
    'http_req_duration{type:detail}': ['p(95)<2000'],
    'http_req_duration{type:dashboard}': ['p(95)<2000'],
    'http_req_duration{type:chat_send}': ['p(95)<3000'],
    'http_req_duration{type:chat_list}': ['p(95)<2000'],
    'http_req_duration{type:signin}': ['p(95)<2000'],
    'checks': ['rate>0.99'],
  },
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'max', 'count'],
};

const auth = (t) => ({ headers: { Authorization: `Bearer ${t}`, 'Content-Type': 'application/json' } });
const tag = (type, name) => ({ tags: { type, name } });

export default function () {
  // 60% clients browsing, 25% chat, 10% freelancer, 5% admin; plus a few sign-ins
  const r = Math.random();
  const c = data.clients[__VU % data.clients.length];
  const pid = c.projects[Math.floor(Math.random() * c.projects.length)];
  if (r < 0.6) {
    let res = http.get(`${API}/api/v1/projects?pageSize=20`, { ...auth(c.token), ...tag('list', 'GET /projects') });
    check(res, { 'list 200': (x) => x.status === 200 });
    res = http.get(`${API}/api/v1/projects/${pid}`, { ...auth(c.token), ...tag('detail', 'GET /projects/{id}') });
    check(res, { 'detail 200': (x) => x.status === 200 });
    res = http.get(`${API}/api/v1/dashboard/client`, { ...auth(c.token), ...tag('dashboard', 'GET /dashboard/client') });
    check(res, { 'dashboard 200': (x) => x.status === 200 });
  } else if (r < 0.85) {
    const sender = Math.random() < 0.5 ? c.token : data.freelancer.token;
    let res = http.post(`${API}/api/v1/projects/${pid}/messages`, JSON.stringify({ body: `qa-p8m3 load ${__VU}-${__ITER}`, fileIds: [] }), { ...auth(sender), ...tag('chat_send', 'POST /projects/{id}/messages') });
    check(res, { 'chat send 2xx': (x) => x.status >= 200 && x.status < 300 });
    res = http.get(`${API}/api/v1/projects/${pid}/messages`, { ...auth(c.token), ...tag('chat_list', 'GET /projects/{id}/messages') });
    check(res, { 'chat list 200': (x) => x.status === 200 });
  } else if (r < 0.95) {
    const res = http.get(`${API}/api/v1/dashboard/freelancer`, { ...auth(data.freelancer.token), ...tag('dashboard', 'GET /dashboard/freelancer') });
    check(res, { 'freelancer dashboard 200': (x) => x.status === 200 });
  } else if (r < 0.98) {
    const res = http.get(`${API}/api/v1/admin/dashboard`, { ...auth(data.admin.token), ...tag('dashboard', 'GET /admin/dashboard') });
    check(res, { 'admin dashboard 200': (x) => x.status === 200 });
  } else {
    const res = http.post(`${API}/api/v1/auth/login/email`, JSON.stringify({ email: c.email, password: c.password, clientType: c.clientType }),
      { headers: { 'Content-Type': 'application/json' }, tags: { type: 'signin', name: 'POST /auth/login/email' }, responseCallback: http.expectedStatuses(200, 429) });
    if (res.status === 429) signin429.add(1);
    check(res, { 'signin 200/429': (x) => x.status === 200 || x.status === 429 });
  }
  sleep(1 + Math.random() * 2); // think time
}
