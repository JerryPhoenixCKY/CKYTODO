(()=>{
    "use strict";
    const M=window.CKModel,H=window.CKHost,V=window.CKView;
    const {esc,getState}=V, sheet=document.querySelector("#sheet");
    const deleteDialog=document.querySelector("#delete-confirm");
    const $=selector=>sheet.querySelector(selector);
    const reminders=[[-1,"不提醒"],[0,"截止时"],[5,"提前 5 分钟"],[10,"提前 10 分钟"],[15,"提前 15 分钟"],[30,"提前 30 分钟"],[60,"提前 1 小时"],[1440,"提前 1 天"]];
    const priorities=V.labels.map((x,i)=>[i,x]);
    let save=null,erase=null,saving=false,mode="",tab=0,settingsFocus="",steps=[],stepPage=0;
    const stepsPerPage=12;
    const options=(entries,current)=>entries.map(([value,name])=>`<option value="${esc(value)}"${String(value)===String(current)?" selected":""}>${esc(name)}</option>`).join("");
    const pair=(left,right)=>`<div class="pair">${left}${right}</div>`;
    const field=(label,body)=>`<label class="field"><span>${label}</span>${body}</label>`;
    const select=(id,label,entries,value)=>field(label,`<select id="${id}">${options(entries,value)}</select>`);
    const input=(id,label,value,type="text",attrs="")=>field(label,`<input id="${id}" type="${type}" value="${esc(value)}" ${attrs}>`);
    function show(title,body,footer,focus) {
        if(sheet.open)return;
        sheet.innerHTML=`<div class="sheet-frame"><header class="sheet-header"><h2 id="sheet-title">${title}</h2><button type="button" data-close aria-label="关闭">×</button></header>`+
            (mode==="settings"?`<div class="settings-tabs" role="group" aria-label="设置页"></div>`:"")+
            `<div class="sheet-body">${body}</div><p class="form-error" role="alert"></p><footer class="editor-actions">${footer}</footer></div>`;
        sheet.showModal();
        if(focus)$(focus)?.focus();
    }
    function buttons(existing,label) {
        const remove=mode==="task"?"删除任务":"删除清单";
        return (existing?`<button type="button" data-delete class="delete" aria-haspopup="dialog" aria-controls="delete-confirm">${remove}</button>`:"")+`<button type="button" data-close>取消</button><button type="button" class="primary" data-save>${label}</button>`;
    }
    function closeSheet() {
        sheet.close();
        mode="";save=erase=null;sheet.replaceChildren();
        V.render();
    }
    function dueFields(obj) {
        return pair(input("field-date","截止日期",obj.due?.slice(0,10)||"","date",'min="0001-01-01" max="9999-12-31"'),input("field-time","截止时间",M.timed(obj)?obj.due?.slice(11,16)||"":"","time",'step="60"'))+
            '<div class="quick-dates" role="group" aria-label="快捷截止日期"><button type="button" data-day="today">今天</button><button type="button" data-day="tomorrow">明天</button><button type="button" data-day="clear" aria-label="清除日期和时间">清除</button></div>';
    }
    function updateQuickDates() {
        const date=$("#field-date"), today=new Date(), next=new Date(), week=new Date();
        if(!date)return;
        next.setDate(today.getDate()+1);
        week.setDate(today.getDate()+7);
        const values={today:V.dayKey(today),tomorrow:V.dayKey(next),week:V.dayKey(week)};
        sheet.querySelectorAll("[data-day]").forEach(b=>{
            if(b.dataset.day==="clear")b.disabled=!date.value && !$("#field-time").value;
            else b.setAttribute("aria-pressed",String(date.value===values[b.dataset.day]));
        });
    }
    function getDeadline(old) {
        const day=$("#field-date").value,time=$("#field-time").value;
        if(!$("#field-date").checkValidity()||!$("#field-time").checkValidity())throw new Error("请填写有效日期和时间。");
        if(time&&!day){focusDate();throw new Error("请先选择截止日期。");}
        if(!day)return {due:null,hasDueTime:false};
        const same=day===old.due?.slice(0,10) && time===(M.timed(old)?old.due?.slice(11,16):"");
        return {due:same?old.due:`${day}T${time||"00:00"}:00`,hasDueTime:same?!!old.hasDueTime:!!time};
    }
    function focusDate() {
        const calendar=$("#schedule-date");
        if(calendar)calendar.open=true;
        $("#field-date").focus();
    }
    const clone=x=>JSON.parse(JSON.stringify(x));
    function stepMarkup(s,index) {
        return `<div class="step" data-step-index="${index}"><input aria-label="子步骤已完成" type="checkbox" ${s.done?"checked":""}><input type="text" aria-label="子步骤名称" value="${esc(s.title)}"><button type="button" data-remove-step aria-label="移除子步骤">×</button></div>`;
    }
    function readSteps() {
        for(const row of sheet.querySelectorAll(".step"))steps[Number(row.dataset.stepIndex)]={
            title:row.querySelector('[type=text]').value,done:row.querySelector('[type=checkbox]').checked};
    }
    function drawSteps(focusIndex) {
        const pages=Math.ceil(steps.length/stepsPerPage);
        if(focusIndex!=null)stepPage=Math.floor(focusIndex/stepsPerPage);
        stepPage=Math.max(0,Math.min(stepPage,pages-1));
        const start=stepsPerPage*stepPage;
        $("#steps").innerHTML=steps.slice(start,start+stepsPerPage).map((s,i)=>stepMarkup(s,start+i)).join("");
        $("#step-pages").innerHTML=pages<=1?"":`<div class="pager"><button type="button" data-step-page="-1" ${stepPage===0?"disabled":""} aria-label="子步骤上一页">‹</button><span>${stepPage+1} / ${pages}</span><button type="button" data-step-page="1" ${stepPage+1===pages?"disabled":""} aria-label="子步骤下一页">›</button></div>`;
        if(focusIndex!=null)$(`[data-step-index="${focusIndex}"] input[type=text]`)?.focus();
    }
    function appendStep() {
        readSteps();steps.push({title:"",done:false});drawSteps(steps.length-1);
    }
    function required(id,what) {
        const el=$(id),value=el.value.trim();
        if(!value){el.focus();throw new Error("请填写"+what+"。");}return value;
    }
    function taskFromEvent(event) {
        const start=M.localISO(event.start);
        const draft=M.newTask(getState(),null,start.slice(0,event.allDay?10:16));
        draft.title=event.title.replace(/[\r\n]+/g," ").trim();
        draft.notes=event.location||"";
        editTask(draft,null);
    }
    function task(id,listId,day) {
        const state=getState(), existing=id?state.tasks.find(t=>t.id===id):null;
        if(id&&!existing){V.toast("这项任务已删除");return;}
        const draft=existing?clone(existing):M.newTask(state,listId,day);
        editTask(draft,existing);
    }
    function editTask(draft,existing) {
        const state=getState(), id=draft.id;
        mode="task";
        const reminderChoices = reminders.some(([n])=>n===draft.reminderMinutes) ? reminders :
            [...reminders,[draft.reminderMinutes,"提前 "+draft.reminderMinutes+" 分钟"]].sort((a,b)=>a[0]-b[0]);
        const body=input("task-title","任务名称",draft.title,"text",'autocomplete="off" required')+
            pair(select("task-list","所属清单",state.lists.map(l=>[l.id,l.title]),draft.listId),select("task-priority","重要程度",priorities,draft.priority))+
            window.CKTaskSchedule.markup(state.options.sundayFirst)+select("task-reminder","提醒",reminderChoices,draft.reminderMinutes)+
            input("task-tags","标签",draft.tags,"text",'placeholder="如：学习、项目"')+
            field("备注",`<textarea id="task-notes" rows="2">${esc(draft.notes)}</textarea>`)+
            `<h3>子步骤</h3><div id="step-pages"></div><div id="steps"></div><button type="button" data-step class="linkbtn">＋ 添加子步骤</button>`;
        show(existing?"编辑任务":"新建任务",body,buttons(!!existing,existing?"保存任务":"创建任务"),"#task-title");
        const readRule=window.CKTaskSchedule.attach(sheet,draft,state.options.sundayFirst);
        updateQuickDates();
        steps=draft.steps.map(s=>({...s}));stepPage=0;drawSteps();
        let reminderTouched=!!existing;
        $("#task-reminder").addEventListener("change",()=>reminderTouched=true);
        $("#task-reminder").addEventListener("click",()=>reminderTouched=true);
        $("#field-date").addEventListener("change",()=>{
            updateQuickDates();
            if(!reminderTouched)$("#task-reminder").value=String($("#field-date").value?state.options.defaultReminder:-1);
        });
        save=async()=>{
            const title=required("#task-title","任务名称");
            const deadline=getDeadline(draft),reminderMinutes=Number($("#task-reminder").value);
            if(!deadline.due&&($("#task-repeat").value!=="none"||reminderMinutes>=0)){focusDate();throw new Error("设置提醒或重复周期前，请先选择截止日期。");}
            readSteps();
            const patch={title,listId:$("#task-list").value,priority:Number($("#task-priority").value),...deadline,
                ...readRule(true),reminderMinutes,notes:$("#task-notes").value,tags:$("#task-tags").value.trim(),
                steps:steps.map(s=>({title:s.title.trim(),done:s.done})).filter(s=>s.title)};
            return H.change(s=>{
                if(!s.lists.some(l=>l.id===patch.listId))patch.listId="inbox";
                if(!existing){s.tasks.push({...draft,...patch});return;}
                const curr=s.tasks.find(t=>t.id===id);if(!curr)throw new Error("这项任务已被删除。请复制需要保留的内容，再新建任务。");
                const sameDue=curr.due===patch.due && M.timed(curr)===M.timed(patch);
                if(!sameDue||curr.reminderMinutes!==patch.reminderMinutes)curr.reminderSent=false;
                M.reconcileRecurrence(patch,draft,curr);
                Object.assign(curr,patch);
            });
        };
        erase=existing?{id,apply:()=>H.change(s=>{s.tasks=s.tasks.filter(t=>t.id!==id);})}:null;
    }
    function list(id) {
        const state=getState(),existing=id?state.lists.find(l=>l.id===id):null;
        if(id&&!existing){V.toast("这份清单已删除");return;}
        const draft=existing?clone(existing):{id:M.newId(),title:"",color:"#a882ff",due:null,hasDueTime:false};
        mode="list";
        show(existing?"编辑清单":"新建清单",input("list-title","清单名称",draft.title,"text","required")+
            input("list-color","清单颜色",V.color(draft.color),"color")+dueFields(draft),
            buttons(!!existing&&id!=="inbox",existing?"保存清单":"创建清单"),"#list-title");
        updateQuickDates();
        save=()=> {
            const patch={title:required("#list-title","清单名称"),color:$("#list-color").value,...getDeadline(draft)};
            return H.change(s=>{
                if(!existing){s.lists.push({...draft,...patch});return;}
                const curr=s.lists.find(l=>l.id===id);if(!curr)throw new Error("这份清单已删除。请复制需要保留的内容。");
                Object.assign(curr,patch);
            });
        };
        erase=existing&&id!=="inbox"?{id,apply:()=>H.change(s=>{M.removeList(s,id);})}:null;
    }
    function askDelete() {
        if(!erase || saving || deleteDialog.open)return;
        const s=getState(), task=mode==="task", kind=task?"任务":"清单";
        const object=(task?s.tasks:s.lists).find(item=>item.id===erase.id);
        if(!object){$(".form-error").textContent="这"+(task?"项任务":"份清单")+"已被删除。";return;}
        let impact;
        if(task) {
            const count=object.steps.length;
            impact=count?`任务及其 ${count} 个子步骤会一并删除。`:"这项任务将从待办列表中删除。";
        } else {
            const count=s.tasks.filter(t=>t.listId===object.id).length;
            const inbox=s.lists.find(l=>l.id==="inbox")?.title || "收集箱";
            impact=count?`清单中的 ${count} 个任务会移入「${inbox}」。`:"这是一个空清单，删除后会从「我的清单」移除。";
        }
        const title=deleteDialog.querySelector("#delete-object");
        title.textContent=object.title;
        deleteDialog.querySelector("#delete-heading").textContent="删除"+kind+"？";
        deleteDialog.querySelector("#delete-impact").textContent=impact;
        deleteDialog.querySelector("[data-confirm-delete]").textContent="删除"+kind;
        deleteDialog.showModal();
        title.tabIndex=title.scrollHeight>title.clientHeight ? 0 : -1;
        deleteDialog.querySelector("[data-cancel-delete]").focus();
    }
    function dismissDelete() {
        deleteDialog.close();
        $("[data-delete]")?.focus({preventScroll:true});
    }
    deleteDialog.addEventListener("cancel",e=>{e.preventDefault();dismissDelete();});
    deleteDialog.addEventListener("click",e=>{
        const button=e.target.closest("button");
        if(!button || !deleteDialog.open)return;
        dismissDelete();
        if(button.hasAttribute("data-confirm-delete"))commit(erase?.apply);
    });
    deleteDialog.addEventListener("keydown",e=>{
        if(e.key==="Enter" && (e.ctrlKey || e.metaKey || e.isComposing || e.keyCode===229)){
            e.preventDefault();e.stopPropagation();
        }
    });
    async function commit(fn) {
        if(!fn||saving)return;
        saving=true;
        const footer=$(".editor-actions"), controls=[...footer.querySelectorAll("button")];
        controls.forEach(b=>b.disabled=true);
        $(".form-error").textContent="";
        try {
            if(await fn()===false)throw new Error("保存失败，请重试。");
            closeSheet();
        } catch(e){ $(".form-error").textContent=e?.message||"保存失败，请重试。"; }
        finally{controls.forEach(b=>b.disabled=false);saving=false;}
    }
    const tabs=["工作区","任务与提醒","桌面与启动","数据与字体"];
    const nums=(a,b)=>Array.from({length:b-a+1},(_,i)=>a+i);
    const labelOption=key=>({startView:"启动时打开",taskSort:"默认任务排序",fontScalePercent:"字体大小",compactRows:"紧凑任务行",sundayFirst:"每周第一天",
        calendarCompleted:"在日历显示已完成任务",calendarListDeadlines:"在日历显示清单截止日期",defaultListId:"默认清单",defaultPriority:"默认重要程度",
        defaultDue:"默认截止日期",defaultReminder:"默认提醒",remindersEnabled:"启用任务提醒",allDayReminderHour:"全天任务提醒基准",widgetVisible:"显示桌面小组件",
        widgetWidthDip:"小组件宽度",widgetHeightDip:"小组件高度",widgetRows:"最多显示事项",widgetScope:"显示日期范围",widgetImportantOnly:"仅显示重要和紧急任务",
        widgetListDeadlines:"显示清单截止日期",login:"登录时启动"})[key];
    function val(key) {
        const state=getState();
        if(key==="widgetVisible")return state.widgetVisible;
        if(key==="login")return !!(H.environment?.login??H.environment?.loginEnabled);
        return state.options[key];
    }
    function setting(key,choices) {
        const current=val(key),name=labelOption(key),type=typeof current;
        const control=choices?`<select data-pref="${key}" data-kind="${type}">${options(choices,current)}</select>`:
            `<input type="checkbox" ${current?"checked":""} data-pref="${key}">`;
        return `<label class="setting-row"><span>${name}</span>${control}</label>`;
    }
    function sizeOptions(key,values) {
        return [...new Set([0,...values,val(key)])].sort((a,b)=>a-b).map(v=>[v,v?v+" pt":"自动"]);
    }
    const nativeButton=(name,label)=>`<button type="button" data-native="${name}">${label}</button>`;
    function settingsBody() {
        const state=getState();
        switch(tab){
        case 0: return setting("fontScalePercent",[85,100,115,130,150].map(v=>[v,v+"%"]))+setting("startView",Object.entries(V.titles))+
            setting("taskSort",Object.entries(V.sortNames))+setting("compactRows")+setting("sundayFirst",[[false,"星期一"],[true,"星期日"]])+setting("calendarCompleted")+setting("calendarListDeadlines");
        case 1: return setting("defaultListId",state.lists.map(l=>[l.id,l.title]))+setting("defaultPriority",priorities)+
            setting("defaultDue",[["none","不设日期"],["today","今天"],["tomorrow","明天"],["week","7 天后"]])+setting("defaultReminder",reminders)+
            setting("remindersEnabled")+setting("allDayReminderHour",nums(0,23).map(v=>[v,String(v).padStart(2,"0")+":00"]))+
            `<div class="native-actions">${nativeButton("requestNotifications","允许 macOS 通知")}</div>`;
        case 2: return setting("widgetVisible")+setting("widgetWidthDip",sizeOptions("widgetWidthDip",[220,260,320,360,420,520,680,840,1200,1600]))+
            setting("widgetHeightDip",sizeOptions("widgetHeightDip",[160,220,300,360,420,520,680,900,1100,1400]))+
            `<div class="native-actions"><button type="button" data-reset-size>恢复自动大小</button></div>`+setting("widgetRows",nums(1,10).map(v=>[v,v+" 项"]))+
            setting("widgetScope",[["all","全部日期"],["today","仅今天"],["week","接下来 7 天"]])+setting("widgetImportantOnly")+setting("widgetListDeadlines")+setting("login");
        default:return `<h3>数据备份</h3><p class="setting-note">完整备份包含可用于访问日历的订阅链接。离线副本仅移除订阅地址，仍包含任务、备注和课表。</p><div class="native-actions">`+
            nativeButton("exportBackup","导出备份")+nativeButton("exportOffline","导出离线副本")+nativeButton("importBackup","恢复备份")+nativeButton("openData","打开数据目录")+`</div><h3>本机字体</h3><p class="setting-note">选择本机已有的乐米像素体 TTF 字体文件。</p><div class="native-actions">`+nativeButton("importFont","导入乐米像素体")+"</div>";
        }
    }
    function drawSettings() {
        if(mode!=="settings"||!sheet.open)return;
        const scroll=$(".sheet-body").scrollTop;
        $(".settings-tabs").innerHTML=tabs.map((name,i)=>`<button type="button" data-tab="${i}" aria-pressed="${tab===i}" class="${tab===i?"selected":""}">${name}</button>`).join("");
        $(".sheet-body").innerHTML=settingsBody();
        $(".sheet-body").scrollTop=scroll;
        if(settingsFocus)sheet.querySelector(`[data-pref="${settingsFocus}"]`)?.focus({preventScroll:true});
    }
    function settings() {
        mode="settings";tab=0;settingsFocus="";save=null;erase=null;
        show("设置","","<button type=\"button\" class=\"primary\" data-close>完成</button>");drawSettings();
    }
    async function runSetting(fn) {
        try{await fn();}catch(e){if(sheet.open)$(".form-error").textContent=e?.message||"无法保存设置。";}
        drawSettings();
    }
    sheet.addEventListener("change",e=>{
        const el=e.target,key=el.dataset.pref;if(!key)return;
        const value=el.type==="checkbox"?el.checked:el.dataset.kind==="number"?Number(el.value):el.dataset.kind==="boolean"?el.value==="true":el.value;
        settingsFocus=key;
        runSetting(()=>key==="login"?H.command("setLogin",{enabled:value}):H.change(s=>{if(key==="widgetVisible")s.widgetVisible=value;else s.options[key]=value;}));
    });
    sheet.addEventListener("input",e=>{if(e.target.id==="field-date" || e.target.id==="field-time")updateQuickDates();});
    sheet.addEventListener("click",e=>{
        const el=e.target.closest("button");if(!el||saving)return;
        if(el.hasAttribute("data-close"))closeSheet();
        else if(el.hasAttribute("data-save"))commit(save);
        else if(el.hasAttribute("data-day")){
            const date=new Date();
            if(el.dataset.day==="tomorrow")date.setDate(date.getDate()+1);
            if(el.dataset.day==="week")date.setDate(date.getDate()+7);
            $("#field-date").value=el.dataset.day==="clear"?"":V.dayKey(date);
            if(el.dataset.day==="clear")$("#field-time").value="";
            $("#field-date").dispatchEvent(new Event("change",{bubbles:true}));
            updateQuickDates();
        }
        else if(el.hasAttribute("data-step"))appendStep();
        else if(el.hasAttribute("data-step-page")){readSteps();stepPage+=Number(el.dataset.stepPage);drawSteps();}
        else if(el.hasAttribute("data-remove-step")){
            readSteps();const index=Number(el.closest(".step").dataset.stepIndex);steps.splice(index,1);
            drawSteps(steps.length?Math.min(index,steps.length-1):null);
            if(!steps.length)$("[data-step]").focus();
        }
        else if(el.hasAttribute("data-delete"))askDelete();
        else if(el.hasAttribute("data-tab")){tab=Number(el.dataset.tab);settingsFocus="";drawSettings();$(".sheet-body").scrollTop=0;}
        else if(el.hasAttribute("data-native"))runSetting(()=>H.command(el.dataset.native));
        else if(el.hasAttribute("data-reset-size"))runSetting(()=>H.change(s=>{s.options.widgetHeightDip=s.options.widgetWidthDip=0;}));
    });
    sheet.addEventListener("keydown",e=>{
        if(e.key!=="Enter"||e.isComposing||e.keyCode===229)return;
        if((e.metaKey||e.ctrlKey) && mode!=="settings"){e.preventDefault();commit(save);return;}
        if(e.target.matches(".step input[type=text]")){
            e.preventDefault();const index=Number(e.target.closest(".step").dataset.stepIndex);
            readSteps();if(index+1<steps.length)drawSteps(index+1);else if(steps[index].title.trim())appendStep();
        }
    });
    sheet.addEventListener("cancel",e=>{if(saving)e.preventDefault();});
    sheet.addEventListener("close",()=>{if(sheet.open)return;mode="";save=erase=null;sheet.replaceChildren();});
    window.addEventListener("cky-environment",drawSettings);
    function syncSettings(){if(sheet.open&&mode==="settings")drawSettings();}
    window.CKEditors={task,taskFromEvent,list,settings,syncSettings};
})();
