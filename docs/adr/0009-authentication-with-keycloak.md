# ADR-0009: Authentication with Keycloak and per-service validation

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
The brief requires authentication but names no identity provider.

## Decision
- Keycloak issues OAuth 2.0 access tokens. Its realm is imported from a file in the repository.
- The gateway validates tokens and applies rate limits. Each API validates the token again.
- Scopes are `greetings:read` and `greetings:write`. The owner is the token's `sub` claim and is
  never accepted from the request body.
- Any authenticated user can read greetings. Only the owner can change them.

## Alternatives
- **Validate only at the gateway:** anyone reaching a service directly bypasses security.
- **Locally signed development tokens:** lighter, but does not show a real provider integration.

## Consequences
- Keycloak adds startup time and memory use.
- Cached signing keys let existing tokens work through a short Keycloak outage; new logins fail.
- API tests use a test signing key. Only end-to-end tests run Keycloak.
