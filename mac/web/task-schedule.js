// The editor keeps the draft in native form controls. The model generates both
// the dates shown here and the next task created when an occurrence is finished.
(() => {
    "use strict";
    const M=window.CKModel;
    const L=window.CKLocale, {t:tr,weekday}=L;
    const frequencies=()=>[["none",tr("不重复","Does not repeat")],["daily",tr("每天","Daily")],["weekly",tr("每周","Weekly")],["monthly",tr("每月","Monthly")],["yearly",tr("每年","Yearly")]];
    const units={daily:["天","day"],weekly:["周","week"],monthly:["个月","month"],yearly:["年","year"]};
    const pad=n=>String(n).padStart(2,"0");
    const options=items=>items.map(([v,t])=>`<option value="${v}">${t}</option>`).join("");
    const repeatDays=()=>Array.from({length:31},(_,i)=>[i+1,tr(`${i+1} 日`,`Day ${i+1}`)]);
    const slots=Array.from({length:48},(_,i)=>pad(Math.floor(i/2))+":"+(i%2?"30":"00"));
    const dateIcon='<svg aria-hidden="true" viewBox="0 0 24 24"><rect x="3.5" y="5.5" width="17" height="15" rx="2"/><path d="M7.5 3v5m9-5v5M4 10.5h16"/></svg>';
    const clockIcon='<svg aria-hidden="true" viewBox="0 0 24 24"><circle cx="12" cy="12" r="8.5"/><path d="M12 6.5v6l4 2"/></svg>';
    const utcDate=key=>new Date(key+"T00:00:00Z");
    const dateKey=date=>date.toISOString().slice(0,10);
    const weekdayOf=key=>utcDate(key).getUTCDay();
    const dayLabel=(key,withYear=false)=>{
        const day=weekday(weekdayOf(key),"short");
        return L.en ? day+", "+L.date(key,withYear) : (withYear?key.slice(0,4)+" · ":"")+L.date(key)+" "+day;
    };

    function markup(sundayFirst) {
        const weekOrder=Array.from({length:7},(_,i)=>(i+(sundayFirst?0:1))%7);
        const weekButtons=weekOrder.map(n=>`<button type="button" data-weekday="${n}" aria-label="${weekday(n)}" aria-pressed="false">${weekday(n,"narrow")}</button>`).join("");
        return `<section class="task-schedule">
          <div class="deadline-pair">
            <div><span class="schedule-label" id="schedule-date-label">${tr("截止日期","Due date")}</span>
              <details id="schedule-date"><summary aria-labelledby="schedule-date-label schedule-date-value">${dateIcon}<span id="schedule-date-value"></span></summary>
                <div class="picker-body"><div class="monthbar"><strong id="picker-month" aria-live="polite"></strong>
                  <button type="button" data-shift-month="-1" aria-label="${tr("上个月","Previous month")}">‹</button><button type="button" data-shift-month="1" aria-label="${tr("下个月","Next month")}">›</button></div>
                  <div id="picker-grid" class="mini monthgrid" role="group" aria-label="${tr("选择日期","Choose date")}"></div>
                  <label class="field"><span>${tr("输入日期","Enter date")}</span><input id="field-date" type="date" min="0001-01-01" max="9999-12-31"></label>
                </div></details>
            </div>
            <div><span class="schedule-label" id="schedule-time-label">${tr("截止时间","Due time")}</span>
              <details id="schedule-time"><summary aria-labelledby="schedule-time-label schedule-time-value">${clockIcon}<span id="schedule-time-value"></span></summary>
                <div class="picker-body">
                  <label class="field"><span>${tr("输入时间","Enter time")}</span><input id="field-time" type="time" step="60"></label>
                  <label class="field"><span>${tr("选择时段","Time slot")}</span><select id="schedule-slot">${options([["",tr("半小时时段","30-minute slots")],...slots.map(t=>[t,t])])}</select></label>
                  <div class="quick-dates time-presets" role="group" aria-label="${tr("快捷时间","Quick times")}">${["","09:00","14:00","18:00"].map(t=>`<button type="button" data-time="${t}">${t||tr("全天","All day")}</button>`).join("")}</div>
                </div></details>
            </div>
          </div>
          <div class="quick-dates schedule-days" role="group" aria-label="${tr("快捷截止日期","Quick dates")}"><button type="button" data-day="today">${tr("今天","Today")}</button><button type="button" data-day="tomorrow">${tr("明天","Tomorrow")}</button><button type="button" data-day="week">${tr("一周后","In a week")}</button><button type="button" data-day="clear" aria-label="${tr("清除日期和时间","Clear date and time")}">${tr("清除","Clear")}</button></div>
          <div class="repeat-editor">
            <label class="field"><span>${tr("重复周期","Repeat")}</span><select id="task-repeat">${options(frequencies())}</select></label>
            <div id="repeat-settings" hidden>
              <label class="repeat-interval">${tr("每隔","Every")} <input id="repeat-interval" type="number" inputmode="numeric" min="1" max="999" step="1" required aria-label="${tr("重复间隔","Repeat interval")}"> <span id="repeat-unit"></span></label>
              <div id="repeat-week" hidden><span class="schedule-label" id="week-label">${tr("重复日","Repeat on")}</span><div class="repeat-weekdays" role="group" aria-labelledby="week-label">${weekButtons}</div></div>
              <div id="repeat-month" hidden>
                <label class="field"><span id="repeat-month-label">${tr("每月重复方式","Repeat by")}</span>
                  <select id="repeat-pattern">${options([["day",tr("按日期","Day of month")],["weekday",tr("按第几个星期几","Weekday")]])}</select></label>
                <label class="field" id="month-day-field"><span>${tr("日期","Day")}</span><select id="repeat-month-day">${options([[0,tr("同截止日","Due day")],...repeatDays()])}</select></label>
                <div id="ordinal-fields" class="schedule-inline" hidden><label class="field"><span>${tr("顺序","Which week")}</span><select id="repeat-ordinal">${options([[1,tr("第一个","First")],[2,tr("第二个","Second")],[3,tr("第三个","Third")],[4,tr("第四个","Fourth")],[-1,tr("最后一个","Last")]])}</select></label><label class="field"><span>${tr("星期","Weekday")}</span><select id="repeat-weekday">${options(weekOrder.map(n=>[n,weekday(n)]))}</select></label></div>
              </div>
              <div class="schedule-inline"><label class="field"><span>${tr("结束条件","Ends")}</span><select id="repeat-end">${options([["never",tr("不设结束","Never")],["date",tr("截至日期","On date")],["count",tr("指定次数","After")]])}</select></label>
                <label class="field" id="until-field" hidden><span>${tr("结束日期（含当天）","Last date (inclusive)")}</span><input id="repeat-until" type="date" min="0001-01-01" max="9999-12-31" required></label>
                <label class="field" id="count-field" hidden><span>${tr("总次数（含首次）","Total (including first)")}</span><input id="repeat-count" type="number" inputmode="numeric" min="1" max="9999" step="1" required></label></div>
              <div class="repeat-preview" aria-live="polite"><span class="schedule-label">${tr("日期预览（含当前截止日）","Preview including this due date")}</span><div id="repeat-preview"></div></div>
            </div>
          </div></section>`;
    }

    function attach(root,original,sundayFirst) {
        const $=s=>root.querySelector(s);
        const fieldDate=$("#field-date"),fieldTime=$("#field-time"),calendar=$("#schedule-date"),clock=$("#schedule-time");
        const frequency=$("#task-repeat"),end=$("#repeat-end"),pattern=$("#repeat-pattern");
        const initDay=original.due?.slice(0,10)||window.CKView.dayKey();
        fieldDate.value=original.due?.slice(0,10)||"";
        fieldTime.value=M.timed(original)?original.due.slice(11,16):"";
        frequency.value=original.repeat||"none";
        $("#repeat-interval").value=original.repeatInterval||1;
        $("#repeat-month-day").value=original.repeatMonthDay||0;
        pattern.value=original.repeatOrdinal?"weekday":"day";
        $("#repeat-ordinal").value=original.repeatOrdinal||1;
        $("#repeat-weekday").value=original.repeatOrdinal?original.repeatWeekday:weekdayOf(initDay);
        end.value=original.repeatUntil?"date":original.repeatCount?"count":"never";
        $("#repeat-until").value=original.repeatUntil?.slice(0,10)||"";
        $("#repeat-count").value=original.repeatCount||10;
        let weekdayMask=original.repeatWeekdays||0,month=initDay.slice(0,7),gridFocus=initDay;
        let defaultOrdinal=!original.repeatOrdinal;
        const weekStart=sundayFirst?0:1;
        const weekButtons=Array.from(root.querySelectorAll("[data-weekday]"));
        const selectedDay=()=>fieldDate.validity.valid?fieldDate.value:"";
        function useDateForOrdinal(day) {
            if(!defaultOrdinal||!day)return;
            const ordinal=Math.ceil(Number(day.slice(8))/7);
            $("#repeat-ordinal").value=ordinal>4?-1:ordinal;
            $("#repeat-weekday").value=weekdayOf(day);
        }
        useDateForOrdinal(initDay);

        function drawMonth() {
            const first=utcDate(month+"-01"),offset=(first.getUTCDay()-weekStart+7)%7;
            const last=new Date(first);last.setUTCMonth(last.getUTCMonth()+1,0);
            let html="";
            for(let i=0;i<7;i++)html+=`<span class="weekday">${weekday((i+weekStart)%7,"narrow")}</span>`;
            for(let i=0;i<offset;i++)html+="<span></span>";
            const today=window.CKView.dayKey();
            for(let n=1;n<=last.getUTCDate();n++){
                const day=month+"-"+pad(n),selected=day===fieldDate.value,now=day===today;
                html+=`<button type="button" class="day${selected?" selected":""}${now?" now":""}" tabindex="${day===gridFocus?0:-1}" data-pick-day="${day}" aria-label="${day} ${weekday(weekdayOf(day))}" aria-pressed="${selected}" ${now?'aria-current="date"':""}><b class="digit">${n}</b></button>`;
            }
            $("#picker-month").textContent=tr(Number(month.slice(0,4))+" 年 "+Number(month.slice(5))+" 月",L.monthYear(month));
            $("#picker-grid").innerHTML=html;
            $('[data-shift-month="-1"]').disabled=month==="0001-01";
            $('[data-shift-month="1"]').disabled=month==="9999-12";
        }
        function focusPicker(panel){panel.open=false;panel.querySelector("summary").focus();}
        function announceDay() {
            fieldDate.dispatchEvent(new Event("change",{bubbles:true}));
        }
        function chooseTime(time) {
            fieldTime.value=time;
            if(time && !fieldDate.value){fieldDate.value=window.CKView.dayKey();announceDay();}
            focusPicker(clock);refresh();
        }
        function readRule(focusError=false) {
            const fail=(el,message)=>{if(focusError)el.focus();throw new Error(message);};
            const number=(id,min,max)=>{const el=$(id),n=el.valueAsNumber;
                if(!Number.isInteger(n)||n<min||n>max)fail(el,tr(`请输入 ${min} 至 ${max} 之间的整数。`,`Enter a whole number between ${min} and ${max}.`));
                return n;};
            const rule={repeat:frequency.value,repeatInterval:1,repeatWeekdays:0,repeatMonthDay:0,
                repeatOrdinal:0,repeatWeekday:0,repeatCount:0,repeatUntil:null};
            if(rule.repeat==="none")return rule;
            rule.repeatInterval=number("#repeat-interval",1,999);
            if(rule.repeat==="weekly")rule.repeatWeekdays=weekdayMask;
            if(rule.repeat==="monthly"||rule.repeat==="yearly"){
                if(pattern.value==="day")rule.repeatMonthDay=Number($("#repeat-month-day").value);
                else {rule.repeatOrdinal=Number($("#repeat-ordinal").value);rule.repeatWeekday=Number($("#repeat-weekday").value);}
            }
            if(end.value==="count")rule.repeatCount=number("#repeat-count",1,9999);
            if(end.value==="date"){
                const el=$("#repeat-until");
                if(!el.value||!el.checkValidity())fail(el,tr("请选择有效的结束日期。","Choose a valid end date."));
                if(fieldDate.value && el.value<fieldDate.value)fail(el,tr("结束日期不能早于当前截止日期。","The end date must be on or after the due date."));
                rule.repeatUntil=el.value;
            }
            return rule;
        }
        function refresh() {
            const day=selectedDay(),time=fieldTime.value,freq=frequency.value;
            $("#schedule-date-value").textContent=day?dayLabel(day,true):tr("选择日期","Choose date");
            $("#schedule-time-value").textContent=time||tr("全天","All day");
            $("#schedule-slot").value=slots.includes(time)?time:"";
            root.querySelectorAll("[data-time]").forEach(b=>b.setAttribute("aria-pressed",String(b.dataset.time===time)));
            $("#repeat-settings").hidden=freq==="none";
            if(freq==="none")return;
            const [zhUnit,enUnit]=units[freq];
            $("#repeat-unit").textContent=tr(zhUnit,enUnit+(Number($("#repeat-interval").value)===1?"":"s"));
            $("#repeat-week").hidden=freq!=="weekly";
            const selectedMask=weekdayMask||(1<<weekdayOf(day||window.CKView.dayKey()));
            weekButtons.forEach(b=>b.setAttribute("aria-pressed",String(!!(selectedMask & (1<<Number(b.dataset.weekday))))));
            $("#repeat-month").hidden=freq!=="monthly"&&freq!=="yearly";
            $("#repeat-month-label").textContent=freq==="yearly"&&day?tr("每年 "+Number(day.slice(5,7))+" 月的重复方式","Repeat every "+L.monthName(day)):tr("每月重复方式","Repeat by");
            const dayOfMonth=day&&(original.repeatDay&&original.due?.slice(0,10)===day?original.repeatDay:Number(day.slice(8)));
            $("#repeat-month-day").options[0].textContent=tr("同截止日","Due day")+(day?tr("（"+dayOfMonth+" 日）"," ("+dayOfMonth+")"):"");
            $("#month-day-field").hidden=pattern.value!=="day";
            $("#ordinal-fields").hidden=pattern.value!=="weekday";
            $("#until-field").hidden=end.value!=="date";
            $("#count-field").hidden=end.value!=="count";
            const preview=$("#repeat-preview");preview.replaceChildren();
            if(!day){preview.textContent=tr("选择截止日期后可预览。","Choose a due date to see a preview.");return;}
            try {
                const same=day===original.due?.slice(0,10) && time===(M.timed(original)?original.due.slice(11,16):"");
                const candidate={...readRule(),due:same?original.due:day+"T"+(time||"00:00")+":00",hasDueTime:!!time};
                M.reconcileRecurrence(candidate,original,original);
                const dates=M.previewRecurrence(candidate,3);
                for(const stamp of dates){
                    const chip=document.createElement("span");chip.className="date-chip";
                    const otherYear=stamp.slice(0,4)!==day.slice(0,4);
                    chip.textContent=L.en ? dayLabel(stamp.slice(0,10),otherYear) :
                        (otherYear?Number(stamp.slice(0,4))+"年":"")+dayLabel(stamp.slice(0,10));
                    chip.title=stamp.slice(0,10)+(time?" "+time:tr(" 全天"," All day"));
                    preview.append(chip);
                }
                if(dates.length===1){
                    const finalNote=document.createElement("small");
                    finalNote.textContent=tr("本次是这一周期的最后一期。","This is the last occurrence.");preview.append(finalNote);
                }
            }catch(err){preview.textContent=err.message;}
        }
        function syncDate(){
            const day=selectedDay();
            if(day){month=day.slice(0,7);gridFocus=day;useDateForOrdinal(day);}
            if(calendar.open)drawMonth();refresh();
        }
        // Keep listeners on controls in this editor instance. Dismissing the
        // draft discards its calendar state and all handlers with its nodes.
        const section=$(".task-schedule");
        for(const panel of [calendar,clock])panel.addEventListener("toggle",()=>{
            if(!panel.open)return;
            (panel===calendar?clock:calendar).open=false;
            if(panel===calendar){gridFocus=selectedDay()||window.CKView.dayKey();month=gridFocus.slice(0,7);drawMonth();}
        });
        section.addEventListener("keydown",e=>{
            if(e.isComposing||e.keyCode===229)return;
            const open=e.target.closest("details[open]");
            if(open && e.key==="Escape"){e.preventDefault();e.stopPropagation();focusPicker(open);return;}
            const day=e.target.dataset.pickDay;
            if(!day)return;
            const delta={ArrowLeft:-1,ArrowRight:1,ArrowUp:-7,ArrowDown:7}[e.key];
            if(!delta)return;
            e.preventDefault();const d=utcDate(day);d.setUTCDate(d.getUTCDate()+delta);
            if(d.getUTCFullYear()<1||d.getUTCFullYear()>9999)return;
            gridFocus=dateKey(d);month=gridFocus.slice(0,7);drawMonth();$(`[data-pick-day="${gridFocus}"]`).focus();
        });
        section.addEventListener("click",e=>{
            const b=e.target.closest("button");if(!b)return;
            if(b.hasAttribute("data-time")){chooseTime(b.dataset.time);return;}
            if(b.dataset.pickDay){fieldDate.value=b.dataset.pickDay;announceDay();focusPicker(calendar);return;}
            if(b.dataset.shiftMonth){
                const d=utcDate(month+"-01");d.setUTCMonth(d.getUTCMonth()+Number(b.dataset.shiftMonth));
                gridFocus=dateKey(d);month=gridFocus.slice(0,7);drawMonth();return;
            }
            if(b.hasAttribute("data-weekday")){
                const current=weekdayMask||(1<<weekdayOf(selectedDay()||window.CKView.dayKey()));
                const next=current^(1<<Number(b.dataset.weekday));
                if(next)weekdayMask=next; // A weekly rule always has at least one weekday.
                refresh();
            }
        });
        function changed(e) {
            if(e.target===fieldDate){syncDate();return;}
            if(e.target.id==="repeat-ordinal"||e.target.id==="repeat-weekday")defaultOrdinal=false;
            if(e.target.id==="schedule-slot"){if(e.type==="change" && e.target.value)chooseTime(e.target.value);return;}
            refresh();
        }
        section.addEventListener("input",changed);section.addEventListener("change",changed);
        refresh();
        function fill(proposal) {
            if(proposal.time!=null)fieldTime.value=proposal.time;
            if(proposal.date){
                fieldDate.value=proposal.date;
                announceDay();
            }
            if(proposal.repeat){
                frequency.value=proposal.repeat;
                $("#repeat-interval").value=proposal.interval??1;
                weekdayMask=(proposal.weekdays||[]).reduce((mask,n)=>mask|(1<<n),0);
                $("#repeat-month-day").value=proposal.monthDay??0;
                defaultOrdinal=proposal.ordinal==null;
                pattern.value=defaultOrdinal?"day":"weekday";
                if(defaultOrdinal)useDateForOrdinal(selectedDay());
                else{
                    $("#repeat-ordinal").value=proposal.ordinal;
                    $("#repeat-weekday").value=proposal.weekday;
                }
                end.value=proposal.until?"date":proposal.count?"count":"never";
                $("#repeat-until").value=proposal.until||"";
                $("#repeat-count").value=proposal.count??10;
            }
            calendar.open=clock.open=false;
            refresh();
        }
        return {readRule,fill};
    }
    window.CKTaskSchedule={markup,attach};
})();
