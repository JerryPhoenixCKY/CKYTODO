// Only localize authored labels. Task text, imported events and renamed lists
// must remain literal even when their titles match a UI string.
(() => {
    "use strict";
    const english = () => window.CKHost?.state?.options?.language === "en";
    const t = (zh, en) => english() ? en : zh;
    const monthNames = ["Jan","Feb","Mar","Apr","May","Jun","Jul","Aug","Sep","Oct","Nov","Dec"];
    const dayNames = ["Sunday","Monday","Tuesday","Wednesday","Thursday","Friday","Saturday"];
    const week = "日一二三四五六";
    const builtIns = new Map([
        ["inbox",["收集箱","Inbox"]], ["work",["工作","Work"]],
        ["study",["学习","Study"]], ["life",["生活","Life"]]
    ]);
    function listName(list) {
        const names = builtIns.get(list?.id);
        return names && list.title === names[0] ? t(...names) : list?.title;
    }
    function weekday(n, width = "long") {
        if (english()) return width === "long" ? dayNames[n] : dayNames[n].slice(0, width === "short" ? 3 : 2);
        return (width === "long" ? "星期" : width === "short" ? "周" : "") + week[n];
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
        const language=t("zh-Hans","en");
        if (language===current) return false;
        current=language;
        document.documentElement.lang=language;
        shell.forEach(update=>update());
        return true;
    }
    window.CKLocale = {get en(){return english();},t,apply,listName,weekday,monthName,monthYear,date,plural};
})();
