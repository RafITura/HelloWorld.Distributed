# ADR-0001: Use microservices for demonstration purposes

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
Greeting CRUD has one team, little traffic and one bounded context. None of the usual reasons for
microservices apply: independent teams, independent scaling or separate release schedules.

## Decision
Build separate deployables anyway, because demonstrating distributed systems is the purpose of the
project. State this in the README. Apply DDD only in the Command Service, where rules exist.

## Alternatives
- **Modular monolith:** the right production choice here, but it cannot demonstrate broker failure,
  redelivery or projection lag between processes.

## Consequences
- Network failures, eventual consistency and operational work are accepted costs.
- Each service must demonstrate something specific. No further services without a new ADR.
