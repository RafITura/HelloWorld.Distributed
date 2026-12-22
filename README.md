# HelloWorld.Distributed

A Hello World with the engineering of a distributed system: CQRS, Kafka, a transactional outbox and
failure recovery, built around a deliberately trivial domain.

**In production, this should be one service with one database.** It is distributed to demonstrate the
techniques, and [ADR-0001](docs/adr/0001-microservices-for-demonstration.md) says so plainly.

## Status

In progress. The Command Service stores greetings in PostgreSQL and publishes events to Kafka
through a transactional outbox, so no event is lost when Kafka is down. The read side comes next.

## Run it

Requires the .NET 10 SDK and [Rancher Desktop](https://rancherdesktop.io) with the **dockerd (moby)** engine. Kubernetes is
not needed and can be switched off. Any other Docker-compatible engine also works.

Start PostgreSQL and Kafka, create the tables, then start the service:

```shell
docker compose -f deploy/compose.yaml up --detach --wait
```

```shell
dotnet run --project src/CommandService/CommandService.Api -- migrate
```

```shell
dotnet run --project src/CommandService/CommandService.Api
```

Create a development token, which is signed with a key stored only on your machine:

```shell
dotnet user-jwts create --project src/CommandService/CommandService.Api --name alice --audience greetings-api --scope greetings:write --output token
```

Create a greeting, replacing `<token>`:

```shell
curl -i http://localhost:5101/api/v1/greetings -H "Authorization: Bearer <token>" -H "Content-Type: application/json" -d '{"message":"Hello","language":"en-GB"}'
```

The OpenAPI document is at `http://localhost:5101/openapi/v1.json`. Browse topics and events in Kafka UI at
`http://localhost:8088`.

Do not commit `appsettings.Development.json` after `dotnet user-jwts remove` or `clear`. Those commands
delete the token settings from it.

## Test it

```shell
dotnet test
```

Integration tests start their own PostgreSQL and Kafka containers. To use an existing PostgreSQL instead, set
`GREETINGS_TEST_POSTGRES` to an administrator connection string. Each run creates and drops its own
database.

On Windows, clone to a short path such as `C:\src`. Long paths stop the test programs from starting.

## Documentation

- [Architecture overview](docs/architecture/overview.md)
- [Solution structure](docs/architecture/solution-structure.md)
- [Architecture decisions](docs/adr/README.md)
- [Technology baseline](docs/technology-baseline.md)
- [Outbox runbook](docs/operations/outbox.md)
