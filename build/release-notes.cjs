"use strict";
const fs = require("node:fs");
const path = require("node:path");
const repo = "JerryPhoenixCKY/CKYTODO";
const base = "https://github.com/" + repo;

function automatic(files, subjects) {
    const areas = [
        [/calendar|schedule/i, "日历与日程", "the calendar"],
        [/widget|DesktopCard/i, "桌面小组件", "the desktop widget"],
        [/voice/i, "语音输入", "voice input"],
        [/trash|CompletedSelection|DeleteConfirmation/i, "任务删除与回收站", "deletion and Trash"],
        [/font|TextScale/i, "字体与字号", "fonts and text sizing"],
        [/UiLang|locale|zh-hant/i, "界面语言", "interface languages"],
        [/theme|personaliz|brand|main\.css$|\.svg$/i, "界面外观", "appearance"],
        [/sidebar|MainWindow|web\/main\.js/i, "主窗口", "the main window"],
        [/preferences|options/i, "设置", "settings"],
        [/editors|task/i, "任务编辑", "task editing"],
        [/model|PlannerFiles|bridge\.js/i, "数据管理", "data management"]
    ];
    const changed = files.filter(f => !/^(?:docs|tests|mac\/tests)\//.test(f));
    const matched = areas.filter(([pattern]) => changed.some(f => pattern.test(f)));
    if (!matched.length) matched.push([null, "应用与安装包", "the app and installers"]);
    const labels = i => matched.map(row => row[i]).slice(0, 4);
    const topics = new Intl.ListFormat("en").format(labels(2));
    const commits = subjects.filter(s => !/^(merge |release v?\d)|https?:\/\/|@/i.test(s))
        .map(s => s.replace(/[^\p{L}\p{M}\p{N}.,，。()（）+-]+/gu, " ").trim().slice(0, 140))
        .filter(Boolean);
    return {
        title: "Windows & macOS",
        zh: {summary: `本次更新涉及${labels(1).join("、")}。`},
        en: {summary: `This release includes changes to ${topics}.`},
        commits: [...new Set(commits)].slice(0, 5)
    };
}

function renderNotes({version, previous, date, runId, subjects = [], files = [], root}) {
    if (![version, previous].every(v => /^\d+\.\d+\.\d+$/.test(v)) || !/^\d+$/.test(runId)
        || !/^\d{4}-\d{2}-\d{2}$/.test(date) || new Date(date).toISOString().slice(0, 10) !== date)
        throw Error("Invalid release version, date or run ID");
    const tag = "v" + version;
    const notesPath = path.join(root, "docs/releases", version + ".json");
    const notes = fs.existsSync(notesPath) ? JSON.parse(fs.readFileSync(notesPath, "utf8")) : automatic(files, subjects);
    const run = `${base}/actions/runs/${runId}`;
    const download = `${base}/releases/download/${tag}/`;
    const link = `${base}/releases/tag/${tag}`;
    const body = [
        `[Windows MSI](${download}CKYTODO-Setup.msi) · [Mac · Apple Silicon DMG](${download}CKYTODO-macOS-arm64.dmg) · [Windows EXE](${download}CKYTODO.exe) · [SHA-256](${download}SHA256SUMS.txt)`
    ];

    function guide(lang) {
        const zh = lang === "zh";
        const file = zh ? "README.md" : "README.en.md";
        const {summary, details = []} = notes[lang];
        if (!summary?.trim() || /[\r\n|]/.test(summary)) throw Error("Expected a single table-safe summary for " + lang);
        body.push(zh ? "## 更新说明" : "## What's new", summary);
        if (details.length) body.push(details.map(item => "- " + item).join("\n"));
        if (notes.images?.length) body.push(notes.images.map(image => {
            const name = `${image.stem}${zh ? "" : "-en"}.png`;
            if (!/^[\w-]+\.png$/.test(name) || !fs.existsSync(path.join(root, "docs/screenshots", name)))
                throw Error("Missing release image " + name);
            return `[${image[lang]}](https://raw.githubusercontent.com/${repo}/${tag}/docs/screenshots/${name})`;
        }).join(" · "));

        const source = fs.readFileSync(path.join(root, file), "utf8");
        const eol = source.match(/\r?\n/)?.[0] ?? "\n";
        const lines = source.split(/\r?\n/);
        const end = lines.indexOf("</details>");
        let header = lines.slice(0, end).join("\n");
        function update(pattern, value) {
            if (!pattern.test(header)) throw Error(file + " is missing " + pattern);
            header = header.replace(pattern, () => value);
        }
        update(/\*\*v\d+\.\d+\.\d+\*\*/, `**${tag}**`);
        update(/\/releases\/tag\/v\d+\.\d+\.\d+/, "/releases/tag/" + tag);
        update(/\/actions\/runs\/\d+/, "/actions/runs/" + runId);
        update(/\/releases\/download\/v\d+\.\d+\.\d+\//g, "/releases/download/" + tag + "/");
        update(/CKYTODO-macOS-[\w-]+\.dmg/g, "CKYTODO-macOS-arm64.dmg");
        update(/^\*\*(?:v[\d.]+ 更新|New in [\d.]+)\*\*.*$/m, (zh ? `**${tag} 更新**` : `**New in ${version}**`) + "　" + summary);

        const table = lines.findIndex(l => l.startsWith(zh ? "| 日期 | 公开版本 |" : "| Date | Release |"));
        if (end < 0 || table < end) throw Error("Missing README section in " + file);
        let row = table + 2;
        while (lines[row]?.startsWith("|") && !lines[row].includes(`[${tag}](${link})`)) row++;
        const day = zh ? date : new Date(date).toLocaleDateString("en-US", {dateStyle:"medium", timeZone:"UTC"});
        lines.splice(row, lines[row]?.startsWith("|") ? 1 : 0, `| ${day} | [${tag}](${link}) | ${summary} |`);
        return header.split("\n").concat(lines.slice(end)).join(eol);
    }

    const zh = guide("zh"), en = guide("en");
    if (notes.commits?.length) body.push("### 提交摘要 · Commits", notes.commits.map(c => "- \`" + c + "\`").join("\n"));
    body.push(`[中文版](${base}/blob/${tag}/README.md) · [English guide](${base}/blob/${tag}/README.en.md) · [构建与测试 · Build and tests](${run}) · [完整变更 · Compare](${base}/compare/v${previous}...${tag})`);
    return {zh, en, title: `CKYTODO ${tag} · ${notes.title}`, body: body.join("\n\n") + "\n"};
}

module.exports = {renderNotes};
