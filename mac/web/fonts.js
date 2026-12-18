// Local font choices deliberately live outside the task model and backups.
(() => {
    "use strict";
    const host = window.CKHost, tr = window.CKLocale.t;
    const root = document.documentElement, $ = id => document.getElementById(id);
    const maxBytes = 64 * 1024 * 1024;
    const roles = ["--font-main", "--font-mono", "--font-digits"];
    let catalog = { imported: {}, installed: [], selected: {} };
    let panel, active, preview, currentLanguage, catalogError = "";
    const selected = () => catalog.selected[host.language] || "";
    const imported = id => /^[a-f0-9]{64}$/.test(id);
    const name = id => !id ? tr("默认字体", "Default font") :
        id.startsWith("system:") ? id.slice(7) : catalog.imported[id] || tr("字体不可用", "Unavailable font");
    const using = () => tr("使用中 · {0}", "In use · {0}", name(selected()));

    function status(message, error = false) {
        if (!panel?.isConnected) return;
        $("font-status").classList.toggle("error", error);
        $("font-status").textContent = message;
    }
    function paint(family) {
        for (const role of roles) {
            if (family) root.style.setProperty(role, family);
            else root.style.removeProperty(role);
        }
    }
    function dispose(face) {
        if (!face || face === active || face === preview) return;
        if (face.font) document.fonts.delete(face.font);
        face.bytes = null;
    }
    function syncButtons() {
        if (!panel?.isConnected) return;
        const id = $("font-picker").value;
        $("font-apply").disabled = id === selected() || !preview?.ready;
        $("font-reset").disabled = !selected() && !id;
        $("font-remove").hidden = !imported(id);
        $("font-remove").disabled = Object.values(catalog.selected).includes(id);
        $("font-remove").title = $("font-remove").disabled ? tr("请先在使用此字体的语言下切换字体。", "Switch fonts in every language using this font first.") : "";
    }
    function ready(face) {
        if (face !== active && face !== preview) return;
        face.ready = true;
        if (face === active) paint(face.family);
        if (face === preview && panel?.isConnected) {
            $("font-preview").style.fontFamily = face.family || "var(--font-default)";
            status(catalogError || using(), !!catalogError);
            syncButtons();
        }
    }
    function failed(face, detail) {
        if (face !== active && face !== preview) return;
        face.bytes = null;
        face.failed = true;
        face.token = null;
        if (face === active) paint("");
        if (face === preview) {
            status(detail || tr("无法预览此字体，请选择其他字体。", "Could not preview this font. Choose another one."), true);
            syncButtons();
        }
    }
    function load(face) {
        if (!imported(face.id)) {
            face.family = face.id.startsWith("system:") ? JSON.stringify(name(face.id)) + ",var(--font-system)" : "";
            ready(face);
            return;
        }
        face.token = window.CKModel.newId();
        host.command("fontRead", {id:face.id, token:face.token, preview:face === preview});
    }
    function block(face, event) {
        try {
            const {offset, size} = event;
            if (!Number.isSafeInteger(size) || size <= 0 || size > maxBytes || offset !== face.offset) throw new Error();
            if (offset === 0) face.bytes = new Uint8Array(size);
            const chunk = atob(event.data);
            if (!chunk.length || size !== face.bytes.length || offset + chunk.length > size) throw new Error();
            for (let i = 0; i < chunk.length; i++) face.bytes[offset+i] = chunk.charCodeAt(i);
            face.offset += chunk.length;
            if (face.offset !== size) return;
            face.token = null;
            // A generated identifier keeps untrusted font metadata out of CSS.
            const family = "CKYFile" + face.id;
            face.family = family + ",var(--font-system)";
            face.font = new FontFace(family, face.bytes.buffer);
            face.bytes = null;
            face.font.load().then(font => {
                if (face !== active && face !== preview) return;
                document.fonts.add(font);
                ready(face);
            }).catch(() => failed(face));
        } catch (_) { failed(face); }
    }
    function applySelection() {
        const id = selected();
        if (currentLanguage === host.language && active?.id === id && !active.failed) return;
        currentLanguage = host.language;
        const previous = active;
        active = preview?.id === id && preview.ready ? preview : {id, offset:0};
        dispose(previous);
        if (active.ready) ready(active);
        else {
            paint("");
            load(active);
        }
    }
    function choose(id) {
        $("font-remove").textContent = tr("移除字体", "Remove Font");
        delete $("font-remove").dataset.confirm;
        const previous = preview;
        preview = active?.id === id && !active.failed ? active : {id, offset:0};
        dispose(previous);
        $("font-preview").style.fontFamily = "var(--font-default)";
        syncButtons();
        if (preview.ready) ready(preview);
        else {
            status(tr("正在载入字体…", "Loading font…"));
            if (preview !== active) load(preview);
        }
    }
    function renderOptions(focus) {
        if (!panel?.isConnected) return;
        const picker = $("font-picker");
        picker.replaceChildren(new Option(name(""), ""));
        const group = (label, choices) => {
            if (!choices.length) return;
            const list = document.createElement("optgroup");
            list.label = label;
            choices.sort((a,b) => name(a).localeCompare(name(b)));
            for (const id of choices) list.append(new Option(name(id),id));
            picker.append(list);
        };
        group(tr("已导入", "Imported"), Object.keys(catalog.imported).filter(imported));
        group(tr("系统字体", "System fonts"), catalog.installed.map(family => "system:" + family));
        picker.value = focus || selected();
        if (picker.selectedIndex < 0) picker.selectedIndex = 0;
        choose(picker.value);
    }
    function mount(section) {
        panel = section;
        panel.dataset.locale = host.language;
        const language = {en:"English", "zh-Hant":"繁體中文", zh:"简体中文"}[host.language];
        const title = tr("界面字体", "Interface font");
        panel.innerHTML =
            '<h3><label for="font-picker">' + title + '</label><small>' + language + '</small></h3>' +
            '<div class="font-row"><select id="font-picker"></select>' +
            '<button type="button" id="font-import">＋ ' + tr("导入字体", "Import Font") + '</button></div>' +
            '<label id="font-sample">' + tr("字体预览", "Font preview") +
            '<input id="font-preview" type="text" maxlength="150" spellcheck="false" autocomplete="off"></label>' +
            '<div class="font-row"><button type="button" id="font-reset">' + tr("恢复默认", "Restore Default") + '</button>' +
            '<button type="button" hidden id="font-remove">' + tr("移除字体", "Remove Font") + '</button>' +
            '<button type="button" id="font-apply" class="primary">' + tr("应用字体", "Apply Font") + '</button></div>' +
            '<div class="font-meta"><span id="font-status" role="status"></span><span>TTF / OTF · 64 MiB</span></div>';
        $("font-preview").value = host.language === "zh-Hant" ? "今日待辦  09:30  ·  整理會議記錄" :
            tr("今日待办  09:30  ·  整理会议记录", "Today  09:30  ·  Review meeting notes");
        $("font-import").onclick = () => host.command("importFont");
        $("font-import").title = "TTF / OTF · 64 MiB";
        $("font-picker").onchange = e => { catalogError = ""; choose(e.target.value); };
        $("font-reset").onclick = () => {
            if (selected()) host.command("selectFont", {id:"", language:host.language});
            else renderOptions();
        };
        $("font-apply").onclick = () => {
            if (preview?.ready) host.command("selectFont", {id:preview.id, language:host.language});
        };
        $("font-remove").onclick = e => {
            if (!preview || !imported(preview.id)) return;
            const button = e.currentTarget;
            if (button.dataset.confirm === preview.id) {
                host.command("removeFont", {id:preview.id});
                return;
            }
            button.dataset.confirm = preview.id;
            button.textContent = tr("确认移除", "Confirm Removal");
            status(tr("只移除应用中的副本，保留原文件。", "Only the app copy will be removed."));
        };
        renderOptions();
    }
    function unmount() {
        const previous = preview;
        panel = preview = null;
        dispose(previous);
    }
    function receive(event) {
        if (event.type === "fontCatalog") {
            catalog = {imported:event.imported || {}, installed:event.installed || [], selected:event.selected || {}};
            catalogError = event.partial ? tr("部分字体未能导入，请检查文件格式和大小。", "Some fonts could not be imported. Check their format and size.") : "";
            applySelection();
            renderOptions(event.focus);
        } else if (event.token) {
            const face = [active,preview].find(f => f?.token === event.token);
            if (!face) return;
            if (event.type === "fontBlock") block(face, event);
            else failed(face, event.message);
        } else if (event.type === "fontError") {
            catalogError = event.message;
            status(event.message,true);
        }
    }
    host.onState(applySelection);
    window.CKFonts = Object.freeze({mount, unmount, receive});
})();
