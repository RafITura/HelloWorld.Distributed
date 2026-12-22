# ADR-0006: Transactional outbox with a single active publisher

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
Saving to PostgreSQL and publishing to Kafka are separate operations. A crash between them would lose
the event or announce a change that was never saved.

## Decision
- Save the greeting and its outbox row in one local transaction.
- A background publisher sends pending rows in ID order, waits for Kafka's acknowledgement, then
  marks them as published. It keeps at most one event in flight per greeting.
- A PostgreSQL session advisory lock elects one active publisher. Other instances stand by.
- The producer uses `acks=all` and `enable.idempotence=true`.
- Broker outages back off without limit and do not count as failed attempts. Only permanent errors,
  such as an oversized message, mark a row as poisoned. Later events for that greeting are held.
- Published rows are deleted in batches after seven days.

## Why this is not exactly-once
The publisher can crash after Kafka acknowledges an event but before the row is marked. On restart it
sends the event again. The outbox prevents lost events by accepting duplicates.

Producer idempotence does not fix this. It removes duplicates caused by the producer's own retries,
not a second send from a restarted process.

## Alternatives
- **`FOR UPDATE SKIP LOCKED` workers:** higher throughput, but two workers can reorder one greeting.
- **Change data capture with Debezium:** a strong production option, but another platform to operate.
- **Kafka transactions:** do not include PostgreSQL, so the dual write remains.

## Consequences
- One publisher limits throughput. Partitioned publishers are the next step.
- If a publisher loses its database session, it may still be sending when another takes over. Brief
  duplicates and reordering are possible, and `AggregateVersion` makes them harmless to projections.
- Session locks do not work through a transaction-mode connection pooler.
- Pending rows are selected by status, never by "ID greater than last seen", because transactions can
  commit out of ID order.
