"use strict";
const {test}=require("node:test");
const assert=require("node:assert/strict");
const config=require("../../assets/accounts.json");

function valid(c) {
    const allowed=["google","apple","custom:wechat","facebook","phone"];
    if (Object.keys(c).sort().join()!=="providers,publishableKey,url" ||
        !Array.isArray(c.providers) || c.providers.some(id=>!allowed.includes(id)) ||
        new Set(c.providers).size!==c.providers.length) return false;
    if (!c.providers.length) return c.url==="" && c.publishableKey==="";
    return typeof c.url==="string" && /^https:\/\/[a-z0-9.-]+\.[a-z]+\/?$/i.test(c.url) &&
        typeof c.publishableKey==="string" && /^sb_publishable_[a-zA-Z0-9_-]{10,}$/.test(c.publishableKey);
}
test("The packaged account service may contain only public configuration",()=>{
    assert.ok(valid(config),"Provide a public HTTPS project origin, a publishable key and enabled provider IDs, or leave all three empty");
    const ready={providers:["google","custom:wechat"],url:"https://example.supabase.co",publishableKey:"sb_publishable_abcdefghijkl"};
    assert.ok(valid(ready));
    for(const patch of [{url:"http://localhost"},{url:"https://test.invalid/?key=x"},
        {publishableKey:"sb_secret_example"},{providers:["wechat"]},{secret:"x"},{providers:["apple","apple"]}])
        assert.ok(!valid({...ready,...patch}));
});
