import http from 'k6/http';
import { check, sleep } from 'k6';
import exec from 'k6/execution';
import {
  addDays,
  API_URL,
  authParams,
  CANDIDATE_IDS,
  IDS,
  SEEDED_USERS,
  WRITE_APPS,
} from './lib/config.js';
import { loginSeededUsers } from './lib/auth.js';

/**
 * NFR-1.2: creation, stage move and document upload, p95 <= 500 ms at 20 concurrent users.
 *
 * The move pool holds 10,000 applications in Received. The k6 iteration index picks a
 * different card every time, so a move is never a conflict with its own previous iteration;
 * the source app is the same one a recruiter would use, not a synthetic endpoint.
 */
export const options = {
  insecureSkipTLSVerify: true,
  scenarios: {
    writes: {
      executor: 'constant-vus',
      vus: 20,
      duration: __ENV.DURATION || '5m',
      gracefulStop: '30s',
    },
  },
  thresholds: {
    'http_req_failed{scenario:writes}': ['rate<0.01'],
    'http_req_duration{scenario:writes}': ['p(95)<500'],
    'http_req_duration{endpoint:requests.create}': ['p(95)<500'],
    'http_req_duration{endpoint:application.move}': ['p(95)<500'],
    'http_req_duration{endpoint:candidate.upload}': ['p(95)<500'],
  },
};

function createRequest(token) {
  const body = {
    kind: 'new',
    positionId: IDS.request.positionId,
    templateId: IDS.request.templateId,
    headcount: 1,
    targetStartDate: addDays(30),
    justification: 'Solicitud creada por el perfil de rendimiento de NFR-1.2.',
    budgetMonthly: 45000,
    fundingSource: 'Presupuesto de operacion',
  };

  const response = http.post(`${API_URL}/api/v1/requests`, JSON.stringify(body), {
    ...authParams(token, 'requests.create'),
    headers: {
      ...authParams(token, 'requests.create').headers,
      'Content-Type': 'application/json',
    },
  });

  check(response, { 'request created 201': (result) => result.status === 201 });
}

function moveApplication(token, index) {
  if (index >= WRITE_APPS.length) {
    return;
  }

  const body = { toStageId: IDS.stages.screening, reasonCode: null };
  const response = http.post(
    `${API_URL}/api/v1/applications/${WRITE_APPS[index]}/move`,
    JSON.stringify(body),
    {
      ...authParams(token, 'application.move'),
      headers: {
        ...authParams(token, 'application.move').headers,
        'Content-Type': 'application/json',
      },
    },
  );

  check(response, { 'application moved 200': (result) => result.status === 200 });
}

function uploadDocument(token, index) {
  // A distinct candidate per iteration: two uploads to the same candidate and type at the
  // same instant are a concurrency case, not the write NFR this profile measures.
  if (index >= CANDIDATE_IDS.length) {
    return;
  }

  const candidate = CANDIDATE_IDS[index];
  // A different payload per iteration: the same bytes uploaded twice at once collide on
  // `stored_file_content`, which is a concurrency bug, not the write path being measured.
  const content = `%PDF-1.4\n1 0 obj << /Type /Catalog >> endobj\n% perf ${index}\n%%EOF\n`;

  const response = http.post(
    `${API_URL}/api/v1/candidates/${candidate}/documents`,
    {
      documentTypeId: IDS.documentTypeId,
      file: http.file(content, `perf-${index}.pdf`, 'application/pdf'),
    },
    authParams(token, 'candidate.upload'),
  );

  if (response.status !== 200 && __VU === 1) {
    console.error(`upload ${response.status}: ${response.body}`);
  }

  check(response, { 'document uploaded 200': (result) => result.status === 200 });
}

export function setup() {
  return { tokens: loginSeededUsers(SEEDED_USERS.slice(0, 20)) };
}

export default function (data) {
  const token = data.tokens[(__VU - 1) % data.tokens.length];
  const index = exec.scenario.iterationInTest;

  switch (index % 3) {
    case 0:
      createRequest(token);
      break;
    case 1:
      moveApplication(token, index);
      break;
    default:
      uploadDocument(token, index);
      break;
  }

  sleep(0.3);
}
