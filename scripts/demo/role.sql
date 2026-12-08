-- Runtime role for the application. It is NOT a superuser and does NOT bypass RLS, so the
-- tenant policy is enforced. Provisioning and the demo seed keep using the owner role.
--
--   psql -v ON_ERROR_STOP=1 -f scripts/demo/role.sql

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

alter default privileges in schema public grant select, insert, update, delete on tables to cantera_app;
alter default privileges in schema public grant usage, select on sequences to cantera_app;
