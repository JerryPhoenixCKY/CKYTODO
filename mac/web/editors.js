(()=>{
    "use strict";
    const M=window.CKModel,H=window.CKHost,V=window.CKView;
    const {t:tr, listName, plural}=window.CKLocale;
    const {esc,getState}=V, sheet=document.querySelector("#sheet");
    const deleteDialog=document.querySelector("#delete-confirm");
    const $=selector=>sheet.querySelector(selector);
    const reminders=()=>[[-1,tr("不提醒","None")],[0,tr("截止时","At due time")],[5,tr("提前 5 分钟","5 minutes before")],[10,tr("提前 10 分钟","10 minutes before")],[15,tr("提前 15 分钟","15 minutes before")],[30,tr("提前 30 分钟","30 minutes before")],[60,tr("提前 1 小时","1 hour before")],[1440,tr("提前 1 天","1 day before")]];
    const priorities=()=>V.labels().map((x,i)=>[i,x]);
    let save=null,erase=null,saving=false,mode="",tab=0,settingsFocus="",steps=[],stepPage=0;
    const stepsPerPage=12;
    const options=(entries,current)=>entries.map(([value,name])=>`<option value="${esc(value)}"${String(value)===String(current)?" selected":""}>${esc(name)}</option>`).join("");
    const pair=(left,right)=>`<div class="pair">${left}${right}</div>`;
    const field=(label,body)=>`<label class="field"><span>${label}</span>${body}</label>`;
    const select=(id,label,entries,value)=>field(label,`<select id="${id}">${options(entries,value)}</select>`);
    const input=(id,label,value,type="text",attrs="")=>field(label,`<input id="${id}" type="${type}" value="${esc(value)}" ${attrs}>`);
    function show(title,body,footer,focus) {
        if(sheet.open)return;
        sheet.innerHTML=`<div class="sheet-frame"><header class="sheet-header"><h2 id="sheet-title">${title}</h2><button type="button" data-close aria-label="${tr("关闭","Close")}">×</button></header>`+
            (mode==="settings"?`<div class="settings-tabs" role="group" aria-label="${tr("设置页","Settings sections")}"></div>`:"")+
            `<div class="sheet-body">${body}</div><p class="form-error" role="alert"></p><footer class="editor-actions">${footer}</footer></div>`;
        sheet.showModal();
        if(focus)$(focus)?.focus();
    }
    function buttons(existing,label) {
        const remove=mode==="task"?tr("删除任务","Delete Task"):tr("删除清单","Delete List");
        return (existing?`<button type="button" data-delete class="delete" aria-haspopup="dialog" aria-controls="delete-confirm">${remove}</button>`:"")+`<button type="button" data-close>${tr("取消","Cancel")}</button><button type="button" class="primary" data-save>${label}</button>`;
    }
    function closeSheet() {
        sheet.close();
        mode="";save=erase=null;sheet.replaceChildren();
        V.render();
    }
    function dueFields(obj) {
        return pair(input("field-date",tr("截止日期","Due date"),obj.due?.slice(0,10)||"","date",'min="0001-01-01" max="9999-12-31"'),input("field-time",tr("截止时间","Due time"),M.timed(obj)?obj.due?.slice(11,16)||"":"","time",'step="60"'))+
            `<div class="quick-dates" role="group" aria-label="${tr("快捷截止日期","Quick dates")}"><button type="button" data-day="today">${tr("今天","Today")}</button><button type="button" data-day="tomorrow">${tr("明天","Tomorrow")}</button><button type="button" data-day="clear" aria-label="${tr("清除日期和时间","Clear date and time")}">${tr("清除","Clear")}</button></div>`;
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
        if(!$("#field-date").checkValidity()||!$("#field-time").checkValidity())throw new Error(tr("请填写有效日期和时间。","Enter a valid date and time."));
        if(time&&!day){focusDate();throw new Error(tr("请先选择截止日期。","Choose a due date first."));}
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
        return `<div class="step" data-step-index="${index}"><input aria-label="${tr("子步骤已完成","Step completed")}" type="checkbox" ${s.done?"checked":""}><input type="text" aria-label="${tr("子步骤名称","Step name")}" value="${esc(s.title)}"><button type="button" data-remove-step aria-label="${tr("移除子步骤","Remove step")}">×</button></div>`;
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
        $("#step-pages").innerHTML=pages<=1?"":`<div class="pager"><button type="button" data-step-page="-1" ${stepPage===0?"disabled":""} aria-label="${tr("子步骤上一页","Previous steps")}">‹</button><span>${stepPage+1} / ${pages}</span><button type="button" data-step-page="1" ${stepPage+1===pages?"disabled":""} aria-label="${tr("子步骤下一页","Next steps")}">›</button></div>`;
        if(focusIndex!=null)$(`[data-step-index="${focusIndex}"] input[type=text]`)?.focus();
    }
    function appendStep() {
        readSteps();steps.push({title:"",done:false});drawSteps(steps.length-1);
    }
    function required(id,what) {
        const el=$(id),value=el.value.trim();
        if(!value){el.focus();throw new Error(tr("请填写"+what+"。","Enter a "+what.toLowerCase()+"."));}return value;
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
        if(id&&!existing){V.toast(tr("这项任务已删除","This task has been deleted."));return;}
        const draft=existing?clone(existing):M.newTask(state,listId,day);
        editTask(draft,existing);
    }
    function editTask(draft,existing) {
        const state=getState(), id=draft.id;
        mode="task";
        const choices=reminders();
        const reminderChoices = choices.some(([n])=>n===draft.reminderMinutes) ? choices :
            [...choices,[draft.reminderMinutes,tr("提前 "+draft.reminderMinutes+" 分钟",plural(draft.reminderMinutes,"minute")+" before")]].sort((a,b)=>a[0]-b[0]);
        const body=input("task-title",tr("任务名称","Task name"),draft.title,"text",'autocomplete="off" required')+
            pair(select("task-list",tr("所属清单","List"),state.lists.map(l=>[l.id,listName(l)]),draft.listId),select("task-priority",tr("重要程度","Priority"),priorities(),draft.priority))+
            window.CKTaskSchedule.markup(state.options.sundayFirst)+select("task-reminder",tr("提醒","Reminder"),reminderChoices,draft.reminderMinutes)+
            input("task-tags",tr("标签","Tags"),draft.tags,"text",`placeholder="${tr("如：学习、项目","e.g. course, project")}"`)+
            field(tr("备注","Notes"),`<textarea id="task-notes" rows="2">${esc(draft.notes)}</textarea>`)+
            `<h3>${tr("子步骤","Steps")}</h3><div id="step-pages"></div><div id="steps"></div><button type="button" data-step class="linkbtn">${tr("＋ 添加子步骤","＋ Add step")}</button>`;
        show(existing?tr("编辑任务","Edit Task"):tr("新建任务","New Task"),body,buttons(!!existing,existing?tr("保存任务","Save Changes"):tr("创建任务","Create Task")),"#task-title");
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
            const title=required("#task-title",tr("任务名称","Task name"));
            const deadline=getDeadline(draft),reminderMinutes=Number($("#task-reminder").value);
            if(!deadline.due&&($("#task-repeat").value!=="none"||reminderMinutes>=0)){focusDate();throw new Error(tr("设置提醒或重复周期前，请先选择截止日期。","Choose a due date before setting a reminder or repeat schedule."));}
            readSteps();
            const patch={title,listId:$("#task-list").value,priority:Number($("#task-priority").value),...deadline,
                ...readRule(true),reminderMinutes,notes:$("#task-notes").value,tags:$("#task-tags").value.trim(),
                steps:steps.map(s=>({title:s.title.trim(),done:s.done})).filter(s=>s.title)};
            return H.change(s=>{
                if(!s.lists.some(l=>l.id===patch.listId))patch.listId="inbox";
                if(!existing){s.tasks.push({...draft,...patch});return;}
                const curr=s.tasks.find(t=>t.id===id);if(!curr)throw new Error(tr("这项任务已被删除。请复制需要保留的内容，再新建任务。","This task was deleted. Copy anything you want to keep, then create a new task."));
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
        if(id&&!existing){V.toast(tr("这份清单已删除","This list has been deleted."));return;}
        const draft=existing?clone(existing):{id:M.newId(),title:"",color:"#a882ff",due:null,hasDueTime:false};
        mode="list";
        show(existing?tr("编辑清单","Edit List"):tr("新建清单","New List"),input("list-title",tr("清单名称","List name"),listName(draft),"text","required")+
            input("list-color",tr("清单颜色","List color"),V.color(draft.color),"color")+dueFields(draft),
            buttons(!!existing&&id!=="inbox",existing?tr("保存清单","Save Changes"):tr("创建清单","Create List")),"#list-title");
        updateQuickDates();
        save=()=> {
            const title=required("#list-title",tr("清单名称","List name"));
            // Saving a color or deadline must not rename a default list.
            const color=$("#list-color").value;
            const patch={title:title===listName(draft)?draft.title:title,color:color===draft.color.toLowerCase()?draft.color:color,...getDeadline(draft)};
            return H.change(s=>{
                if(!existing){s.lists.push({...draft,...patch});return;}
                const curr=s.lists.find(l=>l.id===id);if(!curr)throw new Error(tr("这份清单已删除。请复制需要保留的内容。","This list was deleted. Copy anything you want to keep."));
                Object.assign(curr,patch);
            });
        };
        erase=existing&&id!=="inbox"?{id,apply:()=>H.change(s=>{M.removeList(s,id);})}:null;
    }
    function askDelete() {
        if(!erase || saving || deleteDialog.open)return;
        const s=getState(), task=mode==="task", remove=task?tr("删除任务","Delete Task"):tr("删除清单","Delete List");
        const object=(task?s.tasks:s.lists).find(item=>item.id===erase.id);
        if(!object){$(".form-error").textContent=task?tr("这项任务已删除","This task has been deleted."):tr("这份清单已删除","This list has been deleted.");return;}
        let impact;
        if(task) {
            const count=object.steps.length;
            impact=count?tr(`任务及其 ${count} 个子步骤会一并删除。`,`This will delete this task and ${plural(count,"step")}.`):tr("这项任务将从待办列表中删除。","This will remove the task from your lists.");
        } else {
            const count=s.tasks.filter(t=>t.listId===object.id).length;
            const inbox=listName(s.lists.find(l=>l.id==="inbox")) || tr("收集箱","Inbox");
            impact=count?tr(`清单中的 ${count} 个任务会移入「${inbox}」。`,`${plural(count,"task")} will move to “${inbox}”.`):tr("这是一个空清单，删除后会从「我的清单」移除。","This empty list will be removed from My Lists.");
        }
        const title=deleteDialog.querySelector("#delete-object");
        title.textContent=task?object.title:listName(object);
        deleteDialog.querySelector("#delete-heading").textContent=remove+tr("？","?");
        deleteDialog.querySelector("#delete-impact").textContent=impact;
        deleteDialog.querySelector("[data-confirm-delete]").textContent=remove;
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
            if(await fn()===false)throw new Error(tr("保存失败，请重试。","Could not save. Please try again."));
            closeSheet();
        } catch(e){ $(".form-error").textContent=e?.message||tr("保存失败，请重试。","Could not save. Please try again."); }
        finally{controls.forEach(b=>b.disabled=false);saving=false;}
    }
    const tabs=()=>[tr("工作区","Workspace"),tr("任务与提醒","Tasks"),tr("桌面与启动","Desktop"),tr("数据与字体","Data & Font")];
    const nums=(a,b)=>Array.from({length:b-a+1},(_,i)=>a+i);
    const labelOption=key=>({startView:tr("启动时打开","Start view"),taskSort:tr("默认任务排序","Default sort"),fontScalePercent:tr("字体大小","Text size"),compactRows:tr("紧凑任务行","Compact task rows"),sundayFirst:tr("每周第一天","Week starts on"),
        calendarCompleted:tr("在日历显示已完成任务","Completed tasks in Calendar"),calendarListDeadlines:tr("在日历显示清单截止日期","List deadlines in Calendar"),defaultListId:tr("默认清单","Default list"),defaultPriority:tr("默认重要程度","Default priority"),
        defaultDue:tr("默认截止日期","Default due date"),defaultReminder:tr("默认提醒","Default reminder"),remindersEnabled:tr("启用任务提醒","Task reminders"),allDayReminderHour:tr("全天任务提醒基准","All-day reminder time"),widgetVisible:tr("显示桌面小组件","Show desktop widget"),
        widgetWidthDip:tr("小组件宽度","Widget width"),widgetHeightDip:tr("小组件高度","Widget height"),widgetRows:tr("最多显示事项","Maximum items"),widgetScope:tr("显示日期范围","Date range"),widgetImportantOnly:tr("仅显示重要和紧急任务","Important and urgent only"),
        widgetListDeadlines:tr("显示清单截止日期","Show list deadlines"),login:tr("登录时启动","Open at login")})[key];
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
        return [...new Set([0,...values,val(key)])].sort((a,b)=>a-b).map(v=>[v,v?v+" pt":tr("自动","Auto")]);
    }
    const nativeButton=(name,label)=>`<button type="button" data-native="${name}">${label}</button>`;
    function languageSetting() {
        const en=val("language")==="en";
        return `<div class="setting-row language-row">
          <span id="language-label">${tr("界面语言","Language")}</span>
          <div class="language-switch" role="group" aria-labelledby="language-label">
            <button type="button" lang="zh-Hans" data-language="zh" aria-pressed="${!en}">简体中文</button>
            <button type="button" lang="en" data-language="en" aria-pressed="${en}">English</button>
          </div>
        </div>`;
    }
    function settingsBody() {
        const state=getState();
        switch(tab){
        case 0: return languageSetting()+setting("fontScalePercent",[85,100,115,130,150].map(v=>[v,v+"%"]))+setting("startView",Object.entries(V.titles()))+
            setting("taskSort",Object.entries(V.sortNames()))+setting("compactRows")+setting("sundayFirst",[[false,tr("星期一","Monday")],[true,tr("星期日","Sunday")]])+setting("calendarCompleted")+setting("calendarListDeadlines");
        case 1: return setting("defaultListId",state.lists.map(l=>[l.id,listName(l)]))+setting("defaultPriority",priorities())+
            setting("defaultDue",[["none",tr("不设日期","No due date")],["today",tr("今天","Today")],["tomorrow",tr("明天","Tomorrow")],["week",tr("7 天后","In 7 days")]])+setting("defaultReminder",reminders())+
            setting("remindersEnabled")+setting("allDayReminderHour",nums(0,23).map(v=>[v,String(v).padStart(2,"0")+":00"]))+
            `<div class="native-actions">${nativeButton("requestNotifications",tr("允许 macOS 通知","Allow notifications"))}</div>`;
        case 2: return setting("widgetVisible")+setting("widgetWidthDip",sizeOptions("widgetWidthDip",[220,260,320,360,420,520,680,840,1200,1600]))+
            setting("widgetHeightDip",sizeOptions("widgetHeightDip",[160,220,300,360,420,520,680,900,1100,1400]))+
            `<div class="native-actions"><button type="button" data-reset-size>${tr("恢复自动大小","Reset to auto size")}</button></div>`+setting("widgetRows",nums(1,10).map(v=>[v,tr(v+" 项",plural(v,"item"))]))+
            setting("widgetScope",[["all",tr("全部日期","All dates")],["today",tr("仅今天","Today")],["week",tr("接下来 7 天","Next 7 days")]])+setting("widgetImportantOnly")+setting("widgetListDeadlines")+setting("login");
        default:return `<h3>${tr("数据备份","Backups")}</h3><p class="setting-note">${tr("完整备份包含可用于访问日历的订阅链接。离线副本仅移除订阅地址，仍包含任务、备注和课表。","Full backups include private calendar subscription links. Offline copies omit these links but still contain tasks, notes and calendar events.")}</p><div class="native-actions">`+
            nativeButton("exportBackup",tr("导出备份","Export Backup"))+nativeButton("exportOffline",tr("导出离线副本","Export Offline Copy"))+nativeButton("importBackup",tr("恢复备份","Restore Backup"))+nativeButton("openData",tr("打开数据目录","Open Data Folder"))+
            `</div><h3>${tr("本机字体","Local fonts")}</h3><p class="setting-note">${tr("英文使用内置的 Space Grotesk 和 Space Mono。中文优先使用乐米像素体。","English uses the bundled Space Grotesk and Space Mono fonts. Chinese uses Lemi Pixel if available.")}</p>
            <p class="setting-note">${tr("选择本机已有的乐米像素体 TTF 字体文件。","Choose the Lemi Pixel TTF file on your Mac.")}</p><div class="native-actions">`+nativeButton("importFont",tr("导入乐米像素体","Import Lemi Pixel"))+"</div>";
        }
    }
    function drawSettings() {
        if(mode!=="settings"||!sheet.open)return;
        const scroll=$(".sheet-body").scrollTop;
        $("#sheet-title").textContent=tr("设置","Settings");
        $(".sheet-header [data-close]").setAttribute("aria-label",tr("关闭","Close"));
        $(".settings-tabs").setAttribute("aria-label",tr("设置页","Settings sections"));
        $(".editor-actions [data-close]").textContent=tr("完成","Done");
        $(".settings-tabs").innerHTML=tabs().map((name,i)=>`<button type="button" data-tab="${i}" aria-pressed="${tab===i}" class="${tab===i?"selected":""}">${name}</button>`).join("");
        $(".sheet-body").innerHTML=settingsBody();
        $(".sheet-body").scrollTop=scroll;
        if(settingsFocus==="language")$("[data-language][aria-pressed=true]")?.focus({preventScroll:true});
        else if(settingsFocus)sheet.querySelector(`[data-pref="${settingsFocus}"]`)?.focus({preventScroll:true});
    }
    function settings() {
        mode="settings";tab=0;settingsFocus="";save=null;erase=null;
        show(tr("设置","Settings"),"",`<button type="button" class="primary" data-close></button>`);drawSettings();
    }
    async function runSetting(fn) {
        $(".form-error").textContent="";
        try{await fn();}catch(e){if(sheet.open)$(".form-error").textContent=e?.message||tr("无法保存设置。","Could not save settings.");}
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
        if(el.dataset.language) {
            const language=el.dataset.language;
            if(mode!=="settings" || !["en","zh"].includes(language) || language===val("language"))return;
            settingsFocus="language";
            runSetting(()=>H.change(s=>{s.options.language=language;}));
        }
        else if(el.hasAttribute("data-close"))closeSheet();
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
