"use strict";
const fs = require("node:fs");
const path = require("node:path");
const {test} = require("node:test");
const assert = require("node:assert/strict");
const {plan,stamp} = require("../build/release.cjs");
const update = (files,versions=["1.24.1"]) => plan("1.24.1",versions,"43","43",files);

test("Only shipping changes trigger a new release, even on dispatch", () => {
    assert.equal(update([]),null);
    assert.equal(update(["README.md","README.en.md","docs/screenshots/today.png","mac/tests/smoke.js",
        "build/release.cjs","tests/ButtonMotion.cs",".github/workflows/macos.yml"]),null);
    for (const source of ["MainWindow.cs","mac/web/main.css","mac/native/Voice.swift","assets/CKYTODO.ico",
        "third_party/fonts/SpaceMono-Bold.ttf","build/installer.wxs","build/build.ps1"]) {
        assert.deepEqual(update([source]), {previous:"1.24.1",version:"1.24.2",build:"44"});
    }
});

test("Use a single explicit higher version, never downgrade or publish mismatched versions", () => {
    const changes = ["Planner.cs"];
    assert.equal(update(changes,["1.24.1","1.25.0"]).version,"1.25.0");
    assert.equal(plan("1.23.0",["1.24.1"],41,43,changes).build,"43");
    for(const versions of [["1.2.3"],["1.25.0","1.26.0"],["1.24.2\nmain"],["1.2.90000"]])
        assert.throws(()=>update(changes,versions));
});

test("Stamp all metadata before building while preserving other source", () => {
    const sources = new Map(["Planner.cs","build/app.manifest","mac/Info.plist"].map(file=>
        [file,fs.readFileSync(path.join(__dirname,"..",file),"utf8")]));
    const apply = () => stamp("2.30.4","123",file=>sources.get(file),(file,data)=>sources.set(file,data));
    apply();
    assert.equal(sources.get("Planner.cs").match(/Version\("2\.30\.4\.0"\)/g).length,2);
    assert.match(sources.get("build/app.manifest"),/version="2\.30\.4\.0"/);
    assert.match(sources.get("mac/Info.plist"),/CFBundleShortVersionString<\/key><string>2\.30\.4<\/string>/);
    assert.match(sources.get("mac/Info.plist"),/CFBundleVersion<\/key><string>123<\/string>/);
    const stamped = new Map(sources);
    apply();
    assert.deepEqual(sources,stamped);
});
