#!/bin/bash
# Checks a running system from the outside, as a user would: log in, create a greeting, read it back.
# Behaviour during failures is covered by tests/EndToEnd.Tests.
set -euo pipefail

greetings=http://127.0.0.1:5100/api/v1/greetings
login=http://127.0.0.1:8085/realms/helloworld/protocol/openid-connect/token

fail() { echo "FAILED: $1" >&2; exit 1; }
# Prints the first text value of a JSON property.
property() { sed -nE "s/.*\"$1\":\"([^\"]+)\".*/\1/p"; }

token=$(curl -fsS "$login" -d grant_type=password -d client_id=greetings-local -d username=alice \
  -d password=local-dev-only -d "scope=greetings:read greetings:write" | property access_token)
[ -n "$token" ] || fail "no access token"

status=$(curl -s -o /dev/null -w '%{http_code}' "$greetings")
[ "$status" = 401 ] || fail "a request without a token got $status, not 401"

# "e" followed by a combining accent. The service must store it as one character, which needs the
# Unicode library that the smallest .NET images leave out.
created=$(curl -fsS "$greetings" -H "Authorization: Bearer $token" -H "Content-Type: application/json" \
  -d '{"message":"Cafe\u0301 '"$RANDOM"'","language":"fr"}')
id=$(property id <<< "$created")
[ -n "$id" ] || fail "no greeting was created"

for _ in $(seq 30); do
  if read=$(curl -fsS "$greetings/$id" -H "Authorization: Bearer $token" 2> /dev/null); then
    [[ $read == *$'Caf\xc3\xa9 '* ]] || fail "the text was not normalized: $read"
    echo "OK: greeting $id was created and can be read"
    exit 0
  fi
  sleep 1
done
fail "greeting $id did not become readable within 30 seconds"
