# ADR-0005: Event contract and topic design

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
Kafka guarantees order only within a partition. Consumers must detect stale and duplicate events and
survive contract changes.

## Decision
**Topic:** `greetings.greeting.events.v1`, following `<domain>.<aggregate>.<kind>.v<n>`. All three
event types share it. The key is `AggregateId`. Start with six partitions.

**Envelope:** JSON containing `EventId`, `EventType`, `EventVersion`, `AggregateId`,
`AggregateVersion`, `OccurredAtUtc`, `CorrelationId`, `CausationId` and `Payload`. W3C trace context
travels in Kafka headers.

| Field | Answers | Used for |
|---|---|---|
| `EventVersion` | What shape is this message? | Choosing how to deserialize it |
| `AggregateVersion` | Which revision of the greeting is this? | Rejecting stale and duplicate events |

**Payload:** created and updated events carry the full greeting state.

**Contract changes:** optional additions keep the same `EventVersion`. Breaking changes increment it,
and consumers that support both versions are deployed before the producer switches. The topic suffix
changes only when the key, partitioning or envelope changes.

**Retention:** log compaction with a minimum compaction lag of seven days. The latest event per
greeting holds its full state, so the read model can always be rebuilt from the topic.

## Alternatives
- **One topic per event type:** a delete could be processed before its create.
- **Delta payloads:** smaller, but one missed event leaves the read model wrong.
- **Avro or Protobuf with a schema registry:** stronger enforcement, but another service to run.
  Contract tests cover this risk for now.

## Consequences
- A consumer offline for more than seven days may miss intermediate events. The projector is
  unaffected; the Notification Service could skip notifications.
- Adding partitions remaps keys and can temporarily break ordering.
- Delete events are ordinary messages, not Kafka null tombstones, so one small record per deleted
  greeting remains.
