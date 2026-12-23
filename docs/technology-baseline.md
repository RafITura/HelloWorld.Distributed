# Technology baseline

What the project uses and why some versions are held back. The versions themselves are in
`Directory.Packages.props` (packages), `Dockerfile` and `deploy/compose.yaml` (images). Dependabot proposes updates
every week.

| Purpose | Package |
|---|---|
| CQRS dispatch | MediatR |
| Logging interface | Microsoft.Extensions.Logging.Abstractions |
| Validation | FluentValidation.DependencyInjectionExtensions |
| Kafka client | Confluent.Kafka |
| ORM | Microsoft.EntityFrameworkCore, .Design |
| PostgreSQL provider | Npgsql.EntityFrameworkCore.PostgreSQL |
| Database health check | Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore |
| Background work | Microsoft.Extensions.Hosting.Abstractions |
| Migrations tool | dotnet-ef |
| Gateway | Yarp.ReverseProxy |
| Authentication | Microsoft.AspNetCore.Authentication.JwtBearer |
| Security override | Microsoft.Bcl.Cryptography |
| OpenAPI | Microsoft.AspNetCore.OpenApi |
| HTTP resilience (Polly) | Microsoft.Extensions.Http.Resilience |
| Logging | Serilog.AspNetCore |
| Telemetry | OpenTelemetry.Extensions.Hosting |
| Telemetry | OpenTelemetry.Instrumentation.AspNetCore |
| Telemetry | OpenTelemetry.Exporter.OpenTelemetryProtocol |
| Tests | xunit.v3.mtp-off |
| Tests | xunit.runner.visualstudio |
| Tests | Microsoft.Extensions.Hosting |
| Tests | Microsoft.Extensions.Logging |
| Tests | Microsoft.Extensions.TimeProvider.Testing |
| Tests | Microsoft.NET.Test.Sdk |
| Tests | Microsoft.AspNetCore.Mvc.Testing |
| Tests | Testcontainers.PostgreSql, Testcontainers.Kafka |
| Load test | k6, as a container |

## Security override

JwtBearer 10.0.16 brings in `Microsoft.Bcl.Cryptography` 10.0.2, which has a high-severity denial of
service advisory, [GHSA-jhxf-6qff-p2jg](https://github.com/advisories/GHSA-jhxf-6qff-p2jg). Pinning
10.0.16 cleared the vulnerability audit. Remove the override when JwtBearer no longer needs it.

## Held back

| What | Why |
|---|---|
| MediatR below 13 | The licence changed. See [ADR-0008](adr/0008-pin-mediatr-12.md) |
| .NET, ASP.NET Core, EF Core and Npgsql on 10 | The long-term support release. They move together, by hand |
| PostgreSQL on 17 | A new major version cannot read the old data files without a migration |

## Container images

PostgreSQL, Apache Kafka, Kafka UI, Keycloak, OpenTelemetry Collector, Tempo, Prometheus and Grafana. Each is
pinned to an exact version, never `latest`. The tests read the same versions from the Compose file.

## Development machine

- .NET 10 SDK and Git.
- Rancher Desktop with the dockerd (moby) engine. See [ADR-0016](adr/0016-rancher-desktop.md).
