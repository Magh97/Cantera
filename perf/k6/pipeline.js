import http from 'k6/http';
import { check, sleep } from 'k6';
import { API_URL, authParams, IDS, SEEDED_USERS } from './lib/config.js';
import { loginSeededUsers } from './lib/auth.js';

/**
 * NFR-1.3: the pipeline of one vacancy with 300 applications in 800 ms. The seed puts 1,000
 * on it, so passing here is stricter than the target, not looser.
 *
 * The read carries every card of every active stage in one response. The client renders it
 * whole, which is why the target is server time rather than a lazy page.
 */
export const options = {
  insecureSkipTLSVerify: true,
  scenarios: {
    pipeline: {
      executor: 'constant-vus',
      vus: 10,
      duration: __ENV.DURATION || '2m',
      gracefulStop: '30s',
    },
  },
  thresholds: {
    'http_req_failed{scenario:pipeline}': ['rate<0.01'],
    'http_req_duration{scenario:pipeline}': ['p(95)<800'],
    'http_req_duration{endpoint:vacancy.pipeline}': ['p(95)<800'],
  },
};

const path = `/api/v1/vacancies/${IDS.vacancies.pipeline}/pipeline`;

export function setup() {
  return { tokens: loginSeededUsers(SEEDED_USERS.slice(0, 10)) };
}

export default function (data) {
  const token = data.tokens[(__VU - 1) % data.tokens.length];
  const response = http.get(`${API_URL}${path}`, authParams(token, 'vacancy.pipeline'));

  check(response, {
    'pipeline 200': (result) => result.status === 200,
    'pipeline carries cards': (result) => {
      if (result.status !== 200) {
        return false;
      }

      const body = result.json();
      return body && body.activeCount > 0 && Array.isArray(body.stages);
    },
  });

  sleep(0.5);
}
