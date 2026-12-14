-- Runtime role for local development, the browser suite and Compose.
--
-- The API and the worker run as this role: NOSUPERUSER and NOBYPASSRLS, so every query goes
-- through the tenant policy instead of around it. Migrations, provisioning and the seed keep
-- using the owner (`cantera`), because they create schema and tenants before a tenant is bound.
--
-- Idempotent. Run it as the owner after the container is ready, or let `scripts/dev-db.ps1`,
-- `docker compose` and `scripts/e2e.sh` do it. The grants on all tables cover a database whose
-- schema already exists; the default privileges cover the migrations that run later.

do $$
begin
  if not exists (select 1 from pg_roles where rolname = 'cantera_app') then
    create role cantera_app login password 'cantera' nosuperuser nobypassrls nocreatedb nocreaterole;
  end if;
end
$$;

grant connect on database cantera to cantera_app;
grant usage on schema public to cantera_app;
grant select, insert, update, delete on all tables in schema public to cantera_app;
grant usage, select on all sequences in schema public to cantera_app;

alter default privileges in schema public
  grant select, insert, update, delete on tables to cantera_app;
alter default privileges in schema public
  grant usage, select on sequences to cantera_app;
