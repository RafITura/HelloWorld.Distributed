# Monitoring runbook

Start it with `docker compose -f deploy/compose.yaml --profile observability up --detach --wait`, then open:

- **Dashboard:** http://localhost:3000
- **Alerts:** http://localhost:9090/alerts

## "I made a change and cannot see it"

Check in this order and stop at the first bad value:

1. **Oldest unpublished change.** Growing means the change is still in the outbox.
2. **Events waiting for consumers.** Growing means the projector is behind or stuck.
3. **Dead letters kept.** Above zero means a consumer may have given up on the change.
4. **Failed requests.** If everything above is fine, the problem is in reading.

For one specific change, open its trace in the table at the bottom of the dashboard. The last step
shows how far it got.

## Alerts

| Alert | Meaning | First step |
|---|---|---|
| OutboxStuck | Changes are saved but do not reach Kafka. Nothing is lost | Check Kafka, then [who is publishing](outbox.md#who-is-publishing) |
| OutboxUnknown | Nobody measures the outbox | Check the Command Service and `command_db` |
| PoisonedEvent | Kafka will never accept an event | [Repair or remove it](outbox.md#poisoned-events) |
| ConsumerStuck | A partition has waiting events but makes no progress | Read that consumer's log. It names the event and the reason |
| DeadLetters | A consumer gave up on an event | Read the dead letter topic in Kafka UI, http://localhost:8088. Its headers give the reason |
| GatewayErrors | Over 5% of requests fail | Open a failed trace. The red step is the cause |
| ServiceSilent | A service stopped sending metrics | Check that it is running |
| MonitoringDown | The collector cannot be reached | Restart it. Until then, no other alert can be trusted |

`ServiceSilent` also fires when you stop a service on purpose. It clears after a day.

## Known issue: a slow restart after Kafka hangs

Seen once, on 2026-12-23. The projector started while Kafka was frozen. Kafka returned after two and a half
minutes, but the projector joined its group only two and a half minutes later. It lost nothing and recovered
alone, and `ConsumerStuck` reported it. Its health check stayed healthy the whole time.

It joined 300 seconds after it started, which is how often the Kafka client refreshes its list of topics.
That is a clue, not a proven cause: about 170 further attempts did not repeat it.

**If it happens again,** restart the consumer. To find the cause, first set `Debug = "cgrp,topic,metadata"` in
`EventConsumer` and look for `postponing join`.

## Find the logs of a trace

Every log line includes the trace ID. Copy it from Grafana and search the service logs for it.
Users can also send the `X-Correlation-Id` from their response, which appears in the logs too.

## Change an alert

Edit `deploy/prometheus/alerts.yml`, add a case to `alerts.test.yml`, then run:

```shell
docker compose -f deploy/compose.yaml run --rm --no-deps --entrypoint promtool prometheus test rules /etc/prometheus/alerts.test.yml
```

## Change the dashboard

Edit it in Grafana, export the JSON over `deploy/grafana/dashboards/greetings.json`, then restart Grafana:

```shell
docker compose -f deploy/compose.yaml restart grafana
```
