(() => {
    "use strict";
    const $ = selector => document.querySelector(selector);
    const {t} = window.CKLocale;
    const colors = ["#BDA2FF","#72E3BF","#FFB068","#84CFFF","#FFA7C3","#FFE56B"];
    const art = [
        ".#......#./.##....##./.#o####o#./.#oooooo#./#oooooooo#/#oo#oo#oo#/#oooooooo#/#o+o##o+o#/.#oooooo#./..######..",
        "..##..##../.#oo##oo#./.#o#oo#o#./.#oooooo#./#oooooooo#/#o#oooo#o#/#oo####oo#/#oooooooo#/.#oooooo#./..######..",
        ".##....##./#oo####oo#/#o#oooo#o#/.#oooooo#./#oooooooo#/#oo#oo#oo#/#ooo++ooo#/#ooo##ooo#/.#oooooo#./..######..",
        "....##..../....##..../..######../.#oooooo#./#o######o#/#o#o##o#o#/#o######o#/.#oooooo#./.#oo++oo#./..######..",
        "..##..##../.#oo##oo#./.#o+##+o#./.#o+##+o#./.#oooooo#./#oooooooo#/#oo#oo#oo#/#o+o##o+o#/.#oooooo#./..######..",
        "....##..../...#+#..../..######../.#oooooo#./#oooooooo#/#oo#oo#oo#/#ooo++ooo#/#ooo++ooo#/.#oooooo#./..######.."
    ];
    function draw(canvas, index) {
        const id = Number.isInteger(index) && art[index] ? index : 0;
        canvas.width = canvas.height = 12;
        const c = canvas.getContext("2d");
        c.fillStyle = colors[id]; c.fillRect(0,0,12,12);
        art[id].split("/").forEach((line,y) => [...line].forEach((p,x) => {
            if (p === ".") return;
            c.fillStyle = ({"#":"#281735",o:"#FFFCF7","+":"#FF8462"})[p];
            c.fillRect(x+1,y+1,1,1);
        }));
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
        let mode = "login", avatar = 0, providers = [], waiting = true, retryAt = 0;
        const form = $("#auth-form"), feedback = $("#auth-status");
        window.CKHost = {language:"zh"};
        const post = (kind, data = {}) => window.webkit.messageHandlers.cky.postMessage({
            type:"account", kind, language:CKHost.language, ...data
        });
        const secret = $("#auth-password"), confirm = $("#auth-confirm"), number = $("#auth-number"), code = $("#auth-code");
        function countdown() {
            const seconds = Math.ceil((retryAt-Date.now())/1000), send = $("#auth-send");
            send.disabled = seconds > 0;
            send.textContent = seconds > 0 ? seconds+" s" : t("发送验证码","Send code");
        }
        function render() {
            CKLocale.apply();
            $("#auth-language").value = CKHost.language;
            const signup = mode === "register", phone = mode === "phone";
            $("#local-fields").hidden = phone;
            $("#auth-avatars").hidden = !signup;
            $("#auth-confirm-label").hidden = !signup;
            $("#auth-name").disabled = secret.disabled = phone;
            secret.autocomplete = signup ? "new-password" : "current-password";
            confirm.disabled = !signup;
            $("#phone-fields").hidden = !phone;
            code.disabled = number.disabled = !phone;
            for (const button of document.querySelectorAll("[data-mode]")) button.ariaPressed = String(mode === button.dataset.mode);
            for (const button of document.querySelectorAll("[data-provider]")) {
                button.disabled = !providers.includes(button.dataset.provider);
                button.ariaPressed = String(phone && button.dataset.provider === "phone");
            }
            for (const button of document.querySelectorAll("[data-avatar]")) {
                button.ariaPressed = String(Number(button.dataset.avatar) === avatar);
                button.setAttribute("aria-label",t("头像","Avatar")+" "+(Number(button.dataset.avatar)+1));
            }
            $("#auth-submit").textContent = signup ? t("创建账号","Create account") : t("登录","Sign in");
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
            mode = next; secret.value = confirm.value = code.value = feedback.textContent = "";
            render(); (mode === "phone" ? number : $("#auth-name")).focus();
        }
        art.forEach((_,id) => {
            const btn = document.createElement("button"), canvas = document.createElement("canvas");
            draw(canvas,id);btn.type="button";btn.dataset.avatar = String(id);btn.append(canvas);
            btn.onclick = () => {avatar = id;render();};
            $("#auth-avatars").append(btn);
        });
        $("#auth-language").onchange = e => { CKHost.language = e.target.value; feedback.textContent=""; render(); };
        for (const btn of document.querySelectorAll("[data-mode]")) btn.onclick = () => setMode(btn.dataset.mode);
        for (const btn of document.querySelectorAll("[data-provider]")) btn.onclick = () => {
            if (btn.dataset.provider === "phone") setMode("phone");
            else {
                secret.value = confirm.value = code.value = "";
                submit("oauth",{provider:btn.dataset.provider});
            }
        };
        const phoneNumber = () => number.value.replace(/[\s()-]/g,"");
        $("#auth-send").onclick = () => {
            if (number.reportValidity()) submit("code",{phone:phoneNumber()});
        };
        $("#auth-offline").onclick = () => { secret.value = confirm.value = code.value = ""; submit("offline"); };
        $("#auth-cancel").onclick = () => post("cancel");
        form.onsubmit = e => {
            e.preventDefault();
            if (mode === "phone") {
                submit("phone",{phone:phoneNumber(),code:code.value.trim()});code.value="";return;
            }
            if (mode === "register" && secret.value !== confirm.value) {
                feedback.textContent=t("两次密码不一致。","The passwords do not match.");confirm.focus();return;
            }
            submit(mode,{username:$("#auth-name").value.trim(),password:secret.value,avatar});
            secret.value = confirm.value = "";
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
        };
        setInterval(countdown,1000);
        post("ready");
        return;
    }

    const button = $("#account-button"), panel = $("#account-panel");
    let account = null;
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
        for (const canvas of document.querySelectorAll(".profile-avatar")) draw(canvas,account.avatar);
        $("#account-label").textContent = status;
        button.title = name+" · "+status;
        button.classList.toggle("account-warning",cloud && ["offline","unavailable","conflict"].includes(account.status));
        $("#account-description").textContent = account.message || (cloud ? status : local ?
            t("此账号的待办和日程保存在这台 Mac 上。","This account’s tasks and events stay on this Mac.") :
            t("原有数据保留在离线空间，不会自动转入账号。","Existing data stays in the offline workspace and is never moved into an account automatically."));
        $("#account-retry").hidden = !cloud || !["offline","unavailable"].includes(account.status);
        $("#account-conflict").hidden = !cloud || account.status !== "conflict";
        $("#account-switch").textContent = local || cloud ? t("退出并切换账号","Sign out & switch accounts") : t("登录或注册","Sign in or register");
        $("#account-switch").disabled = false;
    }
    window.CKAccounts = {receive(value) {account=value;update();}};
    CKHost.onState(update);
    button.onclick=()=>{ if (!$("dialog[open]")) panel.showModal(); };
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
