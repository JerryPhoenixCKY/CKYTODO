// Async function body injected into the bundled main WKWebView in --self-test mode.
const $ = selector => document.querySelector(selector);
const expect = (value, label) => { if (!value) throw new Error(label); };
async function until(check, label) {
    for (let n = 0; n < 100; n++) {
        if (check()) return;
        await new Promise(resolve => setTimeout(resolve, 40));
    }
    throw new Error(label + " " + ($(".form-error")?.textContent || ""));
}
function fill(selector, value) {
    const field = $(selector);
    expect(field, selector);
    field.value = value;
    field.dispatchEvent(new Event("input", {bubbles:true}));
    field.dispatchEvent(new Event("change", {bubbles:true}));
}
async function save() {
    $("#sheet [data-save]").click();
    await until(() => !$("#sheet").open && !$("#sheet").firstChild, "editor did not finish saving");
    await CKHost.flush();
}
const day = CKModel.localISO().slice(0,10);
$("#account-button").click();
expect($("#account-panel").open && document.querySelectorAll("#account-panel [data-avatar]").length === 6, "avatar picker");
for (let n = 0; n < 3 && !$('#account-panel [data-avatar="23"]'); n++) $("#account-panel .avatar-prev").click();
$('#account-panel [data-avatar="23"]').click();
expect($("#account-button canvas").dataset.portrait !== "23", "preview changed the sidebar");
$("#avatar-save").click();
await until(() => $("#account-button canvas").dataset.portrait === "23", "native avatar acknowledgement");
$("#account-close").click();
// Exercise all bundled weights in the signed app without relying on system fonts.
for (const [family,weights] of [["Space Grotesk",[400,500,600,700]],["Space Mono",[400,700]]]) {
    for (const weight of weights) {
        const faces=await document.fonts.load(weight+' 16px "' +family+ '"',"CKYTODO 12:30");
        expect(faces.length === 1 && faces[0].status === "loaded", family+" "+weight+" not loaded");
    }
}
$('[data-group="view"][data-id="today"]').click();
await until(() => $(".progress-art")?.naturalWidth>0, "bundled Today notebook artwork");
expect($(".progress-count strong").textContent==="0" && $(".progress-count b").textContent==="0" &&
    $(".progress-meter b").textContent==="0%", "empty Today progress");
CKMain.action("newList");
fill("#list-title", "共读计划");
fill("#field-date", day);
fill("#field-time", "18:00");
await save();
const list = CKHost.state.lists.find(l => l.title === "共读计划");
expect(list?.hasDueTime, "list deadline missing");
$('[data-group="list"][data-id="'+list.id+'"]').click();
$('.toolbar [data-action="newTask"]').click();
expect($("#task-list").value === list.id, "list context missing");
fill("#task-title", "写下阅读笔记");
$("#task-voice").click();
await until(()=>$("#task-voice")?.dataset.phase==="setup", "expected an inline prompt for missing configuration");
expect(!$("#voice-popover").hidden && !$("#voice-pref").hidden && !$("#voice-input") && !$("#voice-config"),
    "microphone must use an anchored tip in the existing editor");
$("#voice-pref").click();
await until(()=>$("#sheet .settings-tabs [data-tab='5'].selected") && $("#voice-save") && !$("#voice-save").disabled,
    "setup link did not open Voice & AI in Settings");
expect($("#speech-key").type==="password"&&!$("#speech-key").value&&$("#voice-shared").checked, "credential defaults");
expect($("#speech-format").value==="transcribe" && $("#chat-format").value==="chat"
    && $("#chat-model").value && $("#chat-model").maxLength===256, "voice formats and editable models");
fill("#chat-format", "anthropic");
expect($("#voice-shared").disabled && !$("#voice-shared").checked && !$("#chat-endpoint").hidden
    && $("#chat-url").value==="https://api.anthropic.com/v1" && $("#chat-model").value.startsWith("claude-"),
    "Claude uses separate credentials");
