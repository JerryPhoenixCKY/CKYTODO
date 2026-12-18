/* Simulate two independent web views and an asynchronous native disk writer.
   WKWebView XML decoding is covered separately by model-check.swift. */
"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const { webcrypto } = require("node:crypto");
const source = name => fs.readFileSync(path.join(__dirname, "../web", name), "utf8");
const modelScript = source("model.js"), bridgeScript = source("bridge.js");
const traditionalScript = source("zh-hant.js"), localeScript = source("locale.js");
const settle = () => new Promise(resolve => setImmediate(resolve));

class Store {
    constructor(xml = null, backup = null) {
        this.xml = xml;
        this.backup = backup;
        this.revision = 0;
        this.views = [];
        this.writes = [];
        this.commands = [];
        this.now = Date.now();
    }
    connect(page) {
        const store = this;
        const listeners = new Map();
        const sandbox = {
            location: { pathname: "/" + page + ".html" }, console, crypto: webcrypto, structuredClone, TextEncoder,
            Date: class extends Date {
                constructor(...args) { super(...(args.length ? args : [store.now])); }
                static now() { return store.now; }
            },
            Event: class {}, CustomEvent: class {}, dispatchEvent() {},
            document: { querySelectorAll() { return []; }, addEventListener(name, listener) { listeners.set(name, listener); } }
        };
        sandbox.window = sandbox;
        const view = vm.createContext(sandbox);
        vm.runInContext(traditionalScript, view);
        vm.runInContext(modelScript, view);
        vm.runInContext(localeScript, view);
        vm.runInContext('CKModel = { ...CKModel, toXML(s){return JSON.stringify(this.normalize(s))}, parseXML(s){return this.normalize(JSON.parse(s))} }', view);
        view.webkit = { messageHandlers: { cky: { postMessage: message => {
            if (message.type === "save") this.writes.push({ message, view });
            else if (message.type === "ready") this.boot(view);
            else this.commands.push({ view, ...message });
        } } } };
        vm.runInContext(bridgeScript, view);
        this.views.push(view);
        listeners.get("DOMContentLoaded")();
        return view;
    }
    boot(view) {
        view.CKReceive({ type: "state", revision: this.revision, xml: this.xml, backup: this.backup });
    }
    async takeWrite() {
        await settle();
        assert(this.writes.length, "expected a native save");
        return this.writes.shift();
    }
    commit({ message, view }) {
        if (message.base !== this.revision) {
            view.CKReceive({ type: "conflict", id: message.id, revision: this.revision, xml: this.xml });
            return false;
        }
        if (message.cleanBackup) this.backup = message.cleanBackup;
        else if (message.restore || message.recovery) this.backup ??= message.xml;
        else this.backup = this.xml ?? message.xml;
        this.xml = message.xml;
        this.revision++;
        for (const target of this.views)
            target.CKReceive({ type: "state", id: target === view ? message.id : undefined,
                revision: this.revision, xml: this.xml,
                ...(message.cleanBackup || message.restore || message.recovery ? {backup: this.backup} : {}) });
        return true;
    }
    error({ message, view }) { view.CKReceive({ type: "error", id: message.id, message: "模拟写入失败" }); }
    commandsFor(name) { return this.commands.filter(m => m.name === name); }
}

function setRows(view, rows) { return view.CKHost.change(s => { s.options.widgetRows = rows; }); }
function seeded(view) {
    const state = view.CKModel.fresh();
    state.options.widgetRows = 9;
    return JSON.stringify(state);
}

async function undoRevision() {
    const store = new Store();
    const main = store.connect("index"), card = store.connect("widget");
    const options = { snapshot: true };
    const commit = main.CKHost.change(s => { s.options.widgetRows = 5; }, options);
    store.commit(await store.takeWrite());
    const first = main.CKHost.state;
    // Another publication may arrive before the successful save promise resumes.
    main.CKReceive({type:"state", revision:++store.revision, xml:store.xml});
    assert.equal(await commit, first);
    assert.notEqual(main.CKHost.state, first, "a new revision invalidates undo even for an identical restore");
    store.boot(card);
    const saved = main.CKHost.state;
    const widgetChange = setRows(card, 8);
    const undo = main.CKHost.change(s => {
        if (main.CKHost.state !== saved) return false;
        s.options.widgetRows = 4;
    });
    const next = await store.takeWrite(), rollback = await store.takeWrite();
    assert(store.commit(next));
    assert(!store.commit(rollback));
    await Promise.all([widgetChange,undo]);
    assert.equal(store.writes.length, 0, "a conflicted undo never retries against newer data");
    assert.equal(main.CKHost.state.options.widgetRows, 8);
}

