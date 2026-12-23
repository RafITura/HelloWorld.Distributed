# ADR-0023: Service containers

- **Status:** Proposed
- **Date:** 2026-12-23

## Context
The services ran only from source. A visitor needed the .NET SDK, three migration commands and five
terminals to see the system work.

## Decision

### Images
- One `Dockerfile` builds all five services. They share a build stage, so shared code compiles once.
- The base is Microsoft's **chiseled** image: no shell, no package manager, and not root. An attacker who
  gets in finds no tools.
- We use its "extra" variant, about 56 MB larger, because it has the Unicode library. Without it,
  normalizing text **silently does nothing**, and greetings that look the same are stored differently.
- Such an image has no `curl`, so a service checks its own health with a `healthcheck` argument.

### Migrations
- Each database has two accounts. The **owner** may change tables and is used only by migrations. The
  **service account** may only change data. A break-in through the API cannot drop a table.
- Migrations run once, in their own container, before the service starts. If one fails, the service does
  not start. Exit code 139 is how .NET ends after any unhandled error in a container. The log gives the reason.

### Running
- Containers have a read-only disk, no special rights and a memory limit.
- A crashed service restarts. An unhealthy one does not, because a restart cannot repair its database.
- Start order covers only what a service cannot do without: its tables and topics. Everything else may be
  missing at first, as during any outage.
- Only the gateway can be reached from the machine.

### Testing
The end-to-end tests still run plain processes, which [ADR-0021](0021-end-to-end-tests.md) expected to
change here. Killing a process shows the same behaviour with or without a container, and runs faster.
What containers add is packaging and wiring, so CI builds the real images, starts the Compose file and
runs `deploy/smoke-test.sh` against it.

## Alternatives
- **Images built by the .NET SDK, without a Dockerfile:** less to maintain, but Compose cannot build them.
- **Alpine images:** small, but they use another C library, which the Kafka client supports less well.
- **Smallest image for services without text rules:** saves 56 MB each, but invites the same silent bug later.

## Consequences
- Nobody can open a shell in a running service. Use its logs and traces.
- Migrations run while the old version may still be serving, so each must also work with the previous version.
- The passwords in the Compose file are for this machine only. A real deployment needs a secret store.
- Without a collector, a service takes about five seconds to stop, because it tries to send its last telemetry.