fill("#chat-model", "provider/custom-model:latest");
expect($("#chat-preset").value==="" && $("#chat-model").value==="provider/custom-model:latest", "custom model ID");
$("#voice-dismiss").click();
await until(()=>$("#task-voice")?.dataset.phase==="idle", "cancel settings should not start recording");
expect($("#sheet").open && $("#task-list").value===list.id && $("#task-title").value==="写下阅读笔记",
    "settings detour must preserve the unsaved draft");
$("#task-title").dispatchEvent(new KeyboardEvent("keydown", {key:"Enter", isComposing:true, bubbles:true}));
expect($("#sheet").open, "composition submitted the draft");
fill("#field-date", day);
fill("#field-time", "00:00");
fill("#task-priority", "2");
fill("#task-repeat", "monthly");
fill("#task-tags", "review-mac");
fill("#task-notes", "第一行\n第二行");
$("[data-step]").click();
fill('#steps input[type="text"]', "读完第一章");
await save();
const task = CKHost.state.tasks.find(t => t.title === "写下阅读笔记");
expect(task?.hasDueTime && task.due.includes("T00:00") && task.steps.length === 1, "task fields missing");
$('[data-group="view"][data-id="calendar"]').click();
$('[data-date="'+day+'"]').click();
expect($(".rail").textContent.includes(list.title) && $(".rail").textContent.includes(task.title), "calendar lost a deadline");
$('[data-action="importSchedule"]').click();
await until(() => CKHost.state.scheduleSources.some(s=>s.name==="课表") && !$("#sources").open && !$('[data-action="importSchedule"]').disabled, "direct native .ics import");
$('[data-action="scheduleSources"]').click();
$('#sources [data-file]').click();
await until(() => CKHost.state.scheduleSources.some(s=>s.name==="模拟课程") && !$('#sources [data-file]').disabled, "native ZIP import");
const packed = CKHost.state.scheduleSources.find(s=>s.name==="模拟课程");
expect(packed.content.split("BEGIN:VCALENDAR").length===3 && !packed.content.includes("\r"), "ZIP calendar boundaries");
$('#sources [data-file]').click();
await until(() => $('#sources [data-status]').textContent==="已导入日程" && !$('#sources [data-file]').disabled, "native ZIP reimport");
expect(CKHost.state.scheduleSources.length===2 && CKHost.state.scheduleSources.some(s=>s.id===packed.id), "ZIP source identity");
const beforeFailedImports = JSON.stringify(CKHost.state.scheduleSources);
for (const [message, label] of [["不完整","incomplete calendar"], ["无法读取 ZIP","ZIP checksum"],
    ["无法读取 ZIP","truncated ZIP"], ["2 MiB","ZIP expanded size"]]) {
    $('#sources [data-file]').click();
    await until(() => $('#sources [data-status]').textContent.includes(message) && !$('#sources [data-file]').disabled, label);
    expect(JSON.stringify(CKHost.state.scheduleSources)===beforeFailedImports, label+" changed the store");
}
fill("#feed-url", "webcal://calendar.example.test/semester");
fill("#feed-name", "讲座订阅");
$('#sources [data-subscribe]').click();
await until(() => CKHost.state.scheduleSources.some(s=>s.url==="https://calendar.example.test/semester" &&
    s.name==="讲座订阅" && s.content.includes("订阅讲座")) && !$('#sources [data-subscribe]').disabled, "native HTTPS subscription");
