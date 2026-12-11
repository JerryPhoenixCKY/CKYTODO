(()=>{
    "use strict";
    const M=window.CKModel,H=window.CKHost,V=window.CKView;
    const {esc,getState}=V, sheet=document.querySelector("#sheet");
    const $=selector=>sheet.querySelector(selector);
    const reminders=[[-1,"不提醒"],[0,"截止时"],[5,"提前 5 分钟"],[10,"提前 10 分钟"],[15,"提前 15 分钟"],[30,"提前 30 分钟"],[60,"提前 1 小时"],[1440,"提前 1 天"]];
    const priorities=V.labels.map((x,i)=>[i,x]);
    let save=null,erase=null,saving=false,mode="",tab=0,settingsFocus="";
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
        return (existing?`<button type="button" data-delete class="delete">删除</button>`:"")+`<button type="button" data-close>取消</button><button type="button" class="primary" data-save>${label}</button>`;
    }
    function dueFields(obj) {
        return pair(input("field-date","截止日期",obj.due?.slice(0,10)||"","date",'min="0001-01-01" max="9999-12-31"'),input("field-time","截止时间",M.timed(obj)?obj.due?.slice(11,16)||"":"","time",'step="60"'));
    }
    function getDeadline(old) {
        const day=$("#field-date").value,time=$("#field-time").value;
        if(!$("#field-date").checkValidity()||!$("#field-time").checkValidity())throw new Error("请填写有效日期和时间。");
        if(time&&!day){$("#field-date").focus();throw new Error("请先选择截止日期。");}
        if(!day)return {due:null,hasDueTime:false};
        const same=day===old.due?.slice(0,10) && time===(M.timed(old)?old.due?.slice(11,16):"");
        return {due:same?old.due:`${day}T${time||"00:00"}:00`,hasDueTime:same?!!old.hasDueTime:!!time};
    }
    const clone=x=>JSON.parse(JSON.stringify(x));
    function stepMarkup(s={title:"",done:false}) {
        return `<div class="step"><input aria-label="子步骤已完成" type="checkbox" ${s.done?"checked":""}><input type="text" aria-label="子步骤名称" value="${esc(s.title)}"><button type="button" data-remove-step aria-label="移除子步骤">×</button></div>`;
    }
    function appendStep(after) {
        if(after)after.insertAdjacentHTML("afterend",stepMarkup());else $("#steps").insertAdjacentHTML("beforeend",stepMarkup());
        (after?after.nextElementSibling:$("#steps").lastElementChild).querySelector('input[type=text]').focus();
    }
    function required(id,what) {
        const el=$(id),value=el.value.trim();
        if(!value){el.focus();throw new Error("请填写"+what+"。");}return value;
    }
    function task(id,listId,day) {
        const state=getState(), existing=id?state.tasks.find(t=>t.id===id):null;
        if(id&&!existing){V.toast("这项任务已删除");return;}
        const draft=existing?clone(existing):M.newTask(state,listId,day);
        mode="task";
        const body=input("task-title","任务名称",draft.title,"text",'autocomplete="off" required')+
            pair(select("task-list","所属清单",state.lists.map(l=>[l.id,l.title]),draft.listId),select("task-priority","重要程度",priorities,draft.priority))+
            dueFields(draft)+pair(select("task-repeat","重复周期",[["none","不重复"],["daily","每天"],["weekly","每周"],["monthly","每月"]],draft.repeat),select("task-reminder","提醒",reminders,draft.reminderMinutes))+
            input("task-tags","标签",draft.tags,"text",'placeholder="如：学习、项目"')+
            field("备注",`<textarea id="task-notes" rows="2">${esc(draft.notes)}</textarea>`)+
            `<h3>子步骤</h3><div id="steps">${draft.steps.map(stepMarkup).join("")}</div><button type="button" data-step class="linkbtn">＋ 添加子步骤</button>`;
        show(existing?"编辑任务":"新建任务",body,buttons(!!existing,existing?"保存任务":"创建任务"),"#task-title");
        let reminderTouched=!!existing;
        $("#task-reminder").addEventListener("change",()=>reminderTouched=true);
        $("#field-date").addEventListener("change",()=>{if(!reminderTouched)$("#task-reminder").value=String($("#field-date").value?state.options.defaultReminder:-1);});
        save=async()=>{
            const title=required("#task-title","任务名称");
            const deadline=getDeadline(draft),repeat=$("#task-repeat").value,reminderMinutes=Number($("#task-reminder").value);
            if(!deadline.due&&(repeat!=="none"||reminderMinutes>=0)){ $("#field-date").focus();throw new Error("设置提醒或重复周期前，请先选择截止日期。"); }
            const patch={title,listId:$("#task-list").value,priority:Number($("#task-priority").value),...deadline,
                repeat,reminderMinutes,notes:$("#task-notes").value,tags:$("#task-tags").value.trim(),
                steps:Array.from(sheet.querySelectorAll(".step"),r=>({title:r.querySelector('[type=text]').value.trim(),done:r.querySelector('[type=checkbox]').checked})).filter(s=>s.title)};
            return H.change(s=>{
                if(!s.lists.some(l=>l.id===patch.listId))patch.listId="inbox";
                if(!existing){s.tasks.push({...draft,...patch});return;}
                const curr=s.tasks.find(t=>t.id===id);if(!curr)throw new Error("这项任务已被删除。请复制需要保留的内容，再新建任务。");
                const sameDue=curr.due===patch.due && M.timed(curr)===M.timed(patch);
                if(!sameDue||curr.reminderMinutes!==patch.reminderMinutes)curr.reminderSent=false;
                if(!sameDue||curr.repeat!==patch.repeat)curr.repeatDay=0;
                Object.assign(curr,patch);
            });
        };
        erase=existing?{message:`删除「${existing.title}」及其子步骤？`,apply:()=>H.change(s=>{s.tasks=s.tasks.filter(t=>t.id!==id);})}:null;
    }
    function list(id) {
        const state=getState(),existing=id?state.lists.find(l=>l.id===id):null;
        if(id&&!existing){V.toast("这份清单已删除");return;}
        const draft=existing?clone(existing):{id:M.newId(),title:"",color:"#a882ff",due:null,hasDueTime:false};
        mode="list";
        show(existing?"编辑清单":"新建清单",input("list-title","清单名称",draft.title,"text","required")+
            input("list-color","清单颜色",V.color(draft.color),"color")+dueFields(draft),
            buttons(!!existing&&id!=="inbox",existing?"保存清单":"创建清单"),"#list-title");
        save=()=> {
            const patch={title:required("#list-title","清单名称"),color:$("#list-color").value,...getDeadline(draft)};
            return H.change(s=>{
                if(!existing){s.lists.push({...draft,...patch});return;}
                const curr=s.lists.find(l=>l.id===id);if(!curr)throw new Error("这份清单已删除。请复制需要保留的内容。");
                Object.assign(curr,patch);
            });
        };
        erase=existing&&id!=="inbox"?{message:`删除「${existing.title}」？其中的任务会移回收集箱。`,apply:()=>H.change(s=>{M.removeList(s,id);})}:null;
    }
    async function commit(fn) {
        if(!fn||saving)return;
        saving=true;
        const footer=$(".editor-actions"), controls=[...footer.querySelectorAll("button")];
        controls.forEach(b=>b.disabled=true);
        $(".form-error").textContent="";
        try {
            if(await fn()===false)throw new Error("保存失败，请重试。");
            sheet.close();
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
        default:return `<h3>数据备份</h3><p class="setting-note">备份包含任务、清单和设置，可在 Windows 和 Mac 之间迁移。</p><div class="native-actions">`+
            nativeButton("exportBackup","导出备份")+nativeButton("importBackup","恢复备份")+nativeButton("openData","打开数据目录")+`</div><h3>本机字体</h3><p class="setting-note">选择本机已有的乐米像素体 TTF 字体文件。</p><div class="native-actions">`+nativeButton("importFont","导入乐米像素体")+"</div>";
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
    sheet.addEventListener("click",e=>{
        const el=e.target.closest("button");if(!el||saving)return;
        if(el.hasAttribute("data-close"))sheet.close();
        else if(el.hasAttribute("data-save"))commit(save);
        else if(el.hasAttribute("data-step"))appendStep();
        else if(el.hasAttribute("data-remove-step"))el.closest(".step").remove();
        else if(el.hasAttribute("data-delete")&&erase){$(".form-error").textContent=erase.message;el.textContent="确认删除";el.removeAttribute("data-delete");el.setAttribute("data-confirm-delete","");el.nextElementSibling.focus();}
        else if(el.hasAttribute("data-confirm-delete")&&erase)commit(erase.apply);
        else if(el.hasAttribute("data-tab")){tab=Number(el.dataset.tab);settingsFocus="";drawSettings();$(".sheet-body").scrollTop=0;}
        else if(el.hasAttribute("data-native"))runSetting(()=>H.command(el.dataset.native));
        else if(el.hasAttribute("data-reset-size"))runSetting(()=>H.change(s=>{s.options.widgetHeightDip=s.options.widgetWidthDip=0;}));
    });
    sheet.addEventListener("keydown",e=>{
        if(e.key!=="Enter"||e.isComposing||e.keyCode===229)return;
        if((e.metaKey||e.ctrlKey) && mode!=="settings"){e.preventDefault();commit(save);return;}
        if(e.target.matches(".step input[type=text]")){
            e.preventDefault();const row=e.target.closest(".step");
            if(row.nextElementSibling)row.nextElementSibling.querySelector('[type=text]').focus();else appendStep(row);
        }
    });
    sheet.addEventListener("cancel",e=>{if(saving)e.preventDefault();});
    sheet.addEventListener("close",()=>{mode="";save=erase=null;sheet.replaceChildren();});
    window.addEventListener("cky-environment",drawSettings);
    function syncSettings(){if(sheet.open&&mode==="settings")drawSettings();}
    window.CKEditors={task,list,settings,syncSettings};
})();
