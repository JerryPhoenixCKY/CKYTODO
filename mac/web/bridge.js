/* The main window and the desktop card share a revisioned native store.
   Apply each edit to the latest committed snapshot and publish only after disk I/O. */
(() => {
    "use strict";
    const model = window.CKModel;
    const isWidget = location.pathname.endsWith("/widget.html");
    const origin = model.newId();
    const observers = new Set(), actions = new Set();
    const notifications = new Map();
    const environment = { login: false, pendingApproval: false };
    let state = null, revision = -1, previousXML, backupXML, sequence = 0, waiting = null;
    let currentFont = null, lastConfig = "", locked = true, queue = Promise.resolve();
    let recoveryRevision = -1, startupLanguage = "zh", cleaningTrash = false;
    const language = () => state?.options?.language ?? startupLanguage;
    const {t} = window.CKLocale;

    function send(message) { window.webkit.messageHandlers.cky.postMessage(message); }
    function native(name, payload = {}) { send({ type: "command", name, payload }); }
    function report(error) {
        const message = String(error?.message || error);
        if (!isWidget) native("alert", { message });
    }
    function listen(list, handler) { list.add(handler); return () => list.delete(handler); }
    function publish() {
        for (const handler of observers) {
            try { handler(state); } catch (error) { console.error(error); }
        }
        if (isWidget || !state) return;
        const opts = state.options;
        const config = { visible: state.widgetVisible, x: state.widgetX, y: state.widgetY, width: opts.widgetWidthDip,
            height: opts.widgetHeightDip, fontScale: opts.widgetFontScalePercent || opts.fontScalePercent, language: opts.language };
        const key = JSON.stringify(config);
        if (key !== lastConfig) { lastConfig = key; native("widgetConfig", config); }
    }
    function enqueue(operation) {
        const result = queue.then(operation);
        queue = result.catch(() => {});
        return result;
    }
    function submit(xml, flags) {
        const id = origin + "-" + (++sequence);
        return new Promise((resolve, reject) => {
            waiting = { id, resolve, reject };
            try { send({ type: "save", base: revision, id, xml, ...flags }); }
            catch (e) { waiting = null; reject(e); }
        });
    }
    // A deleted task may still be active in the previous generation. Keep unrelated
    // records in that generation during purge, and omit trash from restore archives.
    function backupFlags(draft, restore, xml) {
        const flags = { restore };
        if (isWidget || (!restore && state.trash.length === draft.trash.length)) return flags;
        // A move to Trash is a standalone edit. Both generations must remember the
        // deletion time even if the primary becomes unreadable before the next save.
        if (!restore && state.trash.length < draft.trash.length) {
            flags.cleanBackup = xml;
            return flags;
        }
        const removed = new Set(state?.trash.map(t => t.id));
        if (restore) {
            if (!locked && removed.size) flags.archiveXML = model.toXML({ ...state, trash: [] });
        } else {
            for (const t of draft.tasks) removed.delete(t.id);
            for (const t of draft.trash) removed.delete(t.id);
            if (!removed.size) return flags; // Items were restored.
        }
        let backup;
        try { if (backupXML) backup = model.parseXML(backupXML); }
        catch (_) { /* Preserve unreadable originals during explicit restore. */ }
        if (backup) {
            const before = backup.tasks.length + backup.trash.length;
            backup.tasks = backup.tasks.filter(t => !removed.has(t.id));
            backup.trash = restore ? [] : backup.trash.filter(t => !removed.has(t.id));
            if (before !== backup.tasks.length + backup.trash.length) flags.cleanBackup = model.toXML(backup);
            else if (!restore) flags.cleanBackup = backupXML;
        } else if (!restore) flags.cleanBackup = xml;
        return flags;
    }

    function restoreDraft(imported) {
        const incoming = new Set([...imported.tasks, ...imported.trash].map(t => t.id));
        const draft = { ...imported, trash: imported.trash.slice() };
        if (!locked) for (const task of state.trash) {
            if (!incoming.has(task.id)) draft.trash.push(task);
        }
        model.purgeExpiredTrash(draft);
        // toXML normalizes references to lists absent from the backup.
        return draft;
    }

    function change(edit, options = {}) {
        return enqueue(async () => {
            for (let attempt = 0; attempt < 6; attempt++) {
                if ((!state || locked) && !options.restore) throw new Error(t("请先从备份恢复数据。", "Restore a backup first."));
                const draft = options.restore ? restoreDraft(options.restore) : structuredClone(state);
                if (edit && edit(draft) === false) return;
                const xml = model.toXML(draft);
                if (xml === previousXML && !options.restore) return;
                const flags = backupFlags(draft, Boolean(options.restore), xml);
                const saved = await submit(xml, flags);
                if (saved) return options.snapshot ? saved.snapshot : undefined;
                // A recovery or restore targets a particular file. A concurrent edit invalidates that decision.
                if (options.restore) throw new Error(t("数据刚刚发生变化，请重新选择备份以恢复。", "The data changed. Select your backup again to restore it."));
            }
            throw new Error(t("其他窗口正在更新待办，请再次保存。", "Another window is updating your tasks. Save again."));
        });
    }
    function cleanTrash() {
        if (isWidget || locked || !state || cleaningTrash) return;
        const now = Date.now();
        if (!state.trash.some(t => model.trashExpiry(t) <= now)) return;
        cleaningTrash = true;
        // Recheck against the latest revision on every retry. Native ticks include wake from sleep.
        change(draft => model.purgeExpiredTrash(draft) > 0)
            .catch(() => console.warn("Trash cleanup failed. Will retry on the next tick."))
            .finally(() => { cleaningTrash = false; });
    }
    function receiveState(event) {
        if (event.revision < revision) return;
        // The first validation error can precede a usable planner snapshot.
        if (!state && (event.language === "en" || event.language === "zh-Hant")) startupLanguage = event.language;
        const xml = event.xml ?? null;
        if (state && !locked && previousXML === xml && revision === event.revision) return;
        if (!isWidget) backupXML = Object.hasOwn(event, "backup") ? event.backup : previousXML ?? xml;
        revision = event.revision;
        const backup = event.backup ?? null;
        try {
            if (xml !== null) state = model.parseXML(xml);
            else if (backup !== null) throw new Error(t("主数据文件缺失。", "The main data file is missing."));
            else {
                state = model.fresh();
                if (event.account) state.options.language = startupLanguage;
            }
            previousXML = xml; locked = false;
        } catch (error) {
            if (error.code !== "unsupported" && backup !== null) {
                try {
                    const recovered = model.parseXML(backup);
                    const base = revision;
                    // Only a successful native write makes the backup the current file.
                    previousXML = undefined; locked = true; state = model.fresh();
                    state.options.language = recovered.options.language;
                    if (!isWidget && recoveryRevision !== base) {
                        recoveryRevision = base;
                        enqueue(async () => {
                            if (revision !== base || !locked) return;
                            if (await submit(model.toXML(recovered), { recovery: true }))
                                report(t("已从自动备份恢复待办。", "Your tasks were restored from the automatic backup."));
                        }).catch(report);
                    }
                    publish(); return;
                } catch (_) { /* Keep the original files and allow an explicit restore. */ }
            }
            const currentLanguage = language();
            previousXML = undefined; locked = true; state = model.fresh();
            state.options.language = currentLanguage;
            report(t("待办文件无法载入，原文件已保留。请在设置中选择可读的备份。\n", "The task file could not be opened. The original file has been kept. Choose a readable backup in Settings.\n") + error.message);
        }
        cleanTrash();
        publish();
    }
    function updateEnvironment(event) {
        if (typeof event.loginEnabled !== "boolean") return;
        const pending = Boolean(event.pendingApproval);
        if (environment.login === event.loginEnabled && environment.pendingApproval === pending) return;
        environment.login = event.loginEnabled; environment.pendingApproval = pending;
        window.dispatchEvent(new CustomEvent("cky-environment", { detail: environment }));
    }
    function remind() {
        if (isWidget || locked || !state || !state.options.remindersEnabled) return;
        const now = Date.now();
        const dueTasks = model.pendingReminders(state, new Date(now));
        const dueIDs = new Set(dueTasks.map(t => t.id));
        for (const id of notifications.keys()) if (!dueIDs.has(id)) notifications.delete(id);
        const batch = [];
        const id = origin + "-notify-" + (++sequence);
        for (const task of dueTasks) {
            const when = model.reminderAt(task, state.options)?.getTime();
            const previous = notifications.get(task.id);
            if (previous && previous.when === when && previous.until > now) continue;
            notifications.set(task.id, { id, until: now + 60000, when });
            batch.push(task);
        }
        if (batch.length === 1) {
            const task = batch[0];
            native("notify", { id, taskId: task.id, title: task.title, body: t("截止时间 · ", "Due · ") +
                task.due.replace("T", " ").slice(0, model.timed(task) ? 16 : 10) });
        } else if (batch.length > 1) {
            batch.sort((a,b) => a.due.localeCompare(b.due));
            const titles = batch.slice(0, 3).map(t => t.title.slice(0, 100));
            if (batch.length > 3) titles.push(t(`另有 ${batch.length - 3} 项`, `and ${batch.length - 3} more`));
            native("notify", { id, title: t(`CKYTODO · ${batch.length} 项任务提醒`, `CKYTODO · ${batch.length} task reminders`), body: titles.join("\n") });
        }
    }
    function command(name, payload = {}) {
        if (name === "widgetHeight") return native("widgetMeasure", payload);
        if (isWidget && ["newTask","editTask","editList","calendarDay"].includes(name))
            return native("mainAction", { name, payload });
        if (name === "exportBackup" || name === "exportOffline") return enqueue(() => {
            if (!state || locked) throw new Error(t("请先恢复待办文件，或打开数据目录以复制原文件。", "Restore the tasks first, or open the data folder to copy the original file."));
            const offline = name === "exportOffline";
            const snapshot = offline ? { ...state, scheduleSources: state.scheduleSources.map(source => ({ ...source, url: "" })) } : state;
            native("exportBackup", { xml: model.toXML({ ...snapshot, trash: [] }), offline });
        }).catch(report);
        return native(name, payload);
    }

    window.CKHost = Object.freeze({
        onState(handler) { const stop = listen(observers, handler); if (state) handler(state); return stop; },
        onAction(handler) { return listen(actions, handler); },
        get state() { return state; }, get environment() { return environment; },
        get language() { return language(); },
        change, command, flush() { return queue; }
    });
    window.CKReceive = event => {
        if (!event || typeof event !== "object") return;
        updateEnvironment(event);
        switch (event.type) {
        case "state": case "conflict": {
            receiveState(event);
            if (!isWidget && event.account) window.CKAccounts?.receive(event.account);
            if (waiting && waiting.id === event.id) {
                const request = waiting; waiting = null;
                // Capture this acknowledgement's state before another native
                // publication can advance the store and resume the caller.
                request.resolve(event.type === "state" && { snapshot: !locked && event.revision === revision ? state : null });
            }
            break;
        }
        case "account":
            if (!isWidget) window.CKAccounts?.receive(event.account,event.avatarSaved);
            break;
        case "error":
            if (waiting && waiting.id === event.id) {
                const request = waiting; waiting = null; request.reject(new Error(event.message));
            } else report(event.message);
            break;
        case "import":
            try { const restored = model.parseXML(event.xml); change(null, { restore: restored }).catch(report); }
            catch (error) { report(error); }
            break;
        case "scheduleResult":
            window.CKSchedules?.receive(event);
            break;
        case "voiceResult": case "voiceCancelled":
            window.CKVoice?.receive(event);
            break;
        case "action":
            if (["widgetSize", "widgetVisible", "widgetPosition"].includes(event.name)) {
                change(s => {
                    if (event.name === "widgetVisible") s.widgetVisible = Boolean(event.payload.visible);
                    else if (event.name === "widgetPosition") {
                        if (!Number.isFinite(event.payload.x) || !Number.isFinite(event.payload.y)) return false;
                        s.widgetX = event.payload.x; s.widgetY = event.payload.y;
                    }
                    else { s.options.widgetWidthDip = Math.round(event.payload.width); s.options.widgetHeightDip = Math.round(event.payload.height); }
                }).catch(report);
            } else if (actions.size) {
                for (const handler of actions) handler(event.name, event.payload || {});
            } else window.CKMain?.action(event.name, event.payload || {});
            break;
        case "tick": cleanTrash(); remind(); window.dispatchEvent(new Event("cky-tick")); break;
        case "notificationResult": {
            const matches = new Map(Array.from(notifications).filter(([, request]) => request.id === event.id));
            if (event.ok && matches.size) {
                change(s => {
                    let changed = false;
                    for (const task of s.tasks) {
                        const pending = matches.get(task.id);
                        if (pending && model.reminderAt(task, s.options)?.getTime() === pending.when) {
                            task.reminderSent = true; changed = true;
                        }
                    }
                    return changed;
                }).then(() => {
                    for (const [taskId, pending] of matches)
                        if (notifications.get(taskId) === pending) notifications.delete(taskId);
                }, report);
            }
            break;
        }
        case "fontCatalog": case "fontBlock": case "fontError":
            window.CKFonts?.receive(event);
            break;
        case "font":
            if (typeof event.data === "string" && event.data) {
                const face = new FontFace("CKYLemi", 'url("data:font/ttf;base64,' + event.data + '")');
                face.load().then(font => {
                    if (currentFont) document.fonts.delete(currentFont);
                    currentFont = font; document.fonts.add(font);
                }).catch(() => report(t("无法载入乐米像素体。", "Could not load the Lemi Pixel font.")));
            }
            break;
        }
    };
    document.addEventListener("DOMContentLoaded", () => send({ type: "ready" }), { once: true });
})();
