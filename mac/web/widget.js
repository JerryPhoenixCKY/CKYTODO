(()=>{
    "use strict";
    const H=window.CKHost,M=window.CKModel,$=id=>document.getElementById(id);
    let state,preview=[],today="",lastMeasure="",signature="",measureHandle=0,flags="";
    let selected=null;
    const esc=x=>String(x??"").replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
    const cmp=(a,b)=>a<b?-1:a>b?1:0;
    function error(e){$("error").hidden=false;$("error").textContent=e?.message||"操作失败，请重试。";}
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
        if(measureHandle)return;
        measureHandle=requestAnimationFrame(()=>{
            measureHandle=0;
            const card=$("card");
            const h=Math.ceil(card.offsetHeight-card.clientHeight+card.querySelector("header").offsetHeight+
                card.querySelector("footer").offsetHeight+card.querySelector(".agenda").offsetHeight);
            const bar=card.querySelector(".bar").getBoundingClientRect();
            // The short header merges both bands. Move the native drag handle
            // over the month caption so the day, month map and add button keep receiving clicks.
            const zone=bar.width?bar:card.querySelector(".date-caption").getBoundingClientRect();
            const right=bar.width?$("add").getBoundingClientRect().left-2:zone.right;
            const drag=[zone.left,zone.top,Math.max(0,right-zone.left),zone.height];
            const measurement=[h,...drag].join(",");
            if(h>0&&measurement!==lastMeasure){lastMeasure=measurement;H.command("widgetHeight",{height:h,drag});}
        });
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
    function renderRows(clock) {
        const now=clock.slice(0,10);
        const next=new Date(now+"T12:00:00");next.setDate(next.getDate()+1);
        const tomorrow=next.getFullYear()<=9999?M.localISO(next).slice(0,10):"";
        const newFlags=preview.map(e=>e.obj.due && (M.timed(e.obj)?e.obj.due<clock:e.obj.due.slice(0,10)<now)?"1":"0").join("");
        const nextSignature=JSON.stringify(preview);
        if(signature===nextSignature && flags===now+newFlags)return;
        signature=nextSignature;flags=now+newFlags;
        $("rows").innerHTML=preview.map((e,i)=>{
            const o=e.obj,day=o.due?.slice(0,10),late=newFlags[i]==="1", due=!day?"无截止日期":day===now?"今天":day===tomorrow?"明天":Number(day.slice(5,7))+"/"+Number(day.slice(8,10));
            const timeLabel=day?(M.timed(o)?" "+o.due.slice(11,16):" 全天"):"";
            const detail=(day||"无截止日期")+timeLabel+" · "+e.category;
            return `<div class="row">`+
              (e.type==="task"?`<input type="checkbox" data-toggle="${esc(o.id)}" aria-label="完成 ${esc(o.title)}">`:`<span class="list-marker" aria-hidden="true">▤</span>`)+
              `<button class="edit" type="button" data-type="${e.type}" data-id="${esc(o.id)}" title="${esc(o.title+"\n"+detail)}"><b>${esc(o.title)}</b><small><span class="${late?"late":day===now?"today":""}">${late?"已逾期 ":""}${due}${timeLabel}</span> <i style="--dot:${e.color}"></i>${esc(e.category)}</small></button>`+
              (o.priority?`<b class="priority ${o.priority===2?"urgent":""}">${o.priority===2?"紧急":"重要"}</b>`:"")+"</div>";
        }).join("")||`<p class="empty">暂无待办</p>`;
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
            const e={obj:o,type,category:type==="task"?l?.title:"清单截止",color:/^#[0-9a-f]{6}$/i.test(l?.color||"")?l.color:"#a882ff"};
            if(preview.length===limit && order(e,preview[limit-1])>=0)return;
            const index=preview.findIndex(v=>order(e,v)<0);preview.splice(index<0?preview.length:index,0,e);
            if(preview.length>limit)preview.pop();
        }
        for(const t of state.tasks)add(t,"task",lists.get(t.listId));
        if(options.widgetListDeadlines)for(const l of state.lists)if(l.due)add(l,"list",l);
        document.documentElement.style.fontSize=(15*options.fontScalePercent/100)+"px";
        document.documentElement.classList.toggle("fixed-height",options.widgetHeightDip>0);
        $("date").textContent=today.slice(8);
        $("date").setAttribute("aria-label",date.getFullYear()+"年"+(date.getMonth()+1)+"月"+date.getDate()+"日，打开今天的日历");
        $("month").textContent=today.slice(0,7).replace("-","/");
        $("weekday").textContent="星期"+"日一二三四五六"[date.getDay()];
        $("count").textContent=String(count).padStart(2,"0");
        const scope=options.widgetScope==="today"?"今天截止":options.widgetScope==="week"?"未来 7 天":"";
        $("scope").textContent=scope?(scope+(options.widgetImportantOnly?" · 重要":"")):options.widgetImportantOnly?"重要待办":"待办日程";
        const first=new Date(today.slice(0,7)+"-01T12:00:00"),week=(first.getDay()-(options.sundayFirst?0:1)+7)%7;
        const lastDay=new Date(first);lastDay.setMonth(lastDay.getMonth()+1,0);
        let dots="";for(let i=0;i<week;i++)dots+='<i class="skip"></i>';
        for(let i=1;i<=lastDay.getDate();i++) {
            const key=today.slice(0,8)+String(i).padStart(2,"0"),isMarked=marked.has(i);
            const weekday="日一二三四五六"[(first.getDay()+i-1)%7];
            const tip=(date.getMonth()+1)+"月"+i+"日 星期"+weekday+(isMarked?" · 有截止事项":"")+" · 打开日历";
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
        H.onState(s=>{state=s;rebuild();});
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
        document.addEventListener("visibilitychange",tick);
        window.addEventListener("cky-tick",tick);setInterval(tick,30000);
    });
})();
