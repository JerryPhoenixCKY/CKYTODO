"use strict";
const {test} = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const fs = require("node:fs");
const {renderNotes} = require("../build/release-notes.cjs");
const root = path.resolve(__dirname, "..");
const release = {root, version:"1.24.1", previous:"1.23.0", date:"2026-12-20", runId:"123456789012345678"};
const read = name => fs.readFileSync(path.join(root, name), "utf8");

test("Versioned downloads, bilingual notes and tag-pinned screenshots", () => {
    const {zh, en, title, body} = renderNotes(release);
    assert.match(title, /v1\.24\.1.*Arcade.*墨白/);
    assert.match(body, /设置 → 个性化 → 主题色/);
    assert.match(body, /Settings → Personalize → Color theme/);
    assert.ok(body.includes("/compare/v1.23.0...v1.24.1"));
    assert.equal(body.match(/https:\/\/raw\.githubusercontent\.com\/JerryPhoenixCKY\/CKYTODO\/v1\.24\.1\/docs\/screenshots\/(?:theme|widget)-(?:arcade|mono)(?:-en)?\.png/g).length, 8);
    for (const md of [zh, en]) {
        const header = md.split("</details>")[0];
        assert.ok(header.includes("**v1.24.1**") && header.includes("/actions/runs/" + release.runId));
        assert.ok(header.includes("/releases/tag/v1.24.1"));
        for (const name of ["CKYTODO.exe", "CKYTODO-Setup.msi", "CKYTODO-macOS-arm64.dmg", "SHA256SUMS.txt"]) {
            const url = "https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.24.1/" + name;
            assert.equal(header.split(url).length, 3);
            assert.ok(body.includes(url));
        }
        assert.ok(md.includes("[v1.23.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.23.0)"));
    }
    assert.ok(zh.includes("| 2026-12-20 | [v1.24.1]"));
    assert.ok(en.includes("| Dec 20, 2026 | [v1.24.1]"));
});

test("The Apple Silicon download matches the only Mac package in CI and in both guides", () => {
    const result=renderNotes({...release,version:"1.25.1",previous:"1.25.0"});
    for (const md of [result.zh, result.en]) {
        const current=md.split("</details>")[0];
        assert.equal(current.split("/download/v1.25.1/CKYTODO-macOS-arm64.dmg").length,3);
        assert.ok(current.includes("shasum -a 256 CKYTODO-macOS-arm64.dmg"));
        assert.ok(current.includes("Apple Silicon"));
    }
    const pipeline=read(".github/workflows/macos.yml");
    assert.doesNotMatch(pipeline,/macos-\d+-intel|x86_64|matrix\.arch|release\/mac\/\*\.dmg/);
    for(const file of ["build/publish.sh","mac/package.sh",".github/workflows/macos.yml"]){
        assert.ok(read(file).includes("CKYTODO-macOS-arm64.dmg"), file);
    }
});

test("Automatic notes, safe subjects, history, retries and line endings", t => {
    const docs = new Map(["README.md", "README.en.md"].map((file, i) =>
        [path.join(root, file), read(file).replace(/\r?\n/g, i ? "\n" : "\r\n")]));
    docs.set(path.join(root, "README.en.md"), docs.get(path.join(root, "README.en.md")) + "\r\n");
    const original = fs.readFileSync;
    t.mock.method(fs, "readFileSync", (file, ...args) => docs.get(file) ?? original(file, ...args));
    const options = {...release, version:"998.2.1", previous:"1.24.1",
        files:["CalendarPage.cs", "mac/web/widget.css", "tests/VoiceDraftChecks.cs"],
        subjects:["Fix widget weekend layout", "Fix widget weekend layout", "notify @everyone",
            "`[link](https://example.net)", "one\n## header | HTML <img src=x>"]};
    const result = renderNotes(options);
    assert.match(result.zh, /日历与日程、桌面小组件/);
    assert.match(result.en, /the calendar and the desktop widget/);
    assert.doesNotMatch(result.body, /@everyone|example\.net|## header|<img|语音输入/);
    assert.equal(result.body.split("Fix widget weekend layout").length, 2);
    assert.ok(result.body.includes("/compare/v1.24.1...v998.2.1"));
    assert.doesNotMatch(result.zh, /(?<!\r)\n/);
    assert.doesNotMatch(result.en, /\r/);
    for (const [file, md] of [["README.md", result.zh], ["README.en.md", result.en]]) {
        assert.equal(md.match(/^\| .* \| \[v998\.2\.1\]/gm).length, 1);
        assert.equal(md.split("</details>")[1], read(file).split("</details>")[1]);
        docs.set(path.join(root, file), md);
    }
    assert.deepEqual(renderNotes(options), result);
    assert.throws(() => renderNotes({...options,version:"../bad"}));
    assert.throws(() => renderNotes({...options,runId:"123/evil"}));
});
