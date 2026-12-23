#!/bin/bash
# Creates each service's database and roles. Runs on every start and only adds what is missing, so
# changes here do not require deleting local data. Passwords here are for local development only.
#
# Each database has an owner, used only by migrations, and a service account that can change data but
# not tables.
set -euo pipefail

create_role() {
  psql -v ON_ERROR_STOP=1 -v role="$1" <<'SQL'
SELECT format('CREATE ROLE %I LOGIN PASSWORD %L', :'role', 'local-dev-only')
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = :'role') \gexec
SQL
}

create_database() {
  local name="$1" owner="$2" service="$3"
  create_role "$owner"
  create_role "$service"
  psql -v ON_ERROR_STOP=1 -v name="$name" -v owner="$owner" -v service="$service" <<'SQL'
SELECT format('CREATE DATABASE %I OWNER %I', :'name', :'owner')
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = :'name') \gexec

-- By default every role can connect to every database.
REVOKE CONNECT ON DATABASE :"name" FROM PUBLIC;

\connect :"name"
-- Service accounts owned their tables in earlier versions.
REASSIGN OWNED BY :"service" TO :"owner";

GRANT CONNECT ON DATABASE :"name" TO :"service";
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO :"service";
GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO :"service";
ALTER DEFAULT PRIVILEGES FOR ROLE :"owner" IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO :"service";
ALTER DEFAULT PRIVILEGES FOR ROLE :"owner" IN SCHEMA public GRANT USAGE ON SEQUENCES TO :"service";
SQL
}

create_database command_db command_owner command_service
create_database notification_db notification_owner notification_service
create_database read_db read_side_owner read_side_projector

# The Query API can only read.
create_role read_side_query
psql -v ON_ERROR_STOP=1 -d read_db <<'SQL'
GRANT CONNECT ON DATABASE read_db TO read_side_query;
GRANT SELECT ON ALL TABLES IN SCHEMA public TO read_side_query;
ALTER DEFAULT PRIVILEGES FOR ROLE read_side_owner IN SCHEMA public GRANT SELECT ON TABLES TO read_side_query;
SQL
