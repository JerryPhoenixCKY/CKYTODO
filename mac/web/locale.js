// Only localize authored labels. Task text, imported events and renamed lists
// must remain literal even when their titles match a UI string.
(() => {
    "use strict";
    const language = () => window.CKHost?.language ?? "zh";
    const english = () => language() === "en";
    const {phrases, from, to} = window.CKTraditional;
    const characters = new Map(Array.from(from, (ch, i) => [ch, to[i]]));
    const words = Object.keys(phrases).sort((a,b) => b.length - a.length);
    const alternatives = words.map(word => word.replace(/[.*+?^${}()|[\]\\]/g, "\\$&"));
    const pattern = new RegExp(alternatives.join("|") + "|[" + from + "]", "gu");
    const traditional = label => label.replace(pattern, part => phrases[part] ?? characters.get(part) ?? part);
    function t(zh, en, ...values) {
        const label = english() ? en : language() === "zh-Hant" ? traditional(zh) : zh;
        // Substitute user data only after translating authored text.
        return values.length ? label.replace(/\{(\d+)\}/g, (_,i) => values[i]) : label;
    }
    const monthNames = ["Jan","Feb","Mar","Apr","May","Jun","Jul","Aug","Sep","Oct","Nov","Dec"];
    const dayNames = ["Sunday","Monday","Tuesday","Wednesday","Thursday","Friday","Saturday"];
    const week = "日一二三四五六";
    const builtIns = new Map([
        ["inbox",["收集箱","Inbox"]], ["work",["工作","Work"]],
        ["study",["学习","Study"]], ["life",["生活","Life"]]
    ]);
    function defaultNames(list) {
        const names = builtIns.get(list?.id);
        return names && list.title === names[0] ? names : null;
    }
    function listName(list) {
        const names = defaultNames(list);
        return names ? t(...names) : list?.title;
    }
    function spokenList(lists, spoken) {
        const candidates = key => lists.filter(list => {
            const defaults = defaultNames(list);
            const names = defaults ? [...defaults, traditional(defaults[0])] : [list.title];
            return names.some(name => name.trim().toLowerCase() === key);
        });
        // A custom list can itself be named "Study list" or "工作清單".
        const key = spoken.trim().toLowerCase();
        const exact = candidates(key);
        if (exact.length) return exact.length === 1 ? exact[0] : null;
        const shorter = key.replace(/(?:\s+list|清[单單])$/u, "").trim();
        if (!shorter || shorter === key) return null;
        const matches = candidates(shorter);
        return matches.length === 1 ? matches[0] : null;
    }
    function weekday(n, width = "long") {
        if (english()) return width === "long" ? dayNames[n] : dayNames[n].slice(0, width === "short" ? 3 : 2);
        return (width === "long" ? "星期" : width === "short" ? t("周","") : "") + week[n];
    }
    const monthName = key => monthNames[Number(key.slice(5,7))-1];
    function monthYear(key) {
        const year = Number(key.slice(0,4));
        return t(year+"年"+Number(key.slice(5,7))+"月", monthName(key)+" "+year);
    }
    function date(key, includeYear = false) {
        if (!key) return "";
        const year = Number(key.slice(0,4)), day = Number(key.slice(8,10));
        return t((includeYear ? year+"年" : "")+Number(key.slice(5,7))+"月"+day+"日",
            monthName(key)+" "+day+(includeYear ? ", "+year : ""));
    }
    function plural(n,singular,many=singular+"s") { return n+" "+(n===1?singular:many); }

    // Capture the static document before the first render. Do not walk live
    // task or event nodes, or replace inputs when switching languages.
    const shell = [];
    for (const attr of ["text", "aria-label", "title", "placeholder"]) {
        const name = "data-en-"+attr;
        for (const node of document.querySelectorAll("["+name+"]")) {
            const zh = attr === "text" ? node.textContent : node.getAttribute(attr);
            const en = node.getAttribute(name);
            shell.push(() => {
                if (attr === "text") node.textContent=t(zh,en);
                else node.setAttribute(attr,t(zh,en));
            });
        }
    }
    let current;
    function apply() {
        const tag=language() === "zh" ? "zh-Hans" : language();
        if (tag===current) return false;
        current=tag;
        document.documentElement.lang=tag;
        shell.forEach(update=>update());
        return true;
    }
    window.CKLocale = {get en(){return english();},t,apply,listName,spokenList,weekday,monthName,monthYear,date,plural};
})();
