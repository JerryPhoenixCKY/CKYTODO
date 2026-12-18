(function () {
    "use strict";
    const host = window.CKHost, model = window.CKModel, L = window.CKLocale;
    const tr = L.t;
    const pending = new Map(), active = new Set(), errors = new Map(), attempts = new Map();
    const ranges = new Map(), rangeErrors = new Map();
    let working = false, refreshing = false;
    const dialog = () => document.querySelector("#sources");
    const control = selector => dialog().querySelector(selector);
    const sources = () => host.state?.scheduleSources || [];
    const sixHours = 6 * 3600000, retryDelay = 10 * 60000;

    function readNative(name, payload = {}) {
        const id = model.newId();
        return new Promise((resolve, reject) => {
            pending.set(id, {resolve, reject});
            try { host.command(name, {id, ...payload}); }
            catch (error) { pending.delete(id); reject(error); }
        });
    }
    function receive(event) {
        const request = pending.get(event.id);
        if (!request) return;
        pending.delete(event.id);
        if (event.message) request.reject(new Error(event.message));
        else request.resolve(event.cancelled ? null : event);
    }
    function subscriptionURL(text) {
        const value = text.trim();
        if (value.length > 8192 || /[\u0000-\u001f\u007f-\u009f\\]/.test(value))
            throw new Error(tr("订阅链接过长或含有无效字符，请重新复制完整链接。","This URL is too long or contains invalid characters. Copy the entire link again."));
        let url;
        if (/^(?:https|webcal):\/\//i.test(value)) {
            try { url = new URL(value.replace(/^webcal:/i, "https:")); } catch (_) {}
        }
        if (!url || url.protocol !== "https:" || !url.hostname || url.username || url.password)
            throw new Error(tr("请粘贴 HTTPS 或 webcal 日历订阅链接。","Paste an HTTPS or webcal subscription URL."));
        url.hash = "";
        if (url.href.length > 8192) throw new Error(tr("日历订阅链接过长。","The subscription URL is too long."));
        return url.href;
    }
    function setStatus(message, failed = false) {
        if (!dialog().open) return;
        const field = control("[data-status]");
        field.textContent = message;
        field.classList.toggle("danger", failed);
    }
    function drawSources() {
        const direct=document.querySelector('[data-action="importSchedule"]');
        if(direct)direct.disabled=working;
        if (!dialog().open) return;
        const {esc} = window.CKView;
        const rows = sources().map(source => {
            const stamp = Date.parse(source.updatedUtc);
            const date = Number.isFinite(stamp) ? new Date(stamp).toLocaleString(host.language==="zh-Hant"?"zh-HK":tr("zh-CN","en-US"), {dateStyle:"short", timeStyle:"short"}) : "";
            const detail = [source.url ? tr("订阅","Subscription") : tr("本地文件","Local file"), date].filter(Boolean).join(" · ");
            const error = errors.get(source.id) || rangeErrors.get(source.id);
            return `<div class="source-row"><div><b>${esc(source.name)}</b><small>${esc(detail)}</small>`+
                (error ? `<small class="danger">${esc(error)}</small>` : "")+`</div>`+
                (source.url ? `<button type="button" data-refresh="${esc(source.id)}" ${working || active.has(source.id) ? "disabled" : ""}>${active.has(source.id) ? tr("刷新中","Refreshing") : tr("刷新","Refresh")}</button>` : "")+
                `<button type="button" data-remove="${esc(source.id)}" ${working ? "disabled" : ""}>${tr("移除","Remove")}</button></div>`;
        });
        control("[data-list]").innerHTML = rows.join("") || `<p class="sub">${tr("还没有日程来源。","No calendar sources yet.")}</p>`;
        for (const button of dialog().querySelectorAll("[data-file], [data-subscribe]")) button.disabled = working;
    }
    async function load(source, url, chosenName = "") {
        if (source && active.has(source.id)) return false;
        if (source) { active.add(source.id); drawSources(); }
        try {
            const result = await readNative(url ? "fetchSchedule" : "importSchedule", url ? {url} : {});
            if (!result) return false;
            const content = result.content.replace(/\r\n?/g, "\n");
            window.CKCalendar.validate(content);
            const name = result.name?.trim() || tr("日历","Calendar");
            const local = !url && sources().find(item => !item.url && item.name.toLowerCase() === name.toLowerCase());
            if (local && local.content.replace(/\r\n?/g, "\n") !== content &&
                !window.confirm(tr("用选中的文件更新「{0}」？","Update “{0}” with the selected file?",local.name))) return false;
            const original = source || local;
            await host.change(state => {
                const all = state.scheduleSources;
                const target = original ? all.find(item => item.id === original.id) :
                    all.find(item => url ? item.url === url : !item.url && item.name.toLowerCase() === name.toLowerCase());
                if (original && (!target || target.url !== original.url || target.content !== original.content ||
                    target.updatedUtc !== original.updatedUtc)) throw new Error(tr("该日程来源已经更改，请重新选择。","This calendar has changed. Select it again."));
                if (!target && all.length >= 32) throw new Error(tr("最多可以保留 32 个日程来源。","You can have up to 32 calendar sources."));
                const chars = all.reduce((sum, item) => sum + (item === target ? 0 : item.content.length), content.length);
                if (chars > 16 * 1024 * 1024) throw new Error(tr("日程内容已达容量上限，请先移除不用的来源。","Calendar storage is full. Remove unused sources first."));
                const item = {id: target?.id || model.newId(), name: chosenName.trim() || target?.name || name,
                    url, content, updatedUtc: new Date().toISOString()};
                if (target) Object.assign(target, item); else all.push(item);
            });
            if (source && errors.delete(source.id)) window.CKView.render();
            return true;
        } catch (error) {
            if (source) {
                errors.set(source.id, error.message);
                window.CKView.render();
            }
            throw error;
        } finally {
            if (source) active.delete(source.id);
            drawSources();
        }
    }
    async function userAction(job, message, toastOnSuccess = true) {
        if (working) return;
        working = true; drawSources(); setStatus(tr("正在读取日程…","Reading calendar…"));
        try {
            const done = await job();
            setStatus(done ? message : "");
            if (done && toastOnSuccess) window.CKView.toast(message);
        } catch (error) {
            const message=error.message || tr("无法导入日程。","Could not import the calendar.");
            if(dialog().open)setStatus(message, true);
            else window.CKView.toast(message);
        }
        finally { working = false; drawSources(); }
    }
    function importFile() { return userAction(() => load(null, ""), tr("已导入日程","Calendar imported"), false); }
    function open() {
        const sheet = dialog();
        if (sheet.open) return;
        sheet.innerHTML = `<div class="sheet-frame"><header class="sheet-header"><h2 id="sources-title">${tr("日程来源","Calendar Sources")}</h2><button type="button" data-dismiss aria-label="${tr("关闭","Close")}">×</button></header>
            <div class="sheet-body"><button type="button" data-file>${tr("导入 ICS 或 ZIP…","Import ICS or ZIP…")}</button>
            <p class="setting-note">${tr("可直接选择教务系统导出的课表压缩包。包内的 ICS 会合并为一个日程来源。","Choose your school’s exported ZIP file directly. All ICS files inside are combined into one calendar.")}</p>
            <form class="subscribe-form"><label class="field"><span>${tr("日历订阅链接","Calendar subscription URL")}</span><input id="feed-url" type="password" autocomplete="off" spellcheck="false" placeholder="${tr("https:// 或 webcal://","https:// or webcal://")}" required></label>
            <label class="field"><span>${tr("名称（选填）","Name (optional)")}</span><input id="feed-name" placeholder="${tr("例如：秋季课表","e.g. Fall semester")}"></label><button type="submit" data-subscribe>${tr("订阅","Subscribe")}</button></form>
            <p class="setting-note">${tr("打开日历时，距上次更新满 6 小时的订阅会自动刷新。订阅链接随本地备份保存，分享备份前请留意私人链接。","Opening Calendar refreshes subscriptions older than 6 hours. Full backups include private subscription URLs. Check them before sharing.")}</p>
            <h3>${tr("已添加的来源","Your calendars")}</h3><div data-list></div><p data-status role="status" class="setting-note"></p></div></div>`;
        sheet.showModal(); drawSources();
        sheet.onclose = () => window.CKView.render();
        sheet.querySelector("[data-dismiss]").onclick = () => sheet.close();
        control("[data-file]").onclick = importFile;
        control("form").onsubmit = event => {
            event.preventDefault();
            userAction(async () => {
                const input = control("#feed-url"), url = subscriptionURL(input.value);
                const name = control("#feed-name");
                const applied = await load(sources().find(s => s.url === url), url, name.value);
                if (applied) { input.value = ""; name.value = ""; }
                return applied;
            }, tr("已更新日历订阅","Subscription updated"));
        };
        control("[data-list]").onclick = event => {
            const button = event.target.closest("button");
            if (!button) return;
            const id = button.dataset.refresh || button.dataset.remove;
            const source = sources().find(item => item.id === id);
            if (!source) return;
            if (button.dataset.refresh) userAction(() => load(source, source.url), tr("日程已刷新","Calendar refreshed"));
            else if (window.confirm(tr("移除「{0}」及其在本机显示的日程？","Remove “{0}” and its events from this Mac?",source.name)))
                userAction(async () => {
                    await host.change(state => { state.scheduleSources = state.scheduleSources.filter(s => s.id !== id); });
                    errors.delete(id); attempts.delete(id); return true;
                }, tr("已移除日程来源","Calendar source removed"));
        };
    }
    async function refreshStale() {
        if (refreshing || working || document.hidden) return;
        refreshing = true;
        try {
            for (const source of sources().slice()) {
                if (working || document.hidden) break;
                if (!source.url || active.has(source.id) || !sources().some(s => s.id === source.id)) continue;
                const now = Date.now(), last = Date.parse(source.updatedUtc) || 0;
                if (now - last < sixHours || now - (attempts.get(source.id) || 0) < retryDelay) continue;
                attempts.set(source.id, now);
                try { await load(source, subscriptionURL(source.url)); }
                catch (error) { errors.set(source.id, error.message); }
            }
        } finally { refreshing = false; }
    }

    // Cache each source independently so task edits and minute ticks do not
    // reparse a semester's timetable. Index multi-day events by local civil day.
    function days(first, last) {
        const live = new Set(sources().map(s => s.id));
        for (const id of ranges.keys()) if (!live.has(id)) { ranges.delete(id); rangeErrors.delete(id); }
        const result = new Map();
        if (!live.size) return result;
        const from = new Date(first + "T00:00:00"), end = new Date(last + "T00:00:00");
        end.setDate(end.getDate() + 1);
        for (const source of sources()) {
            let cache = ranges.get(source.id);
            if (!cache || cache.content !== source.content || cache.first !== first || cache.last !== last) {
                let events = [];
                try { events = window.CKCalendar.read(source.content, from, end); rangeErrors.delete(source.id); }
                catch (error) { rangeErrors.set(source.id, error.message || tr("无法展开日程。","Could not load events.")); }
                cache = {first, last, content:source.content, days:new Map()};
                for (const event of events) {
                    let cursor = new Date(Math.max(event.start.getTime(), from.getTime()));
                    cursor.setHours(0,0,0,0);
                    const until = Math.min(Math.max(event.end.getTime(), event.start.getTime() + 1), end.getTime());
                    while (cursor.getTime() < until) {
                        const key = model.localISO(cursor).slice(0,10);
                        if (!cache.days.has(key)) cache.days.set(key, []);
                        cache.days.get(key).push(event);
                        cursor.setDate(cursor.getDate() + 1);
                    }
                }
                ranges.set(source.id, cache);
            }
            for (const [key, events] of cache.days) {
                if (!result.has(key)) result.set(key, []);
                const rows = result.get(key);
                for (const event of events) rows.push({type:"event", obj:event, source});
            }
        }
        return result;
    }
    function warning() {
        const affected = sources().filter(s => errors.has(s.id) || rangeErrors.has(s.id));
        if (!affected.length) return "";
        const names = affected.slice(0,2).map(s => "「"+s.name+"」").join("、");
        return tr("{0}" + (affected.length>2 ? "等 " + affected.length + " 个来源" : "") + "有日程读取或刷新失败，请在日程来源中查看。",
            "Some calendars could not be read or refreshed. Check Sources for details.", names);
    }
    function languageChanged() {
        ranges.clear();
        rangeErrors.clear();
        for (const id of errors.keys())
            errors.set(id, tr("上次刷新失败，请重试。","Last refresh failed. Please try again."));
    }
    window.CKSchedules = {open, importFile, receive, days, refreshStale, drawSources, warning, languageChanged};
})();
