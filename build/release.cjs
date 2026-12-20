"use strict";
const fs = require("node:fs");
const path = require("node:path");
const {execFileSync} = require("node:child_process");
const root = path.resolve(__dirname, "..");
const git = (...args) => execFileSync("git", args, {cwd:root, encoding:"utf8"}).trim();
const read = file => fs.readFileSync(path.join(root,file), "utf8");
const write = (file,data) => fs.writeFileSync(path.join(root,file), data);
const buildField = /(<key>CFBundleVersion<\/key>\s*<string>)(\d+)(<\/string>)/;
const fields = [
    ["Planner.cs", /(AssemblyVersion\(")([\d.]+)(\.0"\))/],
    ["Planner.cs", /(AssemblyFileVersion\(")([\d.]+)(\.0"\))/],
    ["build/app.manifest", /(<assemblyIdentity name="CKYTODO.Planner" version=")([\d.]+)(\.0")/],
    ["mac/Info.plist", /(<key>CFBundleShortVersionString<\/key>\s*<string>)([\d.]+)(<\/string>)/]
];
function number(version) {
    if (!/^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$/.test(version)) throw Error("Invalid release version");
    const [a,b,c] = version.split(".").map(Number);
    if (a>255 || b>255 || c>65534) throw Error("Version exceeds Windows package limits");
    return (a*256+b)*65536+c;
}
function plan(previous, versions, previousBuild, build, files) {
    const base = number(previous);
    const ahead = [...new Set(versions.filter(v => number(v)>base))];
    if (ahead.length>1 || versions.some(v=>number(v)<base)) throw Error("Inconsistent or older source versions");
    if (!files.some(f=>/^(?:[^/]+\.cs$|assets\/|third_party\/|mac\/(?!tests\/)|build\/(?:app\.manifest|installer\.wxs|FrameworkTarget\.cs|build\.ps1|package\.ps1)$)/.test(f))) return null;
    const version = ahead[0] || previous.replace(/\d+$/, patch=>String(Number(patch)+1));
    number(version);
    const macBuild = Math.max(Number(previousBuild)+1,Number(build));
    if (!Number.isSafeInteger(macBuild) || macBuild<1) throw Error("Invalid Mac build number");
    return {previous,version,build:String(macBuild)};
}
function stamp(version,build,load=read,save=write) {
    number(version);
    if (!/^[1-9]\d*$/.test(build)) throw Error("Invalid Mac build number");
    for (const [file,pattern,value=version] of [...fields,["mac/Info.plist",buildField,build]]) {
        const from = load(file);
        if (!pattern.test(from)) throw Error("Missing version field in "+file);
        const to = from.replace(pattern,(_,prefix,old,suffix)=>prefix+value+suffix);
        if (to!==from) save(file,to);
    }
}
function changes(previous) {
    number(previous);
    const range = "v"+previous+"..HEAD";
    return {
        files:git("diff","--name-only","-z",range).split("\0").filter(Boolean),
        subjects:git("log","--no-merges","--format=%s",range).split("\n").filter(Boolean)
    };
}
function main(command) {
    const {VERSION,MAC_BUILD,PREVIOUS,GITHUB_OUTPUT,GITHUB_RUN_ID,RUNNER_TEMP} = process.env;
    if (command==="plan") {
        const {files} = changes(PREVIOUS);
        const old = git("show","v"+PREVIOUS+":mac/Info.plist").match(buildField)[2];
        const versions = fields.map(([file,re])=>read(file).match(re)[2]);
        const result = plan(PREVIOUS,versions,old,read("mac/Info.plist").match(buildField)[2],files);
        if (!result) return console.log("No changes to the shipped application.");
        console.log(result);
        for (const [key,value] of Object.entries(result)) fs.appendFileSync(GITHUB_OUTPUT,key+"="+value+"\n");
        return;
    }
    if (command!=="stamp" && command!=="prepare") throw Error("Expected plan, stamp or prepare");
    stamp(VERSION, MAC_BUILD);
    if (command==="stamp") return;
    const {renderNotes} = require("./release-notes.cjs");
    const date = git("log","-1","--format=%cs");
    const notes = renderNotes({root,version:VERSION,previous:PREVIOUS,runId:GITHUB_RUN_ID,date,...changes(PREVIOUS)});
    write("README.md",notes.zh);
    write("README.en.md",notes.en);
    fs.writeFileSync(path.join(RUNNER_TEMP,"title.txt"),notes.title);
    fs.writeFileSync(path.join(RUNNER_TEMP,"notes.md"),notes.body);
}
if (require.main===module) main(process.argv[2]);
module.exports = {number,plan,stamp};
