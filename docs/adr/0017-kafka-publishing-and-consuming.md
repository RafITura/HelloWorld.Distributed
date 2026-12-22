# ADR-0017: Kafka publishing and the shared consumer

- **Status:** Proposed
- **Date:** 2026-12-22

## Context
ADR-0005 and ADR-0007 define the events and the failure rules. This record covers how they are built.

## Decision

### From domain event to integration event
The aggregate records what happened. `UnitOfWork` collects those events, saves, and publishes them.
A mapper translates them to the public contract, so the domain can change without breaking consumers.
Handlers know nothing about Kafka.

Deleting increases the version, so a consumer can tell a deletion from an older update.

### Producer
- `acks=all` with producer idempotence, and one producer per process.
- A five-second delivery timeout instead of the default five minutes.
- Java-compatible partitioning, so any future producer sends a key to the same partition.

### Consumer
One loop polls Kafka and handles one event at a time. When an event fails temporarily, the loop pauses
that partition, rewinds it and keeps polling. Other partitions continue, and Kafka does not mistake
the consumer for dead. New instances use cooperative rebalancing, which moves only some partitions.

A handler that runs longer than 30 seconds is cancelled and retried.

### Topics
A Compose step creates topics explicitly. Automatic creation is off, because a misspelled name would
silently create a topic with the wrong settings.

### Correlation
Callers may send `X-Correlation-Id`. Unsafe values are replaced, because the ID reaches logs and events.

## Known defect: events can be lost
Publishing happens after the save. If the service crashes or Kafka is down in between, the greeting
exists but its event never does. The request also waits five seconds while Kafka is down.
`An_event_is_lost_when_Kafka_is_unavailable` demonstrates this. Phase 8 replaces it with the outbox.

## Alternatives
- **Publish before saving:** announces changes that may never be saved.
- **Return an error when publishing fails:** the greeting is already saved, so the error would be false.
- **Sleep inside the handler between retries:** blocks every partition, and Kafka removes the consumer
  from its group after five minutes.
- **Handle events in parallel:** faster, but needs ordering per key. Add partitions and instances first.

## Consequences
- One event at a time limits each instance's throughput. The topic allows up to six instances.
- A partition that waits for a long time is visible only in the logs until Phase 12 adds metrics.
- An event stays in its partition for as long as a failure is classified as temporary, so that
  classification must be precise.
