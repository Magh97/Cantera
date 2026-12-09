import http from 'k6/http';
import { check, sleep } from 'k6';
import { API_URL, authParams, IDS, reportRange } from './lib/config.js';
import { login } from './lib/auth.js';

/**
 * NFR-1.4: every report in <= 2 s for a 24-month dataset with 50,000 candidates.
 *
 * The seed spreads the candidates over the last twelve months because the handler refuses a
 * range longer than 366 days; the 50,000 cohort is therefore inside the measured range. Each
 * iteration reads all nine reports once, and the threshold is per report: a fast funnel does
 * not excuse a slow time-to-fill.
 */
export const options = {
  insecureSkipTLSVerify: true,
  scenarios: {
    reports: {
      executor: 'shared-iterations',
      vus: 1,
      iterations: Number(__ENV.ITERATIONS || 20),
      maxDuration: '10m',
    },
  },
  thresholds: {
    'http_req_failed{scenario:reports}': ['rate<0.01'],
    'http_req_duration{scenario:reports}': ['p(95)<2000'],
    'http_req_duration{endpoint:reports.funnel}': ['p(95)<2000'],
    'http_req_duration{endpoint:reports.timeToFill}': ['p(95)<2000'],
    'http_req_duration{endpoint:reports.costPerHire}': ['p(95)<2000'],
    'http_req_duration{endpoint:reports.sources}': ['p(95)<2000'],
    'http_req_duration{endpoint:reports.sla}': ['p(95)<2000'],
    'http_req_duration{endpoint:reports.rejections}': ['p(95)<2000'],
    'http_req_duration{endpoint:reports.terminations}': ['p(95)<2000'],
    'http_req_duration{endpoint:reports.timeMetrics}': ['p(95)<2000'],
    'http_req_duration{endpoint:reports.clients}': ['p(95)<2000'],
  },
};

const range = reportRange();
const query = `from=${range.from}&to=${range.to}`;

const reports = [
  ['reports.funnel', `/api/v1/reports/funnel?${query}`],
  ['reports.timeToFill', `/api/v1/reports/time-to-fill?${query}`],
  ['reports.costPerHire', `/api/v1/reports/cost-per-hire?${query}`],
  ['reports.sources', `/api/v1/reports/sources?${query}`],
  ['reports.sla', `/api/v1/reports/sla?${query}`],
  ['reports.rejections', `/api/v1/reports/rejections?${query}`],
  ['reports.terminations', `/api/v1/reports/terminations?${query}`],
  ['reports.timeMetrics', `/api/v1/reports/time-metrics?${query}`],
  ['reports.clients', `/api/v1/reports/clients?${query}`],
];

export function setup() {
  return { token: login(IDS.login.email, IDS.login.password) };
}

export default function (data) {
  for (const [name, path] of reports) {
    const response = http.get(`${API_URL}${path}`, authParams(data.token, name));
    check(response, { [`${name} 200`]: (result) => result.status === 200 });
  }

  sleep(0.2);
}
