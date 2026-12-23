# ADR-0020: Gateway, login and resilience

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
Services answered 500 during database outages, and clients had no single entry point or real login.
Retries are the usual answer to failures, but a careless retry can repeat a change, misreport its
result or overload a service that is already struggling.

## Decision

### Who retries what
| Where | Retries | Never retries |
|---|---|---|
| Command Service to PostgreSQL | Temporary failures before the commit is sent | Anything after that |
| Query API to PostgreSQL | All temporary failures | Invalid queries |
| Gateway to services | Broken connections on `GET` and `HEAD` | Writes, timeouts and error responses |
| Client | Writes, with the same `Idempotency-Key` or `If-Match` | |

If a connection breaks during a commit, nobody can tell whether the change was saved. EF Core's
default retry would then collide with its own row and report a duplicate that does not exist. The
service answers 503 and says that the outcome is unknown.

### Time limits
Each layer gives up before the one above it. A database connection may take 2 seconds and a statement
5, within the gateway's limit of 10.

### Gateway
- YARP routes reads to the Query API and writes to the Command Service.
- Each service has its own circuit breaker. After repeated broken connections or timeouts, the gateway
  answers 503 at once for 5 seconds. Error responses do not count, because they prove the service is alive.
- Rate limits are per user, with separate allowances for reads and writes. Requests without a valid
  token are limited by network address.

### Login
- Keycloak replaces `dotnet user-jwts`, so development uses the same kind of token as production.
- Services cache Keycloak's keys. A service that starts while Keycloak is down answers 503 to tokens it
  cannot check, not 401, because logging in again would not help.
- The local client exchanges a password for a token. This is only for development; a real application
  would use the authorization code flow with PKCE.

## Alternatives
- **EF Core's default retry for writes:** one line, but reports false duplicates and conflicts.
- **Checking after a lost commit whether the row exists:** gives an exact answer, but only if the
  database comes back in time. `Idempotency-Key` already covers this.
- **Rate limits in Redis:** exact across gateway instances, but adds a dependency to every request.
- **Service discovery and service mesh:** useful with many services, excessive for two.

## Consequences
- A client that sends no `Idempotency-Key` cannot safely repeat a failed `POST`.
- Each gateway instance counts separately, so two instances allow twice the rate.
- Behind a proxy, all callers without a token share one address until forwarded headers are configured.
- Traffic inside the system is plain HTTP. Production needs TLS, at least at the gateway.
