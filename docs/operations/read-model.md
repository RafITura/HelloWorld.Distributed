# Read model runbook

## Is it up to date?

```shell
docker compose -f deploy/compose.yaml exec kafka /opt/kafka/bin/kafka-consumer-groups.sh --bootstrap-server 127.0.0.1:9092 --group greetings-projector --describe
```

`LAG` is the number of events that are not applied yet. It should return to zero within seconds.

## A partition is stuck

The projector log says why:

| Log message | Meaning | Action |
|---|---|---|
| `Temporary failure` | The database is unavailable or misconfigured | Repair it. The projector continues by itself |
| `Consumer is outdated` | An event is newer than this projector | Deploy a projector that supports it |
| `Moved the event` | The event could not be applied | Inspect the dead letter topic, fix the cause, then rebuild |

Dead letter topics are named `greetings.greeting.events.v1.<consumer group>.dlt`. Browse them in Kafka UI.

## Rebuild

Do this after a projection bug or a schema change. Kafka keeps the latest event of every greeting, so
nothing else is needed. Readers see missing greetings until it finishes.

1. Stop every projector. Kafka refuses to reset a group that is in use.
2. In `read_db`, run `TRUNCATE greetings;`.
3. Move the group back to the start:

   ```shell
   docker compose -f deploy/compose.yaml exec kafka /opt/kafka/bin/kafka-consumer-groups.sh --bootstrap-server 127.0.0.1:9092 --group greetings-projector --topic greetings.greeting.events.v1 --reset-offsets --to-earliest --execute
   ```

4. Start the projector.

Do not reset `greetings-notifications`. It has nothing to rebuild.