async function concurrency() {
    const store = new Store();
    const main = store.connect("index"), card = store.connect("widget");
    assert.equal(main.CKHost.state.options.widgetRows, 4);
    const revisions = [];
    main.CKHost.onState(s => revisions.push(s.options.widgetRows));

    const a = setRows(main, 7);
    const b = card.CKHost.change(s => { s.options.widgetWidthDip = 360; });
    const aWrite = await store.takeWrite(), bWrite = await store.takeWrite();
    assert.equal(aWrite.message.base, bWrite.message.base);
    assert.equal(main.CKHost.state.options.widgetRows, 4, "no optimistic publication");
    assert(store.commit(aWrite));
    assert(!store.commit(bWrite), "stale revision is rejected by the native writer");
    const retry = await store.takeWrite();
    assert.equal(retry.message.base, 1, "the editor retried against the published snapshot");
    assert(store.commit(retry));
    await Promise.all([a, b]);
    for (const view of [main, card]) {
        assert.equal(view.CKHost.state.options.widgetRows, 7);
        assert.equal(view.CKHost.state.options.widgetWidthDip, 360);
    }
    const writes = store.writes.length;
    await setRows(main, 7);
    assert.equal(store.writes.length, writes, "identical edits skip writes");
    main.CKReceive({ type: "state", revision: 0, xml: null });
    assert.equal(main.CKHost.state.options.widgetRows, 7, "stale delivery is ignored");

    const x = setRows(main, 6);
    main.CKHost.command("exportBackup");
    const write = await store.takeWrite();
    assert.equal(store.commandsFor("exportBackup").length, 0);
    store.commit(write);
    await x; await main.CKHost.flush();
    assert.equal(JSON.parse(store.commandsFor("exportBackup")[0].payload.xml).options.widgetRows, 6);
    const failed = setRows(main, 5);
    const rejected = assert.rejects(failed, /写入失败/);
    store.error(await store.takeWrite());
    await rejected;
    assert.equal(revisions.at(-1), 6, "failed edit was never published");
    assert.equal(card.CKHost.state.options.widgetRows, 6);
    const next = setRows(main, 8);
    store.commit(await store.takeWrite());
    await next;
    assert.equal(main.CKHost.state.options.widgetRows, 8, "next edit succeeds after a disk fault");
}

