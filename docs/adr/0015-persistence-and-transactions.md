# ADR-0015: Persistence, transactions and idempotent creates

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
Phase 6 replaces in-memory storage with PostgreSQL. ADR-0014 expected a transaction step in the
command pipeline. This record replaces that expectation.

## Decision

### One save is the transaction
Each handler calls `IUnitOfWork.SaveChangesAsync` once. EF Core puts everything from that call in one
transaction, so no transaction behaviour is needed. The outbox row in Phase 8 joins the same save.

A transaction opened around the handler would hold a connection for longer. Opened before validation,
it would also spend connections on requests that are about to be rejected.

### The database decides races
| Race | Protection | Result |
|---|---|---|
| Two updates of one version | `UPDATE ... WHERE version = n` | One succeeds, the other gets 412 |
| Two identical greetings | Unique index on owner, language and message | One succeeds, the other gets 409 |
| Two requests with one key | Primary key on owner and key | Both get the same greeting |

The default isolation level, Read Committed, is enough because each rule is enforced by one statement
or one index.

### Idempotency-Key
- Optional on `POST`, unique per user and up to 100 characters.
- The original response is stored in the same transaction as the greeting. A retry returns it, even if
  the greeting has since changed.
- The same key with different content returns 422.
- Records are deleted after 24 hours. A key counts as used until its record is actually deleted.

### Migrations
Migrations run as a separate step: `CommandService.Api migrate`. Instances never race to change the
schema at startup, and the running service could use a role without permission to alter tables.

### Tests
Tests use Testcontainers. Setting `GREETINGS_TEST_POSTGRES` uses an existing server instead.

## Alternatives
- **Serializable isolation:** also prevents these races, but every transaction may need retrying.
- **`SELECT ... FOR UPDATE`:** suits heavy contention. Conflicts here are rare.
- **PostgreSQL `xmin` as the version:** no extra column, but clients and events need a stable number.
- **Migrating at startup:** convenient, but needs schema permissions and couples deployment to startup.

## Consequences
- Integration tests need Docker or a PostgreSQL server.
- Reading a row runs the domain checks again. If a rule becomes stricter, existing rows that break it
  can no longer be loaded, so such a change needs a data migration.
- Responses kept for idempotency contain greeting text for about a day after a greeting is deleted.
- A database outage currently returns 500. Phase 10 adds 503, timeouts and safe retries.
- Locally, the service owns its database and can alter tables. Splitting the roles is future work.
