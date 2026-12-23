# Contributing

You need the .NET 10 SDK, Git, and [Rancher Desktop](https://rancherdesktop.io) or another Docker-compatible engine.

## Run the services from source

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

## Submit a change

1. Create a branch from `main`.
2. Write a test that fails without your change.
3. Format the code with `dotnet format`. Warnings count as errors.
4. Record significant decisions as an [ADR](docs/adr/README.md). Accepted records are not rewritten: a new one
   replaces them.
5. Open a pull request. All checks must pass.

Some changes need extra care:

- **Database:** a migration must also work with the previous version, which keeps running during a release.
- **Events:** consumers may read old events at any time. Add fields, but never rename or remove them. Anything else
  needs a new event version.
