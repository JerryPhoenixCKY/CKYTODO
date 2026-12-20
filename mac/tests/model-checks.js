/* The Swift WebKit runner and desktop-browser check use this same fixture and
   assertions. The return value is consumed by Windows' actual Store.Read. */
function CKRunModelChecks(fixture) {
    "use strict";
    const m = CKModel;
    function expect(condition, name) { if (!condition) throw new Error(name); }
    function equal(a, b, name) { expect(JSON.stringify(a) === JSON.stringify(b), name); }
    function rejects(fn, name, code) {
        try { fn(); } catch (e) { if (!code || e.code === code) return; throw e; }
        throw new Error("Expected rejection: " + name);
    }

    const loaded = m.parseXML(fixture);
    expect(loaded.options.language === "en" && m.fresh().options.language === "zh", "saved and default languages");
    const traditional = m.parseXML(fixture.replace("<Language>en</Language>", "<Language>zh-Hant</Language>"));
    expect(m.parseXML(m.toXML(traditional)).options.language === "zh-Hant", "Traditional Chinese survives XML round trip");
    equal(traditional.lists, loaded.lists, "Traditional Chinese preserves the stored list names");
    equal(traditional.tasks, loaded.tasks, "Traditional Chinese preserves existing task contents");
    for (const replacement of ["", "<Language>invalid</Language>", "<Language>EN</Language>"]) {
        const fallback = m.parseXML(fixture.replace("<Language>en</Language>", replacement));
        expect(fallback.options.language === "zh", "unknown or missing language falls back to Chinese");
        equal(fallback.lists, loaded.lists, "changing language preserves list titles");
        equal(fallback.tasks, loaded.tasks, "changing language preserves all task data");
    }
    expect(loaded.options.calendarView === "week" && loaded.scheduleSources[0].name === "课程 <A> & B" &&
        loaded.scheduleSources[0].content.includes("SUMMARY:数学 & 应用") && loaded.scheduleSources[0].url === "https://example.invalid/calendar.ics",
        "schedule source and calendar view from Windows");
    const legacy = m.parseXML(fixture.replace(/<ScheduleSources>[\s\S]*?<\/ScheduleSources>/, "").replace(/<CalendarView>.*?<\/CalendarView>/, ""));
    expect(!legacy.scheduleSources.length && legacy.options.calendarView === "month", "legacy calendar data defaults");
    equal(loaded.lists.map(l => l.id), ["life", "study", "work", "inbox"], "list order");
    equal(loaded.options.workspaceOrder, ["calendar", "important", "today", "upcoming", "completed", "all"], "workspace order");
    equal(loaded.options.widgetOrder, ["task:undated", "list:study", "task:reading"], "Windows widget order");
    const orderField = /<WidgetOrder>[\s\S]*?<\/WidgetOrder>/;
    equal(m.parseXML(fixture.replace(orderField, "")).options.widgetOrder, [], "automatic order for legacy files");
    equal(m.parseXML(fixture.replace(orderField, "<WidgetOrder><string>bad</string><string>list:study</string>" +
        "<string>list:study</string><string>list:inbox</string><string>task:allday</string><string>task:reading</string></WidgetOrder>"))
        .options.widgetOrder, ["list:study", "task:reading"], "ignore duplicate, invalid and completed widget entries");
    const rows = m.fresh();
    rows.lists.find(l => l.id === "work").due = "2028-01-31T00:00:00";
    rows.tasks = ["work", "Work", "hidden", "x:<&>"].map(id => ({ ...m.newTask(rows), id, title: "Same title" }));
    const originalTasks = JSON.stringify(rows.tasks);
    const automatic = ["task:work", "list:work", "task:hidden", "task:Work"];
    expect(m.moveWidgetRow(rows, automatic, "task:Work", "task:work", false), "move last row to first");
    const first = ["task:Work", "task:work", "list:work", "task:hidden"];
    equal(m.applyWidgetOrder(automatic, rows.options.widgetOrder), first, "task and list namespaces, case-sensitive IDs");
    expect(!m.moveWidgetRow(rows, automatic, "task:work", "list:work", true) &&
        !m.moveWidgetRow(rows, first, "task:work", "task:Work", true) &&
        !m.moveWidgetRow(rows, ["task:work", "missing"], "missing", "task:work", false) &&
        !m.moveWidgetRow(rows, ["task:work", "task:work", "task:Work"], "task:Work", "task:work", false),
        "stale, duplicate, missing and no-op drops fail");
    equal(rows.options.widgetOrder, first, "invalid drops do not modify the order");
    expect(m.moveWidgetRow(rows, ["task:Work", "list:work"], "task:Work", "list:work", true), "filtered move down");
    equal(rows.options.widgetOrder, ["list:work", "task:work", "task:Work", "task:hidden"], "retain hidden slots");
    const freshPreview = ["task:Work", "task:x:<&>", "list:work"];
    const shown = m.applyWidgetOrder(freshPreview, rows.options.widgetOrder);
    equal(shown, ["list:work", "task:x:<&>", "task:Work"], "new rows keep their automatic slots");
    expect(m.moveWidgetRow(rows, shown, shown[1], shown[0], false), "rank a new item");
    equal(m.applyWidgetOrder(freshPreview, rows.options.widgetOrder), [shown[1], shown[0], shown[2]], "new order applied");
    expect(JSON.stringify(rows.tasks) === originalTasks, "widget order leaves task data untouched");
    equal(m.parseXML(m.toXML(rows)).options.widgetOrder, rows.options.widgetOrder, "widget ID escaping");
    const savedOrder = rows.options.widgetOrder.slice();
    m.toggleTask(rows, "work");
    expect(!m.moveWidgetRow(rows, savedOrder, "task:work", "list:work", true), "reject completed row");
    m.removeList(rows, "work");
    equal(m.normalize(rows).options.widgetOrder, savedOrder.filter(key => key !== "task:work" && key !== "list:work"),
        "drop completed and deleted entries only");
    const task = loaded.tasks.find(t => t.id === "reading");
    expect(task.notes === " 第一行 & 提示\n第二行 " && task.title === "年末 <阅读> 与笔记 📚", "XML text fidelity");
    expect(task.tags === "学习 #周记" && task.reminderMinutes === 15 && task.steps[0].done, "task metadata");
    expect(task.created === "2028-01-26T00:00:00.1234567", "100 ns timestamp precision");
    expect(m.timed(task) && !m.timed(loaded.tasks[1]) && !loaded.tasks[2].due, "midnight, all-day, undated");
    expect(m.timed(loaded.lists[1]) && loaded.lists[1].due !== task.due, "independent list deadline");
    expect(loaded.options.widgetWidthDip === 360 && loaded.options.widgetHeightDip === 420 &&
        loaded.options.widgetImportantOnly && loaded.widgetX === -432.5 && loaded.widgetY === 75.25 &&
        !loaded.widgetVisible && loaded.options.fontScalePercent === 150, "widget and display preferences");
    for (const [key, saved, low, high] of [["sidebarWidthDip", 236, 166, 360], ["asideWidthDip", 312, 228, 480]]) {
        expect(loaded.options[key] === saved && m.fresh().options[key] === 0, "automatic and saved " + key);
        expect(!(key in m.personalizationDefaults), "personalization reset preserves " + key);
        const tag = key[0].toUpperCase() + key.slice(1);
        const field = "<" + tag + ">" + saved + "</" + tag + ">";
        for (const bad of [null, low - 1, high + 1, "invalid", "123456789123", "2.5e2", "250.4", "0x100"]) {
            const replacement = bad === null ? "" : "<" + tag + ">" + bad + "</" + tag + ">";
            equal(m.parseXML(fixture.replace(field, replacement)), { ...loaded, options: { ...loaded.options, [key]: 0 } },
                "only reset missing or invalid " + key + " " + bad);
        }
        for (const width of [0, low, high]) {
            const resized = { ...loaded, options: { ...loaded.options, [key]: width } };
            equal(m.parseXML(m.toXML(resized)), resized, "boundary " + key + " " + width);
        }
    }

    const builtIn = {
        appearance: "lilac", upcomingRows: 5, widgetFontScalePercent: 0,
        showTodayProgress: true, showTaskAside: true, sidebarCounts: true, showTaskList: true, showTaskTags: true,
        highlightWeekends: false, reduceMotion: false,
        widgetCalendar: true, widgetCategories: true, widgetPriority: true, widgetCompact: false
    };
    // The Windows fixture deliberately retains a pre-1.20.2 theme ID.
    const overrides = { ...builtIn, appearance: "dusk", upcomingRows: 8, widgetFontScalePercent: 115 };
    let unconfigured = fixture;
    for (const [key, value] of Object.entries(builtIn)) {
        if (typeof value === "boolean") overrides[key] = !value;
        expect(m.fresh().options[key] === value && m.personalizationDefaults[key] === value, "default " + key);
        expect(loaded.options[key] === overrides[key], "Windows preference " + key);
        const tag = key[0].toUpperCase() + key.slice(1);
        const field = "<" + tag + ">" + (key === "appearance" ? "mint" : overrides[key]) + "</" + tag + ">";
        unconfigured = unconfigured.replace(field, "");
        const repaired = m.parseXML(fixture.replace(field, "<" + tag + ">invalid</" + tag + ">"));
        equal(repaired, { ...loaded, options: { ...loaded.options, [key]: value } }, "repair only " + key);
    }
    equal(m.parseXML(unconfigured), { ...loaded, options: { ...loaded.options, ...builtIn } },
        "old Windows backups keep other preferences, tasks and schedules");
    for (const [legacy, appearance] of [["ROSE", "blue"], ["APRICOT", "orange"], ["MINT", "dusk"]]) {
        const oldXML = fixture.replace("<Appearance>mint</Appearance>", "<Appearance> " + legacy + " </Appearance>");
        const migrated = m.parseXML(oldXML);
        equal(migrated, { ...loaded, options: { ...loaded.options, appearance } },
            "legacy " + legacy + " migrates to " + appearance + " without recoloring lists");
        expect(m.toXML(migrated).includes("<Appearance>" + appearance + "</Appearance>"), "canonical theme in new backups");
    }
    expect(m.defaultListColor("blue") === "#69B5FF", "new lists use ocean blue");
    expect(m.defaultListColor("orange") === "#FF6900" && m.defaultListColor("dusk") === "#35569B",
        "new lists follow the orange and dusk themes");
    expect(m.defaultListColor("mono") === "#171717" && m.defaultListColor("arcade") === "#FFD600",
        "new lists follow the mono and arcade themes");
    for (const [key, values] of Object.entries({
        appearance: ["lilac", "blue", "orange", "dusk", "mono", "arcade"], upcomingRows: [3, 5, 8, 10],
        widgetFontScalePercent: [0, 85, 100, 115, 130, 150]
    })) {
        for (const value of values) {
            const changed = { ...loaded, options: { ...loaded.options, [key]: value } };
            equal(m.parseXML(m.toXML(changed)), changed, "independent " + key + " " + value);
        }
    }
    const invalidChoices = m.normalize({ ...loaded, options: { ...loaded.options, appearance: "unknown",
        upcomingRows: 6, widgetFontScalePercent: 110 } });
    equal(invalidChoices.options, { ...loaded.options, appearance: "lilac", upcomingRows: 5, widgetFontScalePercent: 0 },
        "unsupported display choices fall back individually");

    const roundtrip = m.toXML(loaded);
    equal(m.parseXML(roundtrip), loaded, "all modeled fields round trip");
    const deleted = 1832970600123, expiry = deleted + 30 * 86400000;
    const trash = m.parseXML(roundtrip);
    const archived = trash.trash[0];
    expect(trash.trash.length === 1 && archived.id === "archived" && archived.done && archived.steps[0].done &&
        archived.deletedAtUtcMs === deleted && m.trashExpiry(archived) === expiry, "Windows trash record and UTC retention");
    expect(!m.purgeExpiredTrash(trash, NaN) && !m.restoreFromTrash(trash, ["archived"], NaN) &&
        !m.reminderAt({ ...archived, done:false, reminderMinutes:5 }, trash.options), "invalid clocks and trashed reminders are inert");
    const noTrash = m.parseXML(fixture.replace(/<Trash>[\s\S]*?<\/Trash>/, ""));
    expect(!noTrash.trash.length && !m.toXML(noTrash).includes("DeletedAtUtcMs") && !m.toXML(noTrash).includes("<Trash>"),
        "legacy backups require no trash section or active-task deletion times");
    const stamp = "<DeletedAtUtcMs>" + deleted + "</DeletedAtUtcMs>";
    for (const value of ["", "0", "-1", "1.5", "NaN", "253402300799999", "9007199254740993"]) {
        rejects(() => m.parseXML(fixture.replace(stamp, "<DeletedAtUtcMs>" + value + "</DeletedAtUtcMs>")), "bad deletion time " + value);
    }
    rejects(() => m.parseXML(fixture.replace(stamp, "")), "missing deletion time");
    rejects(() => m.parseXML(fixture.replace(stamp, stamp + stamp)), "duplicate deletion time");
    rejects(() => m.parseXML(fixture.replace("<Id>reading</Id>", "<Id>reading</Id>" + stamp)), "deletion stamp on active task");
    for (const replacement of ["", "<Id>reading</Id>", "<Id>archived</Id><Id>other</Id>"])
        rejects(() => m.parseXML(fixture.replace("<Id>archived</Id>", replacement)), "invalid or duplicate trash ID");
    expect(!m.purgeExpiredTrash(trash, expiry - 1) && !m.restoreFromTrash(trash, ["archived"], expiry) &&
        m.purgeExpiredTrash(trash, expiry) === 1, "precise exclusive restoration boundary");
    expect(m.moveToTrash(trash, ["reading", "allday", "allday"], true, deleted) === 1, "selected completed tasks only");
    m.removeList(trash, "work");
    expect(m.restoreFromTrash(trash, ["allday"], expiry - 1) === 1, "restore before expiry");
    equal(trash.tasks.at(-1), { ...loaded.tasks[1], listId:"inbox" }, "restore completed task and metadata to Inbox");
    const seriesTrash = m.fresh();
    seriesTrash.tasks.push({ ...task });
    m.toggleTask(seriesTrash, "reading", "2028-01-31T00:00:00");
    const nextId = seriesTrash.tasks[1].id;
    m.moveToTrash(seriesTrash, [nextId], false, deleted);
    m.toggleTask(seriesTrash, "reading", "2028-01-31T00:00:00");
    m.toggleTask(seriesTrash, "reading", "2028-01-31T00:00:00");
    expect(seriesTrash.tasks.length === 1 && m.restoreFromTrash(seriesTrash, [nextId], deleted) === 1 &&
        seriesTrash.tasks.length === 2, "an occurrence in trash prevents duplicate recurrence generation");
    const custom = loaded.tasks.find(t => t.id === "custom-series");
    expect(custom.repeat === "weekly" && custom.repeatInterval === 2 && custom.repeatWeekdays === 18 &&
        custom.repeatCount === 12 && custom.repeatIndex === 3, "Windows finite multi-day series");
    const ordinal = loaded.tasks.find(t => t.id === "month-end-review");
    expect(ordinal.repeat === "monthly" && ordinal.repeatInterval === 3 && ordinal.repeatOrdinal === -1 &&
        ordinal.repeatWeekday === 5 && ordinal.repeatUntil === "2029-01-31", "Windows month-end series");
    const old = m.parseXML(fixture.replace(/<Options>[\s\S]*?<\/Options>/, ""));
    equal(old.options, m.fresh().options, "legacy defaults");
    const prefs = m.parseXML(fixture.replace(/<WidgetWidthDip>.*?<\/WidgetWidthDip>/,
        "<WidgetWidthDip>bad</WidgetWidthDip>").replace(/<WorkspaceOrder>[\s\S]*?<\/WorkspaceOrder>/,
        "<WorkspaceOrder><string> CALENDAR </string><string>calendar</string><string>unknown</string></WorkspaceOrder>")
        .replace(/<DefaultListId>[^<]+/, "<DefaultListId>removed"));
    equal(prefs.options.workspaceOrder, ["calendar", "today", "upcoming", "important", "all", "completed"], "legacy sidebar order");
    expect(prefs.options.widgetWidthDip === 0 && prefs.options.defaultListId === "inbox", "optional damaged settings");
    rejects(() => m.parseXML(fixture.replace('Version="1"', 'Version="2"')), "future version", "unsupported");
    rejects(() => m.parseXML("<foreign/>"), "foreign format", "unsupported");
    rejects(() => m.parseXML("<Dayfold><Lists>"), "truncated XML");
    const withoutTasks = fixture.replace(/<Tasks>[\s\S]*?<\/Tasks>/, "");
    rejects(() => m.parseXML(withoutTasks), "missing task section");
    equal(m.parseXML(withoutTasks.replace("</Dayfold>", "<Tasks/></Dayfold>")).tasks, [], "explicit empty task list");
    for (const tag of ["Lists", "Tasks", "Trash", "ScheduleSources", "Options"])
        rejects(() => m.parseXML(fixture.replace("</Dayfold>", "<" + tag + "/></Dayfold>")), "duplicate " + tag + " section");
    rejects(() => m.parseXML("<!DOCTYPE Dayfold><Dayfold/>"), "DOCTYPE");
    rejects(() => m.parseXML(fixture.replace("<Lists>", "<Lists>" + "<x>".repeat(40) + "</x>".repeat(40))), "depth", "unsupported");
    rejects(() => m.parseXML(fixture.replace("<Id>reading</Id>", "<Id>allday</Id>")), "duplicate task");
    rejects(() => m.parseXML(fixture.replace("<ListId>study</ListId>", "<ListId>obsolete</ListId>")), "stale list ID");
    rejects(() => m.parseXML(fixture.replace("<Done>false</Done>", "<Done>probably</Done>")), "invalid boolean");
    rejects(() => m.parseXML(fixture.replace("2028-01-31T18:00:00", "2028-02-30T22:00:00")), "invalid day");
    const invalid = m.fresh();
    invalid.lists[0].title = "a\u0001b";
    rejects(() => m.toXML(invalid), "invalid XML character");
    expect(m.parseXML(fixture.replace("2028-01-31T00:00:00", "2028-01-31T00:00:00+08:00")).tasks[0].due === task.due,
        "local calendar deadline preserved across time zones");

    const state = m.fresh();
    state.options.defaultListId = "study";
    state.options.defaultDue = "week";
    state.options.defaultReminder = 15;
    state.options.defaultPriority = 2;
    const draft = m.newTask(state, null, null, "2028-01-31T19:45:00");
    expect(draft.listId === "study" && draft.priority === 2 && draft.reminderMinutes === 15 &&
        draft.due === "2028-02-07T00:00:00", "new task defaults");
    const inList = m.newTask(state, "work", "2028-02-29", "2028-01-31T19:45:00");
    expect(inList.listId === "work" && inList.due === "2028-02-29T00:00:00", "context overrides defaults");
    expect(!inList.hasDueTime && m.newTask(state, null, "2028-02-29T00:00:00").hasDueTime,
        "all-day calendar cells and explicit midnight slots");
    state.tasks.push({ ...draft, title: "monthly", repeat: "monthly", due: "2028-01-31T16:05:00",
        steps: [{ title: "step", done: true }], reminderSent: true });
    m.toggleTask(state, draft.id, "2028-01-31T18:00:00");
    const feb = state.tasks[1];
    expect(feb.due === "2028-02-29T16:05:00" && feb.repeatDay === 31 && !feb.steps[0].done && !feb.done &&
        !feb.reminderSent && !feb.completed && feb.previousOccurrence === draft.id, "month end and child state");
    m.toggleTask(state, feb.id, "2028-02-29T17:00:00");
    expect(state.tasks[2].due === "2028-03-31T16:05:00", "monthly day restored after leap month");
    m.toggleTask(state, draft.id, "2028-02-01");
    m.toggleTask(state, draft.id, "2028-02-02");
    expect(state.tasks.length === 3 && !m.toggleTask(state, "stale-id"), "repeat idempotence and stale id");
    expect(m.removeList(state, "study") && !m.removeList(state, "inbox") && !m.removeList(state, "study") &&
        state.options.defaultListId === "inbox" && state.tasks.every(t => t.listId === "inbox"), "list removal preserves tasks");

    function recurrence(repeat, due, now) {
        const state = m.fresh(), t = m.newTask(state);
        state.tasks.push({ ...t, repeat, due, title: "test" });
        m.toggleTask(state, t.id, now);
        return state.tasks[1]?.due ?? null;
    }
    expect(recurrence("daily", "2028-03-01T10:00:00", "2028-03-05T09:00:00") === "2028-03-05T10:00:00", "late daily");
    expect(recurrence("weekly", "2028-03-01T18:00:00", "2028-03-15T18:00:00") === "2028-03-22T18:00:00", "weekly at deadline");
    expect(recurrence("daily", "2028-03-01T00:00:00", "2028-03-04T23:59:00") === "2028-03-05T00:00:00", "all-day recurrence");
    expect(recurrence("daily", "1000-01-01T06:00:00", "9000-01-01T05:59:59.9999999") === "9000-01-01T06:00:00", "far future precision");
    expect(recurrence("monthly", "9999-12-31T23:59:59.9999999", "9999-12-31T23:59:59.9999999") === null, "end of calendar");

    const seriesState = m.fresh();
    const series = { ...m.newTask(seriesState), title: "custom", repeat: "weekly", repeatWeekdays: 10,
        repeatInterval: 2, repeatCount: 5, due: "2026-12-14T09:30:00" };
    seriesState.tasks.push(series);
    const days = (task, limit) => m.previewRecurrence(task, limit).map(d => d.slice(0, 10));
    equal(days(series, 9), ["2026-12-14", "2026-12-16", "2026-12-28", "2026-12-30", "2027-01-11"],
        "biweekly selected weekdays across the year");
    m.toggleTask(seriesState, series.id, "2026-12-28T09:30:00");
    const fourth = seriesState.tasks[1];
    expect(fourth.repeatIndex === 4 && fourth.due === "2026-12-30T09:30:00", "finite series counts skipped slots");
    const edited = { ...fourth, repeatCount: 8 };
    m.reconcileRecurrence(edited, fourth, fourth);
    expect(edited.repeatIndex === 4 && days(edited, 10).length === 5, "extending a series preserves position");
    edited.repeatCount = 2;
    m.reconcileRecurrence(edited, fourth, fourth);
    expect(days(edited, 10).length === 1, "shortening ends series");
    edited.repeatInterval = 3;
    m.reconcileRecurrence(edited, fourth, fourth);
    expect(edited.repeatIndex === 1, "changed cadence restarts from edited occurrence");
    m.toggleTask(seriesState, fourth.id, fourth.due);
    m.toggleTask(seriesState, seriesState.tasks[2].id, seriesState.tasks[2].due);
    expect(seriesState.tasks.length === 3 && seriesState.tasks[2].repeatIndex === 5, "no occurrence after final slot");
    equal(days({ ...series, repeat: "daily", repeatInterval: 3, repeatUntil: "2026-12-20" }, 9),
        ["2026-12-14", "2026-12-17", "2026-12-20"], "inclusive until on a timed deadline");
    const monthly = { due: "2027-01-10", repeat: "monthly", repeatMonthDay: 31 };
    equal(days(monthly, 4), ["2027-01-10", "2027-01-31", "2027-02-28", "2027-03-31"], "chosen calendar day");
    Object.assign(monthly, { repeatOrdinal: -1, repeatWeekday: 5, repeatInterval: 3 });
    equal(days(monthly, 3), ["2027-01-10", "2027-01-29", "2027-04-30"], "quarterly last Friday");
    Object.assign(monthly, { repeatOrdinal: 2, repeatInterval: 1 });
    equal(days(monthly, 2), ["2027-01-10", "2027-02-12"], "second Friday");
    monthly.repeat = "yearly";
    equal(days(monthly, 2), ["2027-01-10", "2028-01-14"], "annual ordinal");
    const leap = { due: "2028-02-29", repeat: "yearly" };
    equal(days(leap, 5), ["2028-02-29", "2029-02-28", "2030-02-28", "2031-02-28", "2032-02-29"], "leap year anchor");

    const reminders = m.fresh(), t = m.newTask(reminders);
    Object.assign(t, { title: "due", due: "2028-03-01T12:00:00.1234567", reminderMinutes: 15 });
    reminders.tasks.push(t);
    function fires(now) { return m.pendingReminders(reminders, now).includes(t); }
    expect(!fires("2028-03-01T11:45:00.1234566") && fires("2028-03-01T11:45:00.1234567"), "exact reminder boundary");
    t.due = "2028-03-01T00:00:00";
    reminders.options.allDayReminderHour = 11;
    expect(!fires("2028-03-01T10:44:59") && fires("2028-03-01T10:45:00"), "all-day reminder reference hour");
    t.hasDueTime = true;
    expect(fires("2028-02-29T23:45:00") && !fires("2028-02-29T23:44:59"), "midnight timed reminder");
    t.reminderSent = true;
    expect(!fires("2028-03-01"), "suppress delivered reminder");
    t.reminderSent = false;
    reminders.options.remindersEnabled = false;
    expect(!fires("2028-03-01"), "suppress disabled reminder");
    return roundtrip;
}