async function language() {
    const store = new Store(), main = store.connect("index"), card = store.connect("widget");
    vm.runInContext(source("calendar-engine.js"), main);
    const text = ["BEGIN:VCALENDAR", "VERSION:2.0", "BEGIN:VEVENT", "UID:1", "DTSTART:20270201T090000",
        "END:VEVENT", "BEGIN:VEVENT", "UID:2", "DTSTART:20270201T100000", "SUMMARY:工作", "END:VEVENT", "END:VCALENDAR"].join("\n");
    const events = () => main.CKCalendar.read(text, new Date(2027,1,1), new Date(2027,1,2));
    assert.equal(events()[0].title, "无标题日程");
    const choose = lang => main.CKHost.change(s => { s.options.language = lang; });
    const firstTry = choose("en");
    const rejected = assert.rejects(firstTry, /写入失败/);
    store.error(await store.takeWrite());
    await rejected;
    assert.equal(main.CKHost.state.options.language, "zh");
    assert.equal(store.commandsFor("widgetConfig").at(-1).payload.language, "zh");
    const save = choose("en");
    store.commit(await store.takeWrite());
    await save;
    for (const view of [main, card]) assert.equal(view.CKHost.state.options.language, "en");
    assert.equal(store.commandsFor("widgetConfig").at(-1).payload.language, "en");
    assert.equal(new Store(store.xml).connect("index").CKHost.state.options.language, "en");
    assert.equal(events()[0].title, "Untitled event", "cached occurrences use the new fallback title");
    assert.equal(events()[1].title, "工作", "real event names stay unchanged");
    assert.throws(() => main.CKCalendar.validate(""), /calendar is empty/);
    assert.throws(() => main.CKModel.normalize({}), /lists or tasks/);

    const add = main.CKHost.change(s => {
        const t = main.CKModel.newTask(s);
        s.tasks.push({ ...t, id: "sample", title: "学习", due: "2020-01-01T12:00:00", hasDueTime: true, reminderMinutes: 0 });
    });
    store.commit(await store.takeWrite());
    await add;
    main.CKReceive({ type: "tick" });
    const notification = store.commandsFor("notify").at(-1).payload;
    assert.equal(notification.title, "学习", "task titles remain verbatim");
    assert.equal(notification.body, "Due · 2020-01-01 12:00");
    const traditional = choose("zh-Hant");
    store.commit(await store.takeWrite());
    await traditional;
    for (const view of [main, card, new Store(store.xml).connect("index")]) {
        assert.equal(view.CKHost.state.options.language, "zh-Hant");
        assert.equal(view.CKHost.state.tasks[0].title, "学习");
        assert.equal(view.CKLocale.t("设置、日历、清单、周、语音输入", ""), "設定、日曆、清單、週、語音輸入");
        assert.equal(view.CKLocale.t("移除「{0}」及其日程？", "", "设置$&"), "移除「设置$&」及其日程？");
        const lists = view.CKHost.state.lists;
        const spoken = view.CKLocale.spokenList;
        for (const label of ["学习", "學習", " Study ", "Study LIST", "學習清單", "学习 清单"]) assert.equal(spoken(lists, label)?.id, "study");
        for (const label of ["工作清单","工作清單"]) assert.equal(spoken(lists, label)?.id, "work");
        const named = {id:"mine", title:"工作清單"};
        assert.equal(spoken([...lists, named],"工作清單")?.id,"mine","exact names precede suffix removal");
        assert.equal(spoken([...lists,named,{id:"copy",title:named.title}],"工作清單"),null,"ambiguous exact names never fall back");
        assert.equal(spoken([...lists,{id:"custom",title:"Study"}],"study list"),null,"ambiguous suffix matches stay unassigned");
        assert.equal(spoken(lists,"studylist"),null,"English suffix requires a word boundary");
        assert.equal(spoken([...lists, {id:"renamed",title:"Study"}],"study"),null,"ambiguous aliases stay unassigned");
        assert.equal(spoken([{id:"study",title:"研究"}],"study"),null,"renamed lists no longer use aliases");
    }
    assert.equal(store.commandsFor("widgetConfig").at(-1).payload.language, "zh-Hant");
    assert.equal(events()[0].title, "無標題日程");
    assert.throws(() => main.CKCalendar.validate(""), /日曆為空/);
    assert.throws(() => main.CKModel.normalize({}), /清單或任務/);
    const revert = choose("zh");
    store.commit(await store.takeWrite());
    await revert;
    assert.equal(card.CKHost.state.options.language, "zh");
    assert.equal(events()[0].title, "无标题日程");
    assert.equal(main.CKHost.state.tasks[0].title, "学习");

    const unsupported = new Store(JSON.stringify({ ...main.CKHost.state, version: 2 }));
    unsupported.boot = view => view.CKReceive({ type: "state", revision: 0, language: "en", xml: unsupported.xml });
    const locked = unsupported.connect("index");
    assert.equal(locked.CKHost.state.options.language, "en");
    assert.match(unsupported.commandsFor("alert").at(-1).payload.message, /This version of CKYTODO cannot read/);
    await assert.rejects(setRows(locked, 3), /Restore a backup first/);
    assert.equal(unsupported.writes.length, 0, "a language fallback never changes an unreadable file");
    unsupported.boot = view => view.CKReceive({ type: "state", revision: 0, language: "zh-Hant", xml: unsupported.xml });
    const lockedTraditional = unsupported.connect("index");
    assert.equal(lockedTraditional.CKHost.state.options.language, "zh-Hant");
    assert.match(unsupported.commandsFor("alert").at(-1).payload.message, /無法讀取此備份/);
    assert.equal(unsupported.writes.length, 0);
}

