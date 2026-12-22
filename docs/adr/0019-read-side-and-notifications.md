# ADR-0019: Read side and notifications

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
ADR-0003 and ADR-0007 decided who owns the read model and how consumers stay idempotent. This record
covers how the projector, Query API and Notification Service are built.

## Decision

### Two kinds of idempotency
| | Projector | Notification Service |
|---|---|---|
| Effect | Overwrites a row | Sends a message, which cannot be undone |
| Rule | Apply only a higher `AggregateVersion` | Handle each `EventId` once |
| Late events | Ignored | Still sent, because each change matters |

The projector compares and writes in one SQL statement, so two consumers cannot overwrite each other
during a rebalance. Deleted greetings leave a tombstone with a version and no content.

The Notification Service sends first and records afterwards. A crash in between sends again with the
same idempotency key. Recording first could lose the notification instead.

### Old notifications
The topic keeps the latest event of every greeting forever. A new or reset consumer group would
notify people about all of history, so events older than seven days are skipped.

### Which failures count against an event
Only invalid data and broken constraints do. Every other database error is treated as an outage,
including a missing table or a wrong password. Healthy events then wait instead of filling the dead
letter topic.

### Queries
- Lists page by position (time and ID), not by row number. Late pages cost the same as early ones,
  and new greetings do not shift the rest.
- The page size is at most 100. There is no total count, because it would scan the whole table.
- Statistics are counted on request.
- `GET` returns the version as an `ETag`, ready for `If-Match`.
- The Query API's database account can only read.

### Shared hosting code
`ServiceDefaults` arrives now instead of in Phase 12, because three services need the same token
validation, health endpoints and settings checks.

## Alternatives
- **Page numbers:** simpler and allow jumping to a page, but get slower and can repeat rows.
- **Stored counters for statistics:** fast, but a duplicate or late event could make them wrong.
- **An inbox in the projector too:** removes duplicates, but not late events.

## Consequences
- A greeting is not readable immediately after it is created.
- While a client pages by `updatedAt`, a greeting that changes can appear twice or not at all.
- Tombstones and notification records are never deleted. Notification records may be removed once they
  are older than seven days.
- The read model can be rebuilt from Kafka. See the [read model runbook](../operations/read-model.md).
- After a database restart, the first request on each old connection fails with 500. Phase 10 adds retries.
