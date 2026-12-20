(()=> {
    "use strict";
    const M = window.CKModel, H = window.CKHost, L = window.CKLocale;
    const {t:tr, listName, weekday, plural} = L;
    const $ = selector => document.querySelector(selector);
    const esc = x => String(x ?? "").replace(/[&<>"']/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
    const color = value => /^#[0-9a-f]{6}$/i.test(value || "") ? value : M.defaultListColor(state.options.appearance);
    const titles = () => ({today:tr("今日待办","Today"),upcoming:tr("未来七天","Next 7 Days"),important:tr("重要任务","Important"),all:tr("全部任务","All Tasks"),completed:tr("已完成","Completed"),calendar:tr("日历","Calendar")});
    const icons = {today:"☀",upcoming:"◷",important:"☆",all:"▤",completed:"☑",calendar:"▦"};
    const sortNames = () => ({due:tr("截止时间","Due date"),priority:tr("重要程度","Priority"),created:tr("创建时间","Date created")});
    const calendarModes = () => [["month",tr("月","Month")],["week",tr("周","Week")],["day",tr("日","Day")]];
    const labels = () => [tr("普通","Normal"),tr("重要","Important"),tr("紧急","Urgent")];
    const dayKey = (date = new Date()) => M.localISO(date).slice(0,10);
    const shift = (key,n) => { const d = new Date(key+"T12:00:00"); d.setDate(d.getDate()+n); return d.getFullYear() >= 1 && d.getFullYear() <= 9999 ? dayKey(d) : ""; };
    const niceDay = key => L.date(key);
    const weekIndex = key => new Date(key+"T12:00:00").getDay();
    const displayName = entry => entry.type==="list" ? listName(entry.obj) : entry.obj.title;
    const localCompare = (a,b) => a < b ? -1 : a > b ? 1 : 0;
    const nowISO = () => M.localISO(new Date());
    const late = (obj,clock) => !obj.done && !!obj.due && (M.timed(obj) ? obj.due <= clock : obj.due.slice(0,10) < clock.slice(0,10));
    function dueLabel(obj,clock) {
        if (!obj.due) return "";
        const key = obj.due.slice(0,10), today = clock.slice(0,10);
        const day = key === today ? tr("今天","Today") : key === shift(today,1) ? tr("明天","Tomorrow") : niceDay(key);
        return `${late(obj,clock) ? tr("逾期 · ","Overdue · ") : ""}${day}${M.timed(obj) ? " "+obj.due.slice(11,16) : ""}`;
    }
    let state, data, renderHandle, toastTimer, lastRenderedMinute, navPage = 0, view = "", listId = "", sort = "", selected = dayKey();
    let month = selected.slice(0,7), page = 0, pendingAction = null;
    let batch=null;
    let preferredMonthDay = Number(selected.slice(8)), revealWeekDay = false;

    function setCalendarDate(day) {
        selected=day;
        month=day.slice(0,7);
        preferredMonthDay=Number(day.slice(8));
        revealWeekDay=true;
    }
    function changeMonth(step) {
        const date=new Date(month+"-01T12:00:00");
        date.setMonth(date.getMonth()+step);
        if(date.getFullYear()<1||date.getFullYear()>9999)return;
        month=dayKey(date).slice(0,7);
        date.setMonth(date.getMonth()+1,0);
        // Clamp February without losing the day chosen in a longer month.
        selected=month+"-"+String(Math.min(preferredMonthDay,date.getDate())).padStart(2,"0");
        page=0;render();
    }
    const perPage = 45, navSize = 30;
    let draggingSidebar=false, layoutPanels;
    function toast(message) {
        const el = $(".toast"); el.textContent = message; el.hidden = false;
        clearTimeout(toastTimer); toastTimer = setTimeout(()=>el.hidden = true,3500);
    }
    function fail(error) { render(); toast(error?.message || tr("无法保存更改","Could not save your changes.")); }
    function mutate(fn) { Promise.resolve().then(()=>H.change(fn)).catch(fail); }
    let undo=null, undoGeneration=0;
    function dismissUndo() {
        undoGeneration++;
        if(!undo)return;
        clearTimeout(undo.timer);
        undo=null;
        const button=$(".undo-task");
        button.hidden=true;
        button.removeAttribute("title");
        button.removeAttribute("aria-label");
    }
    async function toggleTask(id,checked) {
        dismissUndo();
        const generation=undoGeneration;
        let prior,order,created;
        const snapshot=await H.change(s=>{
            const task=s.tasks.find(t=>t.id===id);
            // A concurrent widget click may already have applied this intent.
            if(!task || task.done===checked)return false;
            prior={...task};
            order=s.options.widgetOrder.slice();
            const count=s.tasks.length;
            M.toggleTask(s,id);
            created=s.tasks.length>count?s.tasks.at(-1).id:null;
        },{snapshot:true});
        if(!snapshot || snapshot!==H.state || generation!==undoGeneration)return;
        const button=$(".undo-task"), duration=8000;
        button.title=tr(prior.done?"撤销重新打开":"撤销完成",prior.done?"Undo reopening":"Undo completing")+" · "+prior.title;
        button.setAttribute("aria-label",button.title);
        button.disabled=false;
        button.hidden=false;
        undo={snapshot,prior,order,created,until:Date.now()+duration,timer:setTimeout(dismissUndo,duration)};
    }
    function undoTask() {
        if(!undo || $(".undo-task").disabled)return false;
        if(undo.snapshot!==H.state || Date.now()>=undo.until){dismissUndo();return false;}
        const saved=undo;
        $(".undo-task").disabled=true;
        H.change(s=>{
            // This also runs on every conflict retry. Never roll back newer work.
            if(saved!==undo || saved.snapshot!==H.state)return false;
            const index=s.tasks.findIndex(t=>t.id===saved.prior.id);
            if(index<0)return false;
            s.tasks[index]=saved.prior;
            if(saved.created)s.tasks=s.tasks.filter(t=>t.id!==saved.created);
            s.options.widgetOrder=saved.order;
        }).catch(error=>{
            if(undo===saved)$(".undo-task").disabled=false;
            fail(error);
        });
        return true;
    }
    function index() {
        const lists = new Map(state.lists.map(x=>[x.id,x])), tasks = new Map(), counts = new Map(), dated = new Map();
        const entries = [], deadlineDays = new Set();
        function append(obj,type,list) {
            const entry = {obj,type,list}; entries.push(entry);
            if (obj.due) {
                const key = obj.due.slice(0,10);
                if (!dated.has(key)) dated.set(key,[]);
                dated.get(key).push(entry);
                if (type==="task" ? !obj.done : state.options.calendarListDeadlines) deadlineDays.add(key);
            }
            return entry;
        }
        for (const task of state.tasks) {
            tasks.set(task.id,task);
            if (!task.done) counts.set(task.listId,(counts.get(task.listId) || 0)+1);
            append(task,"task",lists.get(task.listId));
        }
        for (const list of state.lists) append(list,"list",list);
        return {lists,tasks,counts,dated,entries,deadlineDays,calendar:new Map(),preview:null,workspace:null};
    }
    function startOfWeek(key) {
        const offset=(new Date(key+"T12:00:00").getDay()-(state.options.sundayFirst?0:1)+7)%7;
        return shift(key,-offset) || "0001-01-01";
    }
    function prepareCalendar() {
        if(data.range===month)return;
        const first=startOfWeek(month+"-01"), last=shift(first,41)||"9999-12-31";
        data.events=CKSchedules.days(first,last);
        data.calendar.clear(); data.range=month;
    }
    function entryTime(entry) {
        if(entry.type==="event")return entry.obj.allDay ? "" : M.localISO(entry.obj.start);
        return M.timed(entry.obj) ? entry.obj.due : "";
    }
    function calendarEntries(key) {
        prepareCalendar();
        if(!data.calendar.has(key)){
            const rows = (data.dated.get(key)||[]).filter(e=>e.type==="list" ? state.options.calendarListDeadlines : state.options.calendarCompleted || !e.obj.done);
            const combined=rows.concat(data.events.get(key)||[]);
            data.calendar.set(key,combined.sort((a,b)=>localCompare(entryTime(a),entryTime(b)) || a.obj.title.localeCompare(b.obj.title)));
        }
        return data.calendar.get(key);
    }
    function sortRows(rows,order) {
        return rows.sort((a,b)=>{
            const dates = localCompare(a.obj.due || "~",b.obj.due || "~"), priorities = (b.obj.priority||0)-(a.obj.priority||0);
            if (order === "created") return localCompare(b.obj.created||"",a.obj.created||"");
            return order === "priority" ? priorities || dates : dates || priorities;
        });
    }
    function eligible(e,target,clock) {
        const o=e.obj, d=o.due?.slice(0,10), now=clock.slice(0,10);
        switch(target) {
        case "today": return d===now || (e.type==="task" && d && d<now && !o.done);
        case "upcoming": return d && !o.done && d>=now && d<=shift(now,6);
        case "important": return e.type==="task" && !o.done && o.priority>0;
        case "completed": return e.type==="task" && o.done;
        case "list": return e.type==="task" && o.listId===listId;
        default: return e.type==="task";
        }
    }
    const button=(name,text,css="")=>`<button type="button" data-action="${name}" class="${css}">${text}</button>`;
    function navButton(group,id,name,mark,count,active) {
        return `<button type="button" class="nav-row" draggable="true" data-group="${group}" data-id="${esc(id)}"${active?' aria-current="page"':""}>${mark}<span class="cut">${esc(name)}</span>${state.options.sidebarCounts && count ? `<small>${count}</small>` : ""}</button>`;
    }
    function pager(action,at,total) {
        if (total<=1) return "";
        return `<div class="pager"><button data-action="${action}" data-dir="-1" aria-label="${tr("上一页","Previous page")}" ${at<=0?"disabled":""}>‹</button><span>${at+1} / ${total}</span><button data-action="${action}" data-dir="1" aria-label="${tr("下一页","Next page")}" ${at>=total-1?"disabled":""}>›</button></div>`;
    }
    function workspaceCounts(clock){
        const counts={today:0,upcoming:0,important:0,all:0,completed:0};
        const today=clock.slice(0,10), last=shift(today,6);
        if(data.workspace?.day===today)return data.workspace.counts;
        for (const t of state.tasks) {
            counts.all++; const day=t.due?.slice(0,10);
            if (day===today || (day && day<today && !t.done)) counts.today++;
            if (!t.done && day && day>=today && day<=last) counts.upcoming++;
            if (t.done) counts.completed++; else if(t.priority>0) counts.important++;
        }
        data.workspace={day:today,counts};
        return counts;
    }
    function listNavRows(active){
        return state.lists.slice(navPage*navSize,(navPage+1)*navSize).map(l=>navButton("list",l.id,listName(l),`<i class="list-dot" style="--dot:${color(l.color)}"></i>`,data.counts.get(l.id),active && view==="list" && listId===l.id)).join("");
    }
    function renderNav(clock) {
        if(draggingSidebar)return;
        const active=!$("#query").value.trim(),counts=state.options.sidebarCounts?workspaceCounts(clock):{}, names=titles();
        navPage=Math.min(navPage,Math.max(0,Math.ceil(state.lists.length/navSize)-1));
        $("#navigation").innerHTML=`<div class="nav-section"><span>${tr("工作空间","Workspace")}</span></div>`+state.options.workspaceOrder.map(id=>navButton("view",id,names[id],`<span class="symbol">${icons[id]}</span>`,counts[id],active && view===id)).join("")+
            `<div class="nav-section"><span>${tr("我的清单","My Lists")}</span><button type="button" data-action="newList" aria-label="${tr("新建清单","New List")}">＋</button></div>`+
            listNavRows(active)+
            pager("navPage",navPage,Math.ceil(state.lists.length/navSize));
        $("#widget-button").setAttribute("aria-pressed",String(state.widgetVisible));
    }
    function taskRow(e,clock,search) {
        const o=e.obj, isTask=e.type==="task", id=esc(o.id);
        const marker=isTask ? `<input data-toggle="${id}" type="checkbox" aria-label="${tr("完成","Complete")} ${esc(o.title)}"${o.done?" checked":""}>` : `<span aria-hidden="true">▤</span>`;
        const badge=isTask && o.priority ? `<b class="${o.priority===2?"tag-urgent":"tag-important"}">${labels()[o.priority]}</b>` : "";
        const metadata=(!isTask || state.options.showTaskList?`<span class="cat" style="--dot:${color(e.list?.color)}"><i></i>${esc(isTask?listName(e.list):o.due?tr("清单截止","List due"):tr("清单","List"))}</span>`:"")+
            (o.due?`<span class="${late(o,clock)?"danger":""}">${dueLabel(o,clock)}</span>`:"")+badge+
            (o.steps?.length?`<span>${tr("子步骤","Steps")} ${o.steps.filter(s=>s.done).length}/${o.steps.length}</span>`:"")+
            (isTask && state.options.showTaskTags && o.tags.trim()?`<span class="tags">${esc(o.tags)}</span>`:"");
        const context=search?.(e,true);
        const preview=context?`<span class="row-excerpt" title="${esc(context)}">${esc(context)}</span>`:"";
        if(batch && isTask && o.done)return `<label class="task-row picking"><input type="checkbox" data-pick="${id}" ${batch.has(o.id)?"checked":""}>`+
            `<span class="row-content"><span class="row-title">${esc(o.title)}</span><span class="meta">${metadata}</span></span></label>`;
        return `<article class="task-row${o.done?" finished":""}">${marker}<button class="row-content" type="button" data-edit="${e.type}" data-id="${id}"><span class="row-title">${esc(displayName(e))}</span>${preview}<span class="meta">${metadata}</span></button>`+
            (isTask?`<button class="star ${o.priority?"active":""}" data-star="${id}" aria-label="${o.priority?tr("取消重要标记","Remove star"):tr("标为重要","Mark as important")}">${o.priority?"★":"☆"}</button>`:"")+`</article>`;
    }
    function grid(mini=false) {
        const first=month+"-01", dow=new Date(first+"T12:00:00").getDay(), start=state.options.sundayFirst ? 0 : 1;
        let cells="", weekdays="";
        for(let i=0;i<7;i++) weekdays+=`<span class="weekday">${weekday((i+start)%7,"narrow")}</span>`;
        const offset=(dow-start+7)%7;
        const lastDay=new Date(first+"T12:00:00");lastDay.setMonth(lastDay.getMonth()+1,0);
        const cellsInView=mini?42:7*Math.ceil((offset+lastDay.getDate())/7), today=dayKey();
        for(let i=0;i<cellsInView;i++) {
            const key=shift(first,i-offset);
            if(!key){ cells+="<span></span>"; continue; }
            const day=calendarEntries(key), entry=day[0];
            const current=key===today, chosen=key===selected, due=data.deadlineDays.has(key);
            const weekend=state.options.highlightWeekends && [0,6].includes((i+start)%7);
            cells+=`<button type="button" class="day ${chosen?"selected":""} ${key.slice(0,7)!==month?"out":""} ${current?"now":""} ${day.length?"mark":""}${due?" has-deadline":""}${weekend?" weekend":""}" data-date="${key}" aria-pressed="${chosen}" ${current?'aria-current="date"':""} aria-label="${key}${tr("，"+day.length+" 项安排",", "+plural(day.length,"item"))}${due?tr("，有待办截止",", due items"):""}"><b class="digit">${Number(key.slice(8))}</b>`+
                (!mini && entry?`<span class="event" style="--dot:${color(entry.list?.color)}">${entry.type==="list"?tr("清单 · ","List · "):""}${esc(displayName(entry))}</span>`:"")+
                (!mini && day.length>1?`<span class="more-events">+${day.length-1}${tr(" 项"," more")}</span>`:"")+"</button>";
        }
        const title=L.monthYear(month);
        return `<div class="monthbar">${mini?"<h3>"+title+"</h3>":periodHeading(title)}`+
            `<button data-month="-1" aria-label="${tr("上个月","Previous month")}" ${month==="0001-01"?"disabled":""}>‹</button><button data-month="1" aria-label="${tr("下个月","Next month")}" ${month==="9999-12"?"disabled":""}>›</button>${button("calendarToday",tr("今天","Today"))}</div>`+
            `<div class="monthgrid ${mini?"mini":""}" style="--weeks:${cellsInView/7}">${weekdays}${cells}</div>`;
    }
    function railItem(e,clock,agenda=false) {
        const kind=e.type==="list"?tr("清单截止","List due"):tr("任务截止","Task due"), list=e.type==="task"?esc(listName(e.list)):"";
        const when=M.timed(e.obj)?e.obj.due.slice(11,16):tr("全天","All day");
        const detail=agenda?list:dueLabel(e.obj,clock)+(list?" · "+list:"");
        return `<button type="button" class="rail-card" data-edit="${e.type}" data-id="${esc(e.obj.id)}" style="--dot:${color(e.list?.color)}"><small>${agenda?when+" · ":""}${kind}</small><b>${esc(displayName(e))}</b>${detail?"<small>"+detail+"</small>":""}</button>`;
    }
    function eventTime(event) {
        if(event.allDay) return tr("全天","All day");
        const start = M.localISO(event.start), end = M.localISO(event.end);
        if(+event.start === +event.end) return start.slice(11,16);
        if(start.slice(0,10) === end.slice(0,10)) return start.slice(11,16) + "–" + end.slice(11,16);
        return niceDay(start.slice(0,10))+" "+start.slice(11,16)+" – "+niceDay(end.slice(0,10))+" "+end.slice(11,16);
    }
    function scheduleRow(entry,clock,index) {
        if(entry.type!=="event")return railItem(entry,clock,true);
        const event=entry.obj;
        const occurrence=esc(JSON.stringify([entry.source.id,+event.start,event.title,event.location]));
        const summary=`<small>${esc(eventTime(event))} · ${tr("日程","Event")}</small><b>${esc(event.title)}</b>`+
            (event.location?`<small>${esc(event.location)}</small>`:"");
        const attrs=`class="rail-card schedule-card" data-occurrence="${occurrence}"`;
        const create=`<button type="button" class="event-task" data-event-task="${index}" aria-label="${tr("为{0}创建待办","Create a task for {0}",esc(event.title))}" aria-haspopup="dialog">＋ ${tr("创建待办","Create Task")}</button>`;
        if(!event.description?.trim())return `<div ${attrs} tabindex="-1">${summary}${create}</div>`;
        return `<details ${attrs}><summary>${summary}</summary>${create}<p class="event-description">${esc(event.description)}</p></details>`;
    }
    function agenda(clock) {
        const rows=calendarEntries(selected), pages=Math.ceil(rows.length/perPage);
        page=Math.max(0,Math.min(page,pages-1));
        return `<div class="section-heading"><b>${niceDay(selected)} · ${weekday(weekIndex(selected))}</b><button type="button" data-action="newTask" class="day-add" aria-label="${tr("为这一天新建任务","Add a task for this day")}" title="${tr("为这一天新建任务","Add a task for this day")}">＋</button></div>`+
            `<div class="agenda-items">${rows.slice(page*perPage,(page+1)*perPage).map((e,i)=>scheduleRow(e,clock,page*perPage+i)).join("")||`<p class="sub">${tr("当天没有日程或截止事项","No events or deadlines")}</p>`}</div>`+pager("page",page,pages);
    }
    function calendarNavigation(mode,start) {
        const count=mode==="week"?7:1, last=shift(start,count-1)||"9999-12-31";
        const full=key=>L.date(key,true);
        const sameYear=start.slice(0,4)===last.slice(0,4);
        const title=mode==="week" ? (sameYear&&L.en?niceDay(start):full(start))+" – "+(sameYear&&!L.en?niceDay(last):full(last)) : full(selected);
        return `<div class="monthbar">${periodHeading(title)}<button data-period="-1" aria-label="${mode==="week"?tr("上一周","Previous week"):tr("上一天","Previous day")}" ${shift(selected,-count)?"":"disabled"}>‹</button><button data-period="1" aria-label="${mode==="week"?tr("下一周","Next week"):tr("下一天","Next day")}" ${shift(selected,count)?"":"disabled"}>›</button>${button("calendarToday",tr("今天","Today"))}</div>`;
    }
    function periodHeading(title) {
        return `<h2><button type="button" data-action="jumpDate" title="${tr("跳转到日期","Jump to date")}" aria-label="${title}${tr("，跳转到日期",", jump to date")}" aria-haspopup="dialog" aria-controls="date-jump">${title}<span aria-hidden="true"></span></button></h2>`;
    }
    function positionDateJump() {
        const pop=$("#date-jump"), button=$('[data-action="jumpDate"]');
        if(!pop.open || !button)return;
        const rect=button.getBoundingClientRect();
        pop.style.left=Math.max(8,Math.min(rect.left,innerWidth-pop.offsetWidth-8))+"px";
        const top=rect.bottom+5+pop.offsetHeight<=innerHeight-8?rect.bottom+5:rect.top-pop.offsetHeight-5;
        pop.style.top=Math.max(8,Math.min(top,innerHeight-pop.offsetHeight-8))+"px";
    }
    const minuteOfDay = d => d.getHours()*60+d.getMinutes()+d.getSeconds()/60;
    function timeColumn(key) {
        const timed=[], allDay=[];
        calendarEntries(key).forEach((entry,index)=>{
            const {obj,type}=entry;
            if(type==="event" ? obj.allDay : !M.timed(obj)) { allDay.push({entry,index}); return; }
            let start,end;
            if(type==="event") {
                start=dayKey(obj.start)<key ? 0 : minuteOfDay(obj.start);
                end=dayKey(obj.end)>key ? 1440 : minuteOfDay(obj.end);
            } else {
                start=Number(obj.due.slice(11,13))*60+Number(obj.due.slice(14,16));
                end=start;
            }
            timed.push({entry,index,start,end:Math.max(start,end)});
        });
        return {key,timed,allDay};
    }
    function timeChip(item,key) {
        const {entry,index}=item, {obj,type}=entry;
        const kind=type==="event"?tr("日程","Event"):type==="list"?tr("清单截止","List due"):tr("任务截止","Task due");
        const when=type==="event"?eventTime(obj):M.timed(obj)?obj.due.slice(11,16):tr("全天","All day");
        const label=`${displayName(entry)} · ${when} · ${kind}${obj.location?" · "+obj.location:""}`;
        const action=type==="event"?`data-agenda-date="${key}" data-agenda-index="${index}"`:`data-edit="${type}" data-id="${esc(obj.id)}"`;
        return `<button type="button" class="time-chip ${type}${obj.done?" finished":""}" ${action} title="${esc(label)}" aria-label="${esc(label)}" style="--dot:${color(entry.list?.color)}">`+
            `<b>${esc(displayName(entry))}</b><small>${esc(when)}${type==="event"?"":" · "+kind}</small></button>`;
    }
    // A short deadline needs a readable hit target. Use its displayed span when
    // partitioning overlapping blocks so a nearby class cannot cover it.
    function timedBlocks(column,first,last,maxLanes) {
        const span=last-first, minimum=44;
        const placement=item=>{
            item.top=Math.min(item.start,last-minimum);
            item.bottom=Math.min(last,Math.max(item.end,item.top+minimum));
            return item;
        };
        const rows=column.timed.map(placement).sort((a,b)=>a.top-b.top || a.start-b.start || b.bottom-a.bottom);
        const blocks=[];
        let group=[], laneEnds=[], groupEnd=0, crowded=false;
        function rectangle(top,bottom,lane,lanes) {
            return `top:${(top-first)/span*100}%;height:${(bottom-top)/span*100}%;left:${lane/lanes*100}%;width:${100/lanes}%`;
        }
        function flush() {
            if(!group.length)return;
            if(crowded) {
                const firstItem=group[0], label=tr(group.length+" 项安排",plural(group.length,"item"));
                blocks.push(`<button type="button" class="time-chip grouped" data-agenda-date="${column.key}" data-agenda-index="${firstItem.index}" title="${tr("查看","View ")}${label}" style="${rectangle(firstItem.top,groupEnd,0,1)}"><b>${label}</b><small>${tr("查看详情","View details")}</small></button>`);
            } else {
                for(const item of group) {
                    const box=rectangle(item.top,item.bottom,item.lane,laneEnds.length);
                    const height=item.bottom-item.top;
                    const mark=`--mark-start:${100*(item.start-item.top)/height}%;--mark-height:${100*(item.end-item.start)/height}%`;
                    const point=item.end===item.start;
                    blocks.push(`<div class="time-item${point?" point":""}" style="${box};${mark};--dot:${color(item.entry.list?.color)}"><i class="time-span" aria-hidden="true"></i>${timeChip(item,column.key)}</div>`);
                }
            }
            group=[]; laneEnds=[]; crowded=false;
        }
        for(const item of rows) {
            if(group.length && item.top>=groupEnd)flush();
            groupEnd=group.length?Math.max(groupEnd,item.bottom):item.bottom;
            if(!crowded) {
                let lane=laneEnds.findIndex(end=>end<=item.top);
                if(lane<0)lane=laneEnds.length;
                if(lane===maxLanes)crowded=true;
                else { item.lane=lane; laneEnds[lane]=item.bottom; }
            }
            group.push(item);
        }
        flush();
        return blocks.join("");
    }
    function timeGrid(mode,start,clock) {
        const week=mode==="week", columns=[];
        let first=8,last=19;
        for(let i=0;i<(week?7:1);i++) {
            const key=week?shift(start,i):selected;
            if(!key)continue;
            const col=timeColumn(key);
            for(const item of col.timed) {
                first=Math.min(first,Math.floor(item.start/60));
                last=Math.min(24,Math.max(last,Math.ceil(Math.max(item.start+1,item.end)/60)));
            }
            columns.push(col);
        }
        const today=clock.slice(0,10), time=clock.slice(11,16);
        const showNow=columns.some(col=>col.key===today);
        let nowLabel="", nowPosition="";
        if(showNow) {
            const hour=Number(time.slice(0,2)), minute=Number(time.slice(3));
            first=Math.min(first,hour);
            last=Math.max(last,hour+1);
            nowPosition=`--now:${(hour-first+minute/60)/(last-first)*100}%`;
            nowLabel=`<time class="now-label" datetime="${time}" aria-label="${tr("当前时间","Current time")} ${time}">${time}</time>`;
        }
        const headers=columns.map(({key})=>{
            const dayName=weekday(weekIndex(key),"short");
            const due=data.deadlineDays.has(key);
            return `<button type="button" class="week-day${due?" has-deadline":""}" data-date="${key}" aria-pressed="${key===selected}" ${key===today?'aria-current="date"':""} aria-label="${key}${tr("，",", ")}${dayName}${due?tr("，有待办截止",", due items"):""}"><b>${dayName}</b><small>${niceDay(key)}</small></button>`;
        }).join("");
        const allDay=columns.map(({key,allDay})=>{
            const cut=3, extra=allDay.length-cut;
            const more=extra>0?`<button type="button" class="all-more" data-agenda-date="${key}" data-agenda-index="${allDay[cut].index}">+${extra}${tr(" 项"," more")}</button>`:"";
            return `<div class="all-cell">${allDay.slice(0,cut).map(item=>timeChip(item,key)).join("")}${more}</div>`;
        }).join("");
        let hours="";
        for(let hour=first;hour<last;hour++)hours+=`<span>${String(hour).padStart(2,"0")}:00</span>`;
        const tracks=columns.map(col=>{
            const marker=col.key===today?'<i class="now-rule" aria-hidden="true"></i>':"";
            return `<div class="time-track" data-column="${col.key}" data-first="${first}" data-hours="${last-first}" title="${tr("双击空白处，在这个时段新建任务","Double-click an empty time slot to add a task")}">${marker}${timedBlocks(col,first*60,last*60,week?2:5)}</div>`;
        }).join("");
        return `<div class="time-grid-scroll ${week?"week-days":""}" data-range="${mode}-${columns[0].key}" role="region" aria-label="${week?tr("周时间表","Week schedule"):tr("日时间表","Day schedule")}" tabindex="0"><div class="time-grid mode-${mode}" style="--days:${columns.length};--hours:${last-first}">`+
            `<div class="time-head"><span class="time-label">${tr("时间","Time")}</span>${headers}</div><div class="all-row"><span class="time-label">${tr("全天","All day")}</span>${allDay}</div>`+
            `<div class="time-body" style="${nowPosition}"><div class="hour-axis">${hours}${nowLabel}</div>${tracks}</div></div></div>`;
    }
    // Hide just the hour text covered by the moving label as the grid stretches.
    const hourObserver=new ResizeObserver(entries=>{
        for(const {target} of entries) {
            const tag=target.querySelector(".now-label").getBoundingClientRect();
            for(const hour of target.querySelectorAll("span")) {
                const row=hour.getBoundingClientRect();
                hour.classList.toggle("covered",row.top<tag.bottom+1 && row.bottom>tag.top-1);
            }
        }
    });
    function revealWeekColumn(table) {
        const chosen=table.querySelector('.week-day[aria-pressed="true"]');
        if(!chosen || table.scrollWidth<=table.clientWidth)return;
        const cell=chosen.getBoundingClientRect();
        const left=table.querySelector(".time-head .time-label").getBoundingClientRect().right;
        const right=table.getBoundingClientRect().left+table.clientLeft+table.clientWidth;
        if(cell.left<left)table.scrollLeft+=cell.left-left;
        else if(cell.right>right)table.scrollLeft+=cell.right-right;
    }
    function revealCurrentTime() {
        const marker=$(".now-rule");
        if(!marker)return;
        const table=$(".time-grid-scroll");
        table.scrollIntoView({block:"nearest",inline:"nearest"});
        const bounds=table.getBoundingClientRect();
        const line=marker.getBoundingClientRect();
        const top=$(".time-head").getBoundingClientRect().bottom;
        const left=$(".hour-axis").getBoundingClientRect().right;
        table.scrollTop+=line.top+line.height/2-(top+bounds.top+table.clientTop+table.clientHeight)/2;
        table.scrollLeft+=line.left+line.width/2-(left+bounds.left+table.clientLeft+table.clientWidth)/2;
    }
    function calendar(clock) {
        const mode=state.options.calendarView||"month", start=startOfWeek(selected);
        const modes=calendarModes().map(([id,label])=>
            `<button data-calendar-view="${id}" aria-pressed="${id===mode}">${label}</button>`).join("");
        const heading=`<div class="calendar-top"><div class="heading"><h1>${tr("日历","Calendar")}</h1><div class="calendar-actions">${button("importSchedule",tr("导入课表","Import"),"accent-action")}${button("scheduleSources",tr("日程来源","Sources"))}</div></div><div class="calendar-modes" role="group" aria-label="${tr("日历视图","Calendar view")}">${modes}</div></div>`;
        const main=mode==="month"?grid():calendarNavigation(mode,start)+timeGrid(mode,start,clock);
        const side=(mode==="day"?`<h2>${tr("选择日期","Pick a date")}</h2>${grid(true)}`:"")+`<div class="agenda-heading"><h2>${tr("当日安排","Agenda")}</h2>${button("backToCalendar",tr("返回日历","Back to calendar"),"back-calendar")}</div>${agenda(clock)}`;
        queueMicrotask(()=>CKSchedules.refreshStale());
        const warning=CKSchedules.warning();
        return `<div class="pane calendar-pane">${heading}${warning?`<p class="setting-note danger" role="status">${esc(warning)}</p>`:""}${main}</div><aside class="rail" id="aside-panel">${side}</aside>`;
    }
    function todayProgress(today) {
        const tasks=(data.dated.get(today)||[]).filter(entry=>entry.type==="task");
        const total=tasks.length, done=tasks.filter(entry=>entry.obj.done).length;
        const percent=total ? Math.round(100*done/total) : 0;
        return `<section class="progress-card" aria-labelledby="today-progress">
            <div class="progress-copy">
              <h2 id="today-progress">${tr("今日进度","Today's progress")}</h2>
              <div class="progress-count" style="--digits:${String(total).length}"><strong>${done}</strong><span>/</span><b>${total}</b><small>${tr("项完成","done")}</small></div>
              <div class="progress-meter"><progress aria-labelledby="today-progress" value="${done}" max="${Math.max(total,1)}"></progress><b>${percent}%</b></div>
            </div>
            <img class="progress-art" src="today-notebook.svg#${state.options.appearance}" width="260" height="155" alt="">
        </section>`;
    }
    function taskQuery(query) {
        const terms=[...new Set(query.toLowerCase().split(/\s+/u))],names=new Map();
        for (const list of state.lists) {
            names.set(list.id,listName(list).toLowerCase()+"\n"+list.title.toLowerCase());
        }
        function excerpt(value,term) {
            const at=value.toLowerCase().indexOf(term);
            let start=Math.max(0,at-10),end=Math.min(value.length,start+64);
            const low=i=>value.charCodeAt(i)>=0xdc00 && value.charCodeAt(i)<=0xdfff;
            if(start && low(start))start--;
            if(low(end))end++;
            return (start?"…":"")+value.slice(start,end).trim().replace(/\s+/gu," ")+(end<value.length?"…":"");
        }
        // Only visible rows need an excerpt. Null means the entry did not match.
        return ({obj,type,list},preview=false)=>{
            const name=names.get(list?.id)||"";
            const title=obj.title.toLowerCase(),tags=obj.tags?.toLowerCase();
            let context="",notes;
            for(const term of terms){
                if(name.includes(term))continue;
                if(type!=="task")return null;
                if(title.includes(term)||tags?.includes(term))continue;
                notes??=obj.notes.toLowerCase();
                if(notes.includes(term)){
                    if(preview&&!context)context=tr("备注","Notes")+" · "+excerpt(obj.notes,term);
                    continue;
                }
                const step=obj.steps.find(s=>s.title.toLowerCase().includes(term));
                if(!step)return null;
                if(preview&&!context)context=tr("子步骤","Step")+" · "+excerpt(step.title,term);
            }
            return context;
        };
    }
    function batchBar(total) {
        return `<div class="batch-bar" data-total="${total}"><strong role="status"></strong>`+
            button("pickAll","")+button("exitBatch",tr("取消","Cancel"))+
            `<button type="button" class="danger" data-action="trashPicked" aria-haspopup="dialog" aria-controls="delete-confirm">${tr("删除","Delete")}</button></div>`;
    }
    function updateBatch() {
        const bar=$(".batch-bar");
        if(!batch || !bar)return;
        const count=batch.size, total=Number(bar.dataset.total);
        bar.querySelector("strong").textContent=tr(`已选 ${count} / ${total} 项`,`${count} of ${total} selected`);
        bar.querySelector("[data-action=pickAll]").textContent=count===total?tr("取消全选","Deselect All"):tr("全选","Select All");
        bar.querySelector("[data-action=trashPicked]").disabled=!count;
        for(const input of document.querySelectorAll("[data-pick]"))input.checked=batch.has(input.dataset.pick);
    }
    function pickAll(toggle) {
        if(!batch)return;
        const all=state.tasks.filter(t=>t.done);
        if(toggle && batch.size===all.length)batch.clear();
        else for(const t of all)batch.add(t.id);
        updateBatch();
    }
    function confirmBatch() {
        if(!batch?.size)return;
        const selection=batch, ids=[...selection];
        window.CKEditors.confirmBatch(ids.length,async()=>{
            let moved=0;
            try{
                await H.change(s=>{moved=M.moveToTrash(s,ids,true);return moved>0;});
                if(selection===batch){batch=null;render();}
                toast(moved?tr(`已将 ${moved} 项任务移入回收站`,`Moved ${plural(moved,"task")} to Trash.`):
                    tr("所选任务已更改，请重新选择。","Selected tasks changed. Select them again."));
            }catch(error){fail(error);}
        });
    }
    function taskPage(clock,query) {
        const q=query,today=clock.slice(0,10),search=q?taskQuery(q):null;
        const matches = search ? data.entries.filter(e=>search(e)!==null) :
            data.entries.filter(e=>eligible(e,view,clock));
        const canBatch=!search && view==="completed" && matches.length>0;
        if(!canBatch)batch=null;
        if(batch)for(const id of batch)if(!data.tasks.get(id)?.done)batch.delete(id);
        sortRows(matches,sort);
        const groupLabels={list:tr("清单","Lists"),tasks:tr("待办任务","Tasks"),done:tr("已完成","Completed"),
            overdue:tr("已逾期","Overdue"),due:tr("今天截止","Due today"),open:tr("待完成","Open")};
        function group(e) {
            if(q) return e.type==="list"?"list":e.obj.done?"done":"tasks";
            if(e.obj.done)return "done";
            if(view==="today")return late(e.obj,clock)?"overdue":"due";
            return "open";
        }
        const names=q?["list","tasks","done"]:view==="today"?["overdue","due","done"]:["open","done"];
        const groups=names.map(name=>({name,rows:[]}));
        const byName=new Map(groups.map(g=>[g.name,g]));
        for(const e of matches)byName.get(group(e)).rows.push(e);
        const pages=Math.ceil(matches.length/perPage);
        page=Math.max(0,Math.min(page,pages-1));
        let remaining=perPage,skip=page*perPage,body="";
        for(const g of groups) {
            if(skip>=g.rows.length){skip-=g.rows.length;continue;}
            const segment=g.rows.slice(skip,skip+remaining);skip=0;remaining-=segment.length;
            if(segment.length)body+=`<section class="task-group"><h3 class="group-label">${groupLabels[g.name]}<span>${g.rows.length}</span></h3><div class="task-rows">${segment.map(e=>taskRow(e,clock,search)).join("")}</div></section>`;
            if(!remaining)break;
        }
        const list=data.lists.get(listId), title = q?tr("搜索结果","Search results"):view==="list"?listName(list):titles()[view];
        const todayPage=view==="today" && !q;
        const sub=q?tr(`${matches.length} 项匹配`,plural(matches.length,"result")):todayPage?
            `${L.date(today,true)} · ${weekday(weekIndex(today))}`:
            view==="list" && list?.due?`${tr("清单截止","List due")} · ${dueLabel(list,clock)}`:
            tr(`${matches.length} 项${view==="all"?"任务":"事项"}`,plural(matches.length,view==="all"?"task":"item"));
        const progress=todayPage && state.options.showTodayProgress?todayProgress(today):"";
        if(state.options.showTaskAside && (!data.preview || data.preview.day!==today || (data.preview.until && clock>=data.preview.until) || clock<data.preview.clock)){
            const upcoming=data.entries.filter(e=>e.obj.due && !e.obj.done && !late(e.obj,clock));
            upcoming.sort((a,b)=>localCompare(a.obj.due,b.obj.due)||a.obj.title.localeCompare(b.obj.title));
            data.preview={clock,day:today,until:upcoming.find(e=>M.timed(e.obj))?.obj.due,rows:upcoming.slice(0,state.options.upcomingRows)};
        }
        const sortSelect=`<select id="sort" aria-label="${tr("任务排序","Sort tasks")}">${Object.entries(sortNames()).map(([id,n])=>`<option value="${id}" ${id===sort?"selected":""}>${tr("按","By ")}${n}</option>`).join("")}</select>`;
        return `<div class="pane"><div class="heading"><div><h1>${esc(title)}</h1><p class="sub">${esc(sub)}</p></div>`+
            (canBatch&&!batch?button("startBatch",tr("批量删除","Bulk Delete"),"danger"):"")+
            (!q && view==="list"?`<button type="button" data-edit="list" data-id="${esc(listId)}">${tr("编辑清单","Edit List")}</button>`:"")+`</div>${progress}`+
            (batch?batchBar(matches.length):`<div class="section-heading"><h2>${q?tr("匹配事项","Results"):todayPage?tr("任务安排","Tasks"):tr("任务","Tasks")}</h2>${sortSelect}</div>`)+
            (body||`<div class="empty">${q?tr("没有找到匹配的事项","No matching tasks or lists"):tr("这里暂时没有任务","No tasks here yet")}${button(q?"clear":"newTask",q?tr("清除搜索","Clear search"):tr("新建任务","New Task"),"linkbtn")}</div>`)+pager("page",page,pages)+`</div>`+
            (state.options.showTaskAside?`<aside class="rail task-rail" id="aside-panel"><h2>${tr("日历速览","At a glance")}</h2>${grid(true)}<section class="aside-sect"><h2>${tr("即将截止","Due soon")}</h2>${data.preview.rows.map(e=>railItem(e,clock)).join("")||`<p class="sub">${tr("暂无即将截止的事项","No upcoming deadlines")}</p>`}</section></aside>`:"");
    }
    function render(languageChanged=false) {
        if(!state || ($("#sheet").open && languageChanged!==true) || $("#date-jump").open)return;
        const c=nowISO();
        const q=$("#query").value.trim();
        if(view==="list"&&!data.lists.has(listId)){view="all";listId="";}
        const pane=$(".pane")?.scrollTop||0,rail=$(".rail")?.scrollTop||0;
        hourObserver.disconnect();
        const oldTable=$(".time-grid-scroll");
        const tableOffset=oldTable && {range:oldTable.dataset.range,top:oldTable.scrollTop,left:oldTable.scrollLeft};
        // Publishing a change or ticking the clock replaces the visible rows.
        // Keep keyboard navigation and any expanded occurrence on the same item.
        const focused=document.activeElement, area=focused?.closest(".pane,.rail,#navigation");
        let focusSelector="";
        if(area) {
            const scope=area.id?"#navigation":area.classList.contains("pane")?".pane":".rail";
            const keyed=focused.closest("[data-occurrence]");
            if(keyed && focused.tagName==="SUMMARY")focusSelector=scope+' details[data-occurrence="'+CSS.escape(keyed.dataset.occurrence)+'"] summary';
            else if(focused.id)focusSelector="#"+CSS.escape(focused.id);
            else {
                const attrs=Array.from(focused.attributes).filter(a=>a.name.startsWith("data-"));
                if(attrs.length)focusSelector=scope+" "+focused.localName+attrs.map(a=>"["+a.name+'="'+CSS.escape(a.value)+'"]').join("");
            }
        }
        const expanded=new Set(Array.from(document.querySelectorAll("details[data-occurrence][open]"),el=>el.dataset.occurrence));
        $("#page").innerHTML=view==="calendar"&&!q?calendar(c):taskPage(c,q);
        if(batch)updateBatch();
        layoutPanels();
        renderNav(c);lastRenderedMinute=c.slice(0,16);
        if(expanded.size)document.querySelectorAll("details[data-occurrence]").forEach(el=>{el.open=expanded.has(el.dataset.occurrence);});
        $(".pane").scrollTop=pane;
        if($(".rail"))$(".rail").scrollTop=rail;
        const table=$(".time-grid-scroll");
        if(table && table.dataset.range===tableOffset?.range){table.scrollTop=tableOffset.top;table.scrollLeft=tableOffset.left;}
        if(table?.classList.contains("week-days") && (revealWeekDay || table.dataset.range!==tableOffset?.range))revealWeekColumn(table);
        revealWeekDay=false;
        if($(".now-label"))hourObserver.observe($(".hour-axis"));
        if(focusSelector)$(focusSelector)?.focus({preventScroll:true});
    }
    function queueRender() {
        if(!renderHandle) renderHandle=requestAnimationFrame(()=>{renderHandle=0;render();});
    }
    function drawer(open) {
        const shell=$(".shell"); shell.classList.toggle("drawer-open",open??!shell.classList.contains("drawer-open"));
        $(".drawer-button").setAttribute("aria-expanded",String(shell.classList.contains("drawer-open")));
    }
    function jump(target,id) {
        dismissUndo();batch=null;
        view=target;listId=id||"";page=0;$("#query").value="";drawer(false);render();
        for(const el of [$("#page"),$(".pane"),$(".rail")])if(el)el.scrollTop=0;
    }
    function showCalendarDay(day, bringAgenda=false) {
        setCalendarDate(day);jump("calendar");
        if(bringAgenda && $(".shell").classList.contains("stacked"))$(".agenda-heading").scrollIntoView({block:"start"});
    }
    function action(name,payload) {
        if(!state){pendingAction=[name,payload];return;}
        if($("#sheet").open || $("#sources").open || $("#date-jump").open || $("#delete-confirm").open || $("#account-panel").open)return;
        const id=typeof payload==="string"?payload:payload?.id;
        switch(name){
        case "newTask": window.CKEditors.task(null,view==="list"&&!payload?.day&&!payload?.date?listId:null,payload?.day||payload?.date||(view==="today"?dayKey():view==="calendar"?selected:null));break;
        case "editTask":window.CKEditors.task(id);break;
        case "editList":window.CKEditors.list(id||listId);break;
        case "newList":window.CKEditors.list(null);break;
        case "settings":drawer(false);window.CKEditors.settings();break;
        case "startBatch":
            if(view!=="completed" || $("#query").value.trim())break;
            dismissUndo();batch=new Set();render();$("[data-action=pickAll]")?.focus();break;
        case "exitBatch":batch=null;render();$("[data-action=startBatch]")?.focus();break;
        case "pickAll":pickAll(true);break;
        case "trashPicked":confirmBatch();break;
        case "search":$("#query").focus();$("#query").select();break;
        case "clear":dismissUndo();$("#query").value="";page=0;render();break;
        case "undoTask":undoTask();break;
        case "today":setCalendarDate(dayKey());jump("today");break;
        case "calendarToday":showCalendarDay(dayKey());revealCurrentTime();break;
        case "calendarDay":{
            const day=payload?.day;
            if(typeof day!=="string" || !/^\d{4}-\d{2}-\d{2}$/.test(day))return;
            try { M.localISO(day); } catch { return; }
            showCalendarDay(day,true);break;
        }
        case "backToCalendar":{
            const date=$('.calendar-pane [data-date][aria-pressed="true"]');
            $(".calendar-pane").scrollIntoView({block:"start"});date?.focus({preventScroll:true});break;
        }
        case "jumpDate":
            $("#jump-value").value=selected;
            $("#date-jump").showModal();positionDateJump();$("#jump-value").focus();break;
        case "importSchedule":window.CKSchedules.importFile();break;
        case "scheduleSources":
            if(view!=="calendar" || $("#query").value)jump("calendar");
            window.CKSchedules.open();break;
        case "widget":mutate(s=>{s.widgetVisible=!s.widgetVisible;});break;
        case "drawer":drawer();break;
        }
    }
    function moveRow(group,source,target,after) {
        if(source===target)return;
        mutate(s=>{
            const arr=group==="view"?s.options.workspaceOrder:s.lists;
            const a=arr.findIndex(x=>(group==="view"?x:x.id)===source), b=arr.findIndex(x=>(group==="view"?x:x.id)===target);
            if(a<0||b<0)return;
            const moved=arr.splice(a,1)[0];
            arr.splice(b+(after?1:0)-(a<b?1:0),0,moved);
        });
    }
    function wireSplitters() {
        const shell=$(".shell");
        const left={el:$("#sidebar-splitter"),key:"sidebarWidthDip",min:166,direction:1};
        const right={el:$("#aside-splitter"),key:"asideWidthDip",min:228,direction:-1};
        let drag=null;
        const clamp=(value,min,max)=>Math.max(min,Math.min(value,max));
        // An automatic 13rem rail can be narrower than the smallest saved width.
        // Moving its edge outwards must never grow it.
        const adjusted=(side,start,delta)=>delta<0 && start<=side.min ? start : clamp(start+delta,side.min,side.max);
        const requested=side=>(drag?.side===side?drag.preview:null)??side.pending?.value??state.options[side.key];
        function setSize(side,width,max) {
            side.width=Math.round(width);
            side.max=Math.floor(max);
            side.el.setAttribute("aria-valuemin",Math.min(side.width,side.min));
            side.el.setAttribute("aria-valuemax",Math.max(side.width,side.max));
            side.el.setAttribute("aria-valuenow",side.width);
        }
        function layout() {
            if(!state)return;
            const scale=state.options.fontScalePercent/100, space=Math.floor(innerWidth/scale);
            const narrow=innerWidth<=720 || space<610;
            const stacked=innerWidth<=940 || space<left.min+460+right.min;
            shell.classList.toggle("narrow",narrow);
            shell.classList.toggle("stacked",stacked);
            if(!narrow && shell.classList.contains("drawer-open"))drawer(false);
            left.el.hidden=narrow;
            right.el.hidden=stacked || !$("#aside-panel");
            if(drag && (drag.side.el.hidden || scale!==drag.scale)){finish(false);return;}
            // Clamp only the rendered widths. A larger window recovers the user's preferred split.
            const budget=space-(right.el.hidden?420:460);
            const preferredRight=requested(right);
            const nav=clamp(requested(left)||200,left.min,Math.min(360,budget-(right.el.hidden?0:right.min)));
            const railMax=Math.min(480,budget-nav);
            const rail=right.el.hidden?0:Math.min(railMax,preferredRight||Math.max(208,(space-nav)*.24));
            const reserved=right.el.hidden?0:preferredRight?rail:right.min;
            setSize(left,nav,Math.min(360,budget-reserved));
            setSize(right,rail,railMax);
            shell.classList.toggle("slim-nav",!narrow && nav<196);
            shell.style.setProperty("--nav-size",nav*scale+"px");
            shell.style.setProperty("--rail-size",rail*scale+"px");
        }
        function save(side,value) {
            const request=side.pending={value};
            layout();
            H.change(s=>{
                if(s.options[side.key]===value)return false;
                s.options[side.key]=value;
            }).catch(fail).finally(()=>{
                if(side.pending===request){side.pending=null;layout();}
            });
        }
        function finish(commit) {
            if(!drag)return;
            const {side,id,preview,start}=drag;
            drag=null;
            if(side.el.hasPointerCapture(id))side.el.releasePointerCapture(id);
            side.el.classList.remove("dragging");
            shell.classList.remove("resizing");
            if(commit && preview!=null && preview!==start)save(side,preview);
            else layout();
        }
        for(const side of [left,right]) {
            const el=side.el;
            el.addEventListener("pointerdown",e=>{
                if(!e.isPrimary || e.button!==0 || e.ctrlKey || drag || draggingSidebar || el.hidden)return;
                e.preventDefault();
                el.focus({preventScroll:true});
                el.setPointerCapture(e.pointerId);
                drag={side,id:e.pointerId,x:e.clientX,start:side.width,scale:state.options.fontScalePercent/100};
                el.classList.add("dragging");
                shell.classList.add("resizing");
            });
            el.addEventListener("pointermove",e=>{
                if(drag?.side!==side || e.pointerId!==drag.id)return;
                const delta=Math.round(side.direction*(e.clientX-drag.x)/drag.scale);
                const next=delta?adjusted(side,drag.start,delta):null;
                if(next!==drag.preview){drag.preview=next;layout();}
            });
            for(const event of ["pointerup","pointercancel","lostpointercapture"])el.addEventListener(event,e=>{
                if(drag?.side===side && e.pointerId===drag.id)finish(event==="pointerup");
            });
            el.addEventListener("dblclick",e=>{if(!drag && e.button===0)save(side,0);});
            el.addEventListener("keydown",e=>{
                if(drag || e.altKey || e.metaKey || e.ctrlKey || !["ArrowLeft","ArrowRight","Home"].includes(e.key))return;
                e.preventDefault();
                const step=side.direction*(e.key==="ArrowLeft"?-8:8);
                const next=e.key==="Home"?0:adjusted(side,side.width,step);
                if(next!==side.width)save(side,next);
            });
        }
        window.addEventListener("keydown",e=>{
            if(drag && e.key==="Escape"){e.preventDefault();e.stopPropagation();finish(false);}
        },true);
        window.addEventListener("blur",()=>finish(false));
        window.addEventListener("resize",()=>{if(drag)finish(false);else layout();});
        return layout;
    }
    function wireDrag() {
        const nav=$("#navigation"); let dragged=null,pageTimer,edgeTimer,velocity=0,hoverPage=null;
        function setVelocity(v){velocity=v;if(!v){clearInterval(edgeTimer);edgeTimer=null;}else if(!edgeTimer){edgeTimer=setInterval(()=>nav.scrollBy(0,velocity),45);}}
        function clearMark(){nav.querySelectorAll(".drop-before,.drop-after").forEach(x=>x.classList.remove("drop-before","drop-after"));}
        function reset(){if(!dragged)return;dragged=null;draggingSidebar=false;clearMark();clearTimeout(pageTimer);hoverPage=null;setVelocity(0);renderNav(nowISO());}
        function dragPage(dir){
            navPage=Math.max(0,Math.min(Math.ceil(state.lists.length/navSize)-1,navPage+dir));
            // Keep the exact source node attached until drop. Replacing it cancels a native WebKit drag session.
            nav.querySelectorAll('.nav-row[data-group="list"]').forEach(row=>{
                if(row.classList.contains("dragging"))row.classList.add("drag-source");
                else row.remove();
            });
            const controls=nav.querySelector(".pager");
            if(!controls)return;
            controls.insertAdjacentHTML("beforebegin",listNavRows(!$("#query").value.trim())+pager("navPage",navPage,Math.ceil(state.lists.length/navSize)));
            controls.remove();
        }
        nav.addEventListener("dragstart",e=>{
            const row=e.target.closest(".nav-row");if(!row)return;
            dragged={group:row.dataset.group,id:row.dataset.id};draggingSidebar=true;e.dataTransfer.setData("text/plain",row.dataset.id);
            e.dataTransfer.effectAllowed="move";row.classList.add("dragging");
        });
        nav.addEventListener("dragover",e=>{
            if(!dragged)return;
            const row=e.target.closest(".nav-row"), next=e.target.closest('[data-action="navPage"]:not(:disabled)');
            if(next && dragged.group==="list") {
                e.preventDefault();
                if(next!==hoverPage){clearTimeout(pageTimer);hoverPage=next;pageTimer=setTimeout(()=>{dragPage(Number(next.dataset.dir));hoverPage=null;},570);}
            } else {clearTimeout(pageTimer);hoverPage=null;}
            const bounds=nav.getBoundingClientRect();setVelocity(e.clientY<bounds.top+24?-12:e.clientY>bounds.bottom-24?12:0);
            clearMark(); if(!row||row.dataset.group!==dragged.group)return;
            e.preventDefault();e.dataTransfer.dropEffect="move";
            const b=row.getBoundingClientRect();row.classList.add(e.clientY<b.top+b.height/2?"drop-before":"drop-after");
        });
        nav.addEventListener("drop",e=>{
            const row=e.target.closest(".nav-row");
            if(dragged && row?.dataset.group===dragged.group){e.preventDefault();const b=row.getBoundingClientRect();moveRow(dragged.group,dragged.id,row.dataset.id,e.clientY>=b.top+b.height/2);}
            reset();
        });
        nav.addEventListener("dragleave",e=>{if(!nav.contains(e.relatedTarget)){clearMark();setVelocity(0);clearTimeout(pageTimer);hoverPage=null;}});
        document.addEventListener("dragend",reset);
    }
    function start() {
        const pop=$("#date-jump");
        pop.querySelector("form").addEventListener("submit",e=>{
            e.preventDefault();
            const field=$("#jump-value");
            if(!field.reportValidity())return;
            setCalendarDate(field.value);page=0;pop.close();
        });
        pop.querySelector("[data-dismiss]").onclick=()=>pop.close();
        pop.addEventListener("click",e=>{
            if(e.target!==pop)return;
            const r=pop.getBoundingClientRect();
            if(e.clientX<r.left || e.clientX>r.right || e.clientY<r.top || e.clientY>r.bottom)pop.close();
        });
        pop.addEventListener("close",()=>{render();$('[data-action="jumpDate"]')?.focus({preventScroll:true});});
        window.addEventListener("resize",positionDateJump);
        $("#page").addEventListener("dblclick",e=>{
            const track=e.target;
            if(e.button!==0 || !track.matches(".time-track"))return;
            const rect=track.getBoundingClientRect(), halves=Number(track.dataset.hours)*2;
            if(rect.height<=0)return;
            const half=Math.min(halves-1,Math.max(0,Math.floor((e.clientY-rect.top)/rect.height*halves)));
            const hour=Number(track.dataset.first)+Math.floor(half/2);
            action("newTask",{day:track.dataset.column+"T"+String(hour).padStart(2,"0")+(half%2?":30:00":":00:00")});
        });
        document.addEventListener("click",e=>{
            if(!state||e.target.closest("#sheet,#sources,#date-jump,#delete-confirm"))return;
            const item=e.target.closest("button,input");if(!item)return;
            const d=item.dataset;
            if(d.group){jump(d.group==="view"?d.id:"list",d.group==="list"?d.id:null);return;}
            if(d.eventTask!==undefined){
                const entry=calendarEntries(selected)[Number(d.eventTask)];
                if(entry?.type==="event")window.CKEditors.taskFromEvent(entry.obj);
                return;
            }
            if(d.agendaDate){
                setCalendarDate(d.agendaDate);
                const index=Number(d.agendaIndex);
                page=Math.floor(index/perPage);render();
                const row=$(".agenda-items").children[index%perPage];
                if(row){
                    if(row.tagName==="DETAILS")row.open=true;
                    (row.querySelector("summary")||row).focus({preventScroll:true});row.scrollIntoView({block:"nearest"});
                }
                return;
            }
            if(d.date){
                const fromGrid=Boolean(item.closest(".calendar-pane"));
                showCalendarDay(d.date,fromGrid);
                return;
            }
            if(d.calendarView){page=0;mutate(s=>{s.options.calendarView=d.calendarView;});return;}
            if(d.period){const next=shift(selected,Number(d.period)*(state.options.calendarView==="week"?7:1));if(next){setCalendarDate(next);page=0;render();}return;}
            if(d.month){changeMonth(Number(d.month));return;}
            if(d.edit){action(d.edit==="task"?"editTask":"editList",d.id);return;}
            if(d.toggle){toggleTask(d.toggle,item.checked).catch(fail);return;}
            if(d.pick && batch){
                if(item.checked && data.tasks.get(d.pick)?.done)batch.add(d.pick);
                else batch.delete(d.pick);
                updateBatch();return;
            }
            if(d.star){mutate(s=>{const obj=s.tasks.find(t=>t.id===d.star);if(obj)obj.priority=obj.priority?0:1;});return;}
            if(d.action==="page"){dismissUndo();page+=Number(d.dir);render();if(batch)$(".pane").scrollTop=0;return;}
            if(d.action==="navPage"){navPage+=Number(d.dir);renderNav(nowISO());return;}
            if(d.action)action(d.action);
        });
        layoutPanels=wireSplitters();
        wireDrag();
        H.onAction(action);
        $("#query").addEventListener("input",e=>{dismissUndo();if(!e.isComposing){page=0;queueRender();}});
        $("#query").addEventListener("compositionend",()=>{page=0;queueRender();});
        $("#page").addEventListener("change",e=>{if(e.target.id==="sort"){sort=e.target.value;page=0;render();}});
        $("#sheet").addEventListener("close",render);
        document.addEventListener("keydown",e=>{
            if(e.isComposing || e.keyCode===229 || $("#sheet").open || $("#sources").open || $("#delete-confirm").open || pop.open)return;
            if(e.key==="Escape"){if($(".shell").classList.contains("drawer-open"))drawer(false);else if(batch)action("exitBatch");else if($("#query").value)action("clear");return;}
            if(!e.metaKey || e.altKey || e.ctrlKey)return;
            const key=e.key.toLowerCase();
            if(batch && key==="a" && !e.shiftKey && document.activeElement!==$("#query")){
                e.preventDefault();pickAll(false);return;
            }
            if(key==="z" && !e.shiftKey && !e.repeat && !e.defaultPrevented && !$("dialog[open]")) {
                const editing=el=>el?.isContentEditable || el?.closest?.("input, textarea, select");
                if(!editing(e.target) && !editing(document.activeElement) && undoTask())e.preventDefault();
                return;
            }
            const name=key==="n"?(e.shiftKey?"newList":"newTask"):key==="f"?"search":key===","?"settings":"";
            if(name){e.preventDefault();action(name);}
        });
        H.onState(s=>{
            const old=state;state=s;data=index();
            const languageChanged=L.apply();
            if(languageChanged && old) {
                $(".toast").hidden=true;
                window.CKSchedules.languageChanged();
            }
            window.CKSchedules.drawSources();
            if(!old){view=s.options.startView;sort=s.options.taskSort;}
            if(!sort||old?.options.taskSort!==s.options.taskSort)sort=s.options.taskSort;
            if(undo && undo.snapshot!==s)dismissUndo();
            document.documentElement.style.fontSize=(16*s.options.fontScalePercent/100)+"px";
            document.documentElement.dataset.appearance=s.options.appearance;
            document.documentElement.classList.toggle("reduce-motion",s.options.reduceMotion);
            document.body.classList.toggle("compact",s.options.compactRows);
            if(!$("#sheet").open || languageChanged)render(languageChanged);
            else {
                // Keep the open form intact while updating the artwork visible behind it.
                if(old?.options.appearance!==s.options.appearance)
                    $(".progress-art")?.setAttribute("src","today-notebook.svg#"+s.options.appearance);
                layoutPanels();
            }
            window.CKEditors?.syncSettings();
            if(pendingAction){const [n,p]=pendingAction;pendingAction=null;action(n,p);}
        });
        let previousDay=dayKey();
        setInterval(()=>{
            if(!state || document.hidden || $("#sheet").open)return;
            const today=dayKey(); if(previousDay!==today){if(selected===previousDay)setCalendarDate(today);previousDay=today;}
            if(lastRenderedMinute!==nowISO().slice(0,16))queueRender();
        },15000);
        document.addEventListener("visibilitychange",()=>{if(!document.hidden)queueRender();});
    }
    window.CKMain={action};
    window.CKView={esc,color,dayKey,labels,titles,sortNames,calendarModes,getState:()=>state,toast,render};
    document.addEventListener("DOMContentLoaded",start);
})();