async function recovery() {
    const sample = new Store().connect("index");
    const backup = seeded(sample);
    for (const missingOrInvalid of [null, "broken"]) {
        const store = new Store(missingOrInvalid, backup);
        const main = store.connect("index"), card = store.connect("widget");
        const recover = await store.takeWrite();
        assert.equal(recover.view, main);
        assert.equal(recover.message.recovery, true);

        // The widget cannot issue a normal write while the good backup is the
        // sole surviving copy. A failed recovery must keep the editor locked.
        await assert.rejects(setRows(card, 1));
        store.error(recover);
        await main.CKHost.flush();
        await assert.rejects(setRows(main, 2));
        assert.equal(store.writes.length, 0);
        main.CKReceive({ type: "import", xml: "bad" });
        await main.CKHost.flush();
        assert.equal(store.writes.length, 0, "malformed import is never submitted");
        main.CKReceive({ type: "import", xml: backup });
        const restore = await store.takeWrite();
        assert(restore.message.restore, "explicit import can unlock a corrupt store");
        store.commit(restore);
        await main.CKHost.flush();
        assert.equal(main.CKHost.state.options.widgetRows, 9);
    }

    const success = new Store("truncated", backup);
    const screen = success.connect("index");
    const restore = await success.takeWrite();
    assert(restore.message.recovery);
    success.commit(restore);
    await screen.CKHost.flush();
    assert.equal(screen.CKHost.state.options.widgetRows, 9);
    const future = new Store(JSON.stringify({ ...JSON.parse(backup), version: 2 }), backup);
    const blocked = future.connect("index");
    await blocked.CKHost.flush();
    await assert.rejects(setRows(blocked, 7));
    assert.equal(future.writes.length, 0, "future-version primary is preserved even with an older backup");
    const dead = new Store("broken", "also broken");
    const locked = dead.connect("index");
    await assert.rejects(setRows(locked, 4));
    await locked.CKHost.command("exportBackup");
    assert.equal(dead.commandsFor("exportBackup").length, 0, "export cannot manufacture a blank backup");
}

async function importRace() {
    const store = new Store(), main = store.connect("index"), card = store.connect("widget");
    const other = setRows(card, 5);
    main.CKReceive({ type: "import", xml: seeded(main) });
    const edit = await store.takeWrite(), restore = await store.takeWrite();
    assert.equal(edit.view, card);
    assert(restore.message.restore);
    store.commit(edit);
    assert(!store.commit(restore));
    await other; await main.CKHost.flush();
    assert.equal(main.CKHost.state.options.widgetRows, 5, "a stale import cannot discard a newer task edit");
    assert.equal(store.writes.length, 0);
    assert(store.commandsFor("alert").length);
}

async function reminders() {
    const store = new Store(), main = store.connect("index"), card = store.connect("widget");
    const add = main.CKHost.change(s => {
        const t = main.CKModel.newTask(s);
        s.tasks.push({ ...t, id: "review", title: "Review", due: "2020-01-01T12:00:00", hasDueTime: true, reminderMinutes: 15 });
    });
    store.commit(await store.takeWrite()); await add;
    main.CKReceive({ type: "tick" }); card.CKReceive({ type: "tick" });
    let notices = store.commandsFor("notify");
    assert.equal(notices.length, 1, "only the main window delivers reminders");
    const first = notices[0].payload;
    assert.equal(first.taskId, "review", "native click route receives the task ID");
    assert(first.id);
    main.CKReceive({ type: "tick" });
    assert.equal(store.commandsFor("notify").length, 1, "no duplicate native request while one is pending");
    const reschedule = card.CKHost.change(s => { s.tasks[0].due = "2020-01-02T12:00:00"; });
    store.commit(await store.takeWrite()); await reschedule;
    store.now += 120000;
    main.CKReceive({ type: "tick" });
    notices = store.commandsFor("notify");
    assert.equal(notices.length, 2);
    const second = notices[1].payload;
    assert.notEqual(first.id, second.id, "callbacks identify a single notification attempt");
    main.CKReceive({ type: "notificationResult", id: first.id, ok: true });
    await main.CKHost.flush();
    assert.equal(store.writes.length, 0, "an obsolete callback cannot mark the current reminder as sent");
    main.CKReceive({ type: "notificationResult", id: second.id, ok: false });
    await main.CKHost.flush();
    assert(!main.CKHost.state.tasks[0].reminderSent);
    store.now += 600000;
    main.CKReceive({ type: "tick" });
    const third = store.commandsFor("notify").at(-1).payload;
    main.CKReceive({ type: "notificationResult", id: third.id, ok: true });
    const ack = await store.takeWrite();
    assert(!card.CKHost.state.tasks[0].reminderSent);
    store.commit(ack);
    await main.CKHost.flush();
    assert(main.CKHost.state.tasks[0].reminderSent && card.CKHost.state.tasks[0].reminderSent);
}

