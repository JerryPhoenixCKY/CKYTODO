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
    let state = null, revision = -1, previousXML, sequence = 0, waiting = null;
    let currentFont = null, lastConfig = "", locked = true, queue = Promise.resolve();
    let recoveryRevision = -1;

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
        const config = { visible: state.widgetVisible, width: opts.widgetWidthDip,
            height: opts.widgetHeightDip, fontScale: opts.fontScalePercent };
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
    function change(edit, options = {}) {
        return enqueue(async () => {
            for (let attempt = 0; attempt < 6; attempt++) {
                if ((!state || locked) && !options.restore) throw new Error("请先从备份恢复数据。");
                const draft = options.restore ? options.restore : structuredClone(state);
                if (edit && edit(draft) === false) return;
                const xml = model.toXML(draft);
                if (xml === previousXML && !options.restore) return;
                const saved = await submit(xml, { restore: Boolean(options.restore) });
                if (saved) return;
                // A recovery or restore targets a particular file. A concurrent edit invalidates that decision.
                if (options.restore) throw new Error("数据刚刚发生变化，请重新选择备份以恢复。");
            }
            throw new Error("其他窗口正在更新待办，请再次保存。");
        });
    }
    function receiveState(event) {
        if (event.revision < revision) return;
        revision = event.revision;
        const xml = event.xml ?? null;
        if (state && !locked && previousXML === xml) return;
        const backup = event.backup ?? null;
        try {
            if (xml !== null) state = model.parseXML(xml);
            else if (backup !== null) throw new Error("主数据文件缺失。");
            else state = model.fresh();
            previousXML = xml; locked = false;
        } catch (error) {
            if (error.code !== "unsupported" && backup !== null) {
                try {
                    const recovered = model.parseXML(backup);
                    const base = revision;
                    // Only a successful native write makes the backup the current file.
                    previousXML = undefined; locked = true; state = model.fresh();
                    if (!isWidget && recoveryRevision !== base) {
                        recoveryRevision = base;
                        enqueue(async () => {
                            if (revision !== base || !locked) return;
                            if (await submit(model.toXML(recovered), { recovery: true }))
                                report("已从自动备份恢复待办。");
                        }).catch(report);
                    }
                    publish(); return;
                } catch (_) { /* Keep the original files and allow an explicit restore. */ }
            }
            previousXML = undefined; locked = true; state = model.fresh();
            report("待办文件无法载入，原文件已保留。请在设置中选择可读的备份。\n" + error.message);
        }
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
        for (const task of dueTasks) {
            const when = model.reminderAt(task, state.options)?.getTime();
            const previous = notifications.get(task.id);
            if (previous && previous.when === when && previous.until > now) continue;
            const id = origin + "-notify-" + (++sequence);
            notifications.set(task.id, { id, until: now + 60000, when });
            native("notify", { id, taskId: task.id, title: task.title, body: "截止时间 · " +
                task.due.replace("T", " ").slice(0, model.timed(task) ? 16 : 10) });
        }
    }
    function command(name, payload = {}) {
        if (name === "widgetHeight") return native("widgetMeasure", payload);
        if (isWidget && ["newTask","editTask","editList"].includes(name))
            return native("mainAction", { name, payload });
        if (name === "exportBackup") return enqueue(() => {
            if (!state || locked) throw new Error("请先恢复待办文件，或打开数据目录以复制原文件。");
            native(name, { xml: model.toXML(state) });
        }).catch(report);
        return native(name, payload);
    }

    window.CKHost = Object.freeze({
        onState(handler) { const stop = listen(observers, handler); if (state) handler(state); return stop; },
        onAction(handler) { return listen(actions, handler); },
        get state() { return state; }, get environment() { return environment; },
        change, command, flush() { return queue; }
    });
    window.CKReceive = event => {
        if (!event || typeof event !== "object") return;
        updateEnvironment(event);
        switch (event.type) {
        case "state": case "conflict": {
            receiveState(event);
            if (waiting && waiting.id === event.id) {
                const request = waiting; waiting = null; request.resolve(event.type === "state");
            }
            break;
        }
        case "error":
            if (waiting && waiting.id === event.id) {
                const request = waiting; waiting = null; request.reject(new Error(event.message));
            } else report(event.message);
            break;
        case "import":
            try { const restored = model.parseXML(event.xml); change(null, { restore: restored }).catch(report); }
            catch (error) { report(error); }
            break;
        case "action":
            if (event.name === "widgetSize" || event.name === "widgetVisible") {
                change(s => {
                    if (event.name === "widgetVisible") s.widgetVisible = Boolean(event.payload.visible);
                    else { s.options.widgetWidthDip = Math.round(event.payload.width); s.options.widgetHeightDip = Math.round(event.payload.height); }
                }).catch(report);
            } else if (actions.size) {
                for (const handler of actions) handler(event.name, event.payload || {});
            } else window.CKMain?.action(event.name, event.payload || {});
            break;
        case "tick": remind(); window.dispatchEvent(new Event("cky-tick")); break;
        case "notificationResult": {
            const match = Array.from(notifications).find(([, request]) => request.id === event.id);
            if (event.ok && match) {
                const [taskId, pending] = match;
                change(s => {
                    const task = s.tasks.find(t => t.id === taskId);
                    if (!task || model.reminderAt(task, s.options)?.getTime() !== pending.when) return false;
                    task.reminderSent = true;
                }).then(() => {
                    if (notifications.get(taskId) === pending) notifications.delete(taskId);
                }, report);
            }
            break;
        }
        case "font":
            if (typeof event.data === "string" && event.data) {
                const face = new FontFace("CKYLemi", 'url("data:font/ttf;base64,' + event.data + '")');
                face.load().then(font => {
                    if (currentFont) document.fonts.delete(currentFont);
                    currentFont = font; document.fonts.add(font);
                }).catch(() => report("无法载入乐米像素体。"));
            }
            break;
        }
    };
    document.addEventListener("DOMContentLoaded", () => send({ type: "ready" }), { once: true });
})();
