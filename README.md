# HelloWorld.Distributed

A Hello World with the engineering of a distributed system: CQRS, Kafka, a transactional outbox and
failure recovery, built around a deliberately trivial domain.

**In production, this should be one service with one database.** It is distributed to demonstrate the
techniques, and [ADR-0001](docs/adr/0001-microservices-for-demonstration.md) says so plainly.

## Status

In progress. The Command Service stores greetings in PostgreSQL and publishes events to Kafka
through a transactional outbox, so no event is lost when Kafka is down. A projector builds a separate
read model for the Query API, and the Notification Service reacts to the same events. The gateway comes next.

## Run it

Requires the .NET 10 SDK and [Rancher Desktop](https://rancherdesktop.io) with the **dockerd (moby)** engine. Kubernetes is
not needed and can be switched off. Any other Docker-compatible engine also works.

Start PostgreSQL and Kafka:

```shell
docker compose -f deploy/compose.yaml up --detach --wait
```

Create the tables:

```shell
dotnet run --project src/CommandService/CommandService.Api -- migrate
```

```shell
dotnet run --project src/ReadSide/ReadSide.Projector -- migrate
```

```shell
dotnet run --project src/NotificationService -- migrate
```

Start each service in its own terminal:

```shell
dotnet run --project src/CommandService/CommandService.Api
```

```shell
dotnet run --project src/ReadSide/ReadSide.Projector
```

```shell
dotnet run --project src/ReadSide/ReadSide.QueryApi
```

```shell
dotnet run --project src/NotificationService
```

Create a development token, which is signed with a key stored only on your machine. It works for both APIs:

```shell
dotnet user-jwts create --project src/CommandService/CommandService.Api --name alice --audience greetings-api --scope "greetings:write greetings:read" --output token
```

Create a greeting, replacing `<token>`:

```shell
curl -i http://localhost:5101/api/v1/greetings -H "Authorization: Bearer <token>" -H "Content-Type: application/json" -d '{"message":"Hello","language":"en-GB"}'
```

Read it back from the other side. It usually appears within a second:

```shell
curl -i http://localhost:5102/api/v1/greetings -H "Authorization: Bearer <token>"
```

The OpenAPI documents are at `/openapi/v1.json` on ports 5101 and 5102. Browse topics and events in Kafka UI at
`http://localhost:8088`.

Do not commit `appsettings.Development.json` after `dotnet user-jwts remove` or `clear`. Those commands
delete the token settings from it.

## Test it

```shell
dotnet test
```

Integration tests start their own PostgreSQL and Kafka containers. To use an existing PostgreSQL instead, set
`GREETINGS_TEST_POSTGRES` to an administrator connection string. Each run creates and drops its own
databases.

On Windows, clone to a short path such as `C:\src`. Long paths stop the test programs from starting.

## Documentation

- [Architecture overview](docs/architecture/overview.md)
- [Solution structure](docs/architecture/solution-structure.md)
- [Architecture decisions](docs/adr/README.md)
- [Technology baseline](docs/technology-baseline.md)
- [Outbox runbook](docs/operations/outbox.md)
- [Read model runbook](docs/operations/read-model.md)