async function offlineExport() {
    const store = new Store(), main = store.connect("index");
    const address = "https://calendar.example.test/term.ics";
    const content = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR";
    const add = main.CKHost.change(s => {
        s.scheduleSources.push({id:"study", name:"Term", url:address, content});
        s.trash.push({ ...main.CKModel.newTask(s), title:"Private trash", deletedAtUtcMs:store.now });
    });
    store.commit(await store.takeWrite()); await add;
    await main.CKHost.command("exportOffline");
    await main.CKHost.command("exportBackup");
    const [offline, full] = store.commandsFor("exportBackup").map(command => command.payload);
    assert(offline.offline && !full.offline);
    assert.equal(JSON.parse(offline.xml).scheduleSources[0].content, content);
    assert(!offline.xml.includes(address));
    assert.equal(JSON.parse(full.xml).scheduleSources[0].url, address);
    for (const {xml} of [offline, full]) assert(!xml.includes("Private trash"));
    assert(store.xml.includes("Private trash"));
    assert.equal(main.CKHost.state.scheduleSources[0].url, address);
}

async function trashLifecycle() {
    const store = new Store(), main = store.connect("index"), card = store.connect("widget");
    const m = main.CKModel, keep = 30 * 86400000;
    const commit = async edit => {
        const result = main.CKHost.change(edit);
        store.commit(await store.takeWrite());
        await result;
    };
    await commit(s => {
        for (const id of ["done", "open", "old"]) s.tasks.push({ ...m.newTask(s), id, title: id,
            done: id !== "open", due:"2020-02-02T14:30:00", reminderMinutes: 5, steps:[{ title:"one", done:true }] });
    });
    const beforeDeletion = store.xml;
    await commit(s => assert.equal(m.moveToTrash(s, ["done","open","old","missing","done"], true), 2));
    assert.equal(card.CKHost.state.tasks.length, 1);
    assert.equal(card.CKHost.state.trash.length, 2);
    assert.equal(store.backup, store.xml, "both files retain the deletion timestamp");
    const restart = new Store(store.xml, beforeDeletion);
    restart.now = store.now + keep;
    const screen = restart.connect("index");
    restart.connect("widget");
    const cleanup = await restart.takeWrite();
    assert.equal(restart.writes.length, 0, "startup cleanup runs only once and only in the main window");
    assert.equal(JSON.parse(cleanup.message.cleanBackup).tasks.length, 1, "purge also removes active copies in .bak");
    restart.commit(cleanup);
    await screen.CKHost.flush();
    assert.equal(screen.CKHost.state.trash.length, 0);
    const recovery = new Store("broken", restart.backup);
    const recovered = recovery.connect("index");
    recovery.commit(await recovery.takeWrite());
    await recovered.CKHost.flush();
    assert.equal(recovered.CKHost.state.tasks.length, 1, "recovery cannot resurrect purged tasks");

    store.now += keep - 1;
    await commit(s => assert.equal(m.restoreFromTrash(s, ["done", "done"]), 1));
    const done = card.CKHost.state.tasks.find(t => t.id === "done");
    assert(done.done && done.steps[0].done && !("deletedAtUtcMs" in done));
    await commit(s => {
        s.options.remindersEnabled = false;
        assert.equal(m.moveToTrash(s, ["open"]), 1);
    });
    main.CKReceive({type:"tick"});
    await main.CKHost.flush();
    assert.equal(store.writes.length, 0, "not one millisecond early");
    store.now++;
    const warnings = [];
    main.console = { ...console, warn: message => warnings.push(message) };
    main.CKReceive({type:"tick"});
    main.CKReceive({type:"tick"});
    card.CKReceive({type:"tick"});
    store.error(await store.takeWrite());
    await settle();
    assert.equal(warnings.length, 1, "one retry notice for a failed cleanup");
    assert.equal(store.writes.length, 0, "simultaneous ticks are coalesced");
    assert.equal(main.CKHost.state.trash.length, 2, "a failed write never advances live state");
    assert.equal(m.restoreFromTrash(structuredClone(main.CKHost.state), ["old"]), 0, "expired tasks cannot be restored during a disk fault");
    const rows = setRows(card, 8);
    main.CKReceive({type:"tick"});
    const widget = await store.takeWrite(), retry = await store.takeWrite();
    assert(store.commit(widget));
    assert(!store.commit(retry), "a concurrent widget edit invalidates the purge");
    store.commit(await store.takeWrite());
    await rows; await main.CKHost.flush();
    for (const page of [main,card]) {
        assert.equal(page.CKHost.state.options.widgetRows, 8);
        assert.equal(page.CKHost.state.trash.length, 1);
        assert.equal(page.CKHost.state.trash[0].id, "open");
    }
    await commit(s => assert.equal(m.purgeTrash(s, ["open"]), 1));
    assert.equal(JSON.parse(store.backup).trash.length, 0);
    assert.equal(JSON.parse(store.backup).tasks[0].id, "done", "unrelated records survive cleanup");
}

