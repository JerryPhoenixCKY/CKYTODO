"use strict";
const assert = require("node:assert/strict");
const {createHash} = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const {sources, faces, noticeSha256} = require("../../third_party/fonts/manifest.json");
const folder = path.resolve(__dirname, "../../third_party/fonts");
const read = file => fs.readFileSync(path.join(folder, file));
const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
const font = file => /\.(?:ttf|otf|ttc|otc|woff2?|dfont)$/i.test(file);
const files = Object.keys(faces).sort();
assert.equal(files.length, 6);
assert.deepEqual(fs.readdirSync(folder).filter(font).sort(), files);
for (const [file, hash] of Object.entries(noticeSha256)) assert.equal(sha256(read(file)), hash, file);

// WPF groups Medium and SemiBold by typographic family (name 16), not legacy family (1).
function checkFace(file, data, source, weight) {
    const tables = {};
    for (let i = 0, p = 12; i < data.readUInt16BE(4); i++, p += 16)
        tables[data.toString("ascii", p, p+4)] = data.subarray(data.readUInt32BE(p+8));
    const names = {}, name = tables.name;
    for (let i = 0, p = 6; i < name.readUInt16BE(2); i++, p += 12) {
        if (name.readUInt16BE(p) !== 3) continue; // Windows
        const start = name.readUInt16BE(4) + name.readUInt16BE(p+10);
        names[name.readUInt16BE(p+6)] = new TextDecoder("utf-16be").decode(name.subarray(start, start+name.readUInt16BE(p+8)));
    }
    assert.equal(names[16] || names[1], source.family, file);
    assert.equal(names[6]+".ttf", file);
    assert.equal(names[5].split(";")[0], "Version "+source.version);
    assert.equal(tables.fvar, undefined, file+" must be static");
    assert.equal(tables["OS/2"].readUInt16BE(4), weight, file);
    assert.equal(tables["OS/2"].readUInt16BE(62) & 0x61, weight === 700 ? 32 : 64, file);
    assert.equal(tables.head.readUInt16BE(44) & 3, weight === 700 ? 1 : 0, file);
}

for (const file of files) {
    const data = read(file), face = faces[file], source = sources[face.source];
    assert.match(source.gitBlob, /^[a-f0-9]{40}$/);
    if (source.generator) assert.equal(sha256(data), face.sha256, file);
    else {
        assert.equal(path.basename(source.path), file);
        const blob = createHash("sha1").update("blob "+data.length+"\0").update(data);
        assert.equal(blob.digest("hex"), source.gitBlob, file);
    }
    checkFace(file, data, source, face.wght);
}

const resources = process.argv[2];
if (resources) {
    for (const file of ["account-sky.png", "avatar-art.js"])
        assert.deepEqual(fs.readFileSync(path.join(resources, "web", file)),
            fs.readFileSync(path.join(__dirname, "../../mac/web", file)), file);
    const bundled = fs.readdirSync(resources, {recursive:true}).filter(font).sort();
    assert.deepEqual(bundled, files.map(file => path.join("web", "fonts", file)));
    for (const file of bundled) assert.ok(fs.readFileSync(path.join(resources, file)).equals(read(path.basename(file))), file);
    for (const [file, hash] of Object.entries(noticeSha256))
        assert.equal(sha256(fs.readFileSync(path.join(resources, path.basename(file)))), hash, file);
}
console.log("PASS  Font provenance, static weights and notices"+(resources ? " in Mac resources" : ""));
