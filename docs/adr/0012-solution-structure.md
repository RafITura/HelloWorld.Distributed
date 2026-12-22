# ADR-0012: One repository, layered only where rules exist

- **Status:** Proposed
- **Date:** 2026-12-22

## Context
Five deployables could each have four Clean Architecture layers. That would create about twenty
projects, many of them holding a single class.

## Decision
- Keep all services in one repository and one solution.
- Split only the Command Service into Domain, Application, Infrastructure and Api. It is the only
  service with business rules to protect.
- Use one project each for the Gateway, Query API, Projector and Notification Service. The two
  read-side deployables also share a persistence project, because they share one database owner.
- Limit shared code to event contracts, Kafka plumbing and hosting defaults. Shared code never
  contains business rules.
- Create a project only in the phase that gives it something to do.
- Enforce the rules with tests that read the project files.

## Dependency rules
1. Domain references no project and no package.
2. Application references Domain only.
3. Infrastructure references Application and Domain.
4. Api is the composition root and may reference every layer of its own service.
5. A service never references another service. It may reference `src/Shared`.
6. Shared projects never reference a service.

## Alternatives
- **Four layers everywhere:** consistent, but mostly ceremony.
- **One repository per service:** suits independent teams. Here, one feature would need several
  coordinated pull requests.
- **Contracts copied into each consumer:** stronger independence, but duplication can drift unnoticed.
- **Assembly inspection for the tests:** the compiler drops unused references, so a forbidden
  reference would pass until someone used it. Project files show it immediately.

## Consequences
- A shared contracts project couples builds, not deployments. Services still run different versions
  side by side, so the compatibility rules in ADR-0005 remain necessary.
- Services are structured differently on purpose, which needs explaining to new contributors.
- The tests cover direct references. They do not detect misuse inside an allowed dependency.
