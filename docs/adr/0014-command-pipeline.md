# ADR-0014: Command handlers and pipeline behaviours

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
Phase 4 put all write use cases in one `GreetingService`. Logging, validation and, from Phase 6,
transactions would have to be repeated in each method.

## Decision
- Each use case has one file holding its command, validator and handler.
- Every command passes through the same steps: **logging, then validation, then the handler**. A
  transaction step joins in Phase 6.
- Logging is outermost so that rejected commands are recorded too. It records the command name,
  outcome and duration, never the content or the user.
- Commands may return the new state. A strict reading of CQRS returns nothing, but the client needs
  the version for its next change, and the read model may not have caught up.
- Handlers return `GreetingDetails`, never the aggregate.
- Queries arrive with the read side in Phase 9. The Command Service will not contain any.

### Where validation lives
Rules belong to the domain types. FluentValidation asks those types through `TryCreate` and collects
every error, so a rule is never written twice. The handler still uses `Create`, so an invalid greeting
cannot exist even if the validation step is missing.

## Alternatives
- **Keep `GreetingService`:** perfectly adequate for three use cases. The pipeline pays off when
  shared steps grow.
- **Rules written in FluentValidation:** familiar, but they duplicate the domain or leave it unprotected.
- **ASP.NET Core endpoint filters:** no library needed, but work outside HTTP would bypass them.

## When CQRS is unnecessary
Use plain CRUD when reads and writes share the same shape, scale and rules, which covers most
applications. Handlers alone are cheap. Separate databases are the expensive step, because they bring
eventual consistency.

## Consequences
- "Go to definition" on `Send` does not lead to the handler. One file per use case makes up for it.
- Behaviour order is significant and set in `ApplicationServices`. Tests cover it.
- Valid input is parsed twice, once by the validator and once by the handler. The cost is negligible.
