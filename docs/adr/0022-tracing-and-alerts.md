# ADR-0022: Tracing and alerts

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
[ADR-0010](0010-observability-pipeline.md) chose the tools. This records how one change is followed through the
system, what is measured, and when a person is told.

## Decision

### Traces
- One trace runs from the gateway through the outbox and Kafka to every consumer. The outbox row keeps
  the trace context, because publishing happens after the request has ended.
- Database commands without a parent are not traced. Outbox polling alone would add four traces a second.
- Every request is traced. That suits this traffic; a busy system would keep only a share.

### Metrics
- Kafka lag comes **from Kafka**, not from the consumers. A crashed consumer cannot report its own lag.
- The outbox is measured separately from the publisher, for the same reason.
- When the outbox cannot be measured, nothing is reported. The last known value would look healthy.
- Greeting, user and correlation IDs are never metric labels. They belong in traces and logs.

### Alerts
- Alerts describe harm: changes not published, a consumer making no progress, requests failing.
  High CPU or a long queue that still moves wakes nobody.
- A consumer counts as stuck when a **partition** has waiting events and its offset does not move. A
  total would hide one stuck partition behind the others.
- Alert rules have unit tests, including cases that must stay silent. CI runs them.

### Logs
JSON on standard output, with trace and correlation IDs. In development they are plain text.

## Alternatives
- **A trace per consumer, linked to the first:** the usual advice for large batches. Here each event is
  handled alone, and one trace is much easier to read.
- **Lag alerts with a fixed limit:** simple, but a limit is wrong for either quiet or busy hours.
- **Alertmanager:** needed to send messages to people. There is no one to notify in a local setup, so
  alerts appear only in Prometheus and Grafana.

## Consequences
- After an outage, a trace can be as long as the outage. That is correct: the change really took that long.
- If the collector is down, services keep working, and the telemetry from that time is lost.
- Metrics arrive every 10 seconds, so alerts need a minute or more to fire.
- Traces are lost when the Tempo container is removed.
