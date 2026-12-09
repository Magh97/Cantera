import http from 'k6/http';
import { check } from 'k6';
import { API_HOST, API_URL, IDS } from './config.js';

/**
 * Signs in one seeded user. Every session is real: the guard reads the account and its roles
 * from the database on every request, so measuring N concurrent sessions is not a simulation.
 */
export function login(email, password = IDS.login.password) {
  const response = http.post(
    `${API_URL}/api/v1/auth/login`,
    JSON.stringify({ email, password }),
    {
      headers: { Host: API_HOST, 'Content-Type': 'application/json' },
      tags: { endpoint: 'auth.login' },
    },
  );

  check(response, { 'login 200': (result) => result.status === 200 });

  const body = response.json();

  if (!body || !body.accessToken) {
    throw new Error(`login failed for ${email}: ${response.status} ${response.body}`);
  }

  if (body.mfaRequired) {
    throw new Error(`the perf user ${email} has MFA enabled; disable it for the load run`);
  }

  return body.accessToken;
}

/** One token per simulated user, never a single shared token. */
export function loginSeededUsers(emails) {
  return emails.map((email) => login(email));
}
