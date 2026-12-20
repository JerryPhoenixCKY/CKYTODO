set local role anon;
do $$
begin
    begin perform public.ckytodo_read(); raise exception 'anonymous read accepted';
    exception when insufficient_privilege then null; end;
    begin perform public.ckytodo_write(0,'x'); raise exception 'anonymous write accepted';
    exception when insufficient_privilege then null; end;
end;
$$;
set local role authenticated;
do $$
begin
    begin perform public.ckytodo_read(); raise exception 'unidentified read accepted';
    exception when insufficient_privilege then null; end;
    perform set_config('request.uid','aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',true);
    perform set_config('request.claims','{"is_anonymous":true}',true);
    begin perform public.ckytodo_write(0,'x'); raise exception 'anonymous session accepted';
    exception when insufficient_privilege then null; end;
    perform set_config('request.claims','{}',true);
    if public.ckytodo_read() <> '{"revision":0,"xml":null}'::jsonb then raise exception 'not empty'; end if;
    if public.ckytodo_write(0,'<A/>') <> 1 then raise exception 'initial save'; end if;
    if public.ckytodo_write(0,'stale') <> -1 then raise exception 'reused creation'; end if;
    if public.ckytodo_write(1,'<A2/>') <> 2 then raise exception 'update'; end if;
    if public.ckytodo_write(1,'stale') <> -1 then raise exception 'stale update'; end if;
    begin perform public.ckytodo_write(2, repeat('字',2796203)); raise exception 'oversize accepted';
    exception when invalid_parameter_value then null; end;
    begin perform count(*) from ckytodo_private.planners; raise exception 'table exposed';
    exception when insufficient_privilege then null; end;
    perform set_config('request.uid','bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',true);
    if public.ckytodo_read() <> '{"revision":0,"xml":null}'::jsonb then raise exception 'cross-account read'; end if;
    if public.ckytodo_write(2,'other') <> -1 then raise exception 'cross-account write'; end if;
    if public.ckytodo_write(0,'<B/>') <> 1 then raise exception 'independent creation'; end if;
    perform set_config('request.uid','aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',true);
    if public.ckytodo_read() <> '{"revision":2,"xml":"<A2/>"}'::jsonb then raise exception 'other data changed'; end if;
end;
$$;
reset role;
delete from auth.users where id = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
do $$ begin
    if (select count(*) from ckytodo_private.planners) <> 1 then raise exception 'account removal did not cascade'; end if;
end; $$;
rollback;
