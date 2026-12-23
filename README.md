# HelloWorld.Distributed

A Hello World with the engineering of a distributed system: CQRS, Kafka, a transactional outbox and
failure recovery, built around a deliberately trivial domain.

**In production, this should be one service with one database.** It is distributed to demonstrate the
techniques, and [ADR-0001](docs/adr/0001-microservices-for-demonstration.md) says so plainly.

## Status

In progress. The Command Service stores greetings in PostgreSQL and publishes events to Kafka
through a transactional outbox, so no event is lost when Kafka is down. A projector builds a separate
read model for the Query API, and the Notification Service reacts to the same events. Clients log in with
Keycloak and reach everything through the API Gateway. End-to-end tests stop and kill parts of the system
and check that nothing is lost. Each change can be followed in one trace, and alerts report when changes stop
flowing. Everything runs in containers, and a version tag
publishes them.

## Run it

Requires only [Rancher Desktop](https://rancherdesktop.io) with the **dockerd (moby)** engine. Kubernetes is not needed and
can be switched off. Any other Docker-compatible engine also works.

```shell
docker compose -f deploy/compose.yaml --profile services up --build --detach --wait
```

This builds the services, creates the databases, tables and topics, and starts everything. The first run
downloads several images. Afterwards, the API is at http://localhost:5100.

Log in as `alice` or `bob` and copy the `access_token`, which lasts 15 minutes. The password is only for
this local setup:

```shell
curl http://127.0.0.1:8085/realms/helloworld/protocol/openid-connect/token -d grant_type=password -d client_id=greetings-local -d username=alice -d password=local-dev-only -d "scope=greetings:read greetings:write"
```

Create a greeting through the gateway, replacing `<token>`:

```shell
curl -i http://localhost:5100/api/v1/greetings -H "Authorization: Bearer <token>" -H "Content-Type: application/json" -d '{"message":"Hello","language":"en-GB"}'
```

Read it back. It usually appears within a second:

```shell
curl -i http://localhost:5100/api/v1/greetings -H "Authorization: Bearer <token>"
```

Browse topics and events in Kafka UI at
`http://localhost:8088`, and manage users in Keycloak at `http://127.0.0.1:8085` as `admin` with the same password.

Stop everything and keep the data:

```shell
docker compose -f deploy/compose.yaml --profile services --profile observability stop
```

### Run the services from source

To debug a service, run it outside its container. This requires the .NET 10 SDK. Start only what the services need:

```shell
docker compose -f deploy/compose.yaml up --detach --wait
```

Create or update the tables:

```shell
dotnet run --project src/CommandService/CommandService.Api -- migrate
```

```shell
dotnet run --project src/ReadSide/ReadSide.Projector -- migrate
```

```shell
dotnet run --project src/NotificationService -- migrate
```

Then start each service in its own terminal with `dotnet run --project <folder>`. The folders are
`src/CommandService/CommandService.Api`, `src/ReadSide/ReadSide.Projector`, `src/ReadSide/ReadSide.QueryApi`,
`src/NotificationService` and `src/Gateway`. Stop the containers of the same services first.

The OpenAPI documents are then at `/openapi/v1.json` on ports 5101 and 5102.

## Watch it

Start the monitoring containers:

```shell
docker compose -f deploy/compose.yaml --profile observability up --detach --wait
```

Open the dashboard at http://localhost:3000. The table at the bottom shows recent changes: open one to follow it
from the request through Kafka to each consumer. The [monitoring runbook](docs/operations/monitoring.md) explains
every alert.

## Test it

Everything:

```shell
dotnet test
```

Without the slower end-to-end tests:

```shell
dotnet test --filter "FullyQualifiedName!~EndToEnd"
```

The end-to-end tests run the whole system, and stop or kill parts of it. If one fails, read the service logs
in `tests/EndToEnd.Tests/bin/<configuration>/net10.0/logs`.

Tests start their own PostgreSQL, Kafka and Keycloak containers, so your local data is safe. To use an existing PostgreSQL for
the integration tests, set `GREETINGS_TEST_POSTGRES` to an administrator connection string. Each run creates and drops its own
databases.

On Windows, clone to a short path such as `C:\src`. Long paths stop the test programs from starting.

Check the images for known vulnerabilities:

```shell
bash deploy/scan-images.sh
```

## Documentation

- [Architecture overview](docs/architecture/overview.md)
- [Solution structure](docs/architecture/solution-structure.md)
- [Architecture decisions](docs/adr/README.md)
- [Technology baseline](docs/technology-baseline.md)
- [Outbox runbook](docs/operations/outbox.md)
- [Read model runbook](docs/operations/read-model.md)
- [Monitoring runbook](docs/operations/monitoring.md)
- [Releasing](docs/operations/releasing.md)
