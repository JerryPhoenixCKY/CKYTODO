/* iCalendar civil recurrence and display intervals. The same fixture exercises
   this implementation and the Windows CalendarEngine in tests/calendar. */
(function (host) {
    "use strict";
    const day = 86400000, weekDays = ["SU","MO","TU","WE","TH","FR","SA"];
    const cache = new Map(), zones = new Map();
    const message = (zh, en) => host.CKHost?.language === "en" ? en : zh;
    const fail = (zh, en) => { throw new Error(message(zh, en)); };
    const civil = (y,m,d,h=0,i=0,s=0) => Date.UTC(y,m-1,d,h,i,s);
    const midnight = wall => Math.floor(wall/day)*day;
    const civilLocal = date => civil(date.getFullYear(),date.getMonth()+1,date.getDate(),date.getHours(),date.getMinutes(),date.getSeconds());
    function localAt(wall) {
        const d = new Date(wall);
        return new Date(d.getUTCFullYear(),d.getUTCMonth(),d.getUTCDate(),d.getUTCHours(),d.getUTCMinutes(),d.getUTCSeconds()).getTime();
    }
    function zoneFor(id,aliases) {
        const original = id;
        const definition = aliases.get(id);
        if (definition && typeof definition === "object") return definition;
        id = definition || id;
        const paths = [id,original];
        for (const name of [id, original]) {
            const tail = name.match(/(?:^|\/)((?:Africa|America|Antarctica|Arctic|Asia|Atlantic|Australia|Europe|Indian|Pacific|Etc)\/.+)$/);
            if (tail) paths.push(tail[1]);
        }
        for (let candidate of paths) {
            const map = host.CKWindowsZones;
            if (map && Object.prototype.hasOwnProperty.call(map,candidate)) candidate = map[candidate];
            if (zones.has(candidate)) return zones.get(candidate);
            try {
                const format = new Intl.DateTimeFormat("en-GB-u-ca-gregory-nu-latn", {timeZone:candidate, year:"numeric",month:"numeric",day:"numeric",
                    hour:"numeric",minute:"numeric",second:"numeric",hourCycle:"h23"});
                const z = {format, offsets:new Map()};
                if (zones.size >= 256) zones.clear();
                zones.set(candidate,z); return z;
            } catch (_) { /* Try the next interoperable identifier. */ }
        }
        fail("日历包含无法识别的时区。", "The calendar uses an unknown time zone.");
    }
    function zoneWall(z,instant) {
        const p = {};
        for (const part of z.format.formatToParts(instant)) if (part.type !== "literal") p[part.type] = Number(part.value);
        return civil(p.year,p.month,p.day,p.hour%24,p.minute,p.second);
    }
    function instant(stamp,wall=stamp.wall) {
        if (stamp.zone === "UTC") return wall;
        if (!stamp.zone) return localAt(wall);
        if (stamp.zone.fixedOffset != null) return wall-stamp.zone.fixedOffset;
        const z = stamp.zone, key = midnight(wall);
        let offsets = z.offsets.get(key);
        if (!offsets) {
            const early = key-2*day, late = key+2*day;
            offsets = [zoneWall(z,early)-early,zoneWall(z,late)-late];
            if (z.offsets.size >= 2048) z.offsets.clear();
            z.offsets.set(key,offsets);
        }
        if (offsets[0] === offsets[1]) return wall-offsets[0];
        const options = offsets.map(offset => wall-offset).filter(value => zoneWall(z,value) === wall);
        // The earlier instant wins during a fold. A gap uses the pre-transition offset.
        return options.length ? Math.min(...options) : wall-offsets[0];
    }
    function missingTime(stamp,wall) {
        if (stamp.allDay || stamp.zone==="UTC" || stamp.zone?.fixedOffset!=null) return false;
        if (!stamp.zone) return civilLocal(new Date(localAt(wall)))!==wall;
        const value=instant(stamp,wall), offsets=stamp.zone.offsets.get(midnight(wall));
        return offsets[0]!==offsets[1] && zoneWall(stamp.zone,value)!==wall;
    }
    function field(line) {
        let quoted = false, mark = 0;
        const parts = [];
        for (let i=0;i<line.length;i++) {
            const c = line[i];
            if (c === '"') quoted = !quoted;
            if (quoted || (c !== ";" && c !== ":")) continue;
            parts.push(line.slice(mark,i)); mark=i+1;
            if (c !== ":") continue;
            const params = Object.create(null);
            for (const part of parts.slice(1)) {
                const eq = part.indexOf("=");
                if (eq>0) params[part.slice(0,eq).toUpperCase()] = part.slice(eq+1).replace(/^"|"$/g,"");
            }
            return {key:parts[0].toUpperCase(),value:line.slice(mark),params};
        }
        fail("日历属性的格式无效。", "A calendar property is invalid.");
    }
    function dateField(f,value,aliases,fallback) {
        if (fallback?.allDay && (f.key==="RDATE" || f.key==="EXDATE") && /^\d{8}Z$/i.test(value)) value=value.slice(0,8);
        if ((f.params.VALUE || "").toUpperCase()==="PERIOD" || value.includes("/"))
            fail("暂不支持 RDATE 时段。请将其导出为单独的日程。", "RDATE periods are not supported. Export them as separate events.");
        const m = /^(\d{4})(\d{2})(\d{2})(?:T(\d{2})(\d{2})(\d{2})?(Z)?)?$/i.exec(value);
        if (!m) fail("日历中含有无效的日期或时间。", "The calendar contains an invalid date or time.");
        const [year,month,date,h,i,s] = m.slice(1,7).map(n => Number(n || 0));
        const wall = civil(year,month,date,h,i,s), dt = new Date(wall), allDay = !m[4];
        const kind = (f.params.VALUE || "").toUpperCase();
        if (kind && kind!==(allDay ? "DATE" : "DATE-TIME")) fail("日历日期的类型无效。", "A calendar date has an invalid type.");
        if (year<100 || month<1 || month>12 || date<1 || dt.getUTCDate()!==date || h>23 || i>59 || s>59)
            fail("日历中含有无效的日期或时间。", "The calendar contains an invalid date or time.");
        const zone = allDay ? null : m[7] ? "UTC" : f.params.TZID ? zoneFor(f.params.TZID,aliases) : fallback && fallback.zone;
        return {wall,zone,allDay};
    }
    const value = (fields,name) => fields.find(f => f.key===name)?.value || "";
    const unescape = text => text.replace(/\\([nN,;\\])/g,(_,ch) => /[nN]/.test(ch) ? "\n" : ch);
    function numbers(text,min,max) {
        return [...new Set(text.split(",").map(v => {
            const n = Number(v);
            if (!/^[+-]?\d+$/.test(v) || n===0 || n<min || n>max) fail("重复日程的数值无效。", "A repeating event has an invalid value.");
            return n;
        }))];
    }
    function rule(f,start,aliases) {
        if (f.value.length>16384) fail("单条日程重复规则最多可包含 16,384 个字符。", "Each repeat rule can contain up to 16,384 characters.");
        const r={freq:"",interval:1,count:Infinity,wkst:1,months:[],monthDays:[],pos:[],days:new Map()};
        const seen=new Set();
        for (const part of f.value.toUpperCase().split(";")) {
            const kv=part.split("="), [key,v]=kv;
            if (kv.length!==2 || seen.has(key)) fail("重复日程规则无效。", "A repeat rule is invalid.");
            seen.add(key);
            switch (key) {
                case "FREQ": r.freq=v; break;
                case "INTERVAL": case "COUNT":
                    if (!/^\d+$/.test(v) || Number(v)<1 || Number(v)>2147483647) fail("重复间隔或次数无效。", "The repeat interval or count is invalid.");
                    r[key.toLowerCase()]=Number(v); break;
                case "UNTIL": r.until=dateField(f,v,aliases,start); break;
                case "WKST": r.wkst=weekDays.indexOf(v); if (r.wkst<0) fail("无效的周起始日。", "The first day of the week is invalid."); break;
                case "BYMONTH": r.months=numbers(v,1,12); break;
                case "BYMONTHDAY": r.monthDays=numbers(v,-31,31); break;
                case "BYSETPOS": r.pos=numbers(v,-366,366); break;
                case "BYDAY":
                    for (const token of v.split(",")) {
                        const m=/^([+-]?[1-9][0-9]?)?(SU|MO|TU|WE|TH|FR|SA)$/.exec(token);
                        if (!m) fail("重复日程中的星期无效。", "A repeat rule contains an invalid weekday.");
                        const weekday=weekDays.indexOf(m[2]);
                        if (!r.days.has(weekday)) r.days.set(weekday,new Set());
                        r.days.get(weekday).add(m[1] ? numbers(m[1],-53,53)[0] : 0);
                    }
                    break;
                default: fail("暂不支持此重复规则：" + key.slice(0,24), "Unsupported repeat rule: " + key.slice(0,24));
            }
        }
        if (!["DAILY","WEEKLY","MONTHLY","YEARLY"].includes(r.freq)) fail("支持按日、周、月和年重复的日程。", "Only daily, weekly, monthly and yearly events are supported.");
        if (seen.has("COUNT") && seen.has("UNTIL")) fail("重复规则同时指定了次数和结束时间。", "A repeat rule cannot specify both a count and an end date.");
        if (["DAILY","WEEKLY"].includes(r.freq) && [...r.days.values()].some(set => set.size>1 || !set.has(0))) fail("星期序号仅适用于按月或按年重复。", "Numbered weekdays are only supported for monthly or yearly events.");
        return r;
    }
    function period(r,wall) {
        const date=new Date(wall);
        if (r.freq==="DAILY") return midnight(wall);
        if (r.freq==="WEEKLY") return midnight(wall)-((date.getUTCDay()-r.wkst+7)%7)*day;
        return civil(date.getUTCFullYear(),r.freq==="MONTHLY" ? date.getUTCMonth()+1 : 1,1);
    }
    function distance(r,a,b) {
        if (r.freq==="DAILY") return (b-a)/day;
        if (r.freq==="WEEKLY") return (b-a)/(day*7);
        const d=new Date(a), e=new Date(b), years=e.getUTCFullYear()-d.getUTCFullYear();
        return r.freq==="YEARLY" ? years : years*12+e.getUTCMonth()-d.getUTCMonth();
    }
    function shift(r,wall,n) {
        if (r.freq==="DAILY") return wall+n*day;
        if (r.freq==="WEEKLY") return wall+n*7*day;
        const d=new Date(wall);
        return r.freq==="MONTHLY" ? civil(d.getUTCFullYear(),d.getUTCMonth()+1+n,1) : civil(d.getUTCFullYear()+n,1,1);
    }
    function matches(r,date,start) {
        const d=date.getUTCDate(), month=date.getUTCMonth()+1, year=date.getUTCFullYear();
        if (r.months.length && !r.months.includes(month)) return false;
        const dayFilter=r.monthDays.length || r.days.size;
        if (r.freq==="YEARLY" && !r.months.length && !dayFilter && month!==start.getUTCMonth()+1) return false;
        if (!dayFilter && ["MONTHLY","YEARLY"].includes(r.freq) && d!==start.getUTCDate()) return false;
        if (r.freq==="WEEKLY" && !r.days.size && date.getUTCDay()!==start.getUTCDay()) return false;
        const monthDays=new Date(civil(year,month+1,0)).getUTCDate();
        if (r.monthDays.length && !r.monthDays.includes(d) && !r.monthDays.includes(d-monthDays-1)) return false;
        if (!r.days.size) return true;
        const ordinals=r.days.get(date.getUTCDay());
        if (!ordinals) return false;
        const yearly=r.freq==="YEARLY" && !r.months.length;
        const n=yearly ? (date.getTime()-civil(year,1,1))/day+1 : d;
        const total=yearly ? (civil(year+1,1,1)-civil(year,1,1))/day : monthDays;
        return ordinals.has(0) || ordinals.has(Math.floor((n-1)/7)+1) || ordinals.has(-Math.floor((total-n)/7)-1);
    }
    function candidates(r,periodStart,start,budget) {
        const dates=[], end=shift(r,periodStart,1), time=start-midnight(start), dt=new Date(start);
        for (let d=periodStart;d<end;d+=day) {
            if (--budget.left<0) fail("此来源的重复规则过于复杂。", "The repeat rules in this calendar are too complex.");
            if (matches(r,new Date(d),dt)) dates.push(d+time);
        }
        if (!r.pos.length) return dates;
        return [...new Set(r.pos.map(p => p>0 ? p-1 : dates.length+p).filter(i => i>=0 && i<dates.length))].sort((a,b)=>a-b).map(i=>dates[i]);
    }
    function parseEvent(fields,aliases,index,cancel) {
        const e={uid:value(fields,"UID") || "\0"+index, title:unescape(value(fields,"SUMMARY")),
            location:unescape(value(fields,"LOCATION")),description:unescape(value(fields,"DESCRIPTION")),
            cancelled:cancel || value(fields,"STATUS").toUpperCase()==="CANCELLED",sequence:Number(value(fields,"SEQUENCE")) || 0,
            duration:0,days:0,extra:[],omit:new Set()};
        const rid=fields.find(f=>f.key==="RECURRENCE-ID"), start=fields.find(f=>f.key==="DTSTART");
        if (rid) {
            if (rid.params.RANGE) fail("暂不支持一次调整所有后续日程的 RANGE 参数。", "Changing all future events with the RANGE parameter is not supported.");
            e.rid=dateField(rid,rid.value,aliases,null);
        }
        if (e.cancelled) return e;
        if (!start) fail("日程缺少开始时间。", "An event is missing its start time.");
        e.start=dateField(start,start.value,aliases,null);
        const end=fields.find(f=>f.key==="DTEND"), duration=value(fields,"DURATION");
        if (end && duration) fail("同一日程不能同时指定结束时间和持续时长。", "An event cannot specify both an end time and a duration.");
        if (end) {
            const stop=dateField(end,end.value,aliases,e.start);
            if (e.start.allDay!==stop.allDay) fail("日程起止时间的类型不一致。", "The event start and end must use the same date type.");
            if (e.start.allDay) e.days=(stop.wall-e.start.wall)/day;
            else e.duration=instant(stop)-instant(e.start);
        } else if (duration) {
            const m=/^\+?P(?:(\d+)W|(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?)$/.exec(duration);
            if (!m || duration.endsWith("T") || !m.slice(1).some(n=>n!==undefined)) fail("日程时长无效。", "An event has an invalid duration.");
            const [w,d,h,i,s]=m.slice(1).map(n=>Number(n || 0));
            e.days=w*7+d; e.duration=((h*60+i)*60+s)*1000;
        } else if (e.start.allDay) e.days=1;
        if (e.days<0 || e.duration<0 || !Number.isFinite(e.days+e.duration) || (e.start.allDay && e.duration!==0)) fail("日程结束时间无效。", "An event has an invalid end time.");
        if (e.days*day+e.duration>civil(10000,1,1)-midnight(e.start.wall)) fail("日程时长超出了日期范围。", "An event extends beyond the supported date range.");
        for (const f of fields) {
            if (f.key==="RRULE") {
                if (e.rule) fail("同一日程有多个重复规则。", "An event has multiple repeat rules."); e.rule=rule(f,e.start,aliases);
            }
            if (f.key==="EXRULE") fail("暂不支持 EXRULE，请使用 EXDATE 表示停课日期。", "EXRULE is not supported. Use EXDATE for canceled dates.");
            if (f.key==="RDATE" || f.key==="EXDATE") for (const part of f.value.split(",")) {
                const d=dateField(f,part,aliases,e.start);
                if (d.allDay!==e.start.allDay) fail("重复日期与日程开始时间的类型不一致。", "The repeat dates and the event start must use the same date type.");
                if (f.key==="RDATE") e.extra.push(d); else e.omit.add(instant(d));
            }
        }
        return e;
    }
    function registerZone(aliases,zone,standard,observances) {
        const id=value(zone,"TZID"), location=value(zone,"X-LIC-LOCATION");
        if (!id) return;
        if (location) aliases.set(id,location);
        const offset=value(standard,"TZOFFSETTO");
        if (observances!==1 || offset!==value(standard,"TZOFFSETFROM")) return;
        const match=/^([+-])(\d{2})(\d{2})(?:00)?$/.exec(offset);
        if (!match) return;
        const minutes=Number(match[2])*60+Number(match[3]);
        if (Number(match[3])<60 && minutes<=840)
            aliases.set(id,{fixedOffset:minutes*60000*(match[1]==="-" ? -1 : 1)});
    }
    function collectCalendar(groups,entries,aliases,cancel,calendarIndex) {
        entries.forEach((fields,i)=>{
            const e=parseEvent(fields,aliases,i,cancel), id=calendarIndex+":"+e.uid;
            if (!groups.has(id)) groups.set(id,{master:null,detached:new Map()});
            const group=groups.get(id);
            if (e.rid) {
                const key=instant(e.rid), existing=group.detached.get(key);
                if (!existing || e.sequence>=existing.sequence) group.detached.set(key,e);
            } else if (!group.master || e.sequence>=group.master.sequence) group.master=e;
        });
    }
    function load(text) {
        if (cache.has(text)) return cache.get(text);
        if (typeof text!=="string" || !text.trim() || text.length>2097152) fail("日历为空或超过 2 MiB。", "The calendar is empty or exceeds 2 MiB.");
        const lines=text.replace(/^\uFEFF/,"").replace(/\r\n?/g,"\n").replace(/\n[ \t]/g,"").split("\n");
        const stack=[],entries=[],aliases=new Map(),groups=new Map();
        let calendars=0,eventCount=0,cancel=false,zone=[],standard=[],observances=0,inStandard=false;
        for (const line of lines) {
            if (!line) continue;
            const f=field(line), name=f.value.toUpperCase(), top=stack[stack.length-1];
            if (f.key==="BEGIN") {
                if ((stack.length===0)!==(name==="VCALENDAR") || stack.length>16) fail("需要一个有效的 iCalendar 文件。", "Choose a valid iCalendar file.");
                if (stack.length===2 && top==="VTIMEZONE" && (name==="STANDARD" || name==="DAYLIGHT")) {
                    observances++;
                    inStandard=name==="STANDARD";
                }
                stack.push(name);
                if (stack.length===2 && name==="VEVENT") {
                    if (++eventCount>10000) fail("单个来源的日程过多。", "This calendar contains too many events.");
                    entries.push([]);
                }
                if (stack.length===2 && name==="VTIMEZONE") {
                    zone=[]; standard=[]; observances=0; inStandard=false;
                }
            } else if (f.key==="END") {
                if (!stack.length || top!==name) fail("日历组件没有完整结束。", "A calendar component is incomplete.");
                if (stack.length===2 && top==="VTIMEZONE") registerZone(aliases,zone,standard,observances);
                if (stack.length===3 && top==="STANDARD") inStandard=false;
                stack.pop();
                if (!stack.length) {
                    collectCalendar(groups,entries,aliases,cancel,calendars++);
                    entries.length=0; aliases.clear(); cancel=false;
                }
            } else if (!stack.length) fail("日历组件外含有无效内容。", "There is invalid content outside the calendar.");
            else if (stack.length===1 && f.key==="VERSION" && f.value!=="2.0") fail("仅支持 iCalendar 2.0 文件。", "Only iCalendar 2.0 files are supported.");
            else if (stack.length===1 && f.key==="CALSCALE" && name!=="GREGORIAN") fail("暂不支持此日历系统。", "This calendar system is not supported.");
            else if (stack.length===1 && f.key==="METHOD" && name==="CANCEL") cancel=true;
            else if (stack.length===2 && top==="VEVENT") entries[entries.length-1].push(f);
            else if (stack.length===2 && top==="VTIMEZONE") zone.push(f);
            else if (inStandard && stack.length===3 && top==="STANDARD") standard.push(f);
        }
        if (!calendars || stack.length) fail("日历文件不完整。", "The calendar file is incomplete.");
        if (cache.size>=4) cache.delete(cache.keys().next().value);
        cache.set(text,groups); return groups;
    }
    function* starts(entry,from,to,budget) {
        const s=entry.start, r=entry.rule;
        yield s; yield* entry.extra;
        if (!r) return;
        const origin=period(r,s.wall), max=distance(r,origin,period(r,to));
        if (max<0) return;
        let first=Math.max(0,Math.floor(distance(r,origin,period(r,from))/r.interval)), seen=1;
        if (Number.isFinite(r.count) && first>0) {
            const fixed=s.allDay || s.zone==="UTC" || s.zone?.fixedOffset!=null;
            if (fixed && r.freq==="DAILY" && !r.days.size && !r.months.length && !r.monthDays.length && !r.pos.length) seen=first;
            else if (fixed && r.freq==="WEEKLY" && !r.months.length && !r.monthDays.length) {
                const week=candidates(r,origin,s.wall,budget);
                seen=1+week.filter(d=>d>s.wall).length+(first-1)*week.length;
            } else first=0;
        }
        for (let p=first*r.interval;p<=max && seen<r.count;p+=r.interval) {
            const base=shift(r,origin,p);
            if (r.until && base>midnight(r.until.wall)+day) return;
            for (const wall of candidates(r,base,s.wall,budget)) {
                if (wall<=s.wall || missingTime(s,wall)) continue;
                if (r.until && (r.until.allDay ? midnight(wall)>r.until.wall : instant(s,wall)>instant(r.until))) return;
                if (++seen>r.count) return;
                if (wall>=from && wall<to) yield {...s,wall};
            }
        }
    }
    function read(text,from,to) {
        if (!(Number.isFinite(+from) && Number.isFinite(+to))) fail("日历日期范围无效。", "The calendar date range is invalid.");
        if (+to<=+from) return [];
        if (+to-+from>370*day) fail("一次最多查看一年的日程。", "You can view up to one year of events at a time.");
        const result=[], budget={left:2000000};
        function emit(e,s) {
            const start=instant(s), end=instant(s,s.wall+e.days*day)+e.duration;
            if (start>=+to || (end===start ? start<+from : end<=+from)) return;
            if (result.length>=30000) fail("此日期范围内的日程过多。", "This date range contains too many events.");
            // Parsed calendars are cached across language changes. Only translate a missing title.
            result.push({title:e.title || message("无标题日程", "Untitled event"),location:e.location,description:e.description,start:new Date(start),end:new Date(end),allDay:s.allDay});
        }
        for (const {master,detached} of load(text).values()) {
            if (master?.cancelled) continue;
            for (const item of detached.values()) if (!item.cancelled) emit(item,item.start);
            if (!master) continue;
            const seen=new Set([...master.omit,...detached.keys()]);
            const lower=midnight(civilLocal(from))-(master.days+Math.floor(master.duration/day)+3)*day;
            const upper=midnight(civilLocal(to))+3*day;
            for (const s of starts(master,lower,upper,budget)) {
                const key=instant(s);
                if (!seen.has(key)) { seen.add(key); emit(master,s); }
            }
        }
        return result.sort((a,b)=>a.start-b.start || (a.title<b.title ? -1 : a.title>b.title ? 1 : 0));
    }
    host.CKCalendar=Object.freeze({read,validate(text){ load(text); }});
})(typeof window==="undefined" ? globalThis : window);
