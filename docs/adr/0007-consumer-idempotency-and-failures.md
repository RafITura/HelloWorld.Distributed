# ADR-0007: Consumer idempotency and failure handling

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
Delivery is at least once. Consumers can see duplicates from the outbox, crashes and rebalances.

## Decision
**Offsets:** store an offset only after the event is processed, or after Kafka acknowledges its copy
in the dead letter topic.

**Idempotency:**
- *Projector:* one atomic upsert applies an event only if its `AggregateVersion` is higher than the
  stored one. Deleted greetings stay as tombstone rows so older events cannot restore them.
- *Notification Service:* an inbox table with a unique `EventId`. The `EventId` is also passed to the
  provider as an idempotency key.

**Failures:**

| Failure | Example | Action |
|---|---|---|
| Transient | Database unavailable | Pause the partition, keep polling, retry with backoff |
| Permanent | Invalid JSON | Dead letter topic immediately |
| Unknown | Unexpected exception | Up to five attempts, then dead letter topic |
| Deployment error | Unsupported `EventVersion` | Pause and alert; do not dead-letter |

Dead letter topics are named `<topic>.<consumer-group>.dlt`. The groups are
`greetings-projector` and `greetings-notifications`.

## Alternatives
- **Retry topics:** keep the partition moving, but reorder events. Revisit if blocking is a problem.
- **Inbox in the projector:** also works, but the version check removes duplicates *and* stale events.

## Consequences
- A transient failure blocks its partition. During a database outage nothing could progress anyway.
- An outage never floods the dead letter topic with healthy messages.
- If the notification provider ignores idempotency keys, a crash after sending can notify twice.
