# Outbox runbook

Run these queries against `command_db`.

## Is it keeping up?

```sql
SELECT count(*) AS pending, now() - min(created_at_utc) AS oldest
FROM outbox_messages
WHERE published_at_utc IS NULL;
```

A few rows that are seconds old are normal. If the age keeps growing, Kafka is unavailable or no
instance is publishing.

## Who is publishing?

```sql
SELECT pid, client_addr, backend_start
FROM pg_stat_activity
WHERE application_name = 'outbox-publisher';
```

One row is normal. Standby instances appear only briefly, when they check for the lock.

## Poisoned events

Kafka will never accept these. Later events of the same greeting wait behind them.

```sql
SELECT id, event_id, aggregate_id, event_type, error, poisoned_at_utc
FROM outbox_messages
WHERE poisoned_at_utc IS NOT NULL;
```

**If the cause is fixed**, for example by raising a size limit, send the event again:

```sql
UPDATE outbox_messages SET poisoned_at_utc = NULL, error = NULL WHERE id = <id>;
```

**If it can never be sent**, skip it. Consumers will never see this event. The next event of the same
greeting carries its full state and repairs the read model; if there is none, it stays out of date.

```sql
UPDATE outbox_messages SET poisoned_at_utc = NULL, published_at_utc = now() WHERE id = <id>;
```
