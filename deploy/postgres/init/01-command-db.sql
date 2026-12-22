-- Runs once, when the data volume is first created. Passwords here are for local development only.
CREATE ROLE command_service LOGIN PASSWORD 'local-dev-only';
CREATE DATABASE command_db OWNER command_service;

-- By default every role can connect to every database. Only the owner should reach this one.
REVOKE CONNECT ON DATABASE command_db FROM PUBLIC;
