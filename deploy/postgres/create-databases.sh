#!/bin/bash
# Creates each service's database and roles. Runs on every start and skips what exists, so adding a
# service does not require deleting local data. Passwords here are for local development only.
set -euo pipefail

create_role() {
  psql -v ON_ERROR_STOP=1 -v role="$1" <<'SQL'
SELECT format('CREATE ROLE %I LOGIN PASSWORD %L', :'role', 'local-dev-only')
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = :'role') \gexec
SQL
}

create_database() {
  psql -v ON_ERROR_STOP=1 -v name="$1" -v owner="$2" <<'SQL'
SELECT format('CREATE DATABASE %I OWNER %I', :'name', :'owner')
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = :'name') \gexec

-- By default every role can connect to every database.
REVOKE CONNECT ON DATABASE :"name" FROM PUBLIC;
SQL
}

create_role command_service
create_database command_db command_service

# The projector owns the read model. The Query API can only read it.
create_role read_side_projector
create_role read_side_query
create_database read_db read_side_projector
psql -v ON_ERROR_STOP=1 -d read_db <<'SQL'
GRANT CONNECT ON DATABASE read_db TO read_side_query;
ALTER DEFAULT PRIVILEGES FOR ROLE read_side_projector IN SCHEMA public GRANT SELECT ON TABLES TO read_side_query;
SQL

create_role notification_service
create_database notification_db notification_service
