# ADR-0003: Separate read and write stores, with one owner each

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
The brief has the Query Service maintain read models while the Event Processor updates them. Two
services writing one database would break database-per-service.

## Decision
- The Command Service owns `command_db`.
- The **Greeting Read Side** owns `read_db`. It has two deployables: a projector with write access,
  which also owns migrations, and a Query API with a read-only database role.
- The Notification Service owns `notification_db`.
- Services share data only through Kafka events.

## Alternatives
- **One database with separate handlers:** simpler and strongly consistent. Best for most systems.
- **Query API consumes Kafka itself:** one deployable, but reads and projection then scale and fail
  together.

## Consequences
- Reads are eventually consistent. A read straight after a write can miss it.
- The two read-side deployables share a schema, so migrations must be backward compatible: expand,
  deploy, then contract.
