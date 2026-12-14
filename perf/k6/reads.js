import http from 'k6/http';
import { check, sleep } from 'k6';
import exec from 'k6/execution';
import { addDays, API_URL, authParams, CANDIDATE_IDS, IDS, SEEDED_USERS } from './lib/config.js';
import { loginSeededUsers } from './lib/auth.js';

/**
 * NFR-1.1: the twelve most-used reads, p95 <= 300 ms at 50 concurrent users, five minutes.
 *
 * Each VU keeps its own session, so the roles lookup, the tenant binding and RLS all run on
 * every request. The threshold is per endpoint as well as for the scenario: an average hides
 * the one screen that is slow. `VUS` overrides the 50 for exploratory runs beyond the target.
 */
export const options = {
  insecureSkipTLSVerify: true,
  scenarios: {
    reads: {
      executor: 'constant-vus',
      vus: Number(__ENV.VUS || 50),
      duration: __ENV.DURATION || '5m',
      gracefulStop: '30s',
    },
  },
  thresholds: {
    'http_req_failed{scenario:reads}': ['rate<0.01'],
    'http_req_duration{scenario:reads}': ['p(95)<300'],
    'http_req_duration{endpoint:auth.me}': ['p(95)<300'],
    'http_req_duration{endpoint:requests.list}': ['p(95)<300'],
    'http_req_duration{endpoint:vacancies.list}': ['p(95)<300'],
    'http_req_duration{endpoint:vacancies.detail}': ['p(95)<300'],
    'http_req_duration{endpoint:candidates.search}': ['p(95)<300'],
    'http_req_duration{endpoint:candidate.record}': ['p(95)<300'],
    'http_req_duration{endpoint:interviews.agenda}': ['p(95)<300'],
    'http_req_duration{endpoint:notifications.inbox}': ['p(95)<300'],
    'http_req_duration{endpoint:notifications.unread}': ['p(95)<300'],
    'http_req_duration{endpoint:candidate.documents}': ['p(95)<300'],
    'http_req_duration{endpoint:request.detail}': ['p(95)<300'],
    'http_req_duration{endpoint:placements.list}': ['p(95)<300'],
  },
};

const today = new Date().toISOString().slice(0, 10);
const agendaEnd = addDays(30);

const endpoints = [
  ['auth.me', '/api/v1/auth/me'],
  ['requests.list', '/api/v1/requests'],
  ['vacancies.list', '/api/v1/vacancies'],
  ['vacancies.detail', `/api/v1/vacancies/${IDS.vacancies.all[0]}`],
  ['candidates.search', '/api/v1/candidates?name=Candidato%20123'],
  ['candidate.record', '/api/v1/candidates/__CANDIDATE__/record'],
  ['interviews.agenda', `/api/v1/interviews?from=${today}T00:00:00Z&to=${agendaEnd}T23:59:59Z`],
  ['notifications.inbox', '/api/v1/in-app-notifications'],
  ['notifications.unread', '/api/v1/in-app-notifications/unread-count'],
  ['candidate.documents', '/api/v1/candidates/__CANDIDATE__/documents'],
  ['request.detail', `/api/v1/requests/${IDS.request.id}`],
  ['placements.list', '/api/v1/placements'],
];

export function setup() {
  return { tokens: loginSeededUsers(SEEDED_USERS) };
}

export default function (data) {
  const token = data.tokens[(__VU - 1) % data.tokens.length];
  const index = exec.scenario.iterationInTest;
  const [name, template] = endpoints[index % endpoints.length];
  const candidate = CANDIDATE_IDS[index % CANDIDATE_IDS.length];
  const path = template.replace('__CANDIDATE__', candidate);

  const response = http.get(`${API_URL}${path}`, authParams(token, name));

  check(response, { [`${name} 200`]: (result) => result.status === 200 });
  sleep(0.2);
}