const lastGood = CKHost.state.scheduleSources.find(s=>s.url);
$('#sources [data-refresh]').click();
await until(() => $('#sources [data-status]').textContent.includes("日历服务没有返回") && !$('#sources [data-subscribe]').disabled, "native HTTP failure");
const afterFailure = CKHost.state.scheduleSources.find(s=>s.id===lastGood.id);
expect(afterFailure.content===lastGood.content && afterFailure.updatedUtc===lastGood.updatedUtc, "failed refresh changed last good schedule");
fill("#feed-url", "https://calendar.example.test/partial");
$('#sources [data-subscribe]').click();
await until(() => $('#sources [data-status]').textContent.includes("日历服务没有返回") && !$('#sources [data-subscribe]').disabled, "reject partial HTTP response");
expect(CKHost.state.scheduleSources.length===3, "partial feed persisted");
fill("#feed-url", "https://calendar.example.test/oversize");
$('#sources [data-subscribe]').click();
await until(() => $('#sources [data-status]').textContent==="单个日历最多可导入 2 MiB。" && !$('#sources [data-subscribe]').disabled, "native streamed size limit");
expect(CKHost.state.scheduleSources.length===3, "oversized feed persisted");
$('#sources [data-dismiss]').click();
expect($(".rail").textContent.includes("音乐基础") && $(".rail").textContent.includes("教室 A"), "month timetable");
expect($(".calendar-pane>.monthgrid").getBoundingClientRect().height>0,"month grid visible");
$('[data-calendar-view="week"]').click();
await until(() => $('[data-period="1"]') && $(".week-days")?.textContent.includes("音乐基础"), "week timetable");
expect($(".now-rule")?.parentElement.dataset.column===day && getComputedStyle($(".now-rule")).pointerEvents==="none",
    "the current-time line belongs to today's column and permits clicking through");
$('[data-period="1"]').click();
expect(!$(".now-rule") && !$(".now-label"), "next week has no current-time marker");
expect($(".week-days").textContent.includes("音乐基础"), "weekly recurrence on next week");
const lesson=$('.pane .time-chip.event[aria-label^="音乐基础"]');
const occurrenceDate=lesson.dataset.agendaDate;
const coursesBefore=JSON.stringify(CKHost.state.scheduleSources);
lesson.click();
$('.rail .event-task[aria-label="为音乐基础创建待办"]').click();
expect($("#task-title").value==="音乐基础" && $("#field-date").value===occurrenceDate && occurrenceDate!==day &&
    $("#field-time").value==="10:00" && $("#task-notes").value==="教室 A" && $("#task-repeat").value==="none",
    "the new task uses this week's occurrence and not the start of the series");
fill("#task-title","预习音乐基础");
await save();
expect(CKHost.state.tasks.some(t=>t.title==="预习音乐基础" && t.hasDueTime && t.due===occurrenceDate+"T10:00:00") &&
    JSON.stringify(CKHost.state.scheduleSources)===coursesBefore,"save an independent task while preserving the course");
$('[data-action="jumpDate"]').click();fill("#jump-value",day);
$('#date-jump button[type="submit"]').click();
await until(() => !$("#date-jump").open && $('.week-day[aria-pressed="true"]')?.dataset.date===day, "week date jump");
expect(CKHost.state.options.calendarView==="week","date jump changed mode");
$('[data-calendar-view="day"]').click();
await until(() => CKHost.state.options.calendarView==="day" && $(".pane .time-track")?.textContent.includes("10:00–11:30"), "day timetable");
expect(document.querySelectorAll(".pane .time-track").length===1,"day view has one time column");
expect($(".now-rule")?.parentElement.dataset.column===day && /^\d\d:\d\d$/.test($(".now-label").textContent), "current time in day view");
const track=$(".pane .time-track"), bounds=track.getBoundingClientRect();
const slotY=bounds.top+(14.75-Number(track.dataset.first))*bounds.height/Number(track.dataset.hours);
track.dispatchEvent(new MouseEvent("dblclick",{bubbles:true,button:0,clientY:slotY}));
expect($("#sheet").open && $("#field-date").value===day && $("#field-time").value==="14:30", "calendar slot opens a timed draft");
$("#sheet [data-close]").click();
$('.pane .time-chip.event[aria-label^="音乐基础"]').click();
expect(document.activeElement.matches(".rail .schedule-card") && document.activeElement.textContent.includes("教室 A")
    && !document.activeElement.textContent.includes("课表"),"timeline focuses the course details without an empty disclosure or source name");
