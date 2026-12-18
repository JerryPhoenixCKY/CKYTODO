(()=>{
    "use strict";
    const H=window.CKHost,M=window.CKModel,L=window.CKLocale,$=id=>document.getElementById(id);
    const {t:tr, listName}=L;
    let state,preview=[],today="",lastMeasure="",signature="",flags="";
    let selected=null;
    const rowKey=e=>e.type+":"+e.obj.id;
    let cancelSort;
    const esc=x=>String(x??"").replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
    const cmp=(a,b)=>a<b?-1:a>b?1:0;
    function error(e){$("error").hidden=false;$("error").textContent=e?.message||tr("操作失败，请重试。","Something went wrong. Please try again.");}
    function monthCellAt(event) {
        const cells=$("dots").children, first=cells[0]?.getBoundingClientRect();
        if(!first?.width)return null;
        const pitchX=cells[1].getBoundingClientRect().left-first.left;
        const pitchY=cells[7].getBoundingClientRect().top-first.top;
        // Split the gutter at its midpoint. Native hit testing can round the
        // tiny painted dots into adjoining slots under fractional display scaling.
        const col=Math.round((event.clientX-first.left-first.width/2)/pitchX);
        const row=Math.round((event.clientY-first.top-first.height/2)/pitchY);
        const cell=col>=0 && col<7 && row>=0?cells[row*7+col]:null;
        return cell?.dataset.day?cell:null;
    }
    function pointMonthCell(cell) {
        const map=$("dots"),old=map.querySelector(".pointed");
        if(old===cell)return;
        old?.classList.remove("pointed");cell?.classList.add("pointed");
        map.title=cell?.dataset.label || "";
    }
    function measure() {
        // The desktop may be completely covered by another app. WebKit can pause
        // animation frames in that state, so publish hit regions as soon as layout changes.
        const card=$("card");
        const h=Math.ceil(card.offsetHeight-card.clientHeight+card.querySelector("header").offsetHeight+
            card.querySelector("footer").offsetHeight+card.querySelector(".agenda").offsetHeight);
        const bar=card.querySelector(".bar").getBoundingClientRect();
        const zone=bar.width?bar:card.querySelector(".date-caption").getBoundingClientRect();
        const right=bar.width?$("add").getBoundingClientRect().left-2:zone.right;
        const drag=[zone.left,zone.top,Math.max(0,right-zone.left),zone.height];
        const measurement=[h,...drag].join(",");
        if(h>0 && measurement!==lastMeasure){lastMeasure=measurement;H.command("widgetHeight",{height:h,drag});}
    }
    function paintSelection() {
        let found=false;
        for(const button of $("rows").querySelectorAll(".edit")) {
            const current=!!selected && button.dataset.type===selected.type && button.dataset.id===selected.id;
            button.parentElement.classList.toggle("selected",current);
            if(current) {button.setAttribute("aria-current","true");found=true;}
            else button.removeAttribute("aria-current");
        }
        if(!found)selected=null;
    }
    function wireRowSort() {
        const rows=$("rows"),pane=rows.closest("section");
        let press=null,suppressClick=false;
        function mark() {
            const p=press;
            p.target?.classList.remove("insert-before","insert-after");
            p.target=null;p.speed=0;
            const bounds=pane.getBoundingClientRect();
            if(p.x<bounds.left || p.x>=bounds.right || p.y<bounds.top || p.y>=bounds.bottom)return;
            const edge=Math.min(24,bounds.height/4);
            p.speed=p.y<bounds.top+edge?-7:p.y>=bounds.bottom-edge?7:0;
            for(const row of rows.children) {
                const b=row.getBoundingClientRect();
                if(p.y>=b.bottom && row.nextElementSibling)continue;
                const after=p.y>=b.top+b.height/2;
                if(row===p.row || (after?row.nextElementSibling:row.previousElementSibling)===p.row)return;
                p.target=row;p.after=after;
                row.classList.add(after?"insert-after":"insert-before");
                return;
            }
        }
        function finish(commit=false) {
            const p=press;if(!p)return;
            press=null;
            clearTimeout(p.hold);clearInterval(p.scroll);
            if(p.capture.hasPointerCapture(p.id))p.capture.releasePointerCapture(p.id);
            if(!commit || p.held)suppressClick=true;
            rows.classList.remove("sorting");
            p.row.classList.remove("moving");
            p.target?.classList.remove("insert-before","insert-after");
            if(!commit || !p.target)return;
            const before=state,visible=preview.map(rowKey);
            const key=row=>{const d=row.querySelector(".edit").dataset;return d.type+":"+d.id;};
            const source=key(p.row),target=key(p.target);
            // Never replay a position measured against a stale widget snapshot.
            H.change(s=>before===state && M.moveWidgetRow(s,visible,source,target,p.after))
                .then(()=>{$("error").hidden=true;},error);
        }
        const cancel=()=>finish();
        document.addEventListener("pointerdown",()=>{suppressClick=false;},true);
        document.addEventListener("click",e=>{
            if(suppressClick && e.detail){e.preventDefault();e.stopPropagation();}
        },true);
        rows.addEventListener("pointerdown",e=>{
            const row=e.target.closest(".row");
            if(!row || e.target.closest("input") || !e.isPrimary || e.button!==0 || e.ctrlKey || press || preview.length<2)return;
            const capture=e.target.closest(".edit")||row;
            capture.setPointerCapture(e.pointerId);
            const p=press={row,capture,id:e.pointerId,startX:e.clientX,startY:e.clientY,speed:0};
            p.hold=setTimeout(()=>{
                p.held=true;
                row.classList.add("moving");rows.classList.add("sorting");
                p.scroll=setInterval(()=>{
                    if(!p.speed)return;
                    const previous=pane.scrollTop;
                    pane.scrollTop+=p.speed;
                    if(previous!==pane.scrollTop)mark();
                },35);
            },350);
        });
        function track(e) {
            const p=press;
            if(!p || p.id!==e.pointerId)return;
            const delta=Math.hypot(e.clientX-p.startX,e.clientY-p.startY);
            if(!p.held){if(delta>6)cancel();return;}
            if(delta<3 && !p.moved)return;
            p.moved=true;p.x=e.clientX;p.y=e.clientY;mark();
        }
        rows.addEventListener("pointermove",track);
        rows.addEventListener("pointerup",e=>{
            if(press?.id!==e.pointerId)return;
            track(e);finish(true);
        });
        for(const event of ["pointercancel","lostpointercapture"])rows.addEventListener(event,e=>{
            if(press?.id===e.pointerId)cancel();
        });
        window.addEventListener("keydown",e=>{if(press && e.key==="Escape"){e.preventDefault();cancel();}});
        window.addEventListener("blur",cancel);
        window.addEventListener("resize",cancel);
        document.addEventListener("visibilitychange",cancel);
        return cancel;
    }
    function renderRows(clock) {
        const now=clock.slice(0,10);
        const next=new Date(now+"T12:00:00");next.setDate(next.getDate()+1);
        const tomorrow=next.getFullYear()<=9999?M.localISO(next).slice(0,10):"";
        const newFlags=preview.map(e=>e.obj.due && (M.timed(e.obj)?e.obj.due<clock:e.obj.due.slice(0,10)<now)?"1":"0").join("");
        const {widgetCategories,widgetPriority}=state.options;
        const nextSignature=JSON.stringify([H.language,widgetCategories,widgetPriority,preview]);
        if(signature===nextSignature && flags===now+newFlags)return;
        cancelSort();
        signature=nextSignature;flags=now+newFlags;
        $("rows").innerHTML=preview.map((e,i)=>{
            const o=e.obj,day=o.due?.slice(0,10),late=newFlags[i]==="1";
            const year=day && day.slice(0,4)!==now.slice(0,4)?day.slice(0,4)+"/":"";
            const due=!day?tr("无截止日期","No due date"):day===now?tr("今天","Today"):day===tomorrow?tr("明天","Tomorrow"):year+Number(day.slice(5,7))+"/"+Number(day.slice(8,10));
            const timeLabel=day?(M.timed(o)?" "+o.due.slice(11,16):tr(" 全天"," All day")):"";
            const name=e.type==="list"?listName(o):o.title;
            const priority=widgetPriority && o.priority?(o.priority===2?tr("紧急","Urgent"):tr("重要","Important")):"";
            const detail=(day||tr("无截止日期","No due date"))+timeLabel+(widgetCategories?" · "+e.category:"")+
                (priority?" · "+priority:"")+
                (preview.length>1?"\n"+tr("长按并拖动调整顺序","Hold and drag to reorder"):"");
            const category=widgetCategories?` <span class="list-tag"><i style="--dot:${e.color}"></i>${esc(e.category)}</span>`:"";
            return `<div class="row">`+
              (e.type==="task"?`<input type="checkbox" data-toggle="${esc(o.id)}" aria-label="${tr("完成","Complete")} ${esc(o.title)}">`:`<span class="list-marker" aria-hidden="true">▤</span>`)+
              `<button class="edit" type="button" data-type="${e.type}" data-id="${esc(o.id)}" title="${esc(name+"\n"+detail)}"><b>${esc(name)}</b><small><span class="${late?"late":day===now?"today":""}">${late?tr("已逾期 ","Overdue "):""}${due}${timeLabel}</span>${category}</small></button>`+
              (priority?`<b class="priority ${o.priority===2?"urgent":""}" title="${priority}" data-mark="${o.priority===2?"!!":"!"}"><span>${priority}</span></b>`:"")+"</div>";
        }).join("")||`<p class="empty">${tr("暂无待办","No tasks yet")}</p>`;
        paintSelection();
        measure();
    }
    function rebuild() {
        if(!state)return;
        if(!state.widgetVisible && selected){selected=null;paintSelection();}
        const date=new Date(),clock=M.localISO(date);today=clock.slice(0,10);
        const options=state.options,last=new Date(date);last.setDate(last.getDate()+6);
        const end=last.getFullYear()<=9999?M.localISO(last).slice(0,10):"9999-12-31";
        const marked=new Set(),lists=new Map(state.lists.map(l=>[l.id,l])),limit=options.widgetRows;
        let count=0;preview=[];
        function order(a,b){return cmp(a.obj.due||"~",b.obj.due||"~")||(b.obj.priority||0)-(a.obj.priority||0)||cmp(a.obj.created||"",b.obj.created||"")||a.obj.title.localeCompare(b.obj.title);}
        function add(o,type,l) {
            const day=o.due?.slice(0,10);
            if(o.done || (options.widgetImportantOnly && !(o.priority>0)))return;
            if(options.widgetScope==="today" && day!==today)return;
            if(options.widgetScope==="week" && (!day || day<today || day>end))return;
            count++;
            if(day?.slice(0,7)===today.slice(0,7))marked.add(Number(day.slice(8)));
            const e={obj:o,type,category:type==="task"?listName(l):tr("清单截止","List due"),color:/^#[0-9a-f]{6}$/i.test(l?.color||"")?l.color:"var(--accent)"};
            if(preview.length===limit && order(e,preview[limit-1])>=0)return;
            const index=preview.findIndex(v=>order(e,v)<0);preview.splice(index<0?preview.length:index,0,e);
            if(preview.length>limit)preview.pop();
        }
        for(const t of state.tasks)add(t,"task",lists.get(t.listId));
        if(options.widgetListDeadlines)for(const l of state.lists)if(l.due)add(l,"list",l);
        if(options.widgetOrder.length) {
            const byId=new Map(preview.map(e=>[rowKey(e),e]));
            preview=M.applyWidgetOrder(preview.map(rowKey),options.widgetOrder).map(id=>byId.get(id));
        }
        document.documentElement.style.fontSize=(15*(options.widgetFontScalePercent||options.fontScalePercent)/100)+"px";
        document.documentElement.dataset.appearance=options.appearance;
        document.documentElement.classList.toggle("reduce-motion",options.reduceMotion);
        document.documentElement.classList.toggle("compact",options.widgetCompact);
        document.documentElement.classList.toggle("fixed-height",options.widgetHeightDip>0);
        $("dots").hidden=!options.widgetCalendar;
        $("date").textContent=today.slice(8);
        $("date").setAttribute("aria-label",L.date(today,true)+tr("，打开今天的日历",", open today in Calendar"));
        $("month").textContent=today.slice(0,7).replace("-","/");
        $("weekday").textContent=L.weekday(date.getDay(),L.en?"short":"long");
        $("count").textContent=String(count).padStart(2,"0");
        const scope=options.widgetScope==="today"?tr("今天截止","Due today"):options.widgetScope==="week"?tr("未来 7 天","Next 7 days"):"";
        $("scope").textContent=scope?(scope+(options.widgetImportantOnly?tr(" · 重要"," ★"):"")):options.widgetImportantOnly?tr("重要待办","Important"):tr("待办日程","Up next");
        const first=new Date(today.slice(0,7)+"-01T12:00:00"),week=(first.getDay()-(options.sundayFirst?0:1)+7)%7;
        const lastDay=new Date(first);lastDay.setMonth(lastDay.getMonth()+1,0);
        let dots="";for(let i=0;i<week;i++)dots+='<i class="skip"></i>';
        for(let i=1;i<=lastDay.getDate();i++) {
            const key=today.slice(0,8)+String(i).padStart(2,"0"),isMarked=marked.has(i);
            const weekday=L.weekday((first.getDay()+i-1)%7);
            const tip=L.date(key)+" "+weekday+(isMarked?tr(" · 有截止事项"," · Deadlines"):"")+tr(" · 打开日历"," · Open Calendar");
            dots+=`<i data-day="${key}" data-label="${tip}" class="${i===date.getDate()?"now ":""}${isMarked?"on":""}"></i>`;
        }
        $("dots").innerHTML=dots;$("dots").removeAttribute("title");renderRows(clock);measure();
    }
    function tick() {
        if(!state || document.hidden)return;
        const clock=M.localISO(new Date());
        if(clock.slice(0,10)!==today)rebuild();else renderRows(clock);
    }
    document.addEventListener("DOMContentLoaded",()=>{
        cancelSort=wireRowSort();
        H.onState(s=>{cancelSort();state=s;L.apply();rebuild();});
        $("open").onclick=()=>H.command("openMain");
        const openToday=()=>H.command("calendarDay",{day:M.localISO(new Date()).slice(0,10)});
        $("date").onclick=openToday;
        const map=$("dots");
        map.onpointermove=map.onpointerdown=map.onpointerup=e=>pointMonthCell(monthCellAt(e));
        map.onpointerleave=()=>pointMonthCell(null);
        map.onclick=e=>{
            const cell=e.detail?(map.querySelector(".pointed") || monthCellAt(e)):e.target.closest("[data-day]");
            const day=cell?.dataset.day;
            if(day)H.command("calendarDay",{day});
            else if(!e.detail && e.target===map)openToday();
        };
        $("add").onclick=()=>H.command("newTask",{day:M.localISO(new Date()).slice(0,10)});
        $("hide").onclick=()=>H.change(s=>{s.widgetVisible=false;}).catch(error);
        $("rows").addEventListener("click",ev=>{
            const el=ev.target.closest("button,input");if(!el)return;
            if(el.dataset.toggle){H.change(s=>M.toggleTask(s,el.dataset.toggle)).catch(e=>{el.checked=false;error(e);});return;}
            selected={type:el.dataset.type,id:el.dataset.id};
            paintSelection();
            H.command(el.dataset.type==="list"?"editList":"editTask",{id:el.dataset.id});
        });
        const observer=new ResizeObserver(measure);
        for(const el of [$("card"),...$("card").querySelectorAll(".agenda,header,footer,.date-caption,#add")])observer.observe(el);
        window.addEventListener("resize",measure);
        document.addEventListener("visibilitychange",()=>{if(!document.hidden){tick();measure();}});
        window.addEventListener("cky-tick",tick);setInterval(tick,30000);
    });
})();
