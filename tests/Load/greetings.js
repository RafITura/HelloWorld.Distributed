// Measures the quality targets in docs/architecture/overview.md. How to run it: tests/Load/README.md
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Trend } from 'k6/metrics';

const greetings = 'http://gateway:8080/api/v1/greetings';
const writes = Number(__ENV.WRITES || 50);
const reads = Number(__ENV.READS || 200);
const visibleAfter = new Trend('visible_after', true);

const constantly = (exec, rate, startTime, duration) => ({
  executor: 'constant-arrival-rate', exec, rate, startTime, duration, preAllocatedVUs: rate, maxVUs: rate * 4,
});

export const options = {
  scenarios: {
    // The first requests after a start are slow, so they are not part of the result.
    warmUp: constantly('warmUp', 20, '0s', '15s'),
    write: constantly('write', writes, '15s', '45s'),
    read: constantly('read', reads, '15s', '45s'),
    // Few, because each one asks repeatedly until it finds its greeting.
    freshness: constantly('freshness', 2, '15s', '45s'),
  },
  thresholds: {
    'http_req_duration{scenario:write}': ['p(95)<100'],
    'http_req_duration{scenario:read}': ['p(95)<50'],
    visible_after: ['p(95)<2000'],
    checks: ['rate==1'],
    // The system must keep up with the planned rate, not only answer quickly at a lower one.
    'dropped_iterations{scenario:write}': ['count==0'],
    'dropped_iterations{scenario:read}': ['count==0'],
  },
  summaryTrendStats: ['med', 'p(95)', 'p(99)', 'max'],
};

export function setup() {
  const login = http.post('http://keycloak:8080/realms/helloworld/protocol/openid-connect/token', {
    grant_type: 'password', client_id: 'greetings-local', username: 'alice', password: 'local-dev-only',
    scope: 'greetings:read greetings:write',
  });

  return { headers: { Authorization: `Bearer ${login.json('access_token')}`, 'Content-Type': 'application/json' } };
}

function create(params) {
  const message = `Load test ${__VU}-${__ITER}-${Math.random()}`;
  const response = http.post(greetings, JSON.stringify({ message, language: 'en' }), params);
  check(response, { created: (r) => r.status === 201 });

  return response;
}

export function warmUp(params) {
  create(params);
  read(params);
}

export function write(params) {
  create(params);
}

export function read(params) {
  check(http.get(`${greetings}?pageSize=20`, params), { listed: (r) => r.status === 200 });
}

export function freshness(params) {
  const id = create(params).json('id');
  const saved = Date.now();
  // Not finding the greeting yet is expected here.
  const poll = Object.assign({ responseCallback: http.expectedStatuses(200, 404) }, params);

  while (http.get(`${greetings}/${id}`, poll).status !== 200 && Date.now() - saved < 30000) {
    sleep(0.02);
  }

  visibleAfter.add(Date.now() - saved);
}
