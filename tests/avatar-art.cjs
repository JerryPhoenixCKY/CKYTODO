"use strict";
const {test} = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");

// Windows consumes the JSON payload as an embedded resource without running JS.
const source = fs.readFileSync(path.join(__dirname, "../mac/web/avatar-art.js"), "utf8").trim();
const prefix = "window.CKAvatars = ";
assert.ok(source.startsWith(prefix) && source.endsWith(";"));
const {items, palette} = JSON.parse(source.slice(prefix.length, -1));

test("Saved avatar IDs still identify their original characters in the expanded gallery", () => {
    assert.equal(items.length, 24);
    assert.deepEqual(items.slice(0, 6).map(item => item.name[2]),
        ["Cat", "Frog", "Bear", "Robot", "Bunny", "Chick"]);
    for (let language = 0; language < 3; language++) {
        const labels = items.map(item => item.name[language].trim());
        assert.ok(labels.every(Boolean));
        assert.equal(new Set(labels).size, items.length);
    }
});

test("All portraits are distinct, opaque 24px sprites with valid palette references", () => {
    for (const [symbol, color] of Object.entries(palette)) {
        assert.match(symbol, /^[!-~]$/);
        assert.match(color, /^#[0-9A-F]{6}$/);
    }
    const outlines = new Set();
    for (const {name, pixels} of items) {
        assert.equal(pixels.length, 24, name[2]);
        for (const row of pixels) {
            assert.equal(row.length, 24, name[2]);
            for (const symbol of row) assert.ok(palette[symbol], name[2] + " unknown pixel " + symbol);
        }
        const mask = pixels.join("").replace(/[^#]/g, ".");
        assert.ok(mask.includes("#"), name[2]);
        assert.ok(!outlines.has(mask), name[2] + " repeats another portrait's outline");
        outlines.add(mask);
    }
});
