-- Disposable, empty Postgres only. Emulate the request identity supplied by PostgREST.
begin;
create role anon;
create role authenticated;
create schema auth;
create table auth.users(id uuid primary key);
insert into auth.users values ('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'),('bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb');
create function auth.uid() returns uuid language sql stable as
$$ select nullif(current_setting('request.uid',true),'')::uuid $$;
create function auth.jwt() returns jsonb language sql stable as
$$ select coalesce(nullif(current_setting('request.claims',true),''),'{}')::jsonb $$;
