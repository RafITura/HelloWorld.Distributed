# ADR-0016: Rancher Desktop for local containers

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
Local infrastructure and integration tests need containers. Earlier records say "Docker" without
naming a product.

## Decision
Use Rancher Desktop with the **dockerd (moby)** engine. "Docker" elsewhere in this repository means the
Docker API and command line, which that engine provides.

The repository depends only on Compose files and the Docker API, never on Rancher features. CI keeps
using the Docker engine on GitHub's Linux runners.

## Alternatives
- **Docker Desktop:** the most common choice, but larger companies need a paid subscription.
- **Rancher Desktop with containerd:** does not provide the Docker API that
  [Testcontainers requires](https://docs.rancherdesktop.io/how-to-guides/using-testcontainers/).

## Consequences
- Windows still needs WSL 2.
- Choosing the wrong engine breaks the integration tests, so the README names the right one.
- The bundled Kubernetes is not used and can be switched off to save memory.
