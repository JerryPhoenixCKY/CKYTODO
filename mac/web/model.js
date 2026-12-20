/* CKYTODO's shared v1 data format. Dates on task and list records are civil
   times, so a date-only deadline and an explicit 00:00 deadline stay distinct. */
(function () {
    "use strict";

    const views = ["today", "upcoming", "important", "all", "completed", "calendar"];
    const scales = [85, 100, 115, 130, 150];
    const reminders = [-1, 0, 5, 10, 15, 30, 60, 1440];
    const maxBytes = 64 * 1024 * 1024;
    const maxElements = 750000;
    const nilNamespace = "http://www.w3.org/2001/XMLSchema-instance";
    const dayMs = 86400000;
    const trashRetention = 30 * dayMs;
    const pad = (value, width = 2) => String(value).padStart(width, "0");
    const validColor = value => /^#[0-9a-f]{6}$/i.test(value);
    const palette = {
        lilac: { hex: "#A882FF", zh: "香芋紫", en: "Lilac" },
        orchid: { hex: "#DE95F5", zh: "兰花紫", en: "Orchid" },
        rose: { hex: "#FF92BB", zh: "樱花粉", en: "Rose" },
        coral: { hex: "#FF8279", zh: "珊瑚红", en: "Coral" },
        apricot: { hex: "#FFAD68", zh: "杏子橙", en: "Apricot" },
        honey: { hex: "#FFD761", zh: "蜂蜜黄", en: "Honey" },
        lime: { hex: "#B7E875", zh: "青柠绿", en: "Lime" },
        mint: { hex: "#62D9B9", zh: "薄荷绿", en: "Mint" },
        sky: { hex: "#72CDFF", zh: "晴空蓝", en: "Sky" },
        periwinkle: { hex: "#889EFF", zh: "长春花蓝", en: "Periwinkle" }
    };
    const listColors = Object.freeze(Object.values(palette).map(Object.freeze));
    const themes = Object.freeze({
        lilac: palette.lilac,
        blue: Object.freeze({ hex: "#69B5FF", zh: "海洋蓝", en: "Blue" }),
        orange: Object.freeze({ hex: "#FF6900", zh: "爱马仕橙", en: "Hermès Orange" }),
        dusk: Object.freeze({ hex: "#35569B", zh: "暮云蓝", en: "Dusk" }),
        mono: Object.freeze({ hex: "#171717", zh: "墨白", en: "Mono" }),
        arcade: Object.freeze({ hex: "#FFD600", zh: "街机黄", en: "Arcade" })
    });
    const themeIds = Object.keys(themes);
    const defaultListColor = appearance => themes[appearance]?.hex ?? palette.lilac.hex;
    const daysInMonth = (year, month) => month === 2
        ? (year % 4 === 0 && (year % 100 !== 0 || year % 400 === 0) ? 29 : 28)
        : [4, 6, 9, 11].includes(month) ? 30 : 31;

    const message = (zh, en) => globalThis.CKLocale?.t(zh, en) ?? zh;
    function fail(zh, en) { throw new Error(message(zh, en)); }
    function unsupported(zh, en) {
        const error = new Error(message(zh, en));
        error.code = "unsupported";
        throw error;
    }

    function newId() {
        const bytes = crypto.getRandomValues(new Uint8Array(16));
        bytes[6] = (bytes[6] & 15) | 64;
        bytes[8] = (bytes[8] & 63) | 128;
        return Array.from(bytes, byte => byte.toString(16).padStart(2, "0")).join("");
    }

    const personalizationDefaults = Object.freeze({
        appearance: "lilac", upcomingRows: 5, widgetFontScalePercent: 0,
        showTodayProgress: true, showTaskAside: true, sidebarCounts: true, showTaskList: true, showTaskTags: true,
        highlightWeekends: false, reduceMotion: false,
        widgetCalendar: true, widgetCategories: true, widgetPriority: true, widgetCompact: false
    });

    function defaults() {
        return {
            startView: "today", workspaceOrder: views.slice(), taskSort: "due", sundayFirst: false,
            calendarCompleted: true, calendarListDeadlines: true, calendarView: "month", compactRows: false, fontScalePercent: 100,
            widgetRows: 4, widgetOrder: [], widgetWidthDip: 0, widgetHeightDip: 0, sidebarWidthDip: 0, asideWidthDip: 0, widgetScope: "all",
            widgetImportantOnly: false, widgetListDeadlines: true, defaultPriority: 0,
            defaultDue: "none", defaultReminder: -1, defaultListId: "inbox", remindersEnabled: true,
            allDayReminderHour: 9, language: "zh", ...personalizationDefaults
        };
    }

    function fresh() {
        const lists = [["inbox", "收集箱", palette.lilac.hex], ["work", "工作", palette.sky.hex],
            ["study", "学习", palette.mint.hex], ["life", "生活", palette.apricot.hex]];
        return { version: 1, lists: lists.map(([id, title, color]) => ({ id, title, color, due: null, hasDueTime: false })),
            tasks: [], trash: [], scheduleSources: [], widgetVisible: true, widgetX: null, widgetY: null, options: defaults() };
    }

    function localISO(date = new Date()) {
        if (!(date instanceof Date)) return dateField(date);
        if (!Number.isFinite(date.getTime()) || date.getFullYear() < 1 || date.getFullYear() > 9999)
            fail("日期超过支持的年份范围。", "That year is outside the supported range.");
        const day = pad(date.getFullYear(), 4) + "-" + pad(date.getMonth() + 1) + "-" + pad(date.getDate());
        const time = pad(date.getHours()) + ":" + pad(date.getMinutes()) + ":" + pad(date.getSeconds());
        return day + "T" + time + (date.getMilliseconds() ? "." + pad(date.getMilliseconds(), 3) : "");
    }

    // Preserve Windows calendar fields (and up to seven fractional digits).
    // An offset emitted by DateTimeKind.Local must not move an all-day deadline
    // into yesterday when a backup is restored on a laptop in another zone.
    function dateField(value) {
        if (value == null || value === "") return null;
        if (value instanceof Date) return localISO(value);
        const m = /^(\d{4})-(\d{2})-(\d{2})(?:T(\d{2}):(\d{2})(?::(\d{2})(\.\d{1,7})?)?(?:Z|([+-])(\d{2}):(\d{2}))?)?$/.exec(String(value).trim());
        if (!m || +m[1] < 1 || +m[2] < 1 || +m[2] > 12 || +m[3] < 1 ||
            +m[3] > daysInMonth(+m[1], +m[2]) || +m[4] > 23 || +m[5] > 59 || +m[6] > 59 ||
            +m[9] > 14 || +m[10] > 59 || (+m[9] === 14 && +m[10] !== 0))
            fail("备份中的日期或时间无效。", "The backup contains an invalid date or time.");
        return m[1] + "-" + m[2] + "-" + m[3] + "T" + (m[4] || "00") + ":" +
            (m[5] || "00") + ":" + (m[6] || "00") + (m[7] || "");
    }

    function timed(item) {
        return Boolean(item.due && (item.hasDueTime || /[1-9]/.test(item.due.slice(11))));
    }

    function text(value) { return value == null ? "" : String(value); }
    function required(value, name, field) {
        if (typeof value !== "string" || !value.trim()) fail("缺少有效的" + name + "。", `Missing or invalid ${field}.`);
        return value;
    }

    function integer(value) {
        if (!/^[+-]?\d+$/.test(String(value).trim())) fail("备份中的数值无效。", "The backup contains an invalid number.");
        const number = Number(value);
        if (!Number.isInteger(number) || number < -2147483648 || number > 2147483647)
            fail("备份中的数值超出范围。", "A number in the backup is outside the supported range.");
        return number;
    }

    function bool(value, fallback) {
        if (fallback !== undefined && typeof value === "string") value = value.trim();
        if (value === true || value === "true" || value === 1 || value === "1") return true;
        if (value === false || value === "false" || value === 0 || value === "0") return false;
        if (fallback !== undefined) return fallback;
        fail("备份中的开关值无效。", "The backup contains an invalid on/off setting.");
    }

    function optionalChoice(value, choices, fallback) {
        if (typeof value === "string" && /^[+-]?\d+$/.test(value.trim())) value = Number(value);
        return choices.includes(value) ? value : fallback;
    }

    const clamp = (v, low, high) => Math.max(low, Math.min(high, v));
    function dimension(value, low, high) {
        if (typeof value === "string" && /^[+-]?\d+$/.test(value.trim())) value = Number(value);
        return Number.isInteger(value) && value >= low && value <= high ? value : 0;
    }
    function choice(value, choices) {
        const id = text(value).trim().toLowerCase();
        return choices.includes(id) ? id : choices[0];
    }

    const ruleDefaults = { repeatInterval: 1, repeatWeekdays: 0, repeatMonthDay: 0, repeatOrdinal: 0,
        repeatWeekday: 0, repeatUntil: null, repeatCount: 0, repeatIndex: 1 };
    function normalizeRule(task) {
        const bounded = (key, low, high) => clamp(integer(task[key] ?? ruleDefaults[key]), low, high);
        const until = task.repeatUntil || null;
        if (until && (!/^\d{4}-\d{2}-\d{2}$/.test(until) || !dateField(until))) fail("任务的重复结束日期无效。", "The task has an invalid end date for its repeat schedule.");
        return { repeatInterval: bounded("repeatInterval", 1, 999), repeatWeekdays: bounded("repeatWeekdays", 0, 127),
            repeatMonthDay: bounded("repeatMonthDay", 0, 31), repeatOrdinal: bounded("repeatOrdinal", -1, 4),
            repeatWeekday: bounded("repeatWeekday", 0, 6), repeatUntil: until,
            repeatCount: bounded("repeatCount", 0, 9999), repeatIndex: bounded("repeatIndex", 1, 3652059) };
    }

    // Only rearrange previously ranked slots in the limited deadline preview.
    function applyWidgetOrder(visible, saved) {
        if (!Array.isArray(visible)) return [];
        if (!Array.isArray(saved) || !saved.length || visible.length < 2) return visible.slice();
        const automatic = new Set(visible);
        if (automatic.size !== visible.length) return visible.slice();
        const ordered = saved.filter(key => automatic.delete(key));
        let next = 0;
        return visible.map(key => automatic.has(key) ? key : ordered[next++]);
    }
    function activeWidgetKeys(tasks, lists) {
        const keys = new Set();
        for (const task of tasks) if (!task.done) keys.add("task:" + task.id);
        for (const list of lists) if (list.due) keys.add("list:" + list.id);
        return keys;
    }
    function moveWidgetRow(state, visible, source, target, after) {
        if (!state || !Array.isArray(visible) || source === target) return false;
        const from = visible.indexOf(source), anchor = visible.indexOf(target);
        if (from < 0 || anchor < 0) return false;
        const to = anchor + Number(after) - Number(from < anchor);
        if (from === to) return false;
        const shown = new Set(visible), active = activeWidgetKeys(state.tasks, state.lists);
        if (shown.size !== visible.length || visible.some(key => !active.has(key))) return false;
        const saved = Array.isArray(state.options.widgetOrder) ? state.options.widgetOrder : [];
        if (applyWidgetOrder(visible, saved).some((key, i) => key !== visible[i])) return false;

        const moved = visible.slice();
        moved.splice(from, 1);
        moved.splice(to, 0, source);
        // Preserve positions of saved keys hidden by the current filter.
        let next = 0;
        const merged = saved.filter(key => active.delete(key)).map(key => shown.has(key) ? moved[next++] : key);
        state.options.widgetOrder = merged.concat(moved.slice(next));
        return true;
    }

    function normalizeOptions(input, listIds, tasks, lists) {
        const options = defaults();
        for (const key of Object.keys(options)) {
            if (!input || input[key] == null) continue;
            const raw = input[key];
            switch (key) {
            case "workspaceOrder": {
                if (!Array.isArray(raw)) fail("工作空间顺序无效。", "The workspace order is invalid.");
                const valid = raw.map(v => text(v).trim().toLowerCase()).filter(v => views.includes(v));
                options[key] = [...new Set(valid.concat(views))];
                break;
            }
            case "widgetOrder": {
                if (Array.isArray(raw) && raw.length) {
                    const active = activeWidgetKeys(tasks, lists);
                    options[key] = raw.filter(item => active.delete(item));
                }
                break;
            }
            case "language": options[key] = raw === "en" || raw === "zh-Hant" ? raw : "zh"; break;
            case "appearance": {
                const saved = text(raw).trim().toLowerCase();
                const migrated = { rose: "blue", apricot: "orange", mint: "dusk" };
                options[key] = Object.hasOwn(migrated, saved) ? migrated[saved] : choice(raw, themeIds);
                break;
            }
            case "upcomingRows": options[key] = optionalChoice(raw, [3, 5, 8, 10], options[key]); break;
            case "widgetFontScalePercent": options[key] = optionalChoice(raw, scales, options[key]); break;
            case "startView": options[key] = choice(raw, views); break;
            case "calendarView": options[key] = choice(raw, ["month", "week", "day"]); break;
            case "taskSort": options[key] = choice(raw, ["due", "priority", "created"]); break;
            case "widgetScope": options[key] = choice(raw, ["all", "today", "week"]); break;
            case "defaultDue": options[key] = choice(raw, ["none", "today", "tomorrow", "week"]); break;
            case "widgetWidthDip": options[key] = dimension(raw, 220, 1600); break;
            case "widgetHeightDip": options[key] = dimension(raw, 160, 1400); break;
            case "sidebarWidthDip": options[key] = dimension(raw, 166, 360); break;
            case "asideWidthDip": options[key] = dimension(raw, 228, 480); break;
            case "widgetRows": options[key] = clamp(integer(raw), 1, 10); break;
            case "defaultPriority": options[key] = clamp(integer(raw), 0, 2); break;
            case "allDayReminderHour": options[key] = clamp(integer(raw), 0, 23); break;
            case "fontScalePercent": options[key] = scales.includes(integer(raw)) ? Number(raw) : 100; break;
            case "defaultReminder": options[key] = reminders.includes(integer(raw)) ? Number(raw) : -1; break;
            case "defaultListId": options[key] = listIds.has(raw) ? raw : "inbox"; break;
            default: options[key] = bool(raw, personalizationDefaults[key]);
            }
        }
        return options;
    }

    function normalize(input) {
        if (!input || !Array.isArray(input.lists) || !Array.isArray(input.tasks)) fail("数据缺少清单或任务。", "The lists or tasks are missing.");
        if (integer(input.version ?? 1) !== 1) unsupported("当前版本无法读取此备份。", "This version of CKYTODO cannot read the backup.");
        const listIds = new Set(), taskIds = new Set();
        const lists = input.lists.map(list => {
            const id = required(list && list.id, "清单编号", "list ID");
            if (listIds.has(id)) fail("清单编号重复。", "Two lists have the same ID.");
            listIds.add(id);
            return { id, title: required(list.title, "清单名称", "list name"), color: validColor(list.color) ? list.color : palette.lilac.hex,
                due: dateField(list.due), hasDueTime: bool(list.hasDueTime ?? false) };
        });
        if (!listIds.has("inbox")) fail("备份缺少收集箱。", "The backup is missing the Inbox.");
        function normalizeTask(task, deleted) {
            const id = required(task && task.id, "任务编号", "task ID");
            const listId = deleted && !listIds.has(task.listId) ? "inbox" : task.listId;
            if (!listIds.has(listId) || taskIds.has(id)) fail("备份中的任务编号或所属清单无效。", "The backup contains an invalid task ID or list reference.");
            taskIds.add(id);
            if (!Array.isArray(task.steps ?? [])) fail("子步骤格式无效。", "The task has an invalid step format.");
            if (!deleted && task.deletedAtUtcMs != null && !/^0+$/.test(String(task.deletedAtUtcMs).trim()))
                fail("有效任务不能包含删除时间。", "An active task cannot have a deletion time.");
            return { id, listId, title: required(task.title, "任务名称", "task title"),
                ...(deleted ? { deletedAtUtcMs: deletionTime(task.deletedAtUtcMs) } : {}),
                notes: text(task.notes), tags: text(task.tags), repeat: choice(task.repeat, ["none", "daily", "weekly", "monthly", "yearly"]),
                ...normalizeRule(task),
                priority: clamp(integer(task.priority ?? 0), 0, 2), done: bool(task.done ?? false),
                due: dateField(task.due), hasDueTime: bool(task.hasDueTime ?? false),
                created: dateField(task.created) || localISO(), completed: dateField(task.completed),
                reminderMinutes: integer(task.reminderMinutes ?? -1), reminderSent: bool(task.reminderSent ?? false),
                previousOccurrence: text(task.previousOccurrence) || null, repeatDay: clamp(integer(task.repeatDay ?? 0), 0, 31),
                steps: (task.steps || []).filter(s => s && text(s.title).trim()).map(s => ({ title: text(s.title), done: bool(s.done ?? false) })) };
        }
        if (!Array.isArray(input.trash ?? [])) fail("回收站格式无效。", "The trash has an invalid format.");
        const tasks = input.tasks.map(t => normalizeTask(t, false));
        const trash = (input.trash ?? []).map(t => normalizeTask(t, true));
        const sources = input.scheduleSources ?? [];
        if (!Array.isArray(sources) || sources.length > 32) fail("最多可保存 32 个日程来源。", "You can save up to 32 calendar sources.");
        const sourceIds = new Set();
        let sourceLength = 0;
        const scheduleSources = sources.map(s => {
            const id = required(s && s.id, "日程来源编号", "calendar source ID"), name = required(s.name, "日程来源名称", "calendar source name");
            if (sourceIds.has(id)) fail("日程来源编号重复。", "Two calendar sources have the same ID.");
            sourceIds.add(id);
            const content = text(s.content);
            if (!content) fail("日程来源缺少内容。", "A calendar source has no content.");
            sourceLength += content.length;
            if (content.length > 2 * 1024 * 1024 || sourceLength > 16 * 1024 * 1024) fail("日程来源内容超出大小限制。", "The calendar data exceeds the size limit.");
            return { id, name, url: text(s.url), content, updatedUtc: text(s.updatedUtc) };
        });
        const coords = [input.widgetX, input.widgetY];
        const haveCoords = coords.every(n => n != null && n !== "" && Number.isFinite(Number(n)) && Math.abs(Number(n)) <= 2147483647);
        return { version: 1, lists, tasks, trash, scheduleSources, widgetVisible: bool(input.widgetVisible ?? true),
            widgetX: haveCoords ? Number(coords[0]) : null, widgetY: haveCoords ? Number(coords[1]) : null,
            options: normalizeOptions(input.options, listIds, tasks, lists) };
    }

    function newTask(state, listId, day, now = new Date()) {
        const created = localISO(now);
        const options = state.options;
        const list = listId ?? options.defaultListId;
        let due = dateField(day);
        if (!due && options.defaultDue !== "none") {
            const days = { today: 0, tomorrow: 1, week: 7 }[options.defaultDue];
            const base = Date.parse(created.slice(0, 10) + "T00:00:00Z");
            const limit = Date.parse("9999-12-31T00:00:00Z");
            due = new Date(Math.min(limit, base + days * dayMs)).toISOString().slice(0, 19);
        }
        return { id: newId(), listId: state.lists.some(l => l.id === list) ? list : "inbox",
            title: "", notes: "", tags: "", repeat: "none", priority: options.defaultPriority, done: false, due,
            hasDueTime: Boolean(due && typeof day === "string" && day.includes("T")), ...ruleDefaults,
            created, completed: null, reminderMinutes: due ? options.defaultReminder : -1,
            reminderSent: false, previousOccurrence: null, repeatDay: 0, steps: [] };
    }

    function removeList(state, id) {
        if (id === "inbox") return false;
        const index = state.lists.findIndex(l => l.id === id);
        if (index < 0) return false;
        state.lists.splice(index, 1);
        for (const t of state.tasks) if (t.listId === id) t.listId = "inbox";
        for (const t of state.trash) if (t.listId === id) t.listId = "inbox";
        if (state.options.defaultListId === id) state.options.defaultListId = "inbox";
        return true;
    }

    function deletionTime(value) {
        if (typeof value === "string" && /^\d+$/.test(value.trim())) value = Number(value);
        if (!Number.isSafeInteger(value) || value < 1 || value > 253402300799999 - trashRetention)
            fail("回收站中的删除时间无效。", "The trash contains an invalid deletion time.");
        return value;
    }

    function trashExpiry(task) { return deletionTime(task.deletedAtUtcMs) + trashRetention; }

    function moveToTrash(state, ids, completedOnly = false, now = Date.now()) {
        const selected = new Set(ids), before = state.tasks.length, deletedAtUtcMs = deletionTime(now);
        state.tasks = state.tasks.filter(task => {
            if (!selected.has(task.id) || (completedOnly && !task.done)) return true;
            state.trash.push({ ...task, deletedAtUtcMs });
            return false;
        });
        return before - state.tasks.length;
    }

    function restoreFromTrash(state, ids, now = Date.now()) {
        if (!Number.isSafeInteger(now)) return 0;
        const selected = new Set(ids), before = state.trash.length;
        const lists = new Set(state.lists.map(l => l.id));
        state.trash = state.trash.filter(task => {
            if (!selected.has(task.id) || trashExpiry(task) <= now) return true;
            const { deletedAtUtcMs, ...restored } = task;
            if (!lists.has(restored.listId)) restored.listId = "inbox";
            state.tasks.push(restored);
            return false;
        });
        return before - state.trash.length;
    }

    function purgeTrash(state, ids) {
        const selected = new Set(ids), before = state.trash.length;
        state.trash = state.trash.filter(t => !selected.has(t.id));
        return before - state.trash.length;
    }

    function purgeExpiredTrash(state, now = Date.now()) {
        if (!Number.isSafeInteger(now)) return 0;
        const before = state.trash.length;
        state.trash = state.trash.filter(t => trashExpiry(t) > now);
        return before - state.trash.length;
    }

    // Number civil days from Monday 0001-01-01; never turn a task's clock into a
    // UTC instant. This keeps local deadlines stable across DST and zone changes.
    const unixDay = 719162, lastDay = 3652058;
    const dayNumber = date => Date.parse(date.slice(0, 10) + "T00:00:00Z") / dayMs + unixDay;
    const isoDay = day => new Date((day - unixDay) * dayMs).toISOString().slice(0, 10);
    const monthIndex = date => (+date.slice(0, 4) - 1) * 12 + +date.slice(5, 7) - 1;
    const weekMask = (task, due) => task.repeatWeekdays || (1 << ((dayNumber(due) + 1) % 7));

    function reconcileRecurrence(draft, original, current) {
        const date = draft.due?.slice(0, 10);
        let same = date === original.due?.slice(0, 10) && draft.repeat === original.repeat &&
            (draft.repeatInterval || 1) === (original.repeatInterval || 1);
        if (same && date && draft.repeat === "weekly") same = weekMask(draft, date) === weekMask(original, date);
        if (same && date && (draft.repeat === "monthly" || draft.repeat === "yearly")) {
            const anchor = original.repeatDay || +date.slice(8);
            same = (draft.repeatOrdinal || 0) === (original.repeatOrdinal || 0) &&
                (draft.repeatOrdinal ? draft.repeatWeekday === original.repeatWeekday :
                    (draft.repeatMonthDay || anchor) === (original.repeatMonthDay || anchor));
        }
        draft.repeatIndex = (same && current.repeatIndex) || 1;
        draft.repeatDay = (same && current.repeatDay) || 0;
    }

    function monthDay(task, due, month) {
        const year = Math.floor(month / 12) + 1, m = month % 12 + 1;
        if (year > 9999) return lastDay + 1;
        const first = dayNumber(pad(year, 4) + "-" + pad(m) + "-01");
        const length = daysInMonth(year, m);
        if (task.repeatOrdinal) {
            const weekday = (task.repeatWeekday + 6) % 7;
            if (task.repeatOrdinal < 0) return first + length - 1 - ((first + length - 1) % 7 - weekday + 7) % 7;
            return first + (weekday - first % 7 + 7) % 7 + (task.repeatOrdinal - 1) * 7;
        }
        const target = task.repeatMonthDay || task.repeatDay || Number(due.slice(8, 10));
        return first + Math.min(length, target) - 1;
    }

    function nextOccurrence(task, after) {
        if (!task.due || task.repeat === "none") return null;
        const due = dateField(task.due), cutoff = civilCompare(due, after) >= 0 ? due : after;
        const start = dayNumber(due), time = due.slice(10);
        const first = dayNumber(cutoff) + (civilCompare(time, cutoff.slice(10)) <= 0 ? 1 : 0);
        if (first > lastDay) return null;
        const interval = clamp(task.repeatInterval || 1, 1, 999);
        let day, steps;
        if (task.repeat === "daily") {
            steps = Math.ceil((first - start) / interval);
            day = start + steps * interval;
        } else if (task.repeat === "weekly") {
            const monday = start - start % 7, span = interval * 7, mask = weekMask(task, due);
            const active = [0,1,2,3,4,5,6].filter(w => mask & (1 << ((w + 1) % 7)));
            if (!active.length) return null;
            let block = Math.floor((first - monday) / span);
            const slot = (first - monday) % span;
            let pos = active.findIndex(w => w >= slot);
            if (pos < 0) { block++; pos = 0; }
            day = monday + block * span + active[pos];
            steps = block * active.length + pos + 1 - active.filter(w => w <= start % 7).length;
        } else if (task.repeat === "monthly" || task.repeat === "yearly") {
            const months = interval * (task.repeat === "yearly" ? 12 : 1), baseMonth = monthIndex(due);
            const initial = monthDay(task, due, baseMonth) > start ? 0 : 1;
            let block = Math.max(initial, Math.floor((monthIndex(isoDay(first)) - baseMonth) / months));
            day = monthDay(task, due, baseMonth + block * months);
            if (day < first) day = monthDay(task, due, baseMonth + (++block) * months);
            steps = block - initial + 1;
        } else return null;
        const repeatIndex = (task.repeatIndex || 1) + steps;
        if (day > lastDay || (task.repeatCount > 0 && repeatIndex > task.repeatCount)) return null;
        const date = isoDay(day);
        if (task.repeatUntil && date > task.repeatUntil) return null;
        return { due: date + time, repeatIndex };
    }

    function previewRecurrence(task, count) {
        if (!task.due || count <= 0) return [];
        const cursor = { ...task, due: dateField(task.due), repeatDay: task.repeatDay || +task.due.slice(8, 10) };
        const dates = [cursor.due];
        while (dates.length < count) {
            const next = nextOccurrence(cursor, cursor.due);
            if (!next) break;
            Object.assign(cursor, next);
            dates.push(next.due);
        }
        return dates;
    }

    function civilCompare(left, right) {
        const a = left.split("."), b = right.split(".");
        if (a[0] !== b[0]) return a[0] < b[0] ? -1 : 1;
        return Number((a[1] || "").padEnd(7, "0")) - Number((b[1] || "").padEnd(7, "0"));
    }

    function toggleTask(state, id, now = new Date()) {
        const task = state.tasks.find(t => t.id === id);
        if (!task) return false;
        const instant = localISO(now);
        task.done = !task.done;
        task.completed = task.done ? instant : null;
        if (!task.done || !task.due || task.repeat === "none" || state.tasks.some(t => t.previousOccurrence === id) ||
            state.trash.some(t => t.previousOccurrence === id)) return true;
        const next = nextOccurrence(task, timed(task) ? instant : instant.slice(0, 10) + "T00:00:00");
        if (next) {
            if ((task.repeat === "monthly" || task.repeat === "yearly") && !task.repeatDay) task.repeatDay = +task.due.slice(8, 10);
            state.tasks.push({ ...task, ...next, id: newId(), created: instant, completed: null,
                previousOccurrence: id, done: false, reminderSent: false,
                steps: task.steps.map(step => ({ title: step.title, done: false })) });
        }
        return true;
    }

    function reminderTarget(task, options) {
        if (task.deletedAtUtcMs || !task.due || task.done || task.reminderSent || task.reminderMinutes < 0) return null;
        const due = dateField(task.due);
        return timed(task) ? due : due.slice(0, 10) + "T" + pad(options.allDayReminderHour) + ":00:00";
    }
    function reminderAt(task, options) {
        const target = reminderTarget(task, options);
        if (!target) return null;
        // Subtract in local calendar minutes like the Windows model. Let the
        // system choose the actual instant for a missing or repeated DST hour.
        const when = new Date(target.slice(0, 23));
        when.setMinutes(when.getMinutes() - task.reminderMinutes);
        return when;
    }
    function pendingReminders(state, now = new Date()) {
        if (!state.options.remindersEnabled) return [];
        const limit = localISO(now);
        const seconds = Date.parse(limit.slice(0, 19) + "Z");
        return state.tasks.filter(task => {
            const target = reminderTarget(task, state.options);
            if (!target) return false;
            const when = Date.parse(target.slice(0, 19) + "Z") - task.reminderMinutes * 60000;
            return when < seconds || (when === seconds && civilCompare(target.slice(19), limit.slice(19)) <= 0);
        });
    }

    const xmlName = key => key[0].toUpperCase() + key.slice(1);
    const jsName = name => name[0].toLowerCase() + name.slice(1);
    const listKeys = ["id", "title", "color", "due", "hasDueTime"];
    const sourceKeys = ["id", "name", "url", "content", "updatedUtc"];
    const taskKeys = ["id", "listId", "title", "notes", "tags", "repeat", "priority", "done", "due",
        "hasDueTime", "created", "completed", "reminderMinutes", "reminderSent", "previousOccurrence", "repeatDay", ...Object.keys(ruleDefaults), "deletedAtUtcMs"];
    const optionKeys = Object.keys(defaults());
    const rootKeys = ["widgetVisible", "widgetX", "widgetY"];

    function direct(node, tag) {
        return Array.from(node.children).filter(el => !el.namespaceURI && el.tagName === tag);
    }
    function child(node, tag) { return direct(node, tag)[0]; }
    function readFields(node, keys) {
        const result = {};
        for (const el of node.children) {
            if (el.namespaceURI) continue;
            const key = jsName(el.tagName);
            if (!keys.includes(key) || Object.hasOwn(result, key)) continue;
            if (key === "workspaceOrder" || key === "widgetOrder") {
                result[key] = direct(el, "string").map(v => v.textContent);
            } else {
                if (el.childElementCount) fail("备份字段包含意外的子元素。", "The backup contains an unexpected nested field.");
                const nil = el.getAttributeNS(nilNamespace, "nil");
                result[key] = nil === "true" || nil === "1" ? null : el.textContent;
            }
        }
        return result;
    }

    function checkSize(source) {
        if (source.length > maxBytes || new TextEncoder().encode(source).length > maxBytes)
            unsupported("数据文件超出 64 MiB 限制。", "The data file exceeds the 64 MiB limit.");
    }

    function parseXML(source) {
        if (typeof source !== "string") fail("备份必须是 XML 文本。", "The backup must be an XML document.");
        checkSize(source);
        if (/<!DOCTYPE\b/i.test(source)) fail("备份包含不支持的文档类型声明。", "The backup contains an unsupported document type declaration.");
        const doc = new DOMParser().parseFromString(source.replace(/^\uFEFF/, ""), "application/xml");
        const root = doc.documentElement;
        if (!root || doc.getElementsByTagName("parsererror").length) fail("备份中的 XML 不完整或无效。", "The backup contains incomplete or invalid XML.");
        if (root.localName !== "Dayfold" || root.namespaceURI) unsupported("不是受支持的 CKYTODO 或拾日备份。", "This file is not a supported CKYTODO or Dayfold backup.");
        if (integer(root.getAttribute("Version") ?? 1) !== 1) unsupported("当前版本无法读取此备份。", "This version of CKYTODO cannot read the backup.");
        // Walk all elements, including unknown ones, before extracting records.
        let count = 0;
        function check(node, depth) {
            if (++count > maxElements || depth > 32) unsupported("备份项目数量或嵌套层数超过限制。", "The backup contains too many items or nesting levels.");
            for (const sub of node.children) check(sub, depth + 1);
        }
        check(root, 0);
        const sections = new Map();
        for (const el of root.children) {
            if (el.namespaceURI || !["Lists", "Tasks", "Trash", "Options", "ScheduleSources"].includes(el.tagName)) continue;
            if (sections.has(el.tagName)) fail("备份含有重复的数据分区：" + el.tagName + "。", `The backup has a duplicate ${el.tagName} section.`);
            sections.set(el.tagName, el);
        }
        if (!sections.has("Lists") || !sections.has("Tasks")) fail("备份缺少清单或任务分区。", "The backup is missing the lists or tasks section.");
        const options = sections.get("Options");
        const lists = direct(sections.get("Lists"), "TodoList").map(el => readFields(el, listKeys));
        function readTask(el, deleted) {
            const task = readFields(el, taskKeys), steps = child(el, "Steps");
            if (deleted && direct(el, "Id").length !== 1) fail("回收站中的任务编号无效。", "A task in the trash has an invalid ID.");
            if (direct(el, "DeletedAtUtcMs").length > 1) fail("任务删除时间重复。", "The deletion time is duplicated.");
            if (!deleted && task.id === undefined) task.id = newId();
            if (task.listId === undefined) task.listId = "inbox";
            task.steps = steps ? direct(steps, "TodoStep").map(s => readFields(s, ["title", "done"])) : [];
            return task;
        }
        const tasks = direct(sections.get("Tasks"), "TodoItem").map(el => readTask(el, false));
        const trash = sections.has("Trash") ? direct(sections.get("Trash"), "TodoItem").map(el => readTask(el, true)) : [];
        const sourceNode = sections.get("ScheduleSources");
        const scheduleSources = sourceNode ? direct(sourceNode, "ScheduleSource").map(el => readFields(el, sourceKeys)) : [];
        return normalize({ ...readFields(root, rootKeys), version: root.getAttribute("Version") ?? 1, lists, tasks, trash, scheduleSources,
            options: options ? readFields(options, optionKeys) : {} });
    }

    function xmlText(value) {
        const s = String(value);
        if (/[\u0000-\u0008\u000B\u000C\u000E-\u001F\uFFFE\uFFFF]/u.test(s) || /[\uD800-\uDFFF]/u.test(s))
            fail("文字包含 XML 无法保存的字符。", "Some characters cannot be saved in XML.");
        return s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/\r/g, "&#13;");
    }
    function toXML(input) {
        const state = normalize(input);
        let count = 0;
        function element(name, content, attribute = "") {
            if (++count > maxElements) fail("备份项目数量超过限制。", "The backup contains too many items.");
            return "<" + name + attribute + ">" + content + "</" + name + ">";
        }
        function fields(object, keys) {
            return keys.map(key => {
                const value = object[key];
                if (value == null) return "";
                if (Object.hasOwn(ruleDefaults, key) && value === ruleDefaults[key]) return "";
                if (key === "workspaceOrder" || key === "widgetOrder")
                    return element(xmlName(key), value.map(v => element("string", xmlText(v))).join(""));
                return element(xmlName(key), xmlText(value));
            }).join("");
        }
        const lists = element("Lists", state.lists.map(l => element("TodoList", fields(l, listKeys))).join(""));
        function taskXML(t) {
            const steps = element("Steps", t.steps.map(s => element("TodoStep", fields(s, ["title", "done"]))).join(""));
            return element("TodoItem", fields(t, taskKeys) + steps);
        }
        const tasks = element("Tasks", state.tasks.map(taskXML).join(""));
        const trash = state.trash.length ? element("Trash", state.trash.map(taskXML).join("")) : "";
        const sources = element("ScheduleSources", state.scheduleSources.map(s => element("ScheduleSource", fields(s, sourceKeys))).join(""));
        const body = lists + tasks + trash + sources + fields(state, rootKeys) + element("Options", fields(state.options, optionKeys));
        const source = '<?xml version="1.0" encoding="utf-8"?>\n' + element("Dayfold", body, ' Version="1"');
        checkSize(source);
        return source;
    }

    const api = { newId, fresh, newTask, normalize, parseXML, toXML, toggleTask, removeList, applyWidgetOrder, moveWidgetRow,
        moveToTrash, restoreFromTrash, purgeTrash, purgeExpiredTrash, trashExpiry,
        personalizationDefaults, listColors, themes, defaultListColor,
        pendingReminders, reminderAt, timed, localISO, previewRecurrence, reconcileRecurrence };
    globalThis.CKModel = Object.freeze(api);
})();
