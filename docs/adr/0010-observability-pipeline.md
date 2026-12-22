# ADR-0010: Observability through an OpenTelemetry Collector

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
The brief lists OpenTelemetry, Prometheus and Grafana, but nothing that stores traces. The
OpenTelemetry Prometheus exporter for ASP.NET Core is still prerelease, and the project requires
stable packages.

## Decision
Services send traces and metrics over OTLP to an OpenTelemetry Collector. It forwards traces to Tempo
and exposes metrics for Prometheus to scrape. Grafana displays both. Serilog writes JSON logs to
standard output, including trace and correlation IDs.

The outbox row stores the W3C trace context, and the publisher restores it. Otherwise each trace
would end at the database commit and a new one would start in the background publisher.

## Alternatives
- **Prerelease Prometheus exporter:** one fewer container, but breaks the stable-package rule.
- **Direct OTLP to each backend:** no collector, but every service must know every backend.
- **Loki for logs:** useful, but not needed to meet the requirements.

## Consequences
- Telemetry runs in an optional Compose profile. Services keep working if the collector is down.
- Key metrics are outbox age, consumer lag, projection delay and dead letter count.
- `AggregateId` and `CorrelationId` never become metric labels, because unbounded values overload
  Prometheus.
