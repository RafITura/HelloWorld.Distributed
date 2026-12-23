# ADR-0025: Protection against overload

- **Status:** Proposed
- **Date:** 2026-12-23

## Context
The first load test met its targets at 50 writes and 200 reads per second. At four times that load, the system
collapsed instead of slowing down. At least 20% of requests failed, some answers took 20 seconds, and the Gateway
and the Query API ran out of memory and restarted.

Two causes strengthened each other:
- Each service could open 100 database connections, the driver's default. PostgreSQL allows 100 in total.
- Nothing limited the requests in progress. They waited, used memory and were repeated.

The limits per user (ADR-0020) do not help. Many users can each stay within their limit and still overload the
system together.

## Decision
- The Gateway allows 100 reads and 100 writes in progress. It refuses more **at once** with 503 and
  `Retry-After`. It does not use 429, because the caller did nothing wrong.
- Reads and writes are counted separately, so a flood of reads cannot stop writes.
- Health checks are exempt. Restarting a gateway because it is busy would make the overload worse.
- The Command Service and the Query API each use at most 30 database connections for requests. A request waits up
  to 2 seconds for one.

## Result
| At 200 writes/s and 800 reads/s | Before | After |
|---|---|---|
| Failed or refused | 20 to 77% | 0 to 0.4% |
| Read, 95th percentile | 17 to 19 s | 0.02 to 0.07 s |
| Write, 95th percentile | 12 to 16 s | 0.02 to 0.05 s |
| Runs in which a service crashed | 3 of 3 | 0 of 3 |

Three runs each, on one machine. The slowest "after" run was the only one with 200,000 greetings in the read model.

## Alternatives
- **More connections in PostgreSQL:** only moves the limit. Each connection is a process and uses memory, and more
  of them than the disks and processors can serve make every query slower.
- **PgBouncer:** right for many service instances. It would be one more part to run, and the outbox lock needs a
  direct connection.
- **Letting requests queue at the gateway:** hides short peaks, but in an overload every request waits and most
  are abandoned.
- **More memory:** the services would only fail later.

## Consequences
- Every new instance adds up to 30 connections. Two instances of both services would need 120, so the limits or
  PostgreSQL must be changed before scaling out.
- The numbers suit this machine. Measure again in another environment.
- Limits are per gateway instance, like the limits per user.
- Under overload, notifications fall behind first, by about 10 seconds. None are lost.
