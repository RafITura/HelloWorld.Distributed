# ADR-0018: Outbox implementation

- **Status:** Proposed
- **Date:** 2026-12-22

## Context
ADR-0006 chose a transactional outbox with one active publisher. This record covers how it is built.
It also removes the known defect in ADR-0017: publishing after the save could lose events.

## Decision

### Saving
`UnitOfWork` adds the outbox rows before its single save, so a greeting and its events commit together.
Requests no longer talk to Kafka at all. The message is stored exactly as it will be sent, so a
retry sends identical bytes.

### Leadership
- One database session holds the advisory lock and runs every outbox query. Losing the session also
  stops that instance from reading or marking rows.
- The connection is not pooled. A pooled connection stays open after it is returned and keeps the lock.
- The store uses Npgsql directly, because EF Core can reopen a broken connection without the lock.
- TCP keepalives free the lock within about a minute if the leader's machine disappears.

### Reading
Rows are selected by status, not by "ID greater than the last one". IDs are assigned on insert, but
rows become visible on commit, so row 10 can appear after row 11. Remembering 11 would skip 10 forever.

### Sending
Greetings are sent in parallel. Events of one greeting are sent one after another. The outbox is
polled every 250 ms.

| Kafka's answer | Action |
|---|---|
| Unavailable or unknown error | Keep the rows and retry, waiting longer each time, up to 30 seconds |
| The message itself is unacceptable | Mark it as poisoned and hold later events of that greeting |
| Fatal producer error | Stop the process so it restarts with a new producer |

## Alternatives
- **`LISTEN/NOTIFY` instead of polling:** lower delay, but still needs polling as a fallback.
- **Skip poisoned events automatically:** keeps data moving, but leaves consumers wrong without anyone
  deciding to accept that.

## Consequences
- Events are delivered at least once. A crash after sending but before marking sends one again.
- A takeover can overlap briefly with sends already in progress. `AggregateVersion` makes that harmless.
- An idle service queries the database four times a second.
- Published rows, including greeting text, stay for seven days.
- Poisoned events need a person. See the [outbox runbook](../operations/outbox.md).
