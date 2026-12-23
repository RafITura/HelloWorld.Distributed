#!/bin/bash
# Fails if a service image has a high or critical vulnerability that an update would fix. Problems without
# a fix are left out, because a check that nobody can satisfy is soon ignored.
set -euo pipefail

failed=0
for service in gateway command-service query-api projector notification-service; do
  image="${IMAGE_PREFIX:-helloworld}/$service:${IMAGE_TAG:-local}"
  echo "Scanning $image"
  docker compose -f deploy/compose.yaml --profile tools run --rm --no-deps -T image-scanner \
    image --quiet --table-mode detailed --ignore-unfixed --severity HIGH,CRITICAL --exit-code 1 "$image" || failed=1
done
exit "$failed"
