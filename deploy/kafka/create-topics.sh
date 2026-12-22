#!/bin/bash
# Creates topics explicitly. Automatic creation is off, so a misspelled name fails instead of
# silently creating a topic with the wrong settings.
set -euo pipefail

# Compaction keeps the latest event for each greeting, enough to rebuild the read model. Seven days
# must pass first, so consumers that fall behind still see every event. See ADR-0005.
/opt/kafka/bin/kafka-topics.sh --bootstrap-server "$KAFKA_SERVERS" --create --if-not-exists \
  --topic greetings.greeting.events.v1 \
  --partitions 6 \
  --replication-factor 1 \
  --config cleanup.policy=compact \
  --config min.compaction.lag.ms=604800000

# One dead letter topic per consumer group, kept for two weeks so there is time to investigate.
for group in greetings-projector greetings-notifications; do
  /opt/kafka/bin/kafka-topics.sh --bootstrap-server "$KAFKA_SERVERS" --create --if-not-exists \
    --topic "greetings.greeting.events.v1.$group.dlt" \
    --partitions 1 \
    --replication-factor 1 \
    --config retention.ms=1209600000
done
