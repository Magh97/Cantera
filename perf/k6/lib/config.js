import { SharedArray } from 'k6/data';

/** Where the API listens. Override with API_URL (for example through Docker). */
export const API_URL = __ENV.API_URL || 'https://localhost:7080';

/** The tenant host. The API resolves the tenant from it, so every request carries it. */
export const API_HOST = __ENV.API_HOST || 'perf.localhost';

/** The fixture refresh.ps1 writes next to this folder. */
export const IDS = JSON.parse(open('../../data/ids.json'));

/**
 * 10,000 applications in Received on the write vacancy. A SharedArray is read once per VU
 * instead of once per iteration, which is the difference between a load test and an OOM.
 */
export const WRITE_APPS = new SharedArray('write-applications', () =>
  open('../../data/write-apps.txt').split('\n').filter((line) => line.trim() !== ''),
);

export const CANDIDATE_IDS = IDS.candidateIds;

/**
 * The NFR-1.4 range: 24 months, the same window the report handler accepts and the retention
 * policy keeps. The seed spreads all 50,000 candidates and their contract trail inside it.
 */
export function reportRange() {
  const to = new Date();
  const from = new Date(to.getTime());
  from.setUTCMonth(from.getUTCMonth() - 24);

  return {
    from: from.toISOString().slice(0, 10),
    to: to.toISOString().slice(0, 10),
  };
}

export function addDays(days) {
  const date = new Date();
  date.setDate(date.getDate() + days);
  return date.toISOString().slice(0, 10);
}

/** Host, bearer and a tag per endpoint so thresholds can name the endpoint that failed. */
export function authParams(token, endpoint, extra = {}) {
  return {
    headers: {
      Host: API_HOST,
      Authorization: `Bearer ${token}`,
      ...(extra.headers || {}),
    },
    tags: { endpoint },
    ...extra,
  };
}

/** The 50 seeded sessions share one password; the user is the only thing that changes. */
export const SEEDED_USERS = Array.from({ length: 50 }, (_, index) => `perf${index + 1}@perf.test`);
