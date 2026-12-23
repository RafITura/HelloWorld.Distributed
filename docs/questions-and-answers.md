# Questions and answers

The questions a reviewer is likely to ask, answered briefly. Each answer links to the full reasoning.

## The big picture

**Why microservices for a Hello World?**
Only to demonstrate the techniques. With one team and little traffic, one service with one database is better.
Separate services make sense when teams, scaling or releases need independence. [ADR-0001](adr/0001-microservices-for-demonstration.md)

**What does CQRS cost here?**
A second database, a projector, and reads that are slightly out of date. In return, reads and writes can be
optimized and can fail independently. Most applications do not need it. [ADR-0003](adr/0003-cqrs-and-read-side-ownership.md)

**A user creates a greeting and gets 404 when reading it. Is that a bug?**
No, the read model needs a moment, usually under a second. The `POST` response therefore contains the whole
greeting, so the client does not need to read it back.

## Messaging

**Why not save to the database and then publish to Kafka?**
A crash between the two loses the event forever. The outbox saves both in one transaction and publishes afterwards.
[ADR-0006](adr/0006-transactional-outbox.md)

**So events are delivered exactly once?**
No, at least once. A crash after sending, but before noting it, sends the event again. Consumers must handle
repeats, and do. [ADR-0007](adr/0007-consumer-idempotency-and-failures.md)

**Why do the two consumers handle repeats differently?**
The projector overwrites a row, so it only needs to know which version is newer. A notification cannot be unsent, so
that service remembers each event it handled. [ADR-0019](adr/0019-read-side-and-notifications.md)

**How is the order kept?**
Kafka keeps order within a partition, and the greeting's ID chooses the partition. The outbox sends events of one
greeting one after another. [ADR-0005](adr/0005-event-contract-and-topics.md)

**What happens to an event that always fails?**
After five attempts it goes to a dead letter topic and an alert fires. An outage is different: then the consumer
waits, because every event would fail. [ADR-0007](adr/0007-consumer-idempotency-and-failures.md)

**Why not MassTransit?**
Its current version needs a commercial licence, and it hides the parts this project wants to show. A company that
can pay for it could reasonably choose the opposite.
[ADR-0004](adr/0004-confluent-kafka-instead-of-masstransit.md)

## Failures

**Why not simply retry everything?**
If the connection breaks during a commit, nobody knows whether it was saved. A retry could then report a duplicate
that does not exist. Only the client can repeat safely, with an `Idempotency-Key`. [ADR-0020](adr/0020-gateway-and-resilience.md)

**What would fail first as traffic grows?**
We measured it: database connections, and then memory. The gateway now refuses what the system cannot handle. The
next limit is probably the single outbox publisher. [ADR-0025](adr/0025-overload-protection.md)

**How do you know that nothing is lost?**
Tests kill services and stop Kafka during writes. Then they compare both databases, the notifications and the
dead letter topics. [ADR-0021](adr/0021-end-to-end-tests.md)

## Looking back

**What did testing find that reviews had missed?**
- A frozen database gave users 504 instead of a clear 503, because timeouts were retried.
- After a projector crash, readers saw old data for 48 seconds. Now it is about 10.
- Overload crashed two services.

**What would you change for real production use?**
Start with one service. If it had to be distributed: encrypted traffic, a managed and replicated PostgreSQL and Kafka,
a secret store, and running totals for statistics.
