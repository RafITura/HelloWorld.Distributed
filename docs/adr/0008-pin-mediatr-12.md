# ADR-0008: Pin MediatR to 12.5.0

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
From v13, MediatR is dual-licensed under RPL-1.5 or a commercial licence, with a
[free community edition](https://www.jimmybogard.com/automapper-and-mediatr-commercial-editions-launch-today/)
for eligible users. Version 12.5.0 is Apache-2.0.

## Decision
Use MediatR 12.5.0 for commands, queries and pipeline behaviours: logging, validation and
transactions. Exclude it from automatic major updates. Do not use its notifications for integration
events, because they are in-process and not durable.

## Alternatives
- **Current MediatR:** maintained, but every user of the repository must consider licensing.
- **Our own dispatcher:** few lines of code, but less familiar to reviewers.

## Consequences
- Future fixes are not guaranteed. Handlers stay thin so the library can be replaced.
