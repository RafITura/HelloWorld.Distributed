# Technology baseline

Checked against nuget.org on 2026-12-22. The versions restored and built together in
a throwaway `net10.0` project, which does not prove runtime behaviour.

| Purpose | Package | Version |
|---|---|---|
| CQRS dispatch | MediatR | 12.5.0 |
| Logging interface | Microsoft.Extensions.Logging.Abstractions | 10.0.16 |
| Validation | FluentValidation.DependencyInjectionExtensions | 12.2.0 |
| Kafka client | Confluent.Kafka | 2.16.0 |
| ORM | Microsoft.EntityFrameworkCore, .Design | 10.0.16 |
| PostgreSQL provider | Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 |
| Database health check | Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 10.0.16 |
| Background work | Microsoft.Extensions.Hosting.Abstractions | 10.0.16 |
| Migrations tool | dotnet-ef | 10.0.16 |
| Gateway | Yarp.ReverseProxy | 2.3.0 |
| Authentication | Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.16 |
| Security override | Microsoft.Bcl.Cryptography | 10.0.16 |
| OpenAPI | Microsoft.AspNetCore.OpenApi | 10.0.16 |
| HTTP resilience (Polly) | Microsoft.Extensions.Http.Resilience | 10.11.1 |
| Logging | Serilog.AspNetCore | 10.0.0 |
| Telemetry | OpenTelemetry.Extensions.Hosting | 1.22.0 |
| Telemetry | OpenTelemetry.Instrumentation.AspNetCore | 1.22.0 |
| Telemetry | OpenTelemetry.Exporter.OpenTelemetryProtocol | 1.22.0 |
| Tests | xunit.v3.mtp-off | 4.0.4 |
| Tests | xunit.runner.visualstudio | 4.0.2 |
| Tests | Microsoft.Extensions.Hosting | 10.0.16 |
| Tests | Microsoft.Extensions.Logging | 10.0.16 |
| Tests | Microsoft.Extensions.TimeProvider.Testing | 10.11.1 |
| Tests | Microsoft.NET.Test.Sdk | 18.13.0 |
| Tests | Microsoft.AspNetCore.Mvc.Testing | 10.0.16 |
| Tests | Testcontainers.PostgreSql, Testcontainers.Kafka | 4.17.0 |

## Security override

JwtBearer 10.0.16 brings in `Microsoft.Bcl.Cryptography` 10.0.2, which has a high-severity denial of
service advisory, [GHSA-jhxf-6qff-p2jg](https://github.com/advisories/GHSA-jhxf-6qff-p2jg). Pinning
10.0.16 cleared the vulnerability audit. Remove the override when JwtBearer no longer needs it.

## Container images

PostgreSQL, Apache Kafka, Kafka UI, Keycloak, OpenTelemetry Collector, Tempo, Prometheus and Grafana.
In use: `postgres:17.12`, `apache/kafka:4.3.2`, `kafbat/kafka-ui:v1.5.1`,
`quay.io/keycloak/keycloak:26.8.4`, `otel/opentelemetry-collector-contrib:0.167.0`, `grafana/tempo:3.1.2`,
`prom/prometheus:v3.17.0`, `grafana/grafana:13.4.1`, `dotnet/sdk:10.0.405-noble` and
`dotnet/aspnet:10.0.16-noble-chiseled-extra`. Each image is pinned to an exact version, never `latest`, in the phase that introduces it.

## Development machine

- .NET 10 SDK and Git.
- Rancher Desktop with the dockerd (moby) engine, from Phase 6 onwards. See [ADR-0016](adr/0016-rancher-desktop.md).

## Source of truth

`Directory.Packages.props` holds the versions the build uses. This page records why they were chosen.
