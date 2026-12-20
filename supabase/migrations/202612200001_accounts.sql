-- Only the two RPCs are exposed to the desktop. The user ID always comes
-- from the authenticated request and is never accepted as an RPC parameter.
create schema if not exists ckytodo_private;
revoke all on schema ckytodo_private from public, anon, authenticated;

create table if not exists ckytodo_private.planners (
    owner_id uuid primary key references auth.users(id) on delete cascade,
    revision bigint not null check (revision > 0),
    document text not null check (octet_length(document) between 1 and 8388608),
    updated_at timestamptz not null default now()
);
alter table ckytodo_private.planners enable row level security;
revoke all on ckytodo_private.planners from public, anon, authenticated;

create or replace function public.ckytodo_read()
returns jsonb language plpgsql stable security definer set search_path = ''
as $$
declare
    uid uuid := auth.uid();
    snapshot jsonb;
begin
    if uid is null or coalesce(auth.jwt()->>'is_anonymous','false') <> 'false' then
        raise insufficient_privilege;
    end if;
    select jsonb_build_object('revision', p.revision, 'xml', p.document)
        into snapshot from ckytodo_private.planners as p where p.owner_id = uid;
    return coalesce(snapshot, '{"revision":0,"xml":null}'::jsonb);
end;
$$;

create or replace function public.ckytodo_write(expected_revision bigint, document text)
returns bigint language plpgsql security definer set search_path = ''
as $$
declare
    uid uuid := auth.uid();
    new_revision bigint;
begin
    if uid is null or coalesce(auth.jwt()->>'is_anonymous','false') <> 'false' then
        raise insufficient_privilege;
    end if;
    if $1 is null or $1 < 0 or $2 is null or octet_length($2) not between 1 and 8388608 then
        raise invalid_parameter_value;
    end if;
    if $1 = 0 then
        insert into ckytodo_private.planners(owner_id, revision, document)
        values(uid, 1, $2) on conflict (owner_id) do nothing
        returning revision into new_revision;
    else
        update ckytodo_private.planners as p
           set document = $2, revision = p.revision + 1, updated_at = now()
         where p.owner_id = uid and p.revision = $1
        returning p.revision into new_revision;
    end if;
    return coalesce(new_revision, -1);
end;
$$;

revoke all on function public.ckytodo_read() from public, anon, authenticated;
revoke all on function public.ckytodo_write(bigint,text) from public, anon, authenticated;
grant execute on function public.ckytodo_read() to authenticated;
grant execute on function public.ckytodo_write(bigint,text) to authenticated;
