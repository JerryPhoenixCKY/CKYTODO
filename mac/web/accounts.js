(() => {
    "use strict";
    const $ = selector => document.querySelector(selector);
    const {t} = window.CKLocale;
    const {items, palette} = window.CKAvatars;
    const collections = [
        ["经典伙伴","經典夥伴","Classics"], ["动物乐园","動物樂園","Animals"],
        ["点心时间","點心時間","Snacks"], ["奇幻星球","奇幻星球","Fantasy"]
    ];
    const perPage = 6;
    const nameOf = labels => labels[CKLocale.en ? 2 : CKHost.language === "zh-Hant" ? 1 : 0];
    const validID = index => Number.isInteger(index) && index >= 0 && index < items.length ? index : 0;
    function draw(canvas, index) {
        const id = validID(index);
        if (canvas.dataset.portrait === String(id)) return;
        canvas.width = canvas.height = 24;
        const c = canvas.getContext("2d");
        items[id].pixels.forEach((row,y) => [...row].forEach((pixel,x) => {
            if (!palette[pixel]) return;
            c.fillStyle = palette[pixel];
            c.fillRect(x,y,1,1);
        }));
        canvas.dataset.portrait = String(id);
    }

    function hint(button, label) {
        button.title = label;
        button.setAttribute("aria-label", label);
    }

    // Use the same six keyboard-focusable slots on every page. Browsing does
    // not change the draft. Saving is explicit in the account panel.
    function avatarPicker(host, changed = () => {}) {
        let selected = 0, page = 0;
        host.classList.add("avatar-picker");
        host.innerHTML = `
            <div class="avatar-bar">
                <div class="avatar-choice" aria-live="polite">
                    <canvas aria-hidden="true"></canvas><b></b>
                    <button type="button" class="avatar-random">
                        <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M2 2h12v12H2zM4 5h2m4 0h2M7 8h2m-5 3h2m4 0h2"/></svg>
                    </button>
                </div>
                <div class="avatar-pager">
                    <button type="button" class="avatar-prev"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M11 2L5 8l6 6"/></svg></button>
                    <span aria-live="polite"><b></b> <small></small></span>
                    <button type="button" class="avatar-next"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M5 2l6 6-6 6"/></svg></button>
                </div>
            </div>
            <div class="avatar-grid"></div>`;
        const find = selector => host.querySelector(selector);
        const random = find(".avatar-random"), prev = find(".avatar-prev"), next = find(".avatar-next");
        const slots = Array.from({length:perPage}, (_, i) => {
            const button = document.createElement("button");
            button.type = "button";
            const canvas = document.createElement("canvas");
            canvas.setAttribute("aria-hidden","true");
            button.innerHTML = '<svg class="avatar-mark" viewBox="0 0 16 16" aria-hidden="true"><path d="M2 8l4 4 8-8"/></svg>';
            button.prepend(canvas);
            button.onclick = () => select(page * perPage + i);
            find(".avatar-grid").append(button);
            return {button, canvas};
        });
        function render() {
            hint(random,t("随机头像","Random avatar"));
            hint(prev,t("上一组","Previous group"));
            hint(next,t("下一组","Next group"));
            draw(find(".avatar-choice canvas"),selected);
            find(".avatar-choice b").textContent = nameOf(items[selected].name);
            find(".avatar-pager b").textContent = nameOf(collections[page]);
            find(".avatar-pager small").textContent = (page+1)+"/"+collections.length;
            slots.forEach(({button,canvas},i) => {
                const id = page * perPage + i;
                button.dataset.avatar = String(id);
                hint(button,nameOf(items[id].name));
                button.setAttribute("aria-pressed",String(id === selected));
                draw(canvas,id);
            });
        }
        function select(id) {
            selected = validID(id);
            page = Math.floor(selected / perPage);
            render();
            changed();
        }
        prev.onclick = () => { page = (page+collections.length-1)%collections.length; render(); };
        next.onclick = () => { page = (page+1)%collections.length; render(); };
        random.onclick = () => select((selected + 1 + Math.floor(Math.random() * (items.length-1))) % items.length);
        return { get id() {return selected;}, select, render };
    }

    // Use exactly the validated planner format. Subscription URLs never leave
    // this Mac and a cloud document cannot inject new network destinations.
    window.CKAccountXML = (xml, local) => {
        const data = CKModel.parseXML(xml);
        const urls = new Map(local ? CKModel.parseXML(local).scheduleSources.map(s => [s.id,s.url]) : []);
        for (const source of data.scheduleSources) source.url = urls.get(source.id) || "";
        return CKModel.toXML(data);
    };

    if ($("#auth-form")) {
        let mode = "login", providers = [], waiting = true, retryAt = 0;
        const form = $("#auth-form"), feedback = $("#auth-status");
        window.CKHost = {language:"zh"};
        const post = (kind, data = {}) => window.webkit.messageHandlers.cky.postMessage({
            type:"account", kind, language:CKHost.language, ...data
        });
        const secret = $("#auth-password"), confirm = $("#auth-confirm"), number = $("#auth-number"), code = $("#auth-code");
        const avatars = avatarPicker($("#auth-avatars")), more = $("#auth-more");
        const eyes = [...document.querySelectorAll(".auth-eye")];
        function renderEye(button) {
            const field = document.getElementById(button.getAttribute("aria-controls"));
            const visible = field.type === "text";
            hint(button,visible ? t("隐藏密码","Hide password") : t("显示密码","Show password"));
            button.setAttribute("aria-pressed",String(visible));
        }
        for (const eye of eyes) {
            eye.innerHTML = '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="M1 8l4-4h6l4 4-4 4H5zM7 7h2v2H7z"/><path class="eye-strike" d="M2 2l12 12"/></svg>';
            eye.onclick = () => {
                const field = document.getElementById(eye.getAttribute("aria-controls"));
                field.type = field.type === "password" ? "text" : "password";
                renderEye(eye);
            };
        }
        function maskPasswords() {
            secret.type = confirm.type = "password";
            eyes.forEach(renderEye);
        }
        window.addEventListener("blur", maskPasswords);
        function clearSecrets() {
            secret.value = confirm.value = code.value = "";
            maskPasswords();
        }
        more.onclick = () => {
            const cloud = $("#auth-cloud");
            cloud.hidden = !cloud.hidden;
            more.setAttribute("aria-expanded",String(!cloud.hidden));
            if (!cloud.hidden) cloud.scrollIntoView({block:"nearest"});
        };
        function countdown() {
            const seconds = Math.ceil((retryAt-Date.now())/1000), send = $("#auth-send");
            send.disabled = seconds > 0;
            send.textContent = seconds > 0 ? seconds+" s" : t("发送验证码","Send code");
        }
        function render() {
            CKLocale.apply();
            $("#auth-language").value = CKHost.language;
            const signup = mode === "register", phone = mode === "phone";
            form.dataset.mode = mode;
            $("#local-fields").hidden = phone;
            $("#auth-avatars").hidden = !signup;
            $("#auth-confirm-label").hidden = !signup;
            $("#auth-name").disabled = secret.disabled = phone;
            secret.autocomplete = signup ? "new-password" : "current-password";
            secret.placeholder = signup ? t("8–128 个字符","8–128 characters") : t("输入密码","Enter your password");
            confirm.disabled = !signup;
            $("#phone-fields").hidden = !phone;
            code.disabled = number.disabled = !phone;
            eyes.forEach(renderEye);
            for (const button of document.querySelectorAll("[data-mode]")) button.setAttribute("aria-pressed",String(mode === button.dataset.mode));
            more.hidden = providers.length > 0;
            $("#auth-cloud").hidden = !more.hidden && more.getAttribute("aria-expanded") !== "true";
            for (const button of document.querySelectorAll("[data-provider]")) {
                button.disabled = !providers.includes(button.dataset.provider);
                button.hidden = more.hidden && button.disabled;
                button.setAttribute("aria-pressed",String(phone && button.dataset.provider === "phone"));
            }
            if (signup) avatars.render();
            $("#auth-submit span").textContent = signup ? t("创建本机账号","Create local account") : t("登录","Sign in");
            $("#auth-note").textContent = providers.length ?
                t("云端账号同步待办和日程，订阅地址只保存在本机。","Cloud accounts sync tasks and events. Subscription URLs stay on this Mac.") :
                t("尚未启用云端登录。本机账号的数据只保存在这台 Mac 上。","Cloud sign-in is not enabled. Local accounts stay on this Mac.");
            countdown();
        }
        function busy(value, canCancel = false) {
            waiting = value;
            form.querySelector("fieldset").disabled = value;
            $("#auth-language").disabled = $("#auth-offline").disabled = value;
            $("#auth-cancel").hidden = !value || !canCancel;
            form.setAttribute("aria-busy",String(value));
        }
        function submit(kind, data = {}) {
            if (waiting) return;
            busy(true,["oauth","code","phone"].includes(kind));
            feedback.textContent = t("请稍候…","Please wait…");
            post(kind,data);
        }
        function setMode(next) {
            if (mode !== next) clearSecrets();
            mode = next;
            feedback.textContent = "";
            render(); (mode === "phone" ? number : $("#auth-name")).focus();
        }
        $("#auth-language").onchange = e => { CKHost.language = e.target.value; feedback.textContent=""; render(); };
        for (const btn of document.querySelectorAll("[data-mode]")) btn.onclick = () => setMode(btn.dataset.mode);
        for (const btn of document.querySelectorAll("[data-provider]")) btn.onclick = () => {
            if (btn.dataset.provider === "phone") setMode("phone");
            else {
                clearSecrets();
                submit("oauth",{provider:btn.dataset.provider});
            }
        };
        const phoneNumber = () => number.value.replace(/[\s()-]/g,"");
        $("#auth-send").onclick = () => {
            if (number.reportValidity()) submit("code",{phone:phoneNumber()});
        };
        $("#auth-offline").onclick = () => { clearSecrets(); submit("offline"); };
        $("#auth-cancel").onclick = () => post("cancel");
        form.onsubmit = e => {
            e.preventDefault();
            if (mode === "phone") {
                submit("phone",{phone:phoneNumber(),code:code.value.trim()});code.value="";return;
            }
            if (mode === "register" && secret.value !== confirm.value) {
                feedback.textContent=t("两次密码不一致。","The passwords do not match.");confirm.focus();return;
            }
            submit(mode,{username:$("#auth-name").value.trim(),password:secret.value,avatar:avatars.id});
            clearSecrets();
        };
        window.CKReceive = event => {
            if (event.type !== "account") return;
            if (event.providers) {
                CKHost.language = event.language;
                providers = event.providers;
                render();
            }
            if (event.sent) {
                retryAt = Date.now()+60000;
                countdown();
            }
            busy(false);feedback.textContent = event.message || "";
            if (event.sent) code.focus();
            else if (event.providers) $("#auth-name").focus();
            if (event.message) feedback.scrollIntoView({block:"nearest"});
        };
        setInterval(countdown,1000);
        post("ready");
        return;
    }

    const button = $("#account-button"), panel = $("#account-panel");
    const save = $("#avatar-save"), picker = $("#account-avatars");
    let account = null, saving = false, saved = null;
    const avatars = avatarPicker(picker, () => {
        saved = null;
        showDraft();
    });
    function showDraft() {
        draw(panel.querySelector(".profile-avatar"),avatars.id);
        save.disabled = saving || avatars.id === validID(account.avatar);
        picker.disabled = $("#account-switch").disabled = saving;
        const message = $("#avatar-status");
        message.classList.toggle("error",saved === false);
        message.textContent = saving ? t("正在保存…","Saving…") :
            saved === false ? t("无法保存头像，请重试。","Could not save. Try again.") :
            saved ? t("头像已保存","Avatar saved") :
            t("头像仅保存在本机","Avatar stays on this Mac");
    }
    function update() {
        if (!account) return;
        const cloud = account.kind === "cloud", local = account.kind === "local";
        const name = account.name || (cloud ? t("云端账号","Cloud account") : t("离线空间","Offline workspace"));
        const states = {
            synced:t("已同步","Synced"), pending:t("正在同步…","Syncing…"), offline:t("仅保存在本机","Saved locally"),
            conflict:t("同步冲突","Sync conflict"), unavailable:t("同步失败","Sync failed")
        };
        const status = cloud ? states[account.status] : local ? t("本机账号","Local account") : t("登录或注册","Sign in or register");
        button.hidden = false;
        for (const node of document.querySelectorAll("[data-account-name]")) node.textContent = name;
        draw(button.querySelector(".profile-avatar"),account.avatar);
        $("#account-label").textContent = status;
        $("#account-kind").textContent = cloud ? t("云端账号","Cloud account") :
            local ? t("本机账号","Local account") : t("仅保存在本机","Saved locally");
        button.title = name+" · "+status;
        button.classList.toggle("account-warning",cloud && ["offline","unavailable","conflict"].includes(account.status));
        $("#account-description").textContent = account.message || (cloud ? status : local ?
            t("此账号的待办和日程保存在这台 Mac 上。","This account’s tasks and events stay on this Mac.") :
            t("原有数据保留在离线空间，不会自动转入账号。","Existing data stays in the offline workspace and is never moved into an account automatically."));
        $("#account-retry").hidden = !cloud || !["offline","unavailable"].includes(account.status);
        $("#account-conflict").hidden = !cloud || account.status !== "conflict";
        $("#account-switch").textContent = local || cloud ? t("退出并切换账号","Sign out & switch accounts") : t("登录或注册","Sign in or register");
        if (panel.open) {
            avatars.render();
            showDraft();
        }
    }
    window.CKAccounts = {receive(value, avatarSaved) {
        if (!value) return;
        const reset = account?.kind !== value.kind || account?.name !== value.name;
        account = value;
        if (reset) {
            saving = false;
            saved = null;
            if (panel.open) avatars.select(account.avatar);
        } else if (typeof avatarSaved === "boolean") {
            saving = false;
            saved = avatarSaved;
        }
        update();
    }};
    CKHost.onState(update);
    button.onclick=()=>{
        if (!account || $("dialog[open]")) return;
        if (!saving) avatars.select(account.avatar);
        panel.showModal();
    };
    save.onclick=()=>{
        if (saving || avatars.id === validID(account.avatar)) return;
        saving = true;
        saved = null;
        showDraft();
        CKHost.command("accountAvatar",{avatar:avatars.id});
    };
    $("#account-close").onclick=()=>panel.close();
    $("#account-retry").onclick=()=>CKHost.command("cloudRetry");
    $("#account-use-cloud").onclick=()=>{
        if (window.confirm(t("使用云端数据替换本机内容？本机副本将归档。","Replace local data with the cloud copy? A local archive will be kept.")))
            CKHost.command("cloudUseRemote");
    };
    $("#account-use-local").onclick=()=>{
        if (window.confirm(t("确认用本机副本替换当前云端版本？","Replace the current cloud version with this Mac’s copy?")))
            CKHost.command("cloudUseLocal");
    };
    $("#account-switch").onclick=async()=>{
        if (account.kind === "cloud" && account.status !== "synced" &&
            !window.confirm(t("尚未同步的改动会保留在本机。仍要退出吗？","Unsynced changes will stay on this Mac. Sign out anyway?")))return;
        $("#account-switch").disabled=true;
        await CKHost.flush();
        CKHost.command("switchAccount");
    };
})();
