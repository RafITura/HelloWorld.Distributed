# Load test

Measures the [quality targets](../../docs/architecture/overview.md#quality-targets) with [k6](https://k6.io) through
the gateway, as a client would. It uses a separate copy of the system, so your local data is not touched.

Both copies use the same ports. Stop the normal one first:

```shell
docker compose -f deploy/compose.yaml --profile services --profile observability stop
```

Start the copy. It lifts the limits per user, because one user sends every request:

```shell
docker compose -p helloworld-load -f deploy/compose.yaml -f tests/Load/compose.yaml --profile services up --build --detach --wait
```

Run the test, which takes a minute. It fails if a target is missed:

```shell
docker compose -p helloworld-load -f deploy/compose.yaml -f tests/Load/compose.yaml --profile services run --rm --no-deps load-test
```

Add `-e WRITES=200 -e READS=800` after `--rm` for four times the load. Refusals are expected there.

Delete the copy and its data:

```shell
docker compose -p helloworld-load -f deploy/compose.yaml -f tests/Load/compose.yaml --profile services down --volumes
```

## Reading the result

- `http_req_duration` shows writes and reads separately. `visible_after` is the time until a new greeting can be read.
- Any `dropped_iterations` mean that the system did not keep up with the planned load.
- Results are only comparable on the same machine. k6 runs next to the services and takes some of its power.
- CI does not run this test. Shared build machines vary too much for time limits to mean anything.
