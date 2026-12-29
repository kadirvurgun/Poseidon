-- INF-01 (security hardening 25.12.2026): the API connects as the least-privilege login role poseidon_app, never as the
-- bootstrap superuser 'poseidon' (POSTGRES_USER), which stays the owner of every object and the role of the migrator only.
-- Applied by 'python3 manage.py db-roles' as 'poseidon' after every migration (deploy.sh), so the tables of a new migration get
-- their grants before the API starts. There are deliberately NO default privileges: a table created by a migration that ran
-- without this script stays closed to the API (fails closed) instead of being opened with UPDATE/DELETE on an audit table.
-- Idempotent: every run revokes the role's table/sequence rights and grants exactly the set below again.
-- The PASSWORD placeholder below is replaced by a SCRAM-SHA-256 verifier computed by manage.py: the password itself is
-- never sent to the server, so it cannot appear in a server log or in pg_stat_activity.
-- Rights of poseidon_app:
--   * LOGIN only: NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS, no role membership (pg_read_server_files,
--     pg_execute_server_program ...), so no COPY ... PROGRAM, no DDL, no ALTER TABLE ... DISABLE TRIGGER (owner only).
--   * CONNECT on this database only; PUBLIC loses CONNECT/TEMPORARY on every other database (an old 'keycloak' database is
--     owned by its own role and keeps working for it).
--   * USAGE on every application schema, never CREATE; PUBLIC loses CREATE on them too.
--   * SELECT, INSERT, UPDATE, DELETE on the tables; never TRUNCATE, REFERENCES or TRIGGER.
--   * audit schema (AuditEvents, SecurityEvents): SELECT and INSERT only (append-only at the privilege level too).
--   * __EFMigrationsHistory: SELECT only.
--   * USAGE, SELECT on sequences.
BEGIN;
SET LOCAL log_statement = 'none';
SET LOCAL log_min_error_statement = 'panic';
DO $roles$
DECLARE
  r record;
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'poseidon_app') THEN
    CREATE ROLE poseidon_app LOGIN;
  END IF;
  -- No inherited powers: a membership given by hand is taken away again.
  FOR r IN SELECT g.rolname FROM pg_auth_members m JOIN pg_roles g ON g.oid = m.roleid JOIN pg_roles u ON u.oid = m.member
           WHERE u.rolname = 'poseidon_app' LOOP
    EXECUTE format('REVOKE %I FROM poseidon_app', r.rolname);
  END LOOP;
END
$roles$;
ALTER ROLE poseidon_app WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS
  PASSWORD '__POSEIDON_APP_VERIFIER__';
DO $grants$
DECLARE
  d record;
  s record;
  t record;
BEGIN
  EXECUTE format('REVOKE ALL ON DATABASE %I FROM PUBLIC', current_database());
  EXECUTE format('REVOKE ALL ON DATABASE %I FROM poseidon_app', current_database());
  EXECUTE format('GRANT CONNECT ON DATABASE %I TO poseidon_app', current_database());
  FOR d IN SELECT datname FROM pg_database WHERE datname <> current_database() AND NOT datistemplate LOOP
    EXECUTE format('REVOKE CONNECT, TEMPORARY ON DATABASE %I FROM PUBLIC', d.datname);
    EXECUTE format('REVOKE ALL ON DATABASE %I FROM poseidon_app', d.datname);
  END LOOP;
  FOR s IN SELECT n.nspname FROM pg_namespace n
           WHERE n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\_%' LOOP
    EXECUTE format('REVOKE CREATE ON SCHEMA %I FROM PUBLIC', s.nspname);
    EXECUTE format('REVOKE ALL ON SCHEMA %I FROM poseidon_app', s.nspname);
    EXECUTE format('GRANT USAGE ON SCHEMA %I TO poseidon_app', s.nspname);
    EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA %I FROM poseidon_app', s.nspname);
    EXECUTE format('REVOKE ALL ON ALL SEQUENCES IN SCHEMA %I FROM poseidon_app', s.nspname);
    IF s.nspname = 'audit' THEN
      EXECUTE format('GRANT SELECT, INSERT ON ALL TABLES IN SCHEMA %I TO poseidon_app', s.nspname);
    ELSE
      EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO poseidon_app', s.nspname);
    END IF;
    EXECUTE format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA %I TO poseidon_app', s.nspname);
  END LOOP;
  FOR t IN SELECT schemaname, tablename FROM pg_tables WHERE tablename = '__EFMigrationsHistory' LOOP
    EXECUTE format('REVOKE INSERT, UPDATE, DELETE ON TABLE %I.%I FROM poseidon_app', t.schemaname, t.tablename);
  END LOOP;
END
$grants$;
COMMIT;
