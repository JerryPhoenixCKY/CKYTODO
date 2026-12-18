(()=>{
    "use strict";
    const M=window.CKModel,H=window.CKHost,V=window.CKView;
    const {t:tr, listName, spokenList, plural}=window.CKLocale;
    const {esc,getState}=V, sheet=document.querySelector("#sheet");
    const deleteDialog=document.querySelector("#delete-confirm");
    const promptPath=deleteDialog.querySelector(".delete-icon path"),trashPath=promptPath.getAttribute("d");
    const $=selector=>sheet.querySelector(selector);
    const reminders=()=>[[-1,tr("不提醒","None")],[0,tr("截止时","At due time")],[5,tr("提前 5 分钟","5 minutes before")],[10,tr("提前 10 分钟","10 minutes before")],[15,tr("提前 15 分钟","15 minutes before")],[30,tr("提前 30 分钟","30 minutes before")],[60,tr("提前 1 小时","1 hour before")],[1440,tr("提前 1 天","1 day before")]];
    const priorities=()=>V.labels().map((x,i)=>[i,x]);
    let save=null,erase=null,saving=false,mode="",tab=0,settingsFocus="",steps=[],stepPage=0;
    let initialDraft=null,confirmAction=null,restoreFocus=null,trashPage=0;
    let voice=null,suspendedTask=null;
    const stepsPerPage=12;
    const options=(entries,current)=>entries.map(([value,name])=>`<option value="${esc(value)}"${String(value)===String(current)?" selected":""}>${esc(name)}</option>`).join("");
    const pair=(left,right)=>`<div class="pair">${left}${right}</div>`;
    const field=(label,body)=>`<label class="field"><span>${label}</span>${body}</label>`;
    const select=(id,label,entries,value)=>field(label,`<select id="${id}">${options(entries,value)}</select>`);
    const input=(id,label,value,type="text",attrs="")=>field(label,`<input id="${id}" type="${type}" value="${esc(value)}" ${attrs}>`);
    function show(title,body,footer,focus) {
        if(sheet.open&&!suspendedTask)return;
        sheet.innerHTML=`<div class="sheet-frame"><header class="sheet-header"><h2 id="sheet-title">${title}</h2><button type="button" data-close aria-label="${tr("关闭","Close")}">×</button></header>`+
            (mode==="settings"?`<div class="settings-tabs" role="group" aria-label="${tr("设置页","Settings sections")}"></div>`:"")+
            `<div class="sheet-body">${body}</div><p class="form-error" role="alert"></p><footer class="editor-actions">${footer}</footer></div>`;
        if(!sheet.open)sheet.showModal();
        if(focus)$(focus)?.focus();
    }
    function buttons(existing,label) {
        const remove=mode==="task"?tr("删除任务","Delete Task"):tr("删除清单","Delete List");
        return (existing?`<button type="button" data-delete class="delete" aria-haspopup="dialog" aria-controls="delete-confirm">${remove}</button>`:"")+`<button type="button" data-close>${tr("取消","Cancel")}</button><button type="button" class="primary" data-save>${label}</button>`;
    }
    function openVoiceSettings() {
        // Keep the live task controls, including partially typed dates, steps and repeat rules.
        suspendedTask={frame:sheet.firstElementChild,save};
        settings(5);
    }
    function closeSheet() {
        window.CKFonts.unmount();
        window.CKVoice.cancelModels();
        if(suspendedTask){
            sheet.replaceChildren(suspendedTask.frame);
            mode="task";save=suspendedTask.save;suspendedTask=null;
            $("#task-voice").focus();
            return;
        }
        voice?.dismiss();voice=null;
        sheet.close();
        mode="";save=erase=initialDraft=null;sheet.replaceChildren();
        V.render();
    }
    // Snapshot on open and close only. Paging and expanding a picker are not edits.
    function draftSnapshot() {
        const fields=[...sheet.querySelectorAll(".sheet-body input[id],.sheet-body select[id],.sheet-body textarea[id]")]
            .filter(el=>el.id!=="schedule-slot" && !el.closest("[hidden]"))
            .map(el=>[el.id,el.value,el.validity.badInput]);
        if(mode==="task"){
            readSteps();
            fields.push(steps.filter(s=>s.title.trim()).map(s=>[s.title.trim(),s.done]));
            if($("#task-repeat").value==="weekly")
                fields.push([...sheet.querySelectorAll('[data-weekday][aria-pressed="true"]')].map(b=>b.dataset.weekday));
        }
        return JSON.stringify(fields);
    }
    function requestClose() {
        if(saving || deleteDialog.open || $('#voice-settings[aria-busy="true"]'))return;
        voice?.dismiss();
        if(mode==="settings" || draftSnapshot()===initialDraft){closeSheet();return;}
        const title=$(mode==="task"?"#task-title":"#list-title");
        const active=document.activeElement;
        restoreFocus=sheet.contains(active) && !active.matches("[data-close]")?active:title;
        showPrompt(true,title.value.trim()||$("#sheet-title").textContent,
            tr("放弃更改？","Discard changes?"),tr("关闭后，未保存的内容会丢失。","Closing will lose your unsaved changes."),
            tr("放弃更改","Discard"));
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
        const nameField=existing?input("task-title",tr("任务名称","Task name"),draft.title,"text",'autocomplete="off" required'):window.CKVoice.titleInput(draft.title);
        const body=nameField+
            pair(select("task-list",tr("所属清单","List"),state.lists.map(l=>[l.id,listName(l)]),draft.listId),select("task-priority",tr("重要程度","Priority"),priorities(),draft.priority))+
            window.CKTaskSchedule.markup(state.options.sundayFirst)+select("task-reminder",tr("提醒","Reminder"),reminderChoices,draft.reminderMinutes)+
            input("task-tags",tr("标签","Tags"),draft.tags,"text",`placeholder="${tr("如：学习、项目","e.g. course, project")}"`)+
            field(tr("备注","Notes"),`<textarea id="task-notes" rows="2">${esc(draft.notes)}</textarea>`)+
            `<h3>${tr("子步骤","Steps")}</h3><div id="step-pages"></div><div id="steps"></div><button type="button" data-step class="linkbtn">${tr("＋ 添加子步骤","＋ Add step")}</button>`;
        show(existing?tr("编辑任务","Edit Task"):tr("新建任务","New Task"),body,buttons(!!existing,existing?tr("保存任务","Save Changes"):tr("创建任务","Create Task")),"#task-title");
        const schedule=window.CKTaskSchedule.attach(sheet,draft,state.options.sundayFirst);
        updateQuickDates();
        steps=draft.steps.map(s=>({...s}));stepPage=0;drawSteps();
        initialDraft=draftSnapshot();
        let reminderTouched=!!existing;
        $("#task-reminder").addEventListener("change",()=>reminderTouched=true);
        $("#task-reminder").addEventListener("click",()=>reminderTouched=true);
        $("#field-date").addEventListener("change",()=>{
            updateQuickDates();
            if(!reminderTouched)$("#task-reminder").value=String($("#field-date").value?state.options.defaultReminder:-1);
        });
        const mic=$("#task-voice");
        if(mic)voice=window.CKVoice.bind(sheet,openVoiceSettings,p=>{
            if(!mic.isConnected||!sheet.open||saving)return;
            $("#task-title").value=p.title;
            if(p.priority!=null)$("#task-priority").value=p.priority;
            let unmatched=false;
            if(p.list){
                const match=spokenList(state.lists,p.list);
                if(match)$("#task-list").value=match.id;
                else unmatched=true;
            }
            schedule.fill(p);
            updateQuickDates();
            if(p.reminderMinutes!=null){
                const reminder=$("#task-reminder"),n=p.reminderMinutes;
                if(![...reminder.options].some(o=>Number(o.value)===n))
                    reminder.add(new Option(tr("提前 "+n+" 分钟",plural(n,"minute")+" before"),String(n)));
                reminder.value=n;
                reminderTouched=true;
            }
            if(p.tags?.length){
                const tags=$("#task-tags"),known=new Set(tags.value.split(/[\s,，;；]+/));
                const additions=[...new Set(p.tags)].filter(tag=>!known.has(tag));
                tags.value=[tags.value.trim(),...additions].filter(Boolean).join(" ");
            }
            if(p.notes&&!$("#task-notes").value.includes(p.notes))
                $("#task-notes").value=[$("#task-notes").value,p.notes].filter(Boolean).join("\n");
            if(p.steps?.length){
                readSteps();
                const known=new Set(steps.map(s=>s.title.trim()));
                for(const title of new Set(p.steps))if(!known.has(title))steps.push({title,done:false});
                stepPage=0;drawSteps();
            }
            $(".form-error").textContent="";
            const hint=$("#voice-hint");
            hint.classList.toggle("danger",unmatched);
            hint.textContent=unmatched?tr("未能匹配唯一清单，已保留原选择。请核对后创建。","No unique list matched. Check the selected list before creating the task."):
                tr("AI 已填入草稿，请核对后创建。","AI filled this draft. Review it before creating the task.");
            hint.hidden=false;
            $(".sheet-body").scrollTop=0;
            $("#task-title").focus();
        });
        save=async()=>{
            const title=required("#task-title",tr("任务名称","Task name"));
            const deadline=getDeadline(draft),reminderMinutes=Number($("#task-reminder").value);
            if(!deadline.due&&($("#task-repeat").value!=="none"||reminderMinutes>=0)){focusDate();throw new Error(tr("设置提醒或重复周期前，请先选择截止日期。","Choose a due date before setting a reminder or repeat schedule."));}
            readSteps();
            const patch={title,listId:$("#task-list").value,priority:Number($("#task-priority").value),...deadline,
                ...schedule.readRule(true),reminderMinutes,notes:$("#task-notes").value,tags:$("#task-tags").value.trim(),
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
        erase=existing?{id,apply:()=>H.change(s=>M.moveToTrash(s,[id])>0)}:null;
    }
    function listPalette(value) {
        const colors=M.listColors.map(({hex,zh,en})=>{
            const name=tr(zh,en);
            return `<input type="radio" name="list-swatch" value="${hex}" style="--swatch:${hex}" aria-label="${name}" title="${name} · ${hex}">`;
        }).join("");
        return `<div class="list-palette" role="group" aria-labelledby="list-color-label">
            <div class="palette-label">
                <span id="list-color-label">${tr("清单颜色","List color")}</span>
                <output id="color-name" for="list-color" aria-live="polite"></output>
                <label>${tr("自定义","Custom")}<input type="color" id="list-color" value="${esc(V.color(value))}"></label>
                <button type="button" id="revert-color" class="linkbtn" title="${tr("还原","Revert")} · ${esc(V.color(value))}">${tr("还原","Revert")}</button>
            </div>
            <div class="list-swatches">${colors}</div>
        </div>`;
    }
    function attachListPalette() {
        const picker=$("#list-color"), revert=$("#revert-color"), original=picker.value;
        const buttons=sheet.querySelectorAll('[name="list-swatch"]');
        function refresh(){
            const hex=picker.value.toUpperCase();
            const preset=M.listColors.find(c=>c.hex===hex)||Object.values(M.themes).find(c=>c.hex===hex);
            revert.disabled=picker.value===original;
            for(const radio of buttons)radio.checked=radio.value===hex;
            $("#color-name").textContent=preset?tr(preset.zh,preset.en)+" · "+hex:hex;
        }
        for(const radio of buttons)radio.addEventListener("change",()=>{picker.value=radio.value;refresh();});
        revert.addEventListener("click",()=>{picker.value=original;refresh();});
        picker.addEventListener("input",refresh);
        picker.addEventListener("change",refresh);
        refresh();
    }
    function list(id) {
        const state=getState(),existing=id?state.lists.find(l=>l.id===id):null;
        if(id&&!existing){V.toast(tr("这份清单已删除","This list has been deleted."));return;}
        const draft=existing?clone(existing):{id:M.newId(),title:"",color:M.defaultListColor(state.options.appearance),due:null,hasDueTime:false};
        mode="list";
        show(existing?tr("编辑清单","Edit List"):tr("新建清单","New List"),input("list-title",tr("清单名称","List name"),listName(draft),"text","required")+
            listPalette(draft.color)+dueFields(draft),
            buttons(!!existing&&id!=="inbox",existing?tr("保存清单","Save Changes"):tr("创建清单","Create List")),"#list-title");
        attachListPalette();
        updateQuickDates();
        const initialTitle=$("#list-title").value;
        initialDraft=draftSnapshot();
        save=()=> {
            const title=required("#list-title",tr("清单名称","List name"));
            // Saving a color or deadline must not rename a default list.
            const color=$("#list-color").value.toUpperCase();
            const patch={color:color===draft.color.toUpperCase()?draft.color:color,...getDeadline(draft)};
            if(!existing||$("#list-title").value!==initialTitle)patch.title=title;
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
            impact=(count?tr(`任务及其 ${count} 个子步骤会一并移入回收站。`,`The task and ${plural(count,"step")} will move to Trash. `):
                tr("任务会移入回收站。","The task will move to Trash. "))+recoveryHint();
        } else {
            const count=s.tasks.filter(t=>t.listId===object.id).length;
            const inbox=listName(s.lists.find(l=>l.id==="inbox")) || tr("收集箱","Inbox");
            impact=count?tr(`清单中的 ${count} 个任务会移入「{0}」。`,`${plural(count,"task")} will move to “{0}”.`,inbox):tr("这是一个空清单，删除后会从「我的清单」移除。","This empty list will be removed from My Lists.");
        }
        restoreFocus=$("[data-delete]");
        showPrompt(false,task?object.title:listName(object),remove+tr("？","?"),impact,remove);
    }
    const recoveryHint=()=>tr("30 天内可在「设置 → 回收站」中还原。","Restore it in Settings → Trash within 30 days.");
    function confirmBatch(count,apply) {
        if(!count || sheet.open || deleteDialog.open)return;
        restoreFocus=document.querySelector("[data-action=trashPicked]");
        showPrompt(false,tr(`已选 ${count} 项已完成任务`,`${plural(count,"completed task")} selected`),
            tr("移入回收站？","Move to Trash?"),
            tr("任务和子步骤将保留 30 天，可在「设置 → 回收站」中还原。","Restore tasks and their steps in Settings → Trash within 30 days."),
            tr("移入回收站","Move to Trash"),apply);
    }
    function showPrompt(discard,name,heading,impact,action,apply) {
        confirmAction=apply || (discard?closeSheet:()=>commit(erase?.apply));
        promptPath.setAttribute("d",discard?"M4 11h10a6 6 0 0 1 0 12H9M9 6l-5 5 5 5":trashPath);
        const title=deleteDialog.querySelector("#delete-object");
        title.textContent=name;
        deleteDialog.querySelector("#delete-heading").textContent=heading;
        deleteDialog.querySelector("#delete-impact").textContent=impact;
        deleteDialog.querySelector("[data-cancel-delete]").textContent=discard?tr("继续编辑","Keep editing"):tr("取消","Cancel");
        deleteDialog.querySelector("[data-confirm-delete]").textContent=action;
        deleteDialog.querySelector("[data-dismiss-delete]").setAttribute("aria-label",tr("关闭确认框","Close confirmation"));
        deleteDialog.showModal();
        title.tabIndex=title.scrollHeight>title.clientHeight ? 0 : -1;
        deleteDialog.querySelector("[data-cancel-delete]").focus();
    }
    function dismissPrompt() {
        confirmAction=null;
        deleteDialog.close();
        restoreFocus?.focus();
        restoreFocus=null;
    }
    deleteDialog.addEventListener("cancel",e=>{e.preventDefault();dismissPrompt();});
    deleteDialog.addEventListener("click",e=>{
        const button=e.target.closest("button");
        if(!button || !deleteDialog.open)return;
        const apply=confirmAction;
        dismissPrompt();
        if(button.hasAttribute("data-confirm-delete"))apply?.();
    });
    deleteDialog.addEventListener("keydown",e=>{
        if(e.key==="Enter" && (e.ctrlKey || e.metaKey || e.isComposing || e.keyCode===229)){
            e.preventDefault();e.stopPropagation();
        }
    });
    async function commit(fn) {
        if(!fn||saving||voice?.busy())return;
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
    const tabs=()=>[tr("工作区","Workspace"),tr("任务与提醒","Tasks"),tr("桌面与启动","Desktop"),tr("数据与字体","Data & Font"),tr("个性化","Personalize"),tr("语音与 AI","Voice & AI"),tr("回收站","Trash")];
    const nums=(a,b)=>Array.from({length:b-a+1},(_,i)=>a+i);
    const fontScales=[85,100,115,130,150].map(v=>[v,v+"%"]);
    const labelOption=key=>({startView:tr("启动时打开","Start view"),taskSort:tr("默认任务排序","Default sort"),fontScalePercent:tr("字体大小","Text size"),compactRows:tr("紧凑任务行","Compact task rows"),sundayFirst:tr("每周第一天","Week starts on"),
        calendarView:tr("日历视图","Calendar view"),showTodayProgress:tr("显示今日进度","Show today's progress"),showTaskAside:tr("显示右侧日历和即将截止事项","Show calendar and deadlines panel"),
        upcomingRows:tr("即将截止最多显示","Upcoming deadlines"),sidebarCounts:tr("侧栏显示任务数量","Show sidebar counts"),showTaskList:tr("显示任务所属清单","Show list names on tasks"),
        showTaskTags:tr("显示任务标签","Show task tags"),highlightWeekends:tr("月历突出显示周末","Highlight weekends in month view"),reduceMotion:tr("减少动态效果","Reduce motion"),
        widgetFontScalePercent:tr("小组件字体大小","Widget text size"),widgetCalendar:tr("显示点阵日历","Show dot calendar"),widgetCategories:tr("显示清单名称","Show list names"),
        widgetPriority:tr("显示重要程度","Show priority badges"),widgetCompact:tr("紧凑排列事项","Compact widget rows"),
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
    function setting(key,choices,disabled=false) {
        const current=val(key),name=labelOption(key),type=typeof current;
        const control=choices?`<select data-pref="${key}" data-kind="${type}"${disabled?" disabled":""}>${options(choices,current)}</select>`:
            `<input type="checkbox" ${current?"checked":""} data-pref="${key}">`;
        return `<label class="setting-row"><span>${name}</span>${control}</label>`;
    }
    function sizeOptions(key,values) {
        return [...new Set([0,...values,val(key)])].sort((a,b)=>a-b).map(v=>[v,v?v+" pt":tr("自动","Auto")]);
    }
    const nativeButton=(name,label)=>`<button type="button" data-native="${name}">${label}</button>`;
    function languageSetting() {
        const language=val("language");
        return `<div class="setting-row language-row">
          <span id="language-label">${tr("界面语言","Language")}</span>
          <div class="language-switch" role="group" aria-labelledby="language-label">
            <button type="button" lang="zh-Hans" data-language="zh" aria-pressed="${language==="zh"}">简体中文</button>
            <button type="button" lang="zh-Hant" data-language="zh-Hant" aria-pressed="${language==="zh-Hant"}">繁體中文</button>
            <button type="button" lang="en" data-language="en" aria-pressed="${language==="en"}">English</button>
          </div>
        </div>`;
    }
    function personalize() {
        const themes=Object.entries(M.themes).map(([id,{zh,en}])=>[id,tr(zh,en)]);
        const swatches=themes.map(([id,name])=>
            `<button type="button" data-appearance="${id}" aria-pressed="${val("appearance")===id}"><span aria-hidden="true"></span>${name}</button>`
        ).join("");
        return `<div class="personalize">
            <h3 id="theme-title">${tr("主题色","Color theme")}</h3>
            <div class="swatches" role="group" aria-labelledby="theme-title">${swatches}</div>
            ${setting("reduceMotion")}
            <h3>${tr("任务与日历","Tasks & calendar")}</h3>
            ${setting("showTodayProgress")}${setting("showTaskAside")}
            ${setting("upcomingRows",[3,5,8,10].map(n=>[n,tr(n+" 项",plural(n,"item"))]),!val("showTaskAside"))}
            ${setting("sidebarCounts")}${setting("showTaskList")}${setting("showTaskTags")}${setting("highlightWeekends")}
            <h3>${tr("桌面小组件","Desktop widget")}</h3>
            ${setting("widgetFontScalePercent",[[0,tr("跟随主应用","Match app")],...fontScales])}
            ${setting("widgetCalendar")}${setting("widgetCategories")}${setting("widgetPriority")}${setting("widgetCompact")}
            <button type="button" data-reset-personalization>${tr("仅重置本页设置","Reset only this page")}</button>
        </div>`;
    }
    function remainingTime(ms) {
        if(ms>86400000){
            const n=Math.ceil(ms/86400000);
            return tr(`还剩 ${n} 天`,`${plural(n,"day")} left`);
        }
        if(ms>3600000){
            const n=Math.ceil(ms/3600000);
            return tr(`还剩 ${n} 小时`,`${plural(n,"hour")} left`);
        }
        const n=Math.max(1,Math.ceil(ms/60000));
        return tr(`还剩 ${n} 分钟`,`${plural(n,"minute")} left`);
    }
    function trashBody(state) {
        const now=Date.now(), size=25;
        const items=state.trash.filter(t=>M.trashExpiry(t)>now).sort((a,b)=>b.deletedAtUtcMs-a.deletedAtUtcMs);
        const pages=Math.ceil(items.length/size);
        trashPage=Math.max(0,Math.min(trashPage,pages-1));
        const info=`<p class="setting-note trash-note">${tr("任务删除满 30 天后自动清除。","Each task is deleted forever after 30 days in Trash.")}</p>`;
        if(!items.length)return info+`<div class="empty">${tr("回收站是空的","Trash is empty")}</div>`;
        const lists=new Map(state.lists.map(l=>[l.id,listName(l)]));
        const controls=`<div class="trash-tools"><strong>${tr(`${items.length} 项任务`,plural(items.length,"task"))}</strong>`+
            `<button type="button" data-trash="restore">${tr("全部还原","Restore All")}</button>`+
            `<button type="button" data-trash="purge" class="danger" aria-haspopup="dialog">${tr("清空回收站","Empty Trash")}</button></div>`;
        const pager=pages<=1?"":`<div class="pager"><button type="button" data-trash-page="-1" aria-label="${tr("上一页","Previous page")}" ${trashPage===0?"disabled":""}>‹</button>`+
            `<span>${trashPage+1} / ${pages}</span><button type="button" data-trash-page="1" aria-label="${tr("下一页","Next page")}" ${trashPage===pages-1?"disabled":""}>›</button></div>`;
        const rows=items.slice(trashPage*size,(trashPage+1)*size).map(t=>{
            const due=M.trashExpiry(t), title=esc(t.title);
            return `<article class="trash-row" data-trash-id="${esc(t.id)}"><div class="row-content"><span class="row-title" title="${title}">${title}</span>`+
                `<span class="meta"><span>${esc(lists.get(t.listId))}</span><time data-expiry="${due}" class="${due-now<=86400000?"danger":""}">${remainingTime(due-now)}</time></span></div>`+
                `<div class="trash-actions"><button type="button" data-trash="restore" aria-label="${tr("还原","Restore")} ${title}">${tr("还原","Restore")}</button>`+
                `<button type="button" data-trash="purge" class="danger" aria-haspopup="dialog" aria-label="${tr("彻底删除","Delete forever")} ${title}">${tr("彻底删除","Delete Forever")}</button></div></article>`;
        }).join("");
        return info+controls+`<section class="task-rows">${rows}</section>`+pager;
    }
    function trashAction(el) {
        const id=el.closest("[data-trash-id]")?.dataset.trashId, now=Date.now();
        const tasks=getState().trash.filter(t=>(id===undefined||id===t.id)&&M.trashExpiry(t)>now);
        if(!tasks.length){drawSettings();return;}
        // A widget can update the file while confirmation is open. Only act on this deletion.
        const selected=new Map(tasks.map(t=>[t.id,t.deletedAtUtcMs]));
        const apply=operation=>runSetting(()=>H.change(s=>{
            const ids=s.trash.filter(t=>selected.get(t.id)===t.deletedAtUtcMs).map(t=>t.id);
            return operation(s,ids)>0;
        }));
        if(el.dataset.trash==="restore"){apply(M.restoreFromTrash);return;}
        restoreFocus=el;
        showPrompt(false,id===undefined?tr(`回收站中的 ${tasks.length} 项任务`,`${plural(tasks.length,"task")} in Trash`):tasks[0].title,
            id===undefined?tr("清空回收站？","Empty Trash?"):tr("彻底删除任务？","Delete forever?"),
            tr("任务及其子步骤将被彻底删除，无法还原。","Tasks and their steps will be permanently deleted. This cannot be undone."),
            tr("彻底删除","Delete Forever"),()=>apply(M.purgeTrash));
    }
    function refreshTrash() {
        if(document.hidden || !sheet.open || mode!=="settings" || tab!==6)return;
        const now=Date.now();
        for(const el of sheet.querySelectorAll("[data-expiry]")){
            const ms=Number(el.dataset.expiry)-now;
            if(ms<=0){drawSettings();return;}
            el.textContent=remainingTime(ms);
            el.classList.toggle("danger",ms<=86400000);
        }
    }
    setInterval(refreshTrash,60000);
    document.addEventListener("visibilitychange",refreshTrash);
    function settingsBody() {
        const state=getState();
        switch(tab){
        case 0: return languageSetting()+setting("fontScalePercent",fontScales)+setting("startView",Object.entries(V.titles()))+
            setting("taskSort",Object.entries(V.sortNames()))+setting("compactRows")+setting("calendarView",V.calendarModes())+setting("sundayFirst",[[false,tr("星期一","Monday")],[true,tr("星期日","Sunday")]])+setting("calendarCompleted")+setting("calendarListDeadlines");
        case 1: return setting("defaultListId",state.lists.map(l=>[l.id,listName(l)]))+setting("defaultPriority",priorities())+
            setting("defaultDue",[["none",tr("不设日期","No due date")],["today",tr("今天","Today")],["tomorrow",tr("明天","Tomorrow")],["week",tr("7 天后","In 7 days")]])+setting("defaultReminder",reminders())+
            setting("remindersEnabled")+setting("allDayReminderHour",nums(0,23).map(v=>[v,String(v).padStart(2,"0")+":00"]))+
            `<div class="native-actions">${nativeButton("requestNotifications",tr("允许 macOS 通知","Allow notifications"))}</div>`;
        case 2: return setting("widgetVisible")+setting("widgetWidthDip",sizeOptions("widgetWidthDip",[220,260,320,360,420,520,680,840,1200,1600]))+
            setting("widgetHeightDip",sizeOptions("widgetHeightDip",[160,220,300,360,420,520,680,900,1100,1400]))+
            `<div class="native-actions"><button type="button" data-reset-size>${tr("恢复自动大小","Reset to auto size")}</button></div>`+setting("widgetRows",nums(1,10).map(v=>[v,tr(v+" 项",plural(v,"item"))]))+
            setting("widgetScope",[["all",tr("全部日期","All dates")],["today",tr("仅今天","Today")],["week",tr("接下来 7 天","Next 7 days")]])+setting("widgetImportantOnly")+setting("widgetListDeadlines")+
            `<p class="setting-note">${tr("在小组件中长按事项，上下拖动即可排序。","Hold an item in the widget and drag it up or down to reorder.")}</p>`+
            `<div class="native-actions"><button type="button" data-reset-widget-order ${state.options.widgetOrder.length?"":"disabled"}>${tr("恢复按截止时间排序","Reset to due date order")}</button></div>`+setting("login");
        case 4: return personalize();
        case 6: return trashBody(state);
        default:return `<section id="font-panel"></section><h3>${tr("数据备份","Backups")}</h3><p class="setting-note">${tr("完整备份包含可用于访问日历的订阅链接。离线副本移除订阅地址，仍包含任务、备注和课表。两种导出都不含回收站。","Full backups include private calendar subscription links. Offline copies omit these links but still contain tasks, notes and calendar events. Both exports exclude Trash.")}</p><div class="native-actions">`+
            nativeButton("exportBackup",tr("导出备份","Export Backup"))+nativeButton("exportOffline",tr("导出离线副本","Export Offline Copy"))+nativeButton("importBackup",tr("恢复备份","Restore Backup"))+nativeButton("openData",tr("打开数据目录","Open Data Folder"))+
            '</div>';
        }
    }
    function drawSettings() {
        if(mode!=="settings"||!sheet.open)return;
        // A widget or login status refresh must not discard a partially entered API key.
        if(tab===5 && $("#voice-settings"))return;
        if(tab===3 && $("#font-panel")?.dataset.locale===H.language)return;
        const scroll=$(".sheet-body").scrollTop;
        $("#sheet-title").textContent=tr("设置","Settings");
        $(".sheet-header [data-close]").setAttribute("aria-label",tr("关闭","Close"));
        $(".settings-tabs").setAttribute("aria-label",tr("设置页","Settings sections"));
        $(".settings-tabs").innerHTML=tabs().map((name,i)=>`<button type="button" data-tab="${i}" aria-pressed="${tab===i}" class="${tab===i?"selected":""}">${name}</button>`).join("");
        if(tab===5)window.CKVoice.settings(sheet,closeSheet);
        else{
            if($("#voice-settings")){
                window.CKVoice.cancelModels();
                $(".form-error").textContent="";
            }
            $(".editor-actions").innerHTML=`<button type="button" class="primary" data-close>${tr("完成","Done")}</button>`;
            $(".sheet-body").innerHTML=settingsBody();
            if(tab===3)window.CKFonts.mount($("#font-panel"));
            else window.CKFonts.unmount();
        }
        $(".sheet-body").scrollTop=scroll;
        if(settingsFocus==="language")$("[data-language][aria-pressed=true]")?.focus({preventScroll:true});
        else if(settingsFocus==="appearance")$(".swatches [aria-pressed=true]")?.focus({preventScroll:true});
        else if(settingsFocus==="reset")$("[data-reset-personalization]")?.focus({preventScroll:true});
        else if(settingsFocus==="tab")$(".settings-tabs .selected")?.focus({preventScroll:true});
        else if(settingsFocus)sheet.querySelector(`[data-pref="${settingsFocus}"]`)?.focus({preventScroll:true});
    }
    function settings(page=0) {
        mode="settings";tab=page;trashPage=0;settingsFocus=page===5?"tab":"";save=null;erase=null;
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
            if(mode!=="settings" || !["en","zh","zh-Hant"].includes(language) || language===val("language"))return;
            settingsFocus="language";
            runSetting(()=>H.change(s=>{s.options.language=language;}));
        }
        else if(el.hasAttribute("data-close"))requestClose();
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
        else if(el.dataset.trash)trashAction(el);
        else if(el.dataset.trashPage){
            trashPage+=Number(el.dataset.trashPage);drawSettings();$(".sheet-body").scrollTop=0;
        }
        else if(el.hasAttribute("data-tab")){tab=Number(el.dataset.tab);trashPage=0;settingsFocus="tab";drawSettings();$(".sheet-body").scrollTop=0;}
        else if(el.dataset.appearance){
            const appearance=el.dataset.appearance;
            if(appearance===val("appearance"))return;
            settingsFocus="appearance";
            runSetting(()=>H.change(s=>{s.options.appearance=appearance;}));
        }
        else if(el.hasAttribute("data-reset-personalization")){
            settingsFocus="reset";
            runSetting(()=>H.change(s=>{Object.assign(s.options,M.personalizationDefaults);}));
        }
        else if(el.dataset.native==="importBackup"&&suspendedTask){
            $(".form-error").textContent=tr("请先返回新建任务，保存或取消草稿后再恢复备份。",
                "Return to the task editor and save or discard the draft before restoring a backup.");
        }
        else if(el.hasAttribute("data-native"))runSetting(()=>H.command(el.dataset.native));
        else if(el.hasAttribute("data-reset-size"))runSetting(()=>H.change(s=>{s.options.widgetHeightDip=s.options.widgetWidthDip=0;}));
        else if(el.hasAttribute("data-reset-widget-order"))runSetting(()=>H.change(s=>{s.options.widgetOrder=[];}));
    });
    sheet.addEventListener("keydown",e=>{
        if(e.key!=="Enter"||e.isComposing||e.keyCode===229)return;
        if((e.metaKey||e.ctrlKey) && mode!=="settings"){e.preventDefault();commit(save);return;}
        if(e.target.matches(".step input[type=text]")){
            e.preventDefault();const index=Number(e.target.closest(".step").dataset.stepIndex);
            readSteps();if(index+1<steps.length)drawSteps(index+1);else if(steps[index].title.trim())appendStep();
        }
    });
    sheet.addEventListener("pointerdown",e=>voice?.outside(e.target));
    sheet.addEventListener("focusin",e=>voice?.outside(e.target));
    sheet.addEventListener("cancel",e=>{
        e.preventDefault();
        if(mode==="task"&&voice?.dismiss())$("#task-voice").focus();
        else requestClose();
    });
    sheet.addEventListener("close",()=>{
        if(sheet.open)return;
        window.CKVoice.cancelModels();
        voice?.dismiss();voice=suspendedTask=null;
        mode="";save=erase=initialDraft=null;sheet.replaceChildren();
    });
    function hide(){voice?.hide();window.CKVoice.cancelModels();}
    document.addEventListener("visibilitychange",()=>{if(document.hidden)hide();});
    window.addEventListener("pagehide",hide);
    window.addEventListener("cky-environment",drawSettings);
    function syncSettings(){if(sheet.open&&mode==="settings")drawSettings();}
    window.CKEditors={task,taskFromEvent,list,settings,syncSettings,confirmBatch};
})();
