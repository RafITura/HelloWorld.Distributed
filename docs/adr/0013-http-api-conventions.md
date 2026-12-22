# ADR-0013: HTTP API conventions and error model

- **Status:** Proposed
- **Date:** 2026-12-22

## Context
Clients retry, edit concurrently and need to tell failures apart. These choices are hard to change
once clients depend on them.

## Decision
- The version is in the path: `/api/v1/greetings`.
- `PUT` and `DELETE` require `If-Match` with exactly one version. `*` is rejected because it would
  allow lost updates.
- Errors use Problem Details (RFC 9457). Domain errors add a stable `code`; message text may change.
- Expected failures are exceptions derived from `GreetingException`, mapped to HTTP in one place.
- Every endpoint requires a token unless it opts out.

| Status | Meaning |
|---|---|
| 400 | Invalid field, unreadable body or malformed `If-Match` |
| 401 / 403 | No trusted token / missing scope or not the owner |
| 404 | The greeting does not exist |
| 409 | The owner already has this message in this language |
| 412 / 428 | The version is stale / missing |

## Alternatives
- **Result types instead of exceptions:** failures become visible in method signatures, and throwing
  is avoided. They also add plumbing to every layer. Reconsider if failures become frequent enough to
  affect performance.
- **404 for non-owners:** hides that a greeting exists. Any authenticated user can already read
  greetings, so 403 reveals nothing and is clearer.
- **Last write wins:** simpler clients, but silent lost updates.

## Consequences
- The version is checked twice: in the aggregate for a clear early answer, and atomically in storage,
  which is the check that prevents races.
- If a successful `PUT` response is lost, a retry returns 412. The client must read the greeting to
  learn that its change was applied.
- `Idempotency-Key` for `POST` needs a database transaction, so it arrives in Phase 6. Until then a
  repeated `POST` returns 409 instead of the original result.
