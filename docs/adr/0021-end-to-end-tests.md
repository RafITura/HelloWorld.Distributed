# ADR-0021: End-to-end tests

- **Status:** Proposed
- **Date:** 2026-12-23

## Context
Each service was tested well alone. Outages, crashes and logins across services were only checked by
hand. ADR-0011 planned end-to-end tests against the full Compose stack.

## Decision
- Services run as **separate operating system processes**, so a test can kill one as a crash would.
  They become containers in Phase 13.
- PostgreSQL, Kafka and Keycloak run in containers of their own, prepared by the scripts and realm in
  `deploy/`. A mistake in those files fails a test. Local Compose data is never touched.
- Tests act as a user: they log in through Keycloak and call only the gateway.
- After each failure, one shared check compares both sides: every event was published, the read model
  equals the write model, every event caused a notification, and the dead letter topics are empty.
- There are few of these tests. Rules and edge cases stay in the faster suites.
- CI runs them in a separate job, so a slow or failing run is easy to recognize.

### Faults that the first run found
| Fault | Correction |
|---|---|
| A database that hangs gave 504, because timeouts were retried until the gateway gave up | Services no longer retry timeouts. This refines ADR-0020 |
| Readers saw stale data for 48 seconds after the projector crashed | Kafka now declares a consumer dead after 10 seconds, not 45 |

### Coverage
We measure coverage to find untested risks, not to reach a number. The first measurement was 96% of
lines without the end-to-end tests. The missing lines included one that prevents event loss, which
now has a test. There is no required percentage, because it rewards easy tests over useful ones.

## Alternatives
- **Services inside the test process:** faster and easier to debug, but cannot crash realistically.
- **Tests against the developer's Compose stack:** no extra containers, but they would break local
  data and depend on its state.

## Consequences
- The suite needs about two minutes, and memory for three more containers.
- If the test program itself is killed, its service processes may keep running and must be stopped by hand.
- A consumer that stalls completely for 10 seconds loses its partitions. That repeats work but loses nothing.