async function trashImport() {
    const store = new Store(), main = store.connect("index"), m = main.CKModel;
    const local = m.fresh();
    for (const id of ["local","conflict","keep"]) local.tasks.push({ ...m.newTask(local,"study"), id, title:id });
    store.backup = JSON.stringify(local);
    m.moveToTrash(local, ["local","conflict"]);
    store.xml = JSON.stringify(local); store.revision++;
    store.boot(main);
    const imported = m.fresh();
    m.removeList(imported, "study");
    imported.tasks.push({ ...m.newTask(imported), id:"conflict", title:"incoming" });
    main.CKReceive({type:"import",xml:JSON.stringify(imported)});
    const write = await store.takeWrite();
    for (const xml of [write.message.archiveXML, write.message.cleanBackup]) {
        const copy = JSON.parse(xml);
        assert.equal(copy.trash.length, 0);
        assert.deepEqual(copy.tasks.map(t => t.id), ["keep"], "valid archives omit deleted records");
    }
    store.commit(write);
    await main.CKHost.flush();
    const saved = main.CKHost.state;
    assert.equal(saved.trash.length, 1);
    assert.equal(saved.trash[0].id, "local");
    assert.equal(saved.trash[0].listId, "inbox");
    assert.equal(saved.tasks[0].title, "incoming");
}

async function batchReminders() {
    const store = new Store(), main = store.connect("index"), card = store.connect("widget");
    const task = { ...main.CKModel.newTask(main.CKHost.state), due: "2020-01-01T10:00:00",
        hasDueTime: true, reminderMinutes: 30 };
    const add = main.CKHost.change(s => {
        for (let i = 0; i < 100; i++) s.tasks.push({ ...task, id: String(i), title: "Review " + i });
    });
    store.commit(await store.takeWrite()); await add;

    main.CKReceive({ type: "tick" });
    main.CKReceive({ type: "tick" });
    card.CKReceive({ type: "tick" });
    const notices = store.commandsFor("notify");
    assert.equal(notices.length, 1, "100 deadlines produce one native notification");
    const batch = notices[0].payload;
    assert(batch.id && batch.title && batch.body);
    assert.equal(batch.taskId, undefined, "a summary has no single task to open");

    const update = card.CKHost.change(s => {
        s.tasks[0].done = true;
        s.tasks[1].due = "2099-01-01T10:00:00";
        s.tasks.splice(2, 1);
        s.tasks.push({ ...task, id: "new", title: "Added after notification" });
    });
    store.commit(await store.takeWrite()); await update;
    const before = store.revision;
    main.CKReceive({ type: "notificationResult", id: batch.id, ok: true });
    const write = await store.takeWrite();
    assert.equal(main.CKHost.state.tasks.filter(t => t.reminderSent).length, 0, "no optimistic acknowledgments");
    store.commit(write);
    await main.CKHost.flush();
    assert.equal(store.revision, before + 1, "batch receipt is one transaction");
    assert.equal(store.writes.length, 0);
    for (const view of [main, card]) {
        const tasks = view.CKHost.state.tasks;
        assert.equal(tasks.filter(t => t.reminderSent).length, 97);
        assert(tasks.filter(t => ["0", "1", "new"].includes(t.id)).every(t => !t.reminderSent),
            "completed, rescheduled and newly created reminders retain their own status");
    }
    main.CKReceive({ type: "notificationResult", id: batch.id, ok: true });
    await main.CKHost.flush();
    assert.equal(store.writes.length, 0, "duplicate batch receipt is harmless");
}

(async () => {
    for (const run of [concurrency, undoRevision, language, recovery, importRace, reminders, batchReminders, offlineExport,
        trashLifecycle, trashImport]) {
        const watchdog = setTimeout(() => {
            console.error("TIMEOUT  " + run.name);
            process.exit(1);
        }, 6000);
        try { await run(); console.log("PASS  " + run.name); }
        finally { clearTimeout(watchdog); }
    }
})().catch(e => { console.error(e); process.exitCode = 1; });
