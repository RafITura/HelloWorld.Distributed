# ADR-0004: Use Confluent.Kafka directly instead of MassTransit

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
The brief names MassTransit. Its v9 is commercial, and v8 patches are
[planned only through at least the end of 2026](https://masstransit.io/introduction/v9-announcement).

MassTransit supports Kafka through a separate rider. Since v9.1 its
[transactional outbox supports Kafka](https://masstransit.massient.com/configuration/middleware/outbox/),
and v9.2 adds [error topics and delayed redelivery](https://masstransit.massient.com/configuration/transports/kafka).
Missing features are therefore not the reason for this decision.

## Decision
Use `Confluent.Kafka` with a small consumer host of our own.

## Alternatives
- **MassTransit v9:** capable and less code to maintain, but needs a commercial licence.
- **MassTransit v8:** open source, but at the end of its planned maintenance.

## Consequences
- Anyone can clone and run the project without a messaging licence.
- Offsets, partitions and failure handling are visible, which suits a learning project.
- We own polling, pausing, rebalancing and shutdown. These are easy to get wrong and need
  integration tests against a real broker.
- A commercial team with a licence budget could reasonably choose the opposite.