$('[data-action="calendarToday"]').click();
expect($(".pane").textContent.includes(task.title) && $(".pane").textContent.includes(list.title), "day deadline integration");
$('[data-action="jumpDate"]').click();fill("#jump-value","2030-01-16");
$('#date-jump button[type="submit"]').click();
await until(() => !$("#date-jump").open && $(".pane").textContent.includes("合成晨课") && $(".pane").textContent.includes("合成午课"), "recurring ZIP classes in day view");
$('[data-calendar-view="week"]').click();
await until(() => $(".week-days")?.textContent.includes("合成晨课") && $(".week-days").textContent.includes("合成午课"), "ZIP classes in week view");
$('[data-calendar-view="month"]').click();
await until(() => $('[data-date="2030-01-16"][aria-pressed="true"]') && $(".rail").textContent.includes("合成午课"), "ZIP classes in month view");
fill("#query", "review-mac");
await until(() => $("#page h1")?.textContent === "搜索结果" && $("#page").textContent.includes(task.title), "tag search");
const check = $('[data-toggle="'+task.id+'"]');
expect(check, "task completion control missing"); check.click();
await until(() => CKHost.state.tasks.some(t => t.previousOccurrence === task.id && !t.done), "next monthly occurrence missing");
CKMain.action("settings");
fill('[data-pref="fontScalePercent"]', "150");
await until(() => CKHost.state.options.fontScalePercent === 150, "text size failed to persist");
$('[data-language="zh-Hant"]').click();
await until(() => document.documentElement.lang === "zh-Hant" && $("#sheet-title").textContent === "設定", "Traditional settings");
for (const selector of ["#sheet-title", ".settings-tabs button", "#query", '[data-pref="fontScalePercent"]']) {
    const family = getComputedStyle($(selector)).fontFamily;
    expect(/^["']?PingFang TC["']?,/.test(family) && !/Lemi/i.test(family), "Traditional Chinese system font on " + selector);
}
$('[data-language="zh"]').click();
await until(() => document.documentElement.lang === "zh-Hans" && $("#sheet-title").textContent === "设置", "Simplified settings");
expect(/CKYLemi/.test(getComputedStyle($("#sheet-title")).fontFamily), "Simplified font restored");
for (const tab of [1,2,3]) {
    $('#sheet [data-tab="'+tab+'"]').click();
    expect($("#sheet .sheet-body").textContent.trim().length > 0, "missing settings page " + tab);
}
expect($('[data-native="exportBackup"]') && $('[data-native="importBackup"]'), "backup controls missing");
$("#font-import").click();
await until(() => !$("#font-apply").disabled && getComputedStyle($("#font-preview")).fontFamily.includes("CKYFile"), "native font preview");
expect(!getComputedStyle($("#sheet-title")).fontFamily.includes("CKYFile"), "preview does not commit");
$("#font-apply").click();
await until(() => getComputedStyle($("#sheet-title")).fontFamily.includes("CKYFile"), "native font adoption");
$("#font-reset").click();
await until(() => getComputedStyle($("#sheet-title")).fontFamily.includes("CKYLemi"), "native font reset");
const customFont = $("#font-picker").querySelector("optgroup option");
expect(!!customFont, "font library retained imported face");
fill("#font-picker", customFont.value);
await until(() => !$("#font-apply").disabled, "preview retained face");
$("#font-remove").click();
expect($("#font-remove").textContent === "确认移除", "inline font removal confirmation");
$("#font-remove").click();
await until(() => !$("#font-picker").value && $("#font-remove").hidden, "removed application copy");
$('#sheet [data-tab="4"]').click();
expect([...document.querySelectorAll(".swatches button")].map(b=>b.textContent).join()==="香芋紫,海洋蓝,爱马仕橙,暮云蓝,墨白,街机黄","theme choices");
for(const theme of ["blue","orange","dusk","mono","arcade","lilac"]){
    $('.swatches [data-appearance="'+theme+'"]').click();
    await until(()=>document.documentElement.dataset.appearance===theme &&
        $('.swatches [aria-pressed="true"]').dataset.appearance===theme, "theme preview "+theme);
    await CKHost.flush();
}
$("#sheet [data-close]").click();
CKMain.action("editTask",task.id);
fill("#task-notes","继续编辑的草稿");
$("#sheet [data-delete]").click();
expect($("#delete-confirm").open && $("#delete-object").textContent===task.title && document.activeElement.matches("[data-cancel-delete]"),"task delete confirmation");
$("#delete-confirm [data-cancel-delete]").click();
expect($("#sheet").open && $("#task-notes").value==="继续编辑的草稿" && document.activeElement.matches("[data-delete]"),"cancel restores the editor");
$("#sheet [data-close]").click();
expect($("#delete-confirm").open && $("#delete-heading").textContent==="放弃更改？","protect unsaved notes");
$("#delete-confirm [data-confirm-delete]").click();
$('[data-group="view"][data-id="completed"]').click();
$("[data-action=startBatch]").click();
$('[data-pick="'+task.id+'"]').click();
$("[data-action=trashPicked]").click();
expect($("#delete-impact").textContent.includes("30 天") && document.activeElement.matches("[data-cancel-delete]"),"batch confirmation");
$("#delete-confirm [data-confirm-delete]").click();
await until(()=>CKHost.state.trash.some(t=>t.id===task.id && t.done),"completed task moved to Trash");
expect(CKHost.state.tasks.some(t=>t.previousOccurrence===task.id && !t.done),"next occurrence stays active");
CKMain.action("settings");
$("#sheet [data-tab='6']").click();
expect($(".trash-row time").textContent.includes("30 天"),"Trash retention");
$('[data-trash-id="'+task.id+'"] [data-trash=restore]').click();
await until(()=>CKHost.state.tasks.some(t=>t.id===task.id && t.done && t.listId===list.id),"restore completed occurrence");
$("#sheet [data-close]").click();
CKMain.action("editList",list.id);
$("#sheet [data-delete]").click();
expect($("#delete-impact").textContent.includes("会移入"),"list deletion explains where tasks go");
$("#delete-confirm [data-confirm-delete]").click();
await until(()=>!$("#sheet").open && CKHost.state.tasks.some(t=>t.id===task.id && t.listId==="inbox"),"deleting a list preserves its tasks");
CKMain.action("newTask");
fill("#task-title","每两周的讨论课");
$("#schedule-date summary").click();
fill("#field-date","2030-04-06");
$('[data-shift-month="1"]').click();$('[data-pick-day="2030-05-06"]').click();
expect($("#schedule-date-value").textContent.includes("周一"),"calendar day picker");
$("#schedule-time summary").click();fill("#schedule-slot","09:30");
expect($("#schedule-time-value").textContent==="09:30","half-hour time picker");
fill("#task-repeat","weekly");fill("#repeat-interval","2");$('[data-weekday="3"]').click();
fill("#repeat-end","count");fill("#repeat-count","3");
expect([...document.querySelectorAll("#repeat-preview .date-chip")].map(e=>e.title.slice(0,10)).join()==="2030-05-06,2030-05-08,2030-05-20","custom week preview");
await save();
const series=CKHost.state.tasks.find(t=>t.title==="每两周的讨论课");
expect(series?.repeatWeekdays===10 && series.repeatCount===3 && series.due==="2030-05-06T09:30:00","weekly series persisted");
CKMain.action("editTask",series.id);
expect($("#repeat-interval").value==="2" && $("#repeat-end").value==="count","editing a saved custom recurrence");
$("#sheet [data-close]").click();
await CKHost.flush();
return true;
