// Run with Node.js 22+ and Edge or Chrome. The test uses a fresh profile and a temporary data store.
(()=>{
    "use strict";
    const assert=require("node:assert/strict"),fs=require("node:fs"),os=require("node:os");
    const path=require("node:path"),{pathToFileURL}=require("node:url"),{spawn}=require("node:child_process");
    const browser=[process.env.CKY_TEST_BROWSER,
        path.join(process.env["ProgramFiles(x86)"]||"","Microsoft","Edge","Application","msedge.exe"),
        "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome","/usr/bin/google-chrome","/usr/bin/chromium"].find(x=>x&&fs.existsSync(x));
    if(!browser)throw new Error("Set CKY_TEST_BROWSER to a Chromium-based browser executable.");
    const repo=path.resolve(__dirname,"../.."),dir=fs.mkdtempSync(path.join(os.tmpdir(),"cky-mac-view-"));
    const web=path.join(dir,"web"),profile=path.join(dir,"profile");
    fs.cpSync(path.join(repo,"mac/web"),web,{recursive:true});fs.copyFileSync(path.join(repo,"assets/CKYTODO.png"),path.join(web,"icon.png"));
    fs.cpSync(path.join(repo,"third_party/fonts"),path.join(web,"fonts"),{recursive:true});
    const child=spawn(browser,["--headless=new","--disable-gpu","--no-first-run","--no-default-browser-check","--disable-component-update","--disable-background-networking",
        "--disable-background-timer-throttling","--remote-debugging-port=0","--user-data-dir="+profile,"about:blank"],
        {stdio:"ignore",windowsHide:true,env:{...process.env,TMP:dir,TEMP:dir,TMPDIR:dir}});
    let xml=null,revision=0,failNext=false, timetable="", failFeed=false;
    const pages=[],exception=[],commands=[],accountCalls=[];
    const offline={kind:"offline",name:"",avatar:0};
    const fontBytes=fs.readFileSync(path.join(web,"fonts","SpaceMono-Regular.ttf"));
    const fontId=require("node:crypto").createHash("sha256").update(fontBytes).digest("hex");
    const fonts={type:"fontCatalog",selected:{},installed:["Arial","Courier New"],imported:{}};
    const delay=ms=>new Promise(resolve=>setTimeout(resolve,ms));
    async function until(fn,desc){
        for(let i=0;i<150;i++){if(await fn())return;await delay(40);}
        throw new Error("Timed out: "+desc+(exception.length?"; "+exception.join("\n"):""));
    }
    async function page(port,file) {
        const target=await (await fetch(`http://127.0.0.1:${port}/json/new?about:blank`,{method:"PUT"})).json();
        const ws=new WebSocket(target.webSocketDebuggerUrl),pending=new Map();let id=0;
        await new Promise((resolve,reject)=>{ws.onopen=resolve;ws.onerror=reject;});
        function send(method,params={}){return new Promise((resolve,reject)=>{pending.set(++id,{resolve,reject});ws.send(JSON.stringify({id,method,params}));});}
        async function js(expression){
            const result=await send("Runtime.evaluate",{expression,awaitPromise:true,returnByValue:true,userGesture:true});
            if(result.exceptionDetails)throw new Error(result.exceptionDetails.exception?.description||result.exceptionDetails.text);
            return result.result?.value;
        }
        const view={file,ws,js,send,click:async s=>{await send("Page.bringToFront");await until(()=>js(`Boolean(document.querySelector(${JSON.stringify(s)}))`),"DOM "+s);await js(`document.querySelector(${JSON.stringify(s)}).click()`);},
            read:s=>js(`document.querySelector(${JSON.stringify(s)})?.textContent`),
            fill:async(s,v)=>{await send("Page.bringToFront");await js(`(()=>{const el=document.querySelector(${JSON.stringify(s)});el.value=${JSON.stringify(v)};el.dispatchEvent(new Event('input',{bubbles:true}));})()`);},
            receive:payload=>js(`CKReceive(${JSON.stringify(payload)})`),state:()=>js("CKHost.state")};
        async function handle(msg) {
            if(msg.type==="account"){
                accountCalls.push(msg);
                if(msg.kind==="ready")await view.receive({type:"account",language:"zh",providers:[]});
                return;
            }
            if(msg.type==="ready"){await view.receive({type:"state",revision,xml,account:offline});return;}
            if(msg.type==="save"){
                if(failNext){failNext=false;await view.receive({type:"error",id:msg.id,message:"测试写入失败"});return;}
                if(msg.base!==revision){await view.receive({type:"conflict",revision,xml,id:msg.id});return;}
                xml=msg.xml;revision++;await Promise.all(pages.map(p=>p.receive({type:"state",xml,revision,id:msg.id,
                    ...(msg.cleanBackup && p.file==="index.html"?{backup:msg.cleanBackup}:{})})));return;
            }
            if(msg.type==="command"){
                commands.push(msg);
                if(msg.name==="importFont"){
                    fonts.imported[fontId]="Demo <Font>";
                    await view.receive({...fonts,focus:fontId});
                }
                if(msg.name==="fontRead"){
                    assert.equal(msg.payload.id,fontId);
                    const midpoint=Math.ceil(fontBytes.length/2);
                    for(const offset of [0,midpoint])await view.receive({type:"fontBlock",token:msg.payload.token,
                        offset,size:fontBytes.length,data:fontBytes.subarray(offset,offset+midpoint).toString("base64")});
                }
                if(msg.name==="selectFont"){
                    fonts.selected[msg.payload.language]=msg.payload.id;
                    await Promise.all(pages.map(p=>p.receive(fonts)));
                }
                if(msg.name==="removeFont"){
                    assert.ok(!Object.values(fonts.selected).includes(msg.payload.id));
                    delete fonts.imported[msg.payload.id];
                    await view.receive(fonts);
                }
                if(["importSchedule","fetchSchedule"].includes(msg.name)){
                    await view.receive({type:"scheduleResult",id:msg.payload.id,name:msg.name==="importSchedule"?"本地课表":"example.invalid",
                        ...(failFeed?{message:"网络暂时离线"}:{content:timetable})});
                }
                if(msg.name==="mainAction"){await pages[0].receive({type:"action",...msg.payload});}
                if(msg.name==="setLogin"){await pages[0].receive({type:"environment",loginEnabled:msg.payload.enabled});}
            }
        }
        ws.onmessage=ev=>{
            const m=JSON.parse(ev.data);
            if(m.id){const req=pending.get(m.id);if(!req)return;pending.delete(m.id);if(m.error)req.reject(new Error(m.error.message));else req.resolve(m.result);}
            else if(m.method==="Runtime.bindingCalled")handle(JSON.parse(m.params.payload)).catch(e=>exception.push(String(e)));
            else if(m.method==="Runtime.exceptionThrown")exception.push(m.params.exceptionDetails.exception?.description||m.params.exceptionDetails.text);
            else if(m.method==="Runtime.consoleAPICalled"&&m.params.type==="error")exception.push(m.params.args.map(a=>a.description||a.value).join(" "));
        };
        await send("Page.enable");await send("Runtime.enable");await send("Runtime.addBinding",{name:"ckNativePost"});
        await send("Page.addScriptToEvaluateOnNewDocument",{source:'window.webkit={messageHandlers:{cky:{postMessage:m=>ckNativePost(JSON.stringify(m))}}};'});
        pages.push(view);await send("Page.navigate",{url:pathToFileURL(path.join(web,file)).href});
        await until(()=>js(file==="accounts.html"?'document.querySelector("#auth-offline")?.disabled===false':"Boolean(window.CKHost?.state)"),"window state "+file);
        return view;
    }
    async function fontUsed(view,selector,family,style="") {
        await view.js("document.fonts.ready.then(()=>true)");
        await view.send("DOM.enable");await view.send("CSS.enable");
        const {root}=await view.send("DOM.getDocument");
        const {nodeId}=await view.send("DOM.querySelector",{nodeId:root.nodeId,selector});
        const {fonts}=await view.send("CSS.getPlatformFontsForNode",{nodeId});
        const face=family.replace(" ","")+"-"+style;
        assert.ok(fonts.some(f=>f.postScriptName.startsWith(face) && f.isCustomFont && f.glyphCount),
            selector+" should render in the bundled "+face+", got "+JSON.stringify(fonts));
    }
    async function checkTraditionalFont(view,...selectors) {
        const families=await view.js(`${JSON.stringify(selectors)}.map(s=>getComputedStyle(document.querySelector(s)).fontFamily)`);
        families.forEach((family,i)=>{
            assert.match(family,/^["']?PingFang TC["']?,/,selectors[i]);
            assert.doesNotMatch(family,/Lemi/i,selectors[i]);
        });
    }
    async function pressFeedback(view,selector,scheme) {
        await view.send("Page.bringToFront");
        const media=value=>view.send("Emulation.setEmulatedMedia",{features:[
            {name:"prefers-color-scheme",value:scheme},{name:"prefers-reduced-motion",value}
        ]});
        const mouse=(type,point={x:1,y:1})=>view.send("Input.dispatchMouseEvent",{
            type,...point,...(type==="mouseMoved"?{}:{button:"left",clickCount:1})
        });
        const button="document.querySelector("+JSON.stringify(selector)+")";
        async function sample(){
            await until(()=>view.js(button+".getAnimations({subtree:true}).length===0"),"button settles "+selector);
            return view.js(`(el=>{
                const css=getComputedStyle(el),r=el.getBoundingClientRect();
                return {x:r.left,y:r.top,right:r.right,bottom:r.bottom,bg:css.backgroundColor,shadow:css.boxShadow,
                    duration:parseFloat(css.transitionDuration),hover:el.matches(":hover"),pressed:el.matches(":active"),
                    layout:[el.offsetLeft,el.offsetTop,el.offsetWidth,el.offsetHeight,el.parentElement.offsetHeight]};
            })(${button})`);
        }
        await mouse("mouseMoved");await media("no-preference");
        await view.js("document.fonts.ready.then(()=>true)");
        const rest=await sample();
        // The right/bottom edges retreat during lift. The opposite corner
        // retreats when pressed. Neither movement may unseat the pointer.
        const end={x:Math.floor(rest.right)-.5,y:Math.floor(rest.bottom)-.5};
        const start={x:Math.ceil(rest.x)+.5,y:Math.ceil(rest.y)+.5};
        await mouse("mouseMoved",end);
        const up=await sample();
        assert.ok(up.hover && up.x<rest.x && up.y<rest.y && up.duration>0,selector+" lifts");
        assert.notEqual(up.bg,rest.bg);assert.notEqual(up.shadow,rest.shadow);assert.deepEqual(up.layout,rest.layout);
        await mouse("mouseMoved",start);await mouse("mousePressed",start);
        const down=await sample();
        assert.ok(down.hover && down.pressed && down.x>rest.x && down.y>rest.y,selector+" presses");
        assert.notEqual(down.shadow,up.shadow);assert.deepEqual(down.layout,rest.layout);
        await mouse("mouseMoved");await mouse("mouseReleased");
        assert.deepEqual(await sample(),rest);
        await media("reduce");await mouse("mouseMoved",end);
        const reduced=await sample();
        assert.ok(reduced.hover && !reduced.duration && reduced.x===rest.x && reduced.y===rest.y);
        assert.notEqual(reduced.bg,rest.bg);
        await mouse("mouseMoved");await view.send("Emulation.setEmulatedMedia",{features:[]});
    }
    async function checkPalette(main,widget){
        const swatches=(view,selectors)=>view.js(`(${JSON.stringify(selectors)}).map(selector=>{
            const css=getComputedStyle(document.querySelector(selector));
            return [css.backgroundColor,css.color];
        })`);
        const primary=["rgb(168, 130, 255)","rgb(40, 23, 53)"];
        for(const scheme of ["light","dark"]){
            for(const view of [main,widget]){
                await view.send("Emulation.setEmulatedMedia",{features:[
                    {name:"prefers-color-scheme",value:scheme},{name:"prefers-reduced-motion",value:"reduce"}
                ]});
            }
            const dark=scheme==="dark",hero=dark?"rgb(195, 157, 230)":"rgb(212, 173, 255)";
            const [side,list,selected,add,card]=await swatches(main,
                [".sidebar",".nav-row[data-id='study']",".nav-row[aria-current=page]",".toolbar .primary",".progress-card"]);
            assert.deepEqual(side,dark?["rgb(67, 34, 99)","rgb(252, 249, 255)"]:["rgb(238, 224, 255)",primary[1]],scheme+" sidebar");
            assert.deepEqual(list,dark?["rgb(85, 46, 124)","rgb(252, 249, 255)"]:["rgb(244, 235, 255)",primary[1]],scheme+" list");
            assert.deepEqual(selected,primary,scheme+" selection");
            assert.deepEqual(add,primary,scheme+" new task");
            assert.deepEqual(card,[hero,primary[1]],scheme+" progress");
            const [sheet,header,plus]=await swatches(widget,["#card","header","#add"]);
            if(!dark)assert.equal(sheet[0],"rgb(255, 252, 247)","cream widget");
            assert.deepEqual(header,card,scheme+" widget date and progress card match");
            assert.deepEqual(plus,add,scheme+" matching add buttons");
        }
        for(const view of [main,widget])await view.send("Emulation.setEmulatedMedia",{features:[]});
    }
    async function resizeMain(main,width,height) {
        await main.send("Page.bringToFront");
        await main.send("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:2,mobile:false});
        // A viewport override returns before Chromium dispatches the resize event.
        await main.js("new Promise(resolve=>requestAnimationFrame(()=>resolve(true)))");
        assert.deepEqual(await main.js("[innerWidth,innerHeight]"),[width,height]);
    }
    async function checkSidebarControls(main) {
        await resizeMain(main,810,480);
        const nav='document.querySelector("#navigation")';
        const point=await main.js(`(el=>{
            const r=el.getBoundingClientRect();el.scrollTop=0;
            return {x:r.left+r.width/2,y:r.top+r.height/2};
        })(${nav})`);
        assert.ok(await main.js(`(el=>el.scrollHeight>el.clientHeight && el.offsetWidth===el.clientWidth &&
            getComputedStyle(el).scrollbarWidth==="none")(${nav})`),"overflowing sidebar has no visible scrollbar or gutter");
        await main.send("Input.dispatchMouseEvent",{type:"mouseWheel",...point,deltaX:0,deltaY:60});
        await until(()=>main.js(nav+".scrollTop>0"),"wheel scrolls the sidebar");
        await main.js(`${nav}.scrollTop=0;document.querySelector("#widget-button").focus()`);
        for(const type of ["keyDown","keyUp"])await main.send("Input.dispatchKeyEvent",{type,key:"Tab",code:"Tab",windowsVirtualKeyCode:9,modifiers:8});
        await until(()=>main.js(`(el=>el.contains(document.activeElement) && el.scrollTop>0)(${nav})`),"Shift+Tab reveals a clipped list");
        await main.js(`(el=>{
            el.scrollTop=0;
            const source=el.querySelector(".nav-row"),dataTransfer=new DataTransfer();
            source.dispatchEvent(new DragEvent("dragstart",{bubbles:true,dataTransfer}));
            el.dispatchEvent(new DragEvent("dragover",{bubbles:true,dataTransfer,clientY:el.getBoundingClientRect().bottom-4}));
        })(${nav})`);
        await until(()=>main.js(nav+".scrollTop>0"),"edge drag scrolls the sidebar");
        await main.js(`${nav}.dispatchEvent(new DragEvent("dragend",{bubbles:true}))`);
        for(const on of [false,true]) {
            await main.click("#widget-button .switch");
            await until(()=>main.js(`CKHost.state.widgetVisible===${on} && document.querySelector("#widget-button").ariaPressed==="${on}"`),"widget toggle");
            assert.deepEqual(await main.js(`(el=>{
                const box=getComputedStyle(el),knob=getComputedStyle(el,"::before");
                return [el.offsetWidth,el.offsetHeight,box.borderRadius,box.borderWidth,box.paddingInline,
                    knob.width,knob.height,knob.borderRadius,knob.backgroundColor,box.backgroundColor,box.justifyContent.endsWith("end"),
                    el.getBoundingClientRect().right<=document.querySelector("#sidebar").getBoundingClientRect().right];
            })(document.querySelector("#widget-button .switch"))`),
            [26,14,"0px","0px","3px","8px","8px","0px","rgb(40, 23, 53)",on?"rgb(218, 250, 148)":"rgb(188, 148, 221)",on,true],
            "borderless square widget switch fits the narrowest sidebar");
        }
    }
    async function checkSplitters(main) {
        const initial=await main.state();
        const sizes=()=>main.js('["#sidebar",".pane",".rail"].map(s=>document.querySelector(s)?.offsetWidth||0)');
        const point=id=>main.js(`(()=>{const el=document.querySelector("#${id}-splitter"),r=el.getBoundingClientRect();
            return {x:Math.round(r.x+r.width/2),y:Math.round(r.y+r.height/2)};})()`);
        const mouse=(type,at,clickCount=1)=>main.send("Input.dispatchMouseEvent",{type,...at,
            ...(type==="mouseMoved"?{}:{button:"left",clickCount})});
        const key=async name=>{
            for(const type of ["keyDown","keyUp"])await main.send("Input.dispatchKeyEvent",{type,key:name,code:name});
        };
        async function drag(id,dx,cancel=false) {
            const p=await point(id), end={...p,x:p.x+dx}, before=revision;
            await mouse("mouseMoved",p);
            assert.ok(await main.js(`(()=>{const el=document.elementFromPoint(${p.x},${p.y}),line=getComputedStyle(el,"::before");
                return el.id==="${id}-splitter" && getComputedStyle(el).cursor==="col-resize" &&
                    line.backgroundColor!=="rgba(0, 0, 0, 0)" && parseFloat(line.width)<=3 &&
                    getComputedStyle(el,"::after").content==="none";})()`),"hit the slim "+id+" divider without a grip");
            const start=await sizes();
            await mouse("mousePressed",p);
            await mouse("mouseMoved",{...p,x:p.x+Math.round(dx/2),buttons:1,button:"left"});
            await main.js("CKView.render()");
            await mouse("mouseMoved",{...end,buttons:1,button:"left"});
            const preview=await sizes();
            assert.notDeepEqual(preview,start,"layout follows pointer before release");
            assert.equal(revision,before,"no write during preview");
            if(cancel)await key("Escape");
            await mouse("mouseReleased",end);
            if(!cancel)await until(()=>revision>before,"splitter save on release");
            assert.deepEqual(await sizes(),cancel?start:preview);
            assert.equal(revision,before+(cancel?0:1));
        }
        await resizeMain(main,1320,805);
        const auto=await sizes();
        assert.deepEqual(auto,[200,851,269],"default proportions");
        await drag("sidebar",64);
        await drag("aside",-64);
        const manual=await sizes();
        assert.equal(manual[0],264);assert.equal(manual[2],317);
        assert.equal((await main.state()).options.asideWidthDip,317);
        assert.equal((await main.state()).options.sidebarWidthDip,264);
        await main.js("window.beforeSplitReload=true");
        await main.send("Page.reload");
        await until(()=>main.js('!window.beforeSplitReload && CKHost.state?.options.asideWidthDip===317').catch(()=>false),"saved widths reload");
        assert.deepEqual(await sizes(),manual);
        await main.fill("#query","keep");
        await drag("aside",50,true);
        assert.equal(await main.js('document.querySelector("#query").value'),"keep","cancel does not clear search");
        await main.fill("#query","");
        await main.click('.nav-row[data-id="calendar"]');
        assert.deepEqual(await sizes(),manual,"agenda uses the same width");
        await resizeMain(main,955,740);
        assert.ok((await sizes())[1]>=460,"two sides leave the center usable");
        await resizeMain(main,810,740);
        assert.ok(await main.js('document.querySelector("#aside-splitter").hidden && !document.querySelector("#sidebar-splitter").hidden'));
        await resizeMain(main,660,740);
        assert.ok(await main.js('[...document.querySelectorAll(".splitter")].every(el=>el.hidden)'));
        await resizeMain(main,1320,805);assert.deepEqual(await sizes(),manual);
        await main.click('.nav-row[data-id="today"]');
        await main.js("CKHost.change(s=>{s.options.fontScalePercent=150;s.options.showTaskAside=false;})");
        assert.ok(await main.js('document.querySelector("#aside-splitter").hidden'));
        assert.deepEqual(await sizes(),[396,924,0]);
        await drag("sidebar",48);
        assert.equal((await main.state()).options.sidebarWidthDip,296,"drag in scaled logical coordinates");
        await main.js("CKHost.change(s=>{s.options.fontScalePercent=100;s.options.showTaskAside=true;})");
        await main.js('document.querySelector("#aside-splitter").focus()');
        await key("ArrowRight");
        await until(()=>main.js("CKHost.state.options.asideWidthDip===309"),"right divider keyboard direction");
        failNext=true;
        await key("ArrowLeft");
        await until(()=>main.js('document.querySelector(".toast").textContent.includes("测试写入失败") && document.querySelector(".rail").offsetWidth===309'),"failed width rolls back");
        await key("Home");
        await until(()=>main.js("CKHost.state.options.asideWidthDip===0"),"Home resets a single side");
        assert.equal((await sizes())[0],296);
        const pos=await point("sidebar");
        for(const n of [1,2]){
            await mouse("mousePressed",pos,n);await mouse("mouseReleased",pos,n);
        }
        await until(()=>main.js("CKHost.state.options.sidebarWidthDip===0"),"double-click resets the other side");
        assert.deepEqual(await sizes(),auto);
        await drag("sidebar",420);await drag("aside",-500);
        assert.deepEqual(await sizes(),[360,480,480],"largest widths maintain center space");
        await drag("sidebar",-350);await drag("aside",400);
        assert.deepEqual(await sizes(),[166,926,228],"dragging past either limit keeps both sides usable");
        await checkSidebarControls(main);
        await main.js("CKHost.change(s=>{s.options.sidebarWidthDip=s.options.asideWidthDip=0;})");
        assert.deepEqual(await main.state(),initial,"no unrelated state changed by splitter interactions");
        await main.send("Emulation.clearDeviceMetricsOverride");
    }
    async function checkWidgetSort(main,widget) {
        const initial=await main.state(),edits=()=>commands.filter(c=>c.name==="mainAction").length;
        const order=()=>widget.js('[...document.querySelectorAll("#rows .edit")].map(b=>b.dataset.type+":"+b.dataset.id).join(",")');
        const expectOrder=expected=>until(async()=>await order()===expected,"widget order "+expected);
        const point=(index,fraction=.5)=>widget.js(`(()=>{
            const b=document.querySelectorAll("#rows .edit")[${index}].getBoundingClientRect();
            return {x:Math.round(b.x+b.width/2),y:Math.round(b.y+b.height*${fraction})};
        })()`);
        const mouse=(type,at)=>widget.send("Input.dispatchMouseEvent",{type,...at,
            ...(type==="mouseMoved"?{}:{button:"left",clickCount:1})});
        const moving=()=>widget.js('Boolean(document.querySelector("#rows.sorting .moving"))');
        const press=async(index,hold=true)=>{
            const start=await point(index);
            await mouse("mouseMoved",start);await mouse("mousePressed",start);
            if(hold)await until(moving,"long press to reorder");
            return start;
        };
        const move=at=>mouse("mouseMoved",{...at,button:"left",buttons:1});
        const release=async at=>{
            await mouse("mouseReleased",at);await widget.js("CKHost.flush()");
            assert.equal(await moving(),false);
        };
        await resizeMain(widget,340,520);
        await main.js(`CKHost.change(s=>{
            const day=CKModel.localISO().slice(0,10);
            for(const [id,time] of [["a","09"],["b","11"],["c","12"],["d","13"]]){
                s.tasks.push({...CKModel.newTask(s,"study",day),id,title:id,due:day+"T"+time+":00:00",hasDueTime:true});
            }
            Object.assign(s.lists.find(l=>l.id==="study"),{due:day+"T10:00:00",hasDueTime:true});
        })`);
        const automatic="task:a,list:study,task:b,task:c",sorted="list:study,task:b,task:a,task:c";
        await expectOrder(automatic);
        const before=revision,opened=edits(),end=await point(2,.85);
        await press(0);await move(end);
        assert.ok(await widget.js('document.querySelectorAll("#rows .row")[2].classList.contains("insert-after")'));
        assert.equal(revision,before,"preview never saves");
        await release(end);await expectOrder(sorted);
        assert.equal(revision,before+1,"drop saves once");
        await widget.js("window.previousPage=true");await widget.send("Page.reload");
        await until(()=>widget.js("!window.previousPage && Boolean(window.CKHost?.state)").catch(()=>false),"widget reload");
        await expectOrder(sorted);
        await main.js("CKHost.change(s=>{s.options.widgetListDeadlines=false;})");
        await expectOrder("task:b,task:a,task:c,task:d");
        await main.js("CKHost.change(s=>{s.options.widgetListDeadlines=true;})");
        await expectOrder(sorted);
        const stable=revision,top=await point(0,.15);
        await press(2);await move(top);
        assert.ok(await widget.js('Boolean(document.querySelector(".insert-before"))'));
        for(const type of ["keyDown","keyUp"])await widget.send("Input.dispatchKeyEvent",{type,key:"Escape",code:"Escape"});
        assert.equal(await moving(),false);await release(top);
        await press(0);await move(end);await release({x:end.x,y:5});
        await press(0,false);await move(end);await release(end);
        await release(await press(1));
        assert.equal(revision,stable,"cancel, outside, early motion and stationary holds never save");
        assert.equal(edits(),opened,"no editor opens on drop or cancellation");
        failNext=true;
        await press(1);await move(top);await release(top);
        assert.equal(revision,stable,"failed write keeps the last saved order");
        await expectOrder(sorted);
        assert.match(await widget.read("#error"),/测试写入失败/);
        await press(1);await move(top);await release(top);
        await expectOrder("task:b,list:study,task:a,task:c");
        assert.ok(await widget.js('document.querySelector("#error").hidden'),"successful retry clears the error");
        await press(0);await move(end);
        await main.js("CKHost.change(s=>{s.options.widgetRows=5;})");
        await until(async()=>!await moving(),"state update cancels stale drag");
        await release(end);
        await expectOrder("task:b,list:study,task:a,task:c,task:d");
        await resizeMain(widget,340,310);
        await press(0);
        const edge=await widget.js('({x:140,y:Math.floor(document.querySelector("section").getBoundingClientRect().bottom)-4})');
        await move(edge);
        await until(()=>widget.js('document.querySelector("section").scrollTop>35'),"auto-scroll while holding at bottom");
        await release({x:140,y:5});
        await resizeMain(widget,340,520);
        assert.equal(edits(),opened);
        await release(await press(0,false));
        await until(()=>main.js('document.querySelector("#sheet").open && !!document.querySelector("#task-notes")'),"short click opens editor");
        await main.click(".editor-actions [data-close]");
        const reset=await main.state();reset.options.widgetOrder=[];
        await main.click('[data-action="settings"]');await main.click('[data-tab="2"]');
        await main.click("[data-reset-widget-order]");
        await expectOrder(automatic+",task:d");
        await until(()=>main.js('document.querySelector("[data-reset-widget-order]")?.disabled'),"reset disabled");
        assert.deepEqual(await main.state(),reset,"reset only clears the widget order");
        await main.click(".editor-actions [data-close]");
        await resizeMain(widget,220,160);
        await main.js(`CKHost.change(s=>{
            const year=new Date().getFullYear()-1;
            Object.assign(s.options,{language:"en",widgetWidthDip:220,widgetHeightDip:160,widgetFontScalePercent:150});
            Object.assign(s.tasks.find(t=>t.id==="a"),{priority:1,title:"Prepare technical meeting",due:year+"-12-16T12:34:00"});
            s.tasks.find(t=>t.id==="b").priority=2;
        })`);
        await until(()=>widget.js('document.querySelector(".edit[data-id=a]")?.title.includes("Important")'),"narrow widget with priority");
        await widget.js("document.fonts.ready.then(()=>true)");
        assert.ok(await widget.js(`(()=>{
            const edit=document.querySelector(".edit[data-id=a]"),name=edit.querySelector("b"),due=edit.querySelector("small span");
            const marker=document.querySelector(".priority"),year=new Date().getFullYear()-1;
            const range=document.createRange();range.selectNodeContents(due);
            const box=edit.getBoundingClientRect(),time=range.getBoundingClientRect();
            return name.clientWidth>90 && name.getBoundingClientRect().right<=marker.getBoundingClientRect().left &&
                getComputedStyle(marker,"::before").content==='"!"' && getComputedStyle(document.querySelector(".urgent"),"::before").content==='"!!"' &&
                due.textContent.includes(year+"/12/16 12:34") && time.right<=box.right+1 && time.bottom<=box.bottom+1;
        })()`),"compact priority badges leave room for the title and full prior-year deadline");
        await resizeMain(widget,400,350);
        await until(()=>widget.js('getComputedStyle(document.querySelector(".priority span")).display!=="none"'),"full priority badge returns after resizing");
        await main.js(`CKHost.change(s=>{Object.assign(s,${JSON.stringify(initial)});})`);
        await widget.send("Emulation.clearDeviceMetricsOverride");
    }
    async function checkTaskUndo(main,widget) {
        const initial=await main.state(), click=async selector=>{await main.click(selector);await main.js("CKHost.flush()");};
        const shown=()=>main.js('!document.querySelector(".undo-task").hidden');
        const shortcut=()=>main.js('!document.activeElement.dispatchEvent(new KeyboardEvent("keydown",{key:"z",metaKey:true,bubbles:true,cancelable:true}))');
        await main.receive({type:"action",name:"today"});
        await main.js(`CKHost.change(s=>{
            const task=CKModel.newTask(s,"study",CKModel.localISO().slice(0,10));
            s.tasks=[{...task,id:"plain",title:"草图 <A>"},{...task,id:"cycle",title:"复习",repeat:"monthly",steps:[{title:"完成阅读",done:true}]},
                {...task,id:"closed",title:"归档",done:true,completed:"2020-01-01T12:34:56"}];
            s.options.widgetOrder=["task:cycle","task:plain"];
            s.options.fontScalePercent=150;
        })`);
        const before=await main.state();
        await resizeMain(main,400,520);
        await click("[data-toggle=plain]");
        assert.ok(await shown());
        assert.ok(await main.js(`(()=>{
            const u=document.querySelector(".undo-task"),q=document.querySelector("#query"),add=document.querySelector(".toolbar .primary");
            return u.title.includes("草图 <A>") && getComputedStyle(u.querySelector("span")).display==="none" &&
                q.clientWidth>42 && q.getBoundingClientRect().right<u.getBoundingClientRect().left &&
                u.getBoundingClientRect().right<add.getBoundingClientRect().left && add.getBoundingClientRect().right<=innerWidth;
        })()`),"compact undo fits between search and New Task at 150%");
        await main.js('document.querySelector("#query").focus()');
        assert.equal(await shortcut(),false,"the search field keeps text undo");
        await main.js("document.activeElement.blur()");
        await main.receive({type:"action",name:"newTask"});
        assert.equal(await shortcut(),false,"the editor keeps text undo");
        await main.click("#sheet [data-close]");
        await until(()=>main.js('!document.querySelector("#sheet").open'),"editor closed");
        await click(".undo-task");
        assert.deepEqual(await main.state(),before,"undo restores the original task and widget order");
        await click("[data-toggle=cycle]");
        assert.ok((await main.state()).tasks.some(t=>t.previousOccurrence==="cycle"));
        await main.js("document.activeElement.blur()");
        assert.ok(await shortcut());await main.js("CKHost.flush()");
        assert.deepEqual(await main.state(),before,"undo removes only the newly generated occurrence and restores the rule");
        await click("[data-toggle=cycle]");
        const withChild=await main.state();
        await click("[data-toggle=cycle]");await click(".undo-task");
        assert.deepEqual(await main.state(),withChild,"undo reopening preserves an existing recurring child");
        await main.js("CKHost.change(s=>{Object.assign(s,"+JSON.stringify(before)+");})");
        await click("[data-toggle=closed]");
        failNext=true;
        await click(".undo-task");
        assert.ok(await shown(),"write failure keeps undo available for retry");
        await click(".undo-task");
        assert.deepEqual(await main.state(),before,"undo reopening restores the exact completion timestamp");
        await click("[data-toggle=plain]");await click("[data-toggle=cycle]");
        await click(".undo-task");
        assert.equal((await main.state()).tasks[0].done,true,"only the last toggle is reversible");
        assert.equal(await shown(),false);
        await click("[data-toggle=plain]");
        await widget.js('CKHost.change(s=>{s.tasks[0].notes="来自小组件";})');
        await until(async()=>!(await shown()),"widget update cancels undo");
        assert.equal(await shortcut(),false);
        assert.equal((await main.state()).tasks[0].notes,"来自小组件");
        await click("[data-toggle=plain]");
        await main.receive({type:"action",name:"today"});
        assert.equal(await shown(),false,"navigation clears undo");
        await click("[data-toggle=plain]");
        const expired=await main.state();
        await main.js("window.undoTestNow=Date.now;Date.now=()=>undoTestNow()+8100");
        try { assert.equal(await shortcut(),false,"an expired undo does nothing, even with a delayed timer"); }
        finally { await main.js("Date.now=window.undoTestNow;delete window.undoTestNow"); }
        assert.equal(await shown(),false);
        assert.deepEqual(await main.state(),expired);
        await main.js("CKHost.change(s=>{Object.assign(s,"+JSON.stringify(initial)+");})");
        await main.send("Emulation.clearDeviceMetricsOverride");
    }
    async function checkTrash(main,widget) {
        const initial=await main.state();
        const click=async s=>{await main.click(s);await main.js("CKHost.flush()");};
        const confirm=()=>click("[data-confirm-delete]"), cancel=()=>click("[data-cancel-delete]");
        const tab='[data-tab="6"]', open=async()=>{await click("[data-action=settings]");await click(tab);};
        const close=()=>click(".editor-actions [data-close]");
        const start=()=>click("[data-action=startBatch]"), all=()=>click("[data-action=pickAll]");
        const remove=()=>click("[data-action=trashPicked]");
        const fits=selectors=>main.js(`${JSON.stringify(selectors)}.every(s=>{const el=document.querySelector(s);return el.clientHeight>0 && el.scrollWidth<=el.clientWidth+1;})`);
        await main.js(`CKHost.change(s=>{
            const base=CKModel.newTask(s,"study",CKModel.localISO().slice(0,10));
            s.tasks=Array.from({length:47},(_,i)=>({...base,id:"done"+i,title:"任务 <img> "+i,notes:"保留",done:true,completed:"2020-01-01T12:34:56"}));
            s.tasks.push({...base,id:"cycle",title:"重复任务",repeat:"weekly",steps:[{title:"第一步",done:true}]});
            CKModel.toggleTask(s,"cycle");
            s.scheduleSources=[{id:"lectures",name:"课程",content:"BEGIN:VCALENDAR\\nVERSION:2.0\\nBEGIN:VEVENT\\nUID:lecture\\nDTSTART:20300506T123000\\nSUMMARY:Lecture\\nEND:VEVENT\\nEND:VCALENDAR"}];
            s.options.fontScalePercent=150;
        })`);
        const seeded=await main.state(), next=seeded.tasks.find(t=>t.previousOccurrence==="cycle");
        assert.ok(next && !next.done);
        await click(".nav-row[data-id=completed]");
        await resizeMain(main,400,520);
        await start();
        assert.ok(await main.js('document.querySelector("[data-action=trashPicked]").disabled && !document.querySelector(".task-row [data-toggle]")'));
        await click(".picking .row-title");
        await click('.pane [data-action=page][data-dir="1"]');await click("[data-pick]");
        assert.match(await main.read(".batch-bar strong"),/2 \/ 48/);
        await remove();assert.match(await main.read("#delete-impact"),/30 天/);await cancel();
        await click("[data-action=exitBatch]");
        assert.deepEqual((await main.state()).tasks,seeded.tasks);
        await start();await all();assert.match(await main.read(".batch-bar strong"),/48 \/ 48/);
        assert.ok(await fits([".batch-bar",".task-rows",".pane"]));
        await all();assert.match(await main.read(".batch-bar strong"),/0 \/ 48/);
        await all();await remove();failNext=true;await confirm();
        assert.deepEqual(await main.state(),seeded,"a failed batch write preserves all tasks");
        await remove();
        await widget.js('CKHost.change(s=>CKModel.toggleTask(s,"done2"))');
        await until(()=>main.js('!CKHost.state.tasks.find(t=>t.id==="done2").done'),"task reopened while confirmation is visible");
        await confirm();
        const cleaned=await main.state();
        assert.equal(cleaned.trash.length,47);
        assert.deepEqual(cleaned.tasks.map(t=>t.id),["done2",next.id]);
        assert.deepEqual(cleaned.tasks[1],next);
        assert.deepEqual(cleaned.scheduleSources,seeded.scheduleSources);
        assert.ok(await main.js('!document.querySelector("[data-action=startBatch]")'));
        await open();
        assert.equal(await main.read(tab),"回收站");
        assert.ok(await fits([".settings-tabs",".sheet-body",".trash-row"]));
        assert.match(await main.read(".trash-row"),/学习.*30 天/);
        assert.ok(await main.js('!document.querySelector(".trash-row img")'));
        await click('[data-trash-page="1"]');
        await click('[data-trash-id=cycle] [data-trash=restore]');
        assert.deepEqual((await main.state()).tasks.find(t=>t.id==="cycle"),seeded.tasks.find(t=>t.id==="cycle"));
        await click(".trash-tools [data-trash=restore]");
        assert.equal((await main.state()).tasks.length,49);
        assert.equal(await main.read(".sheet-body .empty"),"回收站是空的");
        await close();
        await main.receive({type:"action",name:"editTask",payload:"done0"});
        await main.fill("#task-title","不要自动还原");
        await widget.js('CKHost.change(s=>CKModel.moveToTrash(s,["done0"]))');
        await click("[data-save]");
        assert.match(await main.read("#sheet .form-error"),/已被删除/);
        await close();await confirm();
        await main.js('CKHost.change(s=>{CKModel.moveToTrash(s,["done1"],true,Date.now()-30*86400000+25*60000);s.options.language="en";})');
        await open();
        assert.equal(await main.read(tab),"Trash");
        assert.match(await main.read("[data-trash-id=done1] time"),/25 minutes left/);
        assert.ok(await fits([".settings-tabs",".sheet-body",".trash-tools",".trash-row"]));
        await click("[data-trash-id=done0] [data-trash=purge]");
        assert.equal(await main.read("#delete-object"),"任务 <img> 0");
        assert.match(await main.read("#delete-impact"),/cannot be undone/);
        await cancel();assert.equal((await main.state()).trash.length,2);
        await click("[data-trash-id=done0] [data-trash=purge]");await confirm();
        assert.deepEqual((await main.state()).trash.map(t=>t.id),["done1"]);
        await main.js('CKHost.change(s=>{s.options.language="zh-Hant";})');
        assert.equal(await main.read(tab),"資源回收筒");
        assert.equal(await main.read(".trash-tools [data-trash=purge]"),"清空資源回收筒");
        assert.equal(await main.read(".trash-row [data-trash=purge]"),"徹底刪除");
        assert.ok(await fits([".settings-tabs",".sheet-body",".trash-tools",".trash-row"]));
        await click(".trash-tools [data-trash=purge]");
        await widget.js('CKHost.change(s=>CKModel.moveToTrash(s,["done3"]))');
        await confirm();
        assert.deepEqual((await main.state()).trash.map(t=>t.id),["done3"],"empty only the items shown at confirmation");
        await click(".trash-tools [data-trash=purge]");await confirm();
        assert.equal((await main.state()).trash.length,0);
        await main.js('CKHost.change(s=>CKModel.moveToTrash(s,["done4"]))');
        const expiry=(await main.state()).trash[0].deletedAtUtcMs+30*86400000;
        try {
            await main.js(`window.realTrashClock=Date.now;Date.now=()=>${expiry-1};true`);
            await main.receive({type:"tick"});await main.js("CKHost.flush()");
            assert.equal((await main.state()).trash.length,1,"the last millisecond is recoverable");
            await main.js(`Date.now=()=>${expiry};true`);
            await main.receive({type:"tick"});await main.js("CKHost.flush()");
            assert.equal((await main.state()).trash.length,0,"native tick removes the task after exactly 30 days");
            assert.equal(await main.read(".sheet-body .empty"),"資源回收筒是空的");
        } finally {await main.js("Date.now=window.realTrashClock;delete window.realTrashClock");}
        await close();
        await main.js("CKHost.change(s=>{Object.assign(s,"+JSON.stringify(initial)+");})");
        await main.receive({type:"action",name:"today"});
        await main.send("Emulation.clearDeviceMetricsOverride");
        console.log("PASS: cross-page batch selection, 30-day Trash, restore, permanent deletion, three languages, narrow screens, conflicts and stale editors.");
    }
    async function checkPersonalization(main,widget) {
        const wait=expression=>until(()=>main.js(expression),expression);
        const settings=async()=>{
            await main.click('[data-action="settings"]');
            await main.click('[data-tab="4"]');
        };
        const set=async(key,value)=>{
            const field=`[data-pref="${key}"]`;
            if(await main.js(`document.querySelector('${field}').type==="checkbox"`))await main.click(field);
            else await main.js(`(()=>{const el=document.querySelector('${field}');el.value="${value}";el.dispatchEvent(new Event("change",{bubbles:true}));})()`);
            await wait(`CKHost.state.options.${key}===${JSON.stringify(value)}`);
        };
        const close=()=>main.click(".editor-actions [data-close]");
        const initial=await main.state();
        await resizeMain(main,1320,820);
        await main.js(`CKHost.change(s=>{
            const today=CKModel.localISO().slice(0,10);
            s.tasks=Array.from({length:9},(_,i)=>({...CKModel.newTask(s,"study",today),title:"T"+i,tags:"#<img>",priority:i===0?2:1}));
        })`);
        const before=await main.state();
        assert.equal(await main.read(".meta .tags"),"#<img>");
        assert.equal(await main.js('document.querySelectorAll(".aside-sect .rail-card").length'),5);
        await until(()=>widget.js('Boolean(document.querySelector(".row .priority"))'),"widget priority");
        const normal=await widget.js('document.querySelector(".row").offsetHeight');
        await settings();
        assert.equal(await main.read('[data-tab="4"]'),"Personalize");
        assert.deepEqual(await main.js('[...document.querySelectorAll(".swatches button")].map(b=>b.textContent)'),["Lilac","Blue","Hermès Orange","Dusk","Mono","Arcade"]);
        assert.deepEqual(await main.js('["gridTemplateColumns","gridTemplateRows"].map(p=>getComputedStyle(document.querySelector(".swatches"))[p].split(" ").length)'),[3,2]);
        assert.equal(await main.read('.swatches [aria-pressed="true"]'),"Lilac");
        await set("reduceMotion",true);
        const paint=(view,selectors)=>view.js(`(${JSON.stringify(selectors)}).map(selector=>getComputedStyle(document.querySelector(selector)).backgroundColor)`);
        for(const [name,accent,hero,sidebar,night] of [
            ["blue","rgb(105, 181, 255)","rgb(174, 218, 255)","rgb(220, 238, 255)","rgb(19, 54, 85)"],
            ["orange","rgb(255, 105, 0)","rgb(255, 148, 77)","rgb(255, 215, 181)","rgb(76, 36, 14)"],
            ["mono","rgb(23, 23, 23)","rgb(226, 226, 226)","rgb(231, 231, 231)","rgb(231, 231, 231)"],
            ["arcade","rgb(255, 214, 0)","rgb(255, 202, 40)","rgb(255, 232, 140)","rgb(255, 232, 140)"],
            ["dusk","rgb(53, 86, 155)","rgb(37, 71, 143)","rgb(17, 40, 82)","rgb(17, 40, 82)"]
        ]) {
            await main.click(`.swatches [data-appearance="${name}"]`);
            await wait(`document.activeElement.dataset.appearance==="${name}" && document.activeElement.ariaPressed==="true"`);
            await until(()=>widget.js(`document.documentElement.dataset.appearance==="${name}"`),"widget theme "+name);
            await wait(`document.querySelector(".progress-art")?.src.endsWith("#${name}") && document.querySelector(".progress-art").naturalWidth>0`);
            if(name==="dusk"){
                assert.ok(await main.js('(()=>{const sky=new Image();sky.src="dusk-sky.svg";return sky.decode().then(()=>sky.naturalWidth>0);})()'));
            }
            for(const mode of ["dark","light"]){
                for(const view of [main,widget]){
                    await view.send("Emulation.setEmulatedMedia",{features:[{name:"prefers-color-scheme",value:mode}]});
                    assert.equal(await view.js('parseFloat(getComputedStyle(document.querySelector("button")).transitionDuration)'),0);
                }
                const [side,rail,card,create,settings,tab,tag]=await paint(main,[".sidebar",".rail",".progress-card",".toolbar .primary","#sheet .sheet-header",".settings-tabs .selected",".meta .tags"]);
                assert.deepEqual([side,card,create,tab],[mode==="dark"?night:sidebar,hero,accent,accent],name+" "+mode);
                assert.deepEqual(await paint(widget,["header","#add","#hide"]),[hero,accent,settings]);
                assert.equal(tag,settings);
                if(name==="mono"||name==="arcade"){
                    const mono=name==="mono",ink=mono?"rgb(17, 17, 17)":"rgb(10, 10, 10)",foreground=mono?"rgb(255, 255, 255)":ink;
                    const due=mono?"rgb(185, 239, 218)":"rgb(151, 235, 173)",paper=mono?"rgb(250, 250, 250)":"rgb(255, 251, 240)";
                    const enabled=mono?"rgb(82, 220, 173)":"rgb(99, 229, 208)",urgent=mono?"rgb(255, 231, 232)":"rgb(255, 227, 220)";
                    const listColor=await main.js('getComputedStyle(document.querySelector(".nav-row[data-id=study] i")).getPropertyValue("--dot").trim()');
                    assert.equal(listColor,before.lists.find(x=>x.id==="study").color);
                    const listRGB="rgb("+listColor.slice(1).match(/../g).map(hex=>parseInt(hex,16)).join(", ")+")";
                    assert.deepEqual(await paint(main,[".nav-row[aria-current=page]",".day.has-deadline .digit","body",
                        "#sheet input:checked",".tag-urgent",".nav-row[data-id=study] i",".meta .cat i"]),
                        [accent,due,paper,enabled,urgent,listRGB,listRGB]);
                    assert.equal(rail,mono?"rgb(244, 244, 244)":"rgb(255, 241, 193)");
                    assert.equal(await main.js('getComputedStyle(document.querySelector(".progress-card")).getPropertyValue("--progress").trim()'),mono?"#26bd96":"#14bea5");
                    if(before.widgetVisible)assert.deepEqual(await paint(main,["#widget-button .switch"]),[mono?enabled:"rgb(0, 204, 112)"]);
                    assert.deepEqual(await paint(widget,["#card","footer","#count",".priority.urgent",".list-tag i"]),
                        [paper,paper,enabled,urgent,listRGB]);
                    assert.equal(await widget.js('getComputedStyle(document.querySelector("#dots .on.now"),"::after").backgroundColor'),due);
                    assert.equal(await main.js('getComputedStyle(document.querySelector(".nav-row[aria-current=page] small")).color'),ink);
                    if(!mono) assert.deepEqual(await paint(main,[".nav-section span",".tag-important",".nav-row:not([aria-current]) small"]),
                        [enabled,"rgb(255, 184, 118)","rgb(255, 184, 118)"]);
                    for(const [view,banner,button] of [[main,".progress-card",".toolbar .primary"],[widget,"header","#add"]]){
                        assert.deepEqual(await view.js(`[getComputedStyle(document.documentElement).colorScheme,
                            getComputedStyle(document.querySelector("${banner}")).color,getComputedStyle(document.querySelector("${button}")).color]`),["light",ink,foreground]);
                    }
                    continue;
                }
                if(name==="dusk"){
                    assert.deepEqual(await paint(main,["body",".task-rows"]),["rgb(13, 28, 61)","rgb(21, 45, 89)"]);
                    for(const [view,sel] of [[main,".progress-card"],[widget,"header"]]){
                        assert.equal(await view.js('getComputedStyle(document.documentElement).colorScheme'),"dark");
                        assert.ok(await view.js(`getComputedStyle(document.querySelector("${sel}")).backgroundImage.includes("dusk-sky.svg")`));
                    }
                }
                for(const fill of [rail,settings,...await paint(widget,["#card","footer"])]){
                    const [r,g,b]=fill.match(/\d+/g).map(Number);
                    assert.ok(name==="orange"?r>g&&g>b:b>g&&g>r,name+" "+mode+" expected matching tint, got "+fill);
                }
            }
            if(name==="mono"||name==="arcade"){
                await close();
                await main.click('.nav-row[data-id="calendar"]');
                for(const view of ["month","week","day"]){
                    await main.click('[data-calendar-view="'+view+'"]');
                    const sel=view==="month"?".calendar-pane .day.has-deadline .digit":".week-day.has-deadline small";
                    await wait('Boolean(document.querySelector("'+sel+'"))');
                    assert.deepEqual(await paint(main,[sel]),[name==="mono"?"rgb(185, 239, 218)":"rgb(151, 235, 173)"]);
                }
                await main.click('[data-calendar-view="month"]');
                await main.click('.nav-row[data-id="today"]');
                await settings();
            }
            assert.deepEqual((await main.state()).lists,before.lists,"theme changes preserve list colors");
            for(const view of [main,widget])await view.send("Emulation.setEmulatedMedia",{features:[]});
        }
        await set("widgetCompact",true);
        await until(()=>widget.js(`document.querySelector(".row").offsetHeight<${normal}`),"compact rows");
        await set("widgetFontScalePercent",115);
        for(const key of ["widgetCategories","widgetPriority","widgetCalendar","showTodayProgress","showTaskList","showTaskTags","sidebarCounts"])await set(key,false);
        await set("upcomingRows",8);
        await set("highlightWeekends",true);
        await close();
        await main.receive({type:"action",name:"newList",payload:{}});
        assert.equal(await main.read("#color-name"),"Dusk · #35569B","new list uses the current accent");
        await close();
        assert.equal(await main.js('document.querySelectorAll(".aside-sect .rail-card").length'),8);
        assert.equal(await main.js('document.querySelectorAll(".progress-card,.nav-row small,.meta .cat,.meta .tags").length'),0);
        assert.equal(await main.js('document.querySelectorAll(".mini .weekend").length'),12);
        await until(()=>widget.js('!document.querySelector("#dots").offsetWidth && !document.querySelector(".edit i,.priority") && document.documentElement.style.fontSize==="17.25px"'),"widget display preferences");
        assert.equal(await main.js('document.documentElement.style.fontSize'),"16px");
        assert.equal(commands.filter(m=>m.name==="widgetConfig").at(-1).payload.fontScale,115);
        await settings();await set("showTaskAside",false);
        assert.ok(await main.js('document.querySelector("[data-pref=upcomingRows]").disabled'));
        await main.click('[data-tab="0"]');await set("calendarView","day");await set("sundayFirst",true);
        await close();
        assert.ok(await main.js('!document.querySelector(".rail") && document.querySelector(".pane").offsetWidth===document.querySelector("#page").clientWidth'));
        await main.click('.nav-row[data-id="calendar"]');
        assert.ok(await main.js('document.querySelector(".rail") && document.querySelector("[data-calendar-view=day]").ariaPressed==="true"'));
        await main.click('[data-calendar-view="month"]');
        await wait('Boolean(document.querySelector(".calendar-pane .day.weekend"))');
        assert.ok(await main.js(`[...document.querySelectorAll(".calendar-pane .day")].every(day=>
            day.classList.contains("weekend")===[0,6].includes(new Date(day.dataset.date+"T12:00:00").getDay()))`));
        assert.equal(await main.js('getComputedStyle(document.querySelector(".day.has-deadline .digit")).backgroundColor'),"rgb(183, 232, 117)");
        await settings();await main.click("[data-reset-personalization]");
        await wait('CKHost.state.options.appearance==="lilac"');
        assert.deepEqual(await main.state(),{...before,options:{...before.options,sundayFirst:true}});
        await until(()=>widget.js('document.querySelector("#dots").offsetWidth && document.querySelector(".edit i") && Boolean(document.querySelector(".priority")) && document.documentElement.style.fontSize==="15px"'),"widget defaults restored");
        await close();
        await main.click('.nav-row[data-id="today"]');
        await main.js(`CKHost.change(s=>{s.tasks=${JSON.stringify(initial.tasks)};s.options.sundayFirst=false;})`);
        await main.send("Emulation.clearDeviceMetricsOverride");
    }
    async function checkVoice(main,act) {
        const wait=expr=>until(()=>main.js(expr),expr);
        const initialRevision=revision, voiceCalls=()=>commands.filter(c=>c.name.startsWith("voice"));
        let seq=0;
        const command=async name=>{
            await until(()=>voiceCalls().length>seq,name);
            const cmd=voiceCalls()[seq++];
            assert.equal(cmd.name,name);
            return cmd.payload;
        };
        const respond=async(name,response)=>{
            const req=await command(name);
            await main.receive({type:"voiceResult",id:req.id,ok:true,...response});
            return req;
        };
        const config={speechUrl:"https://transcribe.invalid/v1",speechModel:"gpt-transcribe",hasSpeechKey:true,
            chatUrl:"https://custom.invalid/v2",chatModel:"provider/custom-1",hasChatKey:true,shared:false,canTranscribe:true,canParse:true};
        const layout=selector=>main.js(`[...document.querySelectorAll("${selector}")].every(box=>box.scrollWidth<=box.clientWidth+1 && box.clientHeight>0)`);
        const select=(id,value)=>main.js(`(()=>{const el=document.getElementById("${id}");el.value=${JSON.stringify(value)};el.dispatchEvent(new Event("change",{bubbles:true}));})()`);
        const value=id=>main.js(`document.getElementById("${id}").value`);
        const options=id=>main.js(`Array.from(document.getElementById("${id}").options,o=>o.value)`);
        const phase=value=>wait('document.getElementById("task-voice")?.dataset.phase==='+JSON.stringify(value));
        const tap=async selector=>{
            await main.send("Page.bringToFront");
            const point=await main.js(`(button=>{
                const r=button.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+r.height/2;
                return button.contains(document.elementFromPoint(x,y))?{x,y}:null;
            })(document.querySelector(${JSON.stringify(selector)}))`);
            assert.ok(point,selector+" is reachable by pointer without scrolling");
            for(const type of ["mousePressed","mouseReleased"])
                await main.send("Input.dispatchMouseEvent",{type,...point,button:"left",clickCount:1});
        };
        const mic=()=>tap("#task-voice");
        const idle=async()=>{
            await phase("idle");
            assert.ok(await main.js('document.querySelector("#voice-popover").hidden && !document.querySelector("#sheet [data-save]").disabled'));
        };
        const anchored=async()=>{
            assert.ok(await main.js('document.querySelector("#sheet").open && document.querySelectorAll("dialog[open]").length===1 && !document.querySelector("#voice-input,#voice-config,#voice-text")'),
                "no second dialog or transcription form");
            assert.ok(await layout("#voice-popover,#sheet .sheet-body"),"guidance fits the editor at 150%");
            assert.ok(await main.js(`(()=>{
                const rect=id=>document.getElementById(id).getBoundingClientRect();
                const tip=rect("voice-popover"),mic=rect("task-voice"),list=rect("task-list"),priority=rect("task-priority");
                return tip.width>0 && tip.height>0 && tip.left>=0 && tip.right<=innerWidth+1 && tip.top>=mic.bottom-1 &&
                    tip.top<priority.bottom && tip.bottom>list.top && tip.bottom<=innerHeight+1 &&
                    !!document.elementFromPoint(mic.left+mic.width/2,mic.top+mic.height/2)?.closest("#task-voice");
            })()`),"guidance overlays list/priority below the microphone without blocking it");
        };
        const snapshot=()=>main.js('Array.from(document.querySelectorAll("#sheet input,#sheet select,#sheet textarea"),el=>[el.id,el.value,el.checked])');
        const unconfigured=async missing=>{
            await mic();await respond("voiceConfig",{config:missing});
            await phase("setup");
            assert.equal(voiceCalls().length,seq,"both APIs must be ready before requesting microphone access");
            assert.ok(await main.js('document.querySelector("#voice-pref").getClientRects().length>0'));
            await anchored();
        };
        const settingsLink=async missing=>{
            await tap("#voice-pref");
            await respond("voiceConfig",{config:missing});
            await wait('document.querySelector("#sheet .settings-tabs [data-tab=\\"5\\"].selected") && !document.querySelector("#voice-save").disabled');
            assert.equal(await main.read("#sheet-title"),"设置");
            assert.ok(await main.js('!document.querySelector("#voice-config,#voice-input") && document.querySelectorAll("dialog[open]").length===1'));
        };
        const begin=async()=>{
            await mic();await respond("voiceConfig",{config});
            await respond("voiceStart",{});
            await phase("recording");
            assert.ok(await main.js(`(()=>{
                const mic=document.getElementById("task-voice");
                return mic.getAttribute("aria-pressed")==="true" && getComputedStyle(mic.querySelector("svg")).display==="none" &&
                    getComputedStyle(mic,"::after").content!=="none" && document.querySelector("#sheet [data-save]").disabled;
            })()`),"mic changes to stop while recording, save waits for the draft");
        };
        const checkGuide=async language=>{
            await anchored();
            const [status,...fields]={
                zh:["录音中","任务","清单","重要程度","时间","重复","提醒","子步骤"],
                "zh-Hant":["錄音中","任務","清單","重要程度","時間","重複","提醒","子步驟"],
                en:["Recording","Task","List","Priority","Time","Repeat","Reminder","Steps"]
            }[language];
            assert.equal(await main.read("#voice-status"),status);
            assert.match(await main.read(".voice-duration"),/^\d:\d\d \/ 5:00$/);
            assert.deepEqual(await main.js('Array.from(document.querySelectorAll("#voice-guide li"),li=>li.innerText)'),fields);
            const body=await main.js('document.querySelector("#voice-popover .voice-detail").innerText');
            assert.equal(body.replace(/\s/g,""),fields.join(""),"show only the seven dictation cues without an example or provider address");
            assert.ok(await layout("#voice-guide,.voice-card,#voice-cancel"),"recording controls and field labels remain visible");
            assert.ok(await main.js('document.querySelector(".voice-card").scrollHeight<=document.querySelector(".voice-card").clientHeight+1'),
                "the recording card fits without scrolling at 150%");
        };
        const stop=async text=>{
            await mic();await respond("voiceStop",{text});await phase("parsing");
        };
        const taskFields=async()=>{
            await main.fill("#task-title","手动输入");
            await main.fill("#task-notes","保留笔记");
            await select("task-list","life");await select("task-priority","1");
            await select("field-date","2027-02-10");await select("field-time","08:30");
            await select("task-reminder","5");await select("task-repeat","daily");
            await main.fill("#repeat-interval","3");await main.fill("#task-tags","私人");
            await main.click("[data-step]");
            await main.fill("#steps input[type=text]","手动步骤");
            await main.click("#steps input[type=checkbox]");
            await main.js('document.querySelector("#sheet .sheet-body").scrollTop=0');
        };
        assert.equal(voiceCalls().length,0,"no mic, Keychain or API access on launch and normal editing");
        await act("newTask");
        await taskFields();
        assert.ok(await main.js(`(()=>{
            const field=document.getElementById("task-title"),a=field.getBoundingClientRect(),b=document.getElementById("task-voice").getBoundingClientRect();
            return b.right<a.right && b.top>a.top && b.bottom<a.bottom && b.left>=a.right-parseFloat(getComputedStyle(field).paddingRight);
        })()`),"microphone sits inside the right edge and outside the title text");
        const before=await snapshot(), noChat={...config,canParse:false,hasChatKey:false},noMic={...config,canTranscribe:false,hasSpeechKey:false};
        await unconfigured(noChat);
        await settingsLink(noChat);
        assert.equal(await value("speech-format"),"transcribe");
        assert.equal(await value("chat-format"),"chat");
        assert.equal(await value("chat-preset"),"");
        assert.equal(await value("chat-model"),config.chatModel,"preserve legacy custom model");
        assert.deepEqual((await options("chat-format")).sort(),["anthropic","chat","deepseek","gemini","responses"]);
        const savedHint=await main.js('document.querySelector("#speech-key").placeholder');
        await main.fill("#speech-url","HTTPS://TRANSCRIBE.invalid/v1/models/");
        assert.equal(await main.js('document.querySelector("#speech-key").placeholder'),savedHint,"normalized endpoint recognizes saved key");
        await main.fill("#chat-url","https://gateway.invalid/v1/chat/completions");
        await select("chat-format","responses");
        assert.equal(await value("chat-url"),"https://gateway.invalid/v1");
        assert.equal(await value("chat-model"),config.chatModel,"compatible format changes preserve custom models");
        await select("chat-format","chat");
        await main.click("#voice-shared");
        await select("chat-preset","gpt-5.4-mini");
        await select("chat-format","responses");
        assert.equal(await value("chat-model"),"gpt-5.4-mini","switching compatible formats keeps the chosen model");
        assert.ok(await main.js('document.querySelector("#voice-shared").checked && !document.querySelector("#voice-shared").disabled'));
        const gpt=await options("chat-preset");
        assert.ok(gpt.some(id=>/^gpt-6/.test(id)) && gpt.some(id=>id.includes("nano")) && gpt.includes("gpt-4o-mini"));
        await select("chat-format","anthropic");
        assert.ok(await main.js('document.querySelector("#voice-shared").disabled && !document.querySelector("#voice-shared").checked && !document.querySelector("#voice-split").hidden && !document.querySelector("#chat-endpoint").hidden'));
        assert.equal(await value("chat-url"),"https://api.anthropic.com/v1");
        assert.match(await value("chat-model"),/^claude-/);
        await main.fill("#chat-key","test-claude");
        await select("chat-format","deepseek");
        assert.match(await value("chat-model"),/^deepseek-/);
        assert.match(await value("chat-url"),/^https:\/\/api\.deepseek\.com/);
        assert.equal(await value("chat-key"),"");
        await select("speech-format","gemini");
        await select("chat-format","gemini");
        assert.ok(await main.js('!document.querySelector("#voice-shared").disabled && !document.querySelector("#voice-shared").checked'));
        await main.click("#voice-shared");
        await main.fill("#speech-url","https://mock.invalid/v1beta/models/my-gemini:generateContent");
        assert.equal(await value("speech-model"),"my-gemini");
        await main.fill("#speech-key","mock-gemini");
        assert.equal(voiceCalls().length,seq,"model and key edits never query the network");
        await main.click("#chat-fetch");
        const gemini=await respond("voiceModels",{models:["my-gemini","my-gemini","test-flash"]});
        assert.equal(gemini.speech,false);
        assert.equal(gemini.config.speechKey,"mock-gemini");
        assert.equal(gemini.config.chatKey,"");
        assert.equal(gemini.config.chatFormat,"gemini");
        assert.equal((await options("chat-preset")).filter(id=>id==="my-gemini").length,1);
        await main.click("#speech-fetch");
        const stopped=await command("voiceModels");
        assert.equal(stopped.speech,true);
        await main.fill("#speech-url","https://changed.invalid/v1beta");
        await command("voiceCancel");
        await main.receive({type:"voiceResult",id:stopped.id,ok:true,models:["stale"]});
        assert.ok(!(await options("speech-preset")).includes("stale") && !(await options("chat-preset")).includes("my-gemini"));
        assert.equal(await value("speech-key"),"");
        await main.click("#voice-clear");
        assert.equal(voiceCalls().length,seq,"clear requires confirmation");
        await main.click("#voice-dismiss");await idle();
        assert.deepEqual(await snapshot(),before,"cancel settings preserves unsaved schedule, title, notes and steps");
        await unconfigured(noMic);
        await settingsLink(noMic);
        assert.ok(await layout("#sheet .sheet-body,#sheet .editor-actions"),"voice settings fit at 150%");
        assert.ok(await main.js('document.querySelector("#speech-key").type==="password" && document.querySelector("#speech-key").value===""'));
        assert.equal(await main.js('document.querySelector("#chat-model").value'),config.chatModel);
        await main.fill("#speech-key","test-token");
        await main.fill("#speech-url","https://new.invalid/v1");
        assert.equal(await main.js('document.querySelector("#speech-key").value'),"","typing another URL does not transfer the key");
        await main.fill("#speech-key","new-test-token");
        await select("speech-preset","whisper-1");
        await main.click("#voice-shared");
        assert.ok(await main.js('document.querySelector("#chat-endpoint").hidden'));
        assert.ok(await main.js('!document.querySelector("#voice-shared-warning").hidden'));
        await main.click("#voice-shared");
        const customID="vendor/custom-voice-model:"+"x".repeat(230);
        await main.fill("#chat-model",customID);
        assert.equal(await value("chat-preset"),"");
        assert.equal(await main.js('document.querySelector("#chat-model").maxLength'),256);
        await main.click("#chat-fetch");
        const lookup=await respond("voiceModels",{models:["vendor/custom:v2","vendor/custom:v2","<b>untrusted</b>","no spaces"]});
        assert.equal(lookup.config.speechKey,"","discovery only passes the selected credential");
        assert.equal(lookup.config.chatUrl,config.chatUrl);
        assert.equal(await value("chat-model"),customID);
        assert.deepEqual((await options("chat-preset")).slice(0,2),["vendor/custom:v2","<b>untrusted</b>"]);
        assert.ok(await main.js('!document.querySelector("#chat-preset b")'));
        await main.click("#chat-fetch");
        await respond("voiceModels",{ok:false,message:"Provider unavailable"});
        assert.match(await main.read("#chat-status"),/Provider unavailable/);
        assert.ok((await options("chat-preset")).includes("vendor/custom:v2"));
        assert.ok(await layout("#sheet .sheet-body,#sheet .editor-actions"),"long custom ID and provider error fit");
        await main.receive({type:"environment",loginEnabled:false});
        await main.click("#voice-save");
        const saved=await respond("voiceSave",{config});
        assert.deepEqual(saved.config,{speechFormat:"transcribe",speechUrl:"https://new.invalid/v1",speechModel:"whisper-1",speechKey:"new-test-token",
            chatFormat:"chat",chatUrl:config.chatUrl,chatModel:customID,chatKey:"",shared:false});
        await idle();
        assert.deepEqual(await snapshot(),before,"saving settings restores the same draft");
        assert.equal(voiceCalls().length,seq,"return from settings never opens the microphone");
        assert.equal(revision,initialRevision);
        await mic();
        const delayed=await command("voiceConfig");
        await mic();
        for(const type of ["keyDown","keyUp"])
            await main.send("Input.dispatchKeyEvent",{type,key:"Escape",code:"Escape",windowsVirtualKeyCode:27});
        await command("voiceCancel");await idle();
        await main.receive({type:"voiceResult",id:delayed.id,ok:true,config});
        assert.equal(voiceCalls().length,seq,"duplicate taps and a late Keychain reply cannot start recording after Escape");
        assert.deepEqual(await snapshot(),before);
        await mic();await respond("voiceConfig",{config});
        await respond("voiceStart",{ok:false,message:"No microphone"});
        await phase("error");assert.match(await main.read("#voice-status"),/No microphone/);
        await main.click("#voice-cancel");await idle();
        await begin();
        await main.receive({type:"voiceCancelled",message:"Interrupted"});
        await idle();
        assert.match(await main.read("#voice-hint"),/Interrupted/);
        await begin();await checkGuide("zh");
        await tap("#voice-cancel");await command("voiceCancel");await idle();
        assert.deepEqual(await snapshot(),before,"discard audio changes no draft fields");
        await begin();
        await main.js("performance.now=()=>Performance.prototype.now.call(performance)+300001;true");
        await phase("full");
        await main.js("delete performance.now");
        assert.equal(voiceCalls().length,seq,"five-minute limit does not upload before explicit stop");
        await mic();await respond("voiceStop",{ok:false,retry:true,message:"Offline"});
        await phase("retry");assert.match(await main.read("#voice-status"),/Offline/);
        assert.ok(await main.js('document.querySelector("#voice-guide").hidden'));
        assert.doesNotMatch(await main.read("#voice-popover"),/transcribe\.invalid|custom\.invalid/);
        await main.click("#voice-retry");await respond("voiceStop",{text:"组会原文"});
        const stale=await command("voiceParse");
        assert.deepEqual(stale,{id:stale.id,text:"组会原文"},"only the captured transcript goes to native parse");
        await main.click("#voice-cancel");await command("voiceCancel");await idle();
        await begin();
        await main.receive({type:"voiceResult",id:stale.id,ok:true,text:'{"title":"stale"}'});
        await phase("recording");
        assert.deepEqual(await snapshot(),before,"a cancelled parse may not replace the newer recording");
        await stop("请整理任务");
        await respond("voiceParse",{ok:false,message:"Try later"});
        await phase("retryParse");
        for(const bad of [
            {date:"2027-02-29"},{time:"25:00"},{priority:"2"},{steps:[null]},{tags:["x".repeat(65)]},
            {date:"2027-01-04",repeat:"weekly",weekdays:[1,1]}, {repeat:"none",interval:2},
            {date:"next"},{date:"next",repeat:"daily"},{date:"next",repeat:"weekly"},
            {date:"next",repeat:"weekly",weekdays:[]},{date:"next",repeat:"weekly",weekdays:[7]},
            {date:"next ",repeat:"weekly",weekdays:[1]},{date:"NEXT",repeat:"weekly",weekdays:[1]},
            {date:"next",repeat:"weekly",weekdays:[1],until:"next"},
            {date:"next",repeat:"weekly",weekdays:[1],until:"0001-01-01"},
            {repeat:"monthly",ordinal:-1},{reminderMinutes:43201},{unknown:true},{notes:"\u0000"},
            {date:"2027-01-04",repeat:"daily",until:"2027-01-05",count:2}
        ]){
            await main.click("#voice-retry");
            const req=await respond("voiceParse",{text:JSON.stringify({title:"Invalid",...bad})});
            assert.equal(req.text,"请整理任务","parse retry does not re-record or re-upload");
            await phase("retryParse");
            assert.deepEqual(await snapshot(),before,"invalid proposal leaves all unsaved fields intact");
        }
        const proposal={title:"语音测试",date:"2027-01-04",time:"00:00",list:"学习",priority:2,repeat:"weekly",interval:2,
            weekdays:[1,3],count:8,reminderMinutes:20,tags:["组会","<img>"],steps:["第一步","<button>"],notes:"实验室"};
        await main.click("#voice-retry");
        await respond("voiceParse",{text:"```json\n"+JSON.stringify(proposal)+"\n```"});await idle();
        assert.ok(await main.js('document.querySelector("#sheet").open'));
        assert.equal(revision,initialRevision,"AI never commits a task");
        assert.equal(await main.js('document.querySelectorAll("#repeat-preview .date-chip").length'),3);
        assert.equal(await main.js('document.querySelector("#task-title").value'),proposal.title);
        await resizeMain(main,960,760);
        await begin();await anchored();
        await stop("重新录音");
        const corrected=await respond("voiceParse",{text:JSON.stringify(proposal)});
        assert.deepEqual(corrected,{id:corrected.id,text:"重新录音"},"a second recording does not leak previous content");
        await idle();
        await main.fill("#task-title","核对完成");
        await main.click("[data-save]");await wait('!document.querySelector("#sheet").open');
        const last=(await main.state()).tasks.at(-1);
        assert.deepEqual([last.title,last.listId,last.priority,last.due,last.hasDueTime,last.reminderMinutes,last.repeat,last.repeatInterval,last.repeatWeekdays,last.repeatCount,
            last.notes,last.tags,last.steps.map(s=>s.title),last.steps[0].done],
            ["核对完成","study",2,"2027-01-04T00:00:00",true,20,"weekly",2,10,8,"保留笔记\n实验室","私人 组会 <img>",["手动步骤",...proposal.steps],true]);
        for(const secret of ["new-test-token","custom.invalid","请整理任务","组会原文","重新录音"])assert.ok(!xml.includes(secret));
        await act("newTask");await select("task-list","study");
        await begin();await stop("每月最后一个周五");
        await respond("voiceParse",{text:JSON.stringify({title:"汇报",list:"不存在的清单",date:"2027-01-29",time:"",
            repeat:"monthly",ordinal:-1,weekday:5,until:"2027-12-31"})});
        await idle();
        assert.ok(await main.js('document.querySelector("#voice-hint").classList.contains("danger")'));
        assert.deepEqual(await main.js('["task-list","repeat-pattern","repeat-ordinal","repeat-weekday","repeat-end","repeat-until"].map(id=>document.getElementById(id).value)'),
            ["study","weekday","-1","5","date","2027-12-31"]);
        await main.click(".editor-actions [data-close]");await main.click("[data-confirm-delete]");
        await act("settings");await main.click('[data-tab="5"]');
        await respond("voiceConfig",{config});await main.click("#voice-clear");await main.click("#voice-clear");
        await respond("voiceClear",{config:{...config,canTranscribe:false,canParse:false}});
        assert.equal(revision,initialRevision+1,"voice configuration and cancelled drafts do not modify planner state");
        await resizeMain(main,400,520);
        const language=async code=>{
            await act("settings");
            await main.click('[data-language="'+code+'"]');
            await wait('document.documentElement.lang==='+JSON.stringify(code==="zh"?"zh-Hans":code));
            await main.click(".editor-actions [data-close]");
        };
        await language("en");
        await act("settings");await main.click('[data-tab="5"]');
        await respond("voiceConfig",{config:{...config,speechFormat:"transcribe",chatFormat:"anthropic",chatModel:"claude-custom"}});
        assert.equal(await value("chat-model"),"claude-custom");
        assert.match(await main.read("#chat-fetch"),/Fetch models/);
        assert.match(await main.read("#voice-split"),/separate/);
        assert.ok(await layout("#sheet .sheet-body,#sheet .editor-actions"),"English voice settings fit narrow windows");
        await main.click("#chat-fetch");
        await command("voiceModels");
        await main.receive({type:"voiceCancelled",message:"Interrupted"});
        assert.match(await main.read("#chat-fetch"),/Fetch models/);
        await main.click("#speech-fetch");await command("voiceModels");
        await main.click('[data-tab="0"]');await command("voiceCancel");
        await main.click('[data-tab="5"]');
        await respond("voiceConfig",{config});
        await select("chat-format","anthropic");
        await main.fill("#chat-url","https://gateway.invalid/v1/messages");
        await main.fill("#chat-key","fake-key");
        await main.click("#chat-fetch");
        await respond("voiceModels",{models:["vendor/claude-test:one"]});
        await select("chat-preset","vendor/claude-test:one");
        assert.equal(await value("chat-model"),"vendor/claude-test:one");
        await main.click("#voice-save");
        const partial={...noMic,speechFormat:"transcribe",chatFormat:"anthropic",chatUrl:"https://gateway.invalid/v1",
            chatModel:"vendor/claude-test:one",hasChatKey:true};
        const split=await respond("voiceSave",{config:partial});
        assert.deepEqual(split.config,{speechFormat:"transcribe",speechUrl:config.speechUrl,speechModel:config.speechModel,speechKey:"",
            chatFormat:"anthropic",chatUrl:"https://gateway.invalid/v1/messages",chatModel:"vendor/claude-test:one",chatKey:"fake-key",shared:false});
        assert.match(await main.read("#sheet .form-error"),/Saved.*transcription.*recording/);
        assert.equal(await value("chat-key"),"");
        assert.match(await main.js('document.querySelector("#chat-key").placeholder'),/Saved/);
        await main.fill("#speech-key","fake-speech");
        await main.click("#voice-save");
        const retry=await respond("voiceSave",{config:{...partial,hasSpeechKey:true,canTranscribe:true}});
        assert.equal(retry.config.chatKey,"","newly saved key is preserved by native, never sent back to the page");
        assert.equal(retry.config.chatUrl,partial.chatUrl);
        await act("newTask");await unconfigured(noChat);
        assert.match(await main.read("#voice-pref"),/Settings/i);
        await main.click("#voice-cancel");await idle();
        await begin();await checkGuide("en");
        await main.click("#voice-cancel");await command("voiceCancel");await idle();
        await main.click(".editor-actions [data-close]");
        await wait('!document.querySelector("#sheet").open');
        // Exercise cross-language drafts with simulated native transcription and extraction replies.
        for (const [ui,text,title,list] of [
            ["en","周一早上九点复习，放到学习清单","复习","学习"],
            ["zh-Hant","Study every Monday at nine in the morning on my Study list.","Study","Study list"],
            ["zh","每週一早上九點看書，放進學習清單","看書","學習清單"]
        ]) {
            await language(ui);
            await act("newTask");await begin();await checkGuide(ui);
            await stop(text);
            const request=await respond("voiceParse",{text:JSON.stringify({title,list,date:"2027-01-04",time:"09:00",repeat:"weekly",weekdays:[1]})});
            assert.equal(request.text,text,"dictation is passed through verbatim, regardless of UI language");
            await idle();
            assert.deepEqual(await main.js('["task-title","task-list","field-time","task-repeat"].map(id=>document.getElementById(id).value)'),
                [title,"study","09:00","weekly"]);
            await main.click(".editor-actions [data-close]");await main.click("[data-confirm-delete]");
            await wait('!document.querySelector("#sheet").open');
        }
        await act("newTask");
        for(const [spoken,title,date,time] of [
            ["明天下午两点半开组会。","开组会","2028-02-29","14:30"],
            ["後天上午九點交報告","交報告","2028-03-01","09:00"],
            ["今天 23:59 取快递","取快递","2028-02-28","23:59"],
            ["Tomorrow at 3:30 pm, call Alex.","call Alex","2028-02-29","15:30"],
            ["Today at 12 a.m. email Jo","email Jo","2028-02-28","00:00"]
        ]){
            await begin();
            await main.js(`window.RealDate=Date;window.Date=class extends RealDate {
                constructor(...args){super(...(args.length?args:["2028-02-28T23:59:59"]));}
            };true`);
            let stopRequest;
            try {await mic();stopRequest=await command("voiceStop");}
            finally {await main.js("window.Date=RealDate;delete window.RealDate;true");}
            await main.receive({type:"voiceResult",id:stopRequest.id,ok:true,text:spoken});
            await idle();
            assert.deepEqual(await main.js('["task-title","field-date","field-time"].map(id=>document.getElementById(id).value)'),
                [title,date,time],"single request using the day before the transcription delay");
        }
        for(const spoken of ["明天下午两点开会提前十分钟提醒","明天三点开会","明天上午九点开会，改到十点","Tomorrow at 3 pm call Alex urgently"]){
            await begin();await stop(spoken);
            const req=await respond("voiceParse",{text:JSON.stringify({title:"Check",date:"tomorrow",time:"10:00"})});
            assert.equal(req.text,spoken,"uncertain or compound input still goes to extraction");
            await idle();
        }
        for(const [clock,weekdays,time,date,expected] of [
            ["2027-12-31T21:30:59",[1],"09:00","next","2028-01-03"],
            ["2027-12-31T21:30:59",[5],"21:30","next","2027-12-31"],
            ["2027-12-31T21:30:59",[5],"21:29","next","2028-01-07"],
            ["2027-12-31T21:30:59",[5,1,0],"09:00","next","2028-01-02"],
            ["2027-12-31T21:30:59",[5],"","next","2027-12-31"],
            ["2028-02-28T23:55:00",[2],"12:00","next","2028-02-29"],
            ["2027-03-13T23:55:00",[1],"08:00","next","2027-03-15"],
            ["2027-03-13T23:55:00",[1],"08:00","2027-04-05","2027-04-05"]
        ]){
            await begin();
            // The extraction response arrives under a different clock, even across midnight.
            await main.js(`window.RealDate=Date;window.Date=class extends RealDate {
                constructor(...args){super(...(args.length?args:[${JSON.stringify(clock)}]));}
            };true`);
            try {await stop("weekly at "+time);}
            finally {await main.js("window.Date=RealDate;delete window.RealDate;true");}
            await respond("voiceParse",{text:JSON.stringify({title:"Weekly",date,time,repeat:"weekly",weekdays})});
            await idle();
            assert.equal(await value("field-date"),expected,"civil weekday for "+[clock,weekdays,time,date]);
        }
        await main.click(".editor-actions [data-close]");await main.click("[data-confirm-delete]");
        await act("newTask");
        const ambiguous=await snapshot();
        for(const text of ["not every Monday", "Every Monday and Thursday", "Every Monday except holidays",
            "Every Friday starting in March", "Do not repeat every Thursday", "每週一、三下午兩點", "每周一到周五",
            "下星期二开始每周一开会", "每個星期三，不要重複", "每周四，隔周一次", "每週一次健身", "每周三次", "每週一個任務", "Tuesday"]){
            await begin();await stop(text);
            await respond("voiceParse",{text:JSON.stringify({title:"Ambiguous",date:"next"})});
            await phase("retryParse");
            assert.deepEqual(await snapshot(),ambiguous,"no inferred rule for "+text);
            await main.click("#voice-cancel");await command("voiceCancel");await idle();
        }
        const meeting="每週一下午兩點開會,放到工作清單,標為重要提前十分鐘提醒我";
        const study="Study English every Friday at 3 in the afternoon. Add it to the Study List. This task is important. Remind me 15 minutes before.";
        for(const [text,fields,weekday] of [
            [meeting,{date:"2028-01-07"},null], // Friday is incompatible with the spoken Monday.
            [meeting,{date:"next",time:"14:00"},1],
            [study,{date:"2028-01-07",time:"15:00"},5],
            ["每个星期三早上背单词",{date:"next",repeat:"weekly"},3],
            ["每個禮拜天散步",{date:"next"},0],
            [study,{date:"next",repeat:"weekly",weekdays:[4]},4],
            [study,{date:"2028-01-07",repeat:"none"},null]
        ]){
            await begin();await stop(text);
            await respond("voiceParse",{text:JSON.stringify({title:"Review",...fields})});await idle();
            assert.equal(await value("task-repeat"),weekday===null?"none":"weekly",text);
            const day=await value("field-date");
            if(fields.date!=="next")assert.equal(day,fields.date,"preserve explicit dates");
            if(weekday!==null){
                assert.equal(new Date(day+"T00:00:00Z").getUTCDay(),weekday);
                assert.deepEqual(await main.js('Array.from(document.querySelectorAll("[data-weekday][aria-pressed=true]"),b=>Number(b.dataset.weekday))'),[weekday]);
            }
        }
        await main.click(".editor-actions [data-close]");await main.click("[data-confirm-delete]");
        assert.equal(voiceCalls().length,seq);
        console.log("PASS: Voice settings, multi-provider formats, editable and fetched models, credential isolation, inline guidance, recording, retry, cancellation, extraction, local weekly dates and editable draft.");
    }
    async function checkAccounts(port,main){
        const chooser=await page(port,"accounts.html");
        const active=kind=>until(()=>accountCalls.at(-1)?.kind===kind,"account "+kind);
        await resizeMain(chooser,532,708);
        await chooser.js("document.fonts.ready.then(()=>true)");
        const fits=()=>chooser.js("document.documentElement.scrollHeight<=innerHeight && document.documentElement.scrollWidth<=innerWidth");
        assert.ok(await fits(),"sign in fits the initial Mac viewport");
        assert.ok(await chooser.js('document.querySelector(".auth-card header img").naturalWidth===256'));
        assert.equal(await chooser.js("typeof CKHost.state"),"undefined");
        assert.equal(await chooser.js('document.querySelectorAll("[data-provider]:disabled").length'),5);
        assert.equal(await chooser.js('document.querySelector("#auth-cloud").hidden'),true);
        await chooser.click("#auth-more");
        assert.equal(await chooser.js('document.querySelector("#auth-cloud").hidden'),false);
        await chooser.click('[data-provider="google"]');
        await chooser.click("#auth-more");
        assert.equal(accountCalls.length,1,"unconfigured providers cannot start sign-in");
        const eye='[aria-controls="auth-password"]';
        await chooser.fill("#auth-password","temporary");
        await chooser.click(eye);
        assert.ok(await chooser.js('document.querySelector("#auth-password").type==="text"'));
        await chooser.js('window.dispatchEvent(new Event("blur"))');
        assert.ok(await chooser.js('document.querySelector("#auth-password").type==="password"&&document.querySelector("#auth-password").value==="temporary"'));
        await chooser.click(eye);
        await chooser.click('[data-mode="register"]');
        assert.ok(await fits(),"registration fits the initial Mac viewport");
        assert.ok(await chooser.js('document.querySelector("#auth-password").type==="password"&&!document.querySelector("#auth-password").value'));
        const picked=()=>chooser.js('document.querySelector(".avatar-choice canvas").dataset.portrait');
        for(let i=0;i<4;i++){
            const ids=await chooser.js('Array.from(document.querySelectorAll("[data-avatar]"),b=>Number(b.dataset.avatar))');
            assert.deepEqual(ids,Array.from({length:6},(_,n)=>i*6+n));
            assert.equal(await picked(),"0","browsing collections must not change the draft");
            await chooser.click(".avatar-next");
        }
        await chooser.click(".avatar-random");
        assert.notEqual(await picked(),"0");
        assert.equal(await chooser.js('document.querySelector("[data-avatar][aria-pressed=true]").dataset.avatar'),await picked());
        for (let back=Math.floor(Number(await picked())/6);back>0;back--) await chooser.click(".avatar-prev");
        await resizeMain(chooser,380,415);
        await chooser.click('[data-avatar="4"]');
        await chooser.fill("#auth-name","Test User");
        await chooser.fill("#auth-password","sample-only");
        await chooser.fill("#auth-confirm","mismatch");
        await chooser.click("#auth-submit");
        assert.equal(accountCalls.length,1);
        await chooser.fill("#auth-confirm","sample-only");
        await chooser.click('[aria-controls="auth-confirm"]');
        assert.ok(await chooser.js('document.querySelector("#auth-confirm").type==="text"&&document.querySelector("#auth-password").type==="password"'));
        await chooser.click("#auth-submit");await active("register");
        assert.equal(accountCalls.at(-1).avatar,4);
        assert.ok(await chooser.js('!document.querySelector("#auth-password").value&&!document.querySelector("#auth-confirm").value'));
        await chooser.receive({type:"account",message:"test error"});
        assert.equal(await chooser.read("#auth-status"),"test error");
        await chooser.click(".avatar-prev");
        await chooser.click('[data-avatar="23"]');
        await chooser.fill("#auth-password","sample-only");
        await chooser.fill("#auth-confirm","sample-only");
        await chooser.click("#auth-submit");
        await until(()=>accountCalls.at(-1)?.avatar===23,"last avatar submitted");
        await chooser.receive({type:"account",message:"test error"});
        await chooser.click('[data-mode="login"]');
        await chooser.fill("#auth-password","sample-only");
        await chooser.click("#auth-submit");await active("login");
        const providers=["google","apple","custom:wechat","facebook","phone"];
        await chooser.receive({type:"account",language:"en",providers:["phone"]});
        assert.deepEqual(await chooser.js('Array.from(document.querySelectorAll("[data-provider]")).filter(b=>b.offsetWidth).map(b=>b.dataset.provider)'),["phone"]);
        assert.ok(await chooser.js('document.querySelector("#auth-more").hidden'));
        await resizeMain(chooser,532,800);
        await chooser.receive({type:"account",language:"en",providers});
        await chooser.click('[data-mode="register"]');
        assert.ok(await fits(),"configured sign-in methods fit the initial Mac viewport");
        await resizeMain(chooser,380,415);
        for(const language of ["zh","zh-Hant","en"]){
            await chooser.receive({type:"account",language,providers});
            await chooser.click('[data-mode="register"]');
            assert.ok(await chooser.js("document.documentElement.scrollWidth<=innerWidth && document.querySelector('.auth-card').scrollWidth<=document.querySelector('.auth-card').clientWidth+1"),language+" chooser fits narrow windows");
            assert.equal(await chooser.read("#auth-submit"),{zh:"创建本机账号","zh-Hant":"建立本機帳號",en:"Create local account"}[language]);
            assert.equal(await chooser.read(".avatar-choice b"),{zh:"小龙","zh-Hant":"小龍",en:"Dragon"}[language]);
            assert.equal(await chooser.read('label[for="auth-name"]'),{zh:"用户名","zh-Hant":"使用者名稱",en:"Username"}[language]);
            await chooser.js('document.documentElement.style.fontSize="24px"');
            assert.ok(await chooser.js("document.documentElement.scrollWidth<=innerWidth && document.querySelector('.auth-card').scrollWidth<=document.querySelector('.auth-card').clientWidth+1"),language+" narrow chooser at 150%");
            await chooser.js('document.documentElement.style.removeProperty("font-size")');
        }
        for(const provider of providers.slice(0,4)){
            await chooser.click('[data-provider="'+provider+'"]');await active("oauth");
            assert.equal(accountCalls.at(-1).provider,provider);
            await chooser.click("#auth-cancel");await active("cancel");
            await chooser.receive({type:"account"});
        }
        await chooser.click('[data-provider="phone"]');
        await chooser.fill("#auth-number","+1 415 555 0100");
        await chooser.click("#auth-send");await active("code");
        assert.equal(accountCalls.at(-1).phone,"+14155550100");
        await chooser.receive({type:"account",sent:true});
        assert.ok(await chooser.js('document.querySelector("#auth-send").disabled'));
        await chooser.fill("#auth-code","123456");
        await chooser.click("#auth-submit");await active("phone");
        await chooser.receive({type:"account"});
        await chooser.click("#auth-offline");await active("offline");
        await chooser.send("Page.close");
        chooser.ws.close();pages.splice(pages.indexOf(chooser),1);
        await resizeMain(main,1110,750);
        const account={kind:"local",name:"<user> Sample",avatar:4};
        const sidebarAvatar=()=>main.js('document.querySelector("#account-button canvas").dataset.portrait');
        await main.receive({type:"account",account:{...offline,avatar:24}});
        assert.equal(await sidebarAvatar(),"0","invalid avatar falls back to first portrait");
        await main.click("#account-button");
        await main.click(".avatar-prev");
        await main.click('[data-avatar="22"]');
        assert.equal(await main.js('document.querySelector("#account-panel .profile-avatar").dataset.portrait'),"22");
        await main.click("#avatar-save");
        await until(()=>commands.some(c=>c.name==="accountAvatar"&&c.payload.avatar===22),"offline avatar save");
        assert.equal(await sidebarAvatar(),"0","only native acknowledgement updates sidebar");
        assert.ok(await main.js('document.querySelector("#account-switch").disabled && document.querySelector("#avatar-save").disabled'));
        await main.receive({type:"account",account:offline,avatarSaved:false});
        assert.ok(await main.js('document.querySelector("#avatar-status").classList.contains("error") && !document.querySelector("#avatar-save").disabled'));
        await main.click("#avatar-save");
        await until(()=>commands.filter(c=>c.name==="accountAvatar").length===2,"avatar retry");
        await main.receive({type:"account",account:{...offline,avatar:22},avatarSaved:true});
        assert.equal(await sidebarAvatar(),"22");
        await main.click("#account-close");
        await main.receive({type:"account",account});
        assert.equal(await sidebarAvatar(),"4");
        assert.equal(await main.read("#account-button b"),account.name);
        assert.equal(await main.js('document.querySelectorAll("#account-button user").length'),0);
        await main.click("#account-button");
        assert.ok(await main.js('document.querySelector("#account-panel").open'));
        await main.click(".avatar-next");
        await main.click('[data-avatar="8"]');
        await main.receive({type:"account",account});
        assert.equal(await main.js('document.querySelector(".avatar-choice canvas").dataset.portrait'),"8","no reset during a state refresh");
        await main.click("#account-close");
        await main.click("#account-button");
        assert.equal(await main.js('document.querySelector(".avatar-choice canvas").dataset.portrait'),"4","dismissal discards the draft");
        await main.receive({type:"account",account:{...account,kind:"cloud",status:"conflict"}});
        assert.equal(await main.js('document.querySelector("#account-conflict").hidden'),false);
        await main.receive({type:"account",account:{...account,kind:"cloud",status:"offline"}});
        await main.click("#account-retry");
        await until(()=>commands.some(c=>c.name==="cloudRetry"),"retry sync");
        await main.receive({type:"account",account});
        await main.click("#account-switch");
        await until(()=>commands.some(c=>c.name==="switchAccount"),"switch after flush");
        await main.receive({type:"account",account:offline});
        await main.click("#account-close");
        assert.ok(await main.js(`(()=>{
            const s=CKModel.fresh(),url="https://example.invalid/private?token=do-not-upload";
            const discarded={...CKModel.newTask(s,"inbox",null),title:"Keep this in Trash"};
            s.tasks.push(discarded);CKModel.moveToTrash(s,[discarded.id]);
            s.scheduleSources=[{id:"same",name:"Private",url,content:"fixture calendar",updatedUtc:""}];
            const base=CKModel.toXML(s),cloud=CKAccountXML(base,null);
            if(cloud.includes("do-not-upload") || !cloud.includes("fixture calendar") ||
               CKModel.parseXML(cloud).trash[0]?.id!==discarded.id)return false;
            s.scheduleSources[0].url="https://other.invalid";
            s.scheduleSources.push({...s.scheduleSources[0],id:"different"});
            const merged=CKModel.parseXML(CKAccountXML(CKModel.toXML(s),base));
            try{ CKAccountXML("<!DOCTYPE Dayfold><Dayfold/>",null);return false; }catch(_){}
            return merged.scheduleSources[0].url===url && merged.scheduleSources[1].url==="";
        })()`),"strip service URLs at export and restore only matching local subscriptions");
        console.log("PASS: isolated account chooser, registration, login, 24 avatars, save failure and retry, providers, SMS, sidebar controls and cloud XML privacy.");
    }
    async function run(){
        const portFile=path.join(profile,"DevToolsActivePort");await until(()=>fs.existsSync(portFile),"browser startup");
        const port=Number(fs.readFileSync(portFile,"utf8").split("\n")[0]),main=await page(port,"index.html"),widget=await page(port,"widget.html");
        await checkAccounts(port,main);
        const act=(name,payload={})=>main.receive({type:"action",name,payload});
        const wait=async fn=>until(()=>main.js(fn),fn);
        const today=await main.js("CKModel.localISO().slice(0,10)");
        await main.js(`Promise.all(["400","500","600","700"].map(w=>document.fonts.load(w+' 16px "Space Grotesk"',"CKYTODO"))
            .concat(["400","700"].map(w=>document.fonts.load(w+' 16px "Space Mono"',"12:00")))).then(faces=> {
                if(faces.some(group=>group.length!==1 || group[0].status!=="loaded"))throw Error("Missing local font");
                return true;
            })`);
        assert.match(await widget.js('getComputedStyle(document.querySelector("#date")).fontFamily'),/^CKYLemi/);
        await pressFeedback(main,".toolbar .primary","light");
        await pressFeedback(widget,"#add","dark");
        await checkSplitters(main);
        await checkWidgetSort(main,widget);
        await checkTaskUndo(main,widget);
        await checkTrash(main,widget);
        // Start in Chinese, switch in the open settings panel, then restore the
        // original language. None of this changes a task, list or imported event.
        assert.equal((await main.state()).options.language,"zh");
        assert.deepEqual((await main.state()).lists.map(l=>l.color),["#A882FF","#72CDFF","#62D9B9","#FFAD68"]);
        assert.equal(await main.js('(()=>{const s=CKModel.fresh();s.lists[0].color="bad";return CKModel.normalize(s).lists[0].color;})()'),"#A882FF");
        await main.js(`CKHost.change(s=>{
            s.tasks.push({...CKModel.newTask(s,"study",CKModel.localISO().slice(0,10)),id:"lang-task",title:"今天 <Task>"});
            s.lists.push({id:"lang-list",title:"工作",color:"#64Aa98"});
        })`);
        const preLanguage=await main.state();
        await wait('document.querySelector(".row-title")?.textContent.includes("Task")');
        await fontUsed(main,".row-title","Space Grotesk","Bold");
        await checkPalette(main,widget);
        await main.click('[data-action="settings"]');
        failNext=true;
        await main.click('[data-language="en"]');
        await wait('document.querySelector("#sheet .form-error").textContent.includes("测试写入失败")');
        assert.equal(await main.read("#sheet-title"),"设置");
        await checkTraditionalFont(main,'[data-language="zh-Hant"]');
        await main.click('[data-language="en"]');
        await wait('document.documentElement.lang==="en" && document.querySelector("#sheet-title").textContent==="Settings"');
        await until(()=>widget.js('document.documentElement.lang==="en" && document.querySelector("#hide").textContent==="Hide"'),"widget language");
        assert.equal(await main.js('document.querySelector("#sheet").open && document.querySelector("[data-language=en]").ariaPressed'),"true");
        assert.equal(await main.read(".editor-actions [data-close]"),"Done");
        assert.equal(await main.read("#page h1"),"Today");
        assert.ok((await widget.read("#rows")).includes("今天 <Task>"));
        await fontUsed(main,"#sheet-title","Space Grotesk");
        await fontUsed(main,"[data-tab='0']","Space Mono","Bold");
        await fontUsed(main,'[data-id="study"] .cut',"Space Grotesk","SemiBold");
        await fontUsed(widget,".edit b","Space Grotesk","Bold");
        await fontUsed(widget,".edit small","Space Mono","Bold");
        await fontUsed(widget,"#date","Space Mono");
        assert.equal(await main.read('[data-id="lang-list"] .cut'),"工作");
        assert.equal(await main.read('[data-id="study"] .cut'),"Study");
        assert.ok(xml.includes("<Language>en</Language>"));
        assert.deepEqual(await main.state(),{...preLanguage,options:{...preLanguage.options,language:"en"}});
        await main.click('[data-tab="2"]');
        assert.ok((await main.read(".sheet-body")).includes("Widget width"));
        await main.click(".editor-actions [data-close]");
        await main.js("window.previousLanguageSession=true");
        await main.send("Page.reload");
        await until(()=>main.js('!window.previousLanguageSession && document.documentElement.lang==="en" && document.querySelector("#page h1")?.textContent==="Today"').catch(()=>false),"English restores after reload");
        await checkPersonalization(main,widget);
        await act("editList",{id:"lang-list"});
        assert.equal(await main.read("#color-name"),"#64AA98");
        assert.equal(await main.js('document.querySelectorAll(".list-swatches :checked").length'),0);
        assert.equal(await main.js('document.querySelector("#revert-color").disabled'),true);
        await main.click('.list-swatches [value="#FFD761"]');
        assert.equal(await main.read("#color-name"),"Honey · #FFD761");
        await main.click("#revert-color");
        assert.equal(await main.read("#color-name"),"#64AA98");
        await main.click("[data-save]");await wait('!document.querySelector("#sheet").open');
        assert.deepEqual((await main.state()).lists,preLanguage.lists,"custom color and original spelling survive a no-op save");
        await act("editList",{id:"study"});
        assert.equal(await main.js('document.querySelector("#list-title").value'),"Study");
        assert.equal(await main.js('document.querySelector(".list-swatches :checked").ariaLabel'),"Mint");
        await main.fill("#list-color","#0102fe");
        assert.equal(await main.read("#color-name"),"#0102FE");
        assert.equal(await main.js('document.querySelectorAll(".list-swatches :checked").length'),0);
        await main.click('.list-swatches [value="#62D9B9"]');
        await main.click("[data-save]");
        await wait('!document.querySelector("#sheet").open');
        assert.deepEqual((await main.state()).lists,preLanguage.lists);
        await act("newTask");
        assert.equal(await main.read("#sheet-title"),"New Task");
        await main.click('[data-day="today"]');
        await main.fill("#task-repeat","weekly");
        assert.ok(/Mon|Tue|Wed|Thu|Fri|Sat|Sun/.test(await main.read("#repeat-preview")));
        assert.equal(await main.read("#repeat-unit"),"week");
        await main.click("[data-close]");
        assert.equal(await main.read("#delete-heading"),"Discard changes?");
        assert.equal(await main.read("[data-cancel-delete]"),"Keep editing");
        assert.ok(await main.js('document.activeElement.matches("[data-cancel-delete]")'));
        await main.click("[data-confirm-delete]");
        assert.ok(await main.js('!document.querySelector("#sheet").open'));
        await main.click('.nav-row[data-id="calendar"]');
        await main.click('[data-calendar-view="week"]');
        await wait('document.querySelector(".week-days")?.getAttribute("aria-label")==="Week schedule"');
        await fontUsed(main,".hour-axis span","Space Mono");
        assert.equal(await main.read(".calendar-actions [data-action=importSchedule]"),"Import");
        await main.click('[data-action="scheduleSources"]');
        assert.equal(await main.read("#sources-title"),"Calendar Sources");
        await main.click("#sources [data-dismiss]");
        await act("settings");
        await main.click('[data-language="zh-Hant"]');
        await wait('document.documentElement.lang==="zh-Hant" && document.querySelector("#sheet-title").textContent==="設定"');
        await until(()=>widget.js('document.documentElement.lang==="zh-Hant" && document.title==="CKYTODO 小組件"'),"Traditional widget");
        await checkTraditionalFont(main,"#sheet-title",".settings-tabs button","#query","[data-id=study] .cut",".hour-axis span",'[data-pref="fontScalePercent"]');
        await checkTraditionalFont(widget,"#scope","#date","#weekday",".edit b",".edit small","#hide");
        assert.equal(await main.js('document.querySelectorAll("[data-language][aria-pressed=true]").length'),1);
        assert.equal(await main.read('[data-language][aria-pressed=true]'),"繁體中文");
        assert.equal(await main.read('[data-id="study"] .cut'),"學習");
        assert.equal(await main.read('[data-id="calendar"] .cut'),"日曆");
        assert.equal(await main.read('[data-calendar-view="week"]'),"週");
        assert.match(await main.js('document.getElementById("query").placeholder'),/搜尋任務、清單或標籤/);
        assert.ok(xml.includes("<Language>zh-Hant</Language>"));
        await main.click('[data-tab="3"]');
        assert.match(await main.read("#font-panel"),/介面字體繁體中文/);
        assert.ok(await main.js('document.querySelector(".sheet-body").firstElementChild.id==="font-panel"'));
        assert.equal(await main.read("#font-import"),"＋ 匯入字體");
        const originalXML=xml;
        await main.click("#font-import");
        await wait('!document.querySelector("#font-apply").disabled');
        assert.match(await main.read("#font-picker"),/Demo <Font>/);
        assert.equal(await main.js('document.querySelector("#font-picker font")'),null);
        await main.fill("#font-preview","讀書會議 2026 13:30");
        await wait('getComputedStyle(document.querySelector("#font-preview")).fontFamily.startsWith("CKYFile")');
        await checkTraditionalFont(main,"#sheet-title");
        await main.click("#font-apply");
        await wait('getComputedStyle(document.querySelector("#sheet-title")).fontFamily.startsWith("CKYFile")');
        assert.equal(await main.js('document.querySelector("#font-preview").value'),"讀書會議 2026 13:30");
        await until(()=>widget.js('getComputedStyle(document.querySelector("#date")).fontFamily.startsWith("CKYFile")'),"widget adopts local font");
        await fontUsed(widget,"#date","Space Mono","Regular");
        assert.ok(await main.js('document.querySelector("#font-remove").disabled'));
        assert.equal(xml,originalXML,"local font settings leave portable backup data alone");
        await main.click('[data-tab="0"]');
        await main.click('[data-language="en"]');
        await wait('document.documentElement.lang==="en" && getComputedStyle(document.querySelector("#sheet-title")).fontFamily.includes("Space Grotesk")');
        await main.click('[data-language="zh-Hant"]');
        await wait('document.documentElement.lang==="zh-Hant" && getComputedStyle(document.querySelector("#sheet-title")).fontFamily.startsWith("CKYFile")');
        await main.click('[data-tab="3"]');
        await main.js('const picker=document.querySelector("#font-picker");picker.value="system:Courier New";picker.dispatchEvent(new Event("change"))');
        assert.match(await main.js('getComputedStyle(document.querySelector("#font-preview")).fontFamily'),/Courier New/);
        await main.click("#font-apply");
        await wait('getComputedStyle(document.querySelector("#query")).fontFamily.includes("Courier New")');
        await main.click("#font-reset");
        await wait('getComputedStyle(document.querySelector("#query")).fontFamily.includes("PingFang TC")');
        await until(()=>widget.js('getComputedStyle(document.querySelector("#date")).fontFamily.includes("PingFang TC")'),"widget font reset");
        await checkTraditionalFont(main,"#sheet-title","#query");
        await main.receive({type:"fontError",message:"Invalid font"});
        assert.equal(await main.read("#font-status"),"Invalid font");
        await checkTraditionalFont(main,"#sheet-title","#query");
        await main.click("#font-import");
        await wait('!document.querySelector("#font-apply").disabled');
        await main.click("#font-remove");
        assert.equal(await main.read("#font-remove"),"確認移除");
        assert.ok(fonts.imported[fontId]);
        await main.click("#font-remove");
        await wait('document.querySelector("#font-remove").hidden && !document.querySelector("#font-picker").value');
        assert.equal(fonts.imported[fontId],undefined);
        assert.ok(!xml.includes(fontId),"font keys stay out of regular saves");
        console.log("PASS: Imported TTF preview, editable sample, application on both views, per-language fonts, system choices, reset, removal and backup isolation.");
        assert.deepEqual((await main.state()).tasks,preLanguage.tasks);
        assert.deepEqual((await main.state()).lists,preLanguage.lists);
        await main.click(".editor-actions [data-close]");
        await act("editList",{id:"study"});
        assert.equal(await main.js('document.getElementById("list-title").value'),"學習");
        await main.click("[data-save]");await wait('!document.querySelector("#sheet").open');
        assert.deepEqual((await main.state()).lists,preLanguage.lists,"the display name does not replace the saved original");
        await act("editList",{id:"lang-list"});
        await main.fill("#list-title","任务、设置与日历");
        await main.click("[data-save]");await wait('!document.querySelector("#sheet").open');
        assert.equal(await main.read('[data-id="lang-list"] .cut'),"任务、设置与日历","custom names match the user’s exact spelling");
        await act("newTask");
        assert.equal(await main.read("#sheet-title"),"新增任務");
        await checkTraditionalFont(main,"#task-title","#field-date","#task-priority",".editor-actions [data-save]");
        assert.equal(await main.js('document.querySelector("#task-voice").title'),"語音輸入");
        await main.click(".editor-actions [data-close]");
        await act("settings");
        await main.click('[data-language="zh"]');
        await wait('document.documentElement.lang==="zh-Hans" && document.querySelector("#sheet-title").textContent==="设置"');
        assert.equal(await main.read('[data-id="lang-list"] .cut'),"任务、设置与日历");
        await until(()=>widget.js('document.querySelector("#hide").textContent==="收起"'),"widget language restored");
        assert.match(await widget.js('getComputedStyle(document.querySelector("#date")).fontFamily'),/^CKYLemi/);
        await main.click(".editor-actions [data-close]");
        await main.js('CKHost.change(s=>{s.lists=s.lists.filter(l=>l.id!=="lang-list"); s.tasks=[];s.options.calendarView="month";})');
        await act("today");
        await act("newList");
        await main.click('[name="list-swatch"][value="#62D9B9"]');
        await main.click(".editor-actions [data-close]");
        assert.equal(await main.read("#delete-heading"),"放弃更改？");
        await main.click("[data-cancel-delete]");
        await main.click("#revert-color");await main.click(".editor-actions [data-close]");
        assert.ok(await main.js('!document.querySelector("#sheet").open'),"reverted color closes silently");
        await act("newList");await main.fill("#list-title","示例项目");await main.fill("#field-date",today);await main.fill("#field-time","19:00");
        assert.equal(await main.read("#color-name"),"香芋紫 · #A882FF");
        assert.equal(await main.js('document.querySelectorAll(".list-swatches input").length'),10);
        assert.equal(await main.js('new Set(Array.from(document.querySelectorAll(".list-swatches input"),el=>el.offsetTop)).size'),1);
        for(const {hex,zh} of await main.js("CKModel.listColors")){
            await main.click(`.list-swatches [value="${hex}"]`);
            assert.equal(await main.read("#color-name"),zh+" · "+hex);
            assert.equal(await main.js('document.querySelector("#list-color").value'),hex.toLowerCase());
        }
        await main.click("[data-save]");await wait('!document.querySelector("#sheet").open&&CKHost.state.lists.some(l=>l.title==="示例项目")');
        const listId=(await main.state()).lists.find(l=>l.title==="示例项目").id;
        assert.equal((await main.state()).lists.find(l=>l.id===listId).color,"#889EFF");
        await main.click(`.nav-row[data-group="list"][data-id="${listId}"]`);await act("newTask");
        assert.equal(await main.js('document.activeElement.id'),"task-title");
        await main.send("Input.insertText",{text:"测试中文输入 task"});
        await main.js('document.activeElement.dispatchEvent(new KeyboardEvent("keydown",{key:"Enter",metaKey:true,isComposing:true,bubbles:true}));');
        assert.equal(await main.js('document.querySelector("#sheet").open'),true);
        await widget.click("#date");
        await until(()=>commands.some(c=>c.name==="mainAction" && c.payload.name==="calendarDay"),"widget day reaches the host");
        assert.equal(await main.js('document.querySelector("#sheet").open && document.querySelector("#task-title").value'),"测试中文输入 task");
        await main.fill("#field-time","00:00");await main.click('[data-day="tomorrow"]');
        assert.equal(await main.js('document.querySelector("[data-day=tomorrow]").getAttribute("aria-pressed")'),"true");
        assert.equal(await main.js('document.querySelector("#field-time").value'),"00:00");
        await main.click('[data-day="clear"]');
        assert.equal(await main.js('document.querySelector("#field-date").value'),"");
        assert.equal(await main.js('document.querySelector("[data-day=clear]").disabled'),true);
        await main.fill("#field-date",today);await main.fill("#field-time","00:00");
        await main.fill("#task-repeat","monthly");await main.fill("#task-priority","2");await main.fill("#task-notes","会议纪要");
        await main.fill("#task-tags","review");await main.click("[data-step]");await main.fill(".step input[type=text]","第一步");
        await main.js('document.querySelector(".step input[type=text]").dispatchEvent(new KeyboardEvent("keydown",{key:"Enter",bubbles:true}));');
        await main.send("Input.insertText",{text:"第二步"});
        failNext=true;await main.click("[data-save]");await wait('document.querySelector(".form-error")?.textContent==="测试写入失败"');
        assert.equal(await main.js('document.querySelector("#task-title").value'),"测试中文输入 task");
        await main.click("[data-save]");await wait('!document.querySelector("#sheet").open&&CKHost.state.tasks.length===1');
        const first=(await main.state()).tasks[0];assert.equal(first.steps.length,2);assert.equal(first.listId,listId);assert.equal(first.hasDueTime,true);
        await main.js('CKHost.change(s=>{s.tasks[0].reminderMinutes=45;})');
        await until(()=>widget.js('Boolean(document.querySelector("#dots .now.on"))'),"today has a widget deadline");
        assert.deepEqual(await widget.js(`(()=>{
            const today=document.querySelector("#dots .now.on");
            return [getComputedStyle(today).backgroundColor,getComputedStyle(today,"::after").backgroundColor];
        })()`),["rgb(168, 130, 255)","rgb(183, 232, 117)"],"today retains purple and green when a task is due");
        await widget.click("#dots i[data-day]");
        const firstDay=today.slice(0,8)+"01";
        await wait(`document.querySelector('.day.selected')?.dataset.date==="${firstDay}"`);
        const gap=await widget.js(`(()=>{
            const map=document.querySelector("#dots"),cells=[...map.children];
            const i=cells.findIndex((cell,index)=>cell.dataset.day && index%7<6 && cells[index+1]?.dataset.day);
            const a=cells[i].getBoundingClientRect(),b=cells[i+1].getBoundingClientRect();
            return {x:a.right+(b.left-a.right)/4,y:a.top+a.height/2,day:cells[i].dataset.day};
        })()`);
        const point={x:gap.x,y:gap.y};
        await widget.send("Input.dispatchMouseEvent",{type:"mouseMoved",...point});
        assert.equal(await widget.js('document.querySelector("#dots .pointed")?.dataset.day'),gap.day);
        await widget.send("Input.dispatchMouseEvent",{type:"mousePressed",button:"left",clickCount:1,...point});
        await widget.send("Input.dispatchMouseEvent",{type:"mouseReleased",button:"left",clickCount:1,...point});
        await wait(`document.querySelector('.day.selected')?.dataset.date==="${gap.day}"`);
        const lastDay=await widget.js('document.querySelector("#dots i:last-child").dataset.day');
        await main.click('[data-calendar-view="day"]');
        await widget.click("#dots i:last-child");
        await wait(`document.querySelector('.time-track')?.dataset.column==="${lastDay}"`);
        assert.equal((await main.state()).options.calendarView,"day");
        await widget.js('document.querySelector("#dots").focus()');
        await widget.send("Input.dispatchKeyEvent",{type:"keyDown",key:"Enter",code:"Enter",text:"\r",windowsVirtualKeyCode:13});
        await widget.send("Input.dispatchKeyEvent",{type:"keyUp",key:"Enter",code:"Enter",windowsVirtualKeyCode:13});
        await wait(`document.querySelector('.time-track')?.dataset.column==="${today}"`);
        await main.click('[data-calendar-view="month"]');
        assert.match(await main.read(".rail"),/示例项目/);assert.match(await main.read(".rail"),/测试中文输入 task/);
        const stamp=today.replaceAll("-","");
        const nextStamp=await main.js('(()=>{const d=new Date();d.setDate(d.getDate()+1);return CKModel.localISO(d).slice(0,10).replaceAll("-","");})()');
        timetable=["BEGIN:VCALENDAR","VERSION:2.0","PRODID:-//CKYTODO//QA//EN","BEGIN:VEVENT","UID:qacourse","DTSTAMP:20260101T000000Z",
            "DTSTART:"+stamp+"T093000","DTEND:"+stamp+"T110000","RRULE:FREQ=WEEKLY;COUNT=3","SUMMARY:实验课 <img>","LOCATION:实验室 3","DESCRIPTION:请带实验记录",
            "END:VEVENT","BEGIN:VEVENT","UID:day","DTSTART;VALUE=DATE:"+stamp,"SUMMARY:全天选课",
            "END:VEVENT","BEGIN:VEVENT","UID:short","DTSTART:"+stamp+"T234900","DTEND:"+stamp+"T235900","SUMMARY:十分钟讨论",
            "END:VEVENT","BEGIN:VEVENT","UID:overnight","DTSTART:"+stamp+"T223000","DTEND:"+nextStamp+"T013000","SUMMARY:跨夜观测",
            "END:VEVENT","END:VCALENDAR"].join("\r\n");
        async function fillsPane(selector) {
            const fits=await main.js(`(()=>{const pane=document.querySelector(".calendar-pane"), grid=document.querySelector(${JSON.stringify(selector)});
                if(!grid)return false;
                return Math.abs(pane.getBoundingClientRect().bottom - parseFloat(getComputedStyle(pane).paddingBottom) - grid.getBoundingClientRect().bottom)<2;
            })()`);assert.ok(fits,selector+" fills remaining calendar height");
        }
        async function resize(width,height){
            await resizeMain(main,width,height);
        }
        async function checkCurrentTime() {
            await main.click('[data-action="calendarToday"]');
            const info=await main.js(`(()=>{
                const grid=document.querySelector(".time-grid-scroll"), marker=grid.querySelector(".now-rule");
                const track=marker.parentElement, label=grid.querySelector(".now-label");
                const box=grid.getBoundingClientRect(), body=track.getBoundingClientRect(), line=marker.getBoundingClientRect();
                const [h,m]=label.textContent.split(":").map(Number);
                const top=body.top+(h-Number(track.dataset.first)+m/60)*body.height/Number(track.dataset.hours);
                const head=grid.querySelector(".time-head").getBoundingClientRect(), left=grid.querySelector(".hour-axis").getBoundingClientRect().right;
                return [grid.querySelectorAll(".now-rule").length,track.dataset.column,Math.abs(line.top+line.height/2-top)<3.1,
                    head.top>=box.top && line.top>head.bottom && line.bottom<box.top+grid.clientTop+grid.clientHeight+1 &&
                    line.left>=left && line.right<=box.left+grid.clientLeft+grid.clientWidth+1,
                    getComputedStyle(marker).pointerEvents];
            })()`);
            assert.deepEqual(info,[1,today,true,true,"none"],"Today reveals the current minute without intercepting clicks");
        }
        await resize(1360,800);await fillsPane(".calendar-pane>.monthgrid");
        const monthHeight=()=>main.js('document.querySelector(".calendar-pane>.monthgrid").clientHeight');
        const height=await monthHeight();await resize(1360,1000);await fillsPane(".calendar-pane>.monthgrid");
        assert.ok((await monthHeight())-height>195,"month rows grow when the window grows");
        await main.click('[data-action="jumpDate"]');await main.fill("#jump-value","2027-02-22");
        await main.click('#date-jump button[type=submit]');await wait('document.querySelector(".day.selected")?.dataset.date==="2027-02-22"');
        assert.equal(await main.js("CKHost.state.options.calendarView"),"month");
        const selectedDay=()=>main.js('document.querySelector(".calendar-pane .day.selected").dataset.date');
        for(const [year,end] of [[2027,28],[2028,29]]) {
            await act("calendarDay",{day:(year-1)+"-12-31"});
            const turn=step=>main.click('.calendar-pane [data-month="'+step+'"]');
            await turn(1);await turn(1);
            const february=year+"-02-"+end;
            assert.equal(await selectedDay(),february);
            await turn(1);assert.equal(await selectedDay(),year+"-03-31","restore day 31 after February");
            await turn(-1);await turn(-1);assert.equal(await selectedDay(),year+"-01-31","month navigation is reversible");
            await turn(1);await main.click('.calendar-pane [data-date="'+february+'"]');await turn(1);
            assert.equal(await selectedDay(),year+"-03-"+end,"explicit date selection resets the preferred day");
        }
        await main.click('[data-action="calendarToday"]');
        await main.click('[data-action="importSchedule"]');
        await wait('CKHost.state.scheduleSources.length===1 && !document.querySelector("#sources").open && !document.querySelector("[data-action=importSchedule]").disabled');
        assert.doesNotMatch(await main.read(".toast"),/已导入|本地课表/);
        await main.click('[data-action="scheduleSources"]');
        await main.click('#sources [data-file]');await wait('!document.querySelector("#sources [data-file]").disabled');
        assert.equal((await main.state()).scheduleSources.length,1);
        await main.fill('#feed-url',"file:///Users/private/calendar.ics");await main.click('#sources [data-subscribe]');
        await wait('document.querySelector("#sources [data-status]").textContent.includes("HTTPS")');
        assert.equal(commands.filter(c=>c.name==="fetchSchedule").length,0);
        await main.fill('#feed-url',"https://example.invalid/"+'a'.repeat(8192));await main.click('#sources [data-subscribe]');
        await wait('document.querySelector("#sources [data-status]").textContent.includes("过长")');
        assert.equal(commands.filter(c=>c.name==="fetchSchedule").length,0);
        await main.fill('#feed-url',"webcal://example.invalid/feed?key=private#week");await main.fill("#feed-name","订阅课表");
        await main.click('#sources [data-subscribe]');
        await wait('CKHost.state.scheduleSources.length===2 && !document.querySelector("#sources [data-subscribe]").disabled');
        const subscription=(await main.state()).scheduleSources.find(s=>s.url);
        assert.equal(subscription.name,"订阅课表");assert.equal(subscription.url,"https://example.invalid/feed?key=private");
        assert.ok(!(await main.read("#sources")).includes("key=private"));
        failFeed=true;await main.click("#sources [data-refresh]");
        await wait('document.querySelector("#sources [data-status]").textContent==="网络暂时离线"');
        assert.deepEqual((await main.state()).scheduleSources.find(s=>s.url),subscription);
        failFeed=false;await main.click("#sources [data-dismiss]");
        assert.match(await main.read(".rail"),/实验课 <img>/);
        assert.equal(await main.js('document.querySelectorAll(".rail img").length'),0);
        const beforeDraft=await main.state();
        await main.click('.event-task[aria-label="为全天选课创建待办"]');
        assert.deepEqual(await main.js(`["task-title","field-date","field-time","task-notes"].map(id=>document.getElementById(id).value)`),
            ["全天选课",today,"",""],"all-day event keeps a date-only deadline");
        await main.click("#sheet [data-close]");
        assert.deepEqual(await main.state(),beforeDraft,"cancel leaves the timetable and task list intact");
        const todayCell=`.calendar-pane .day[data-date="${today}"]`;
        assert.ok(await main.js(`Boolean(document.querySelector('${todayCell}.has-deadline.selected[aria-current=date]'))`));
        assert.equal(await main.js(`getComputedStyle(document.querySelector('${todayCell} .digit')).backgroundColor`),"rgb(183, 232, 117)");
        await main.js('CKHost.change(s=>{s.tasks[0].done=true;s.options.calendarListDeadlines=false;s.options.calendarCompleted=true;})');
        await wait(`document.querySelector('${todayCell}.mark') && !document.querySelector('${todayCell}.has-deadline')`);
        assert.match(await main.read(".rail"),/测试中文输入 task/);
        await main.js('CKHost.change(s=>{s.options.calendarCompleted=false;})');
        await wait('!document.querySelector(".rail").textContent.includes("测试中文输入 task")');
        assert.match(await main.read(".rail"),/实验课/);
        assert.equal(await main.js(`Boolean(document.querySelector('${todayCell}.has-deadline'))`),false,"events alone do not mark an open deadline");
        await main.js('CKHost.change(s=>{s.options.calendarListDeadlines=true;})');
        await wait(`Boolean(document.querySelector('${todayCell}.has-deadline'))`);
        assert.match(await main.read(".rail"),/示例项目/);
        await main.js('CKHost.change(s=>{s.tasks[0].done=false;s.options.calendarListDeadlines=false;})');
        await wait('document.querySelector(".rail").textContent.includes("测试中文输入 task")');
        assert.ok(await main.js(`Boolean(document.querySelector('${todayCell}.has-deadline'))`),"open task alone also marks a deadline");
        await main.js('CKHost.change(s=>{s.options.calendarListDeadlines=true;s.options.calendarCompleted=true;})');
        await main.click('.nav-row[data-id="today"]');
        await wait(`Boolean(document.querySelector('.task-rail .mini .day.has-deadline[data-date="${today}"]'))`);
        await act("calendarDay",{day:today});
        await main.click('[data-calendar-view="week"]');await wait('Boolean(document.querySelector(".week-days"))');
        assert.ok(await main.js(`Boolean(document.querySelector('.week-day.has-deadline[data-date="${today}"][aria-current=date][aria-pressed=true]'))`));
        await fillsPane(".time-grid-scroll");
        assert.equal(await main.js('document.querySelectorAll(".time-track").length'),7);
        await checkCurrentTime();
        assert.match(await main.read(".all-row"),/全天选课/);
        const parallel=await main.js(`[...document.querySelectorAll(".time-track .time-chip.event")].filter(b=>b.textContent.includes("实验课")).map(b=>{
            const r=b.getBoundingClientRect();return {left:r.left,right:r.right,top:r.top};}).sort((a,b)=>a.left-b.left)`);
        assert.equal(parallel.length,2);assert.equal(parallel[0].top,parallel[1].top);assert.ok(parallel[0].right<=parallel[1].left+1);
        await main.js('document.querySelector(".time-grid-scroll").scrollTop=185');
        const offset=await main.js('document.querySelector(".time-grid-scroll").scrollTop');
        await main.js('CKHost.change(s=>{s.options.calendarCompleted=!s.options.calendarCompleted;})');
        assert.ok(offset>0);assert.equal(await main.js('document.querySelector(".time-grid-scroll").scrollTop'),offset);
        await main.click('[data-period="1"]');assert.match(await main.read(".week-days"),/实验课/);
        assert.equal(await main.js('document.querySelectorAll(".now-rule,.now-label").length'),0,"no clock outside this week");
        // Tomorrow can be the first day of the next week. The overnight class then extends its axis to midnight.
        const tomorrow=nextStamp.slice(0,4)+"-"+nextStamp.slice(4,6)+"-"+nextStamp.slice(6);
        if(await main.js('document.querySelector(".time-track").dataset.column')===tomorrow){
            assert.equal(await main.js('document.querySelector(".time-track").dataset.first'),"0");
            assert.match(await main.read(".time-track"),/跨夜观测/);
        }
        // The third occurrence is always clear of the overnight event, regardless of the weekday.
        await main.click('[data-period="1"]');assert.match(await main.read(".week-days"),/实验课/);
        await resize(1360,815);
        assert.ok(await main.js(`(()=>{const grid=document.querySelector(".time-grid-scroll");
            return document.querySelector(".time-track").dataset.first==="8" &&
                document.querySelector(".hour-axis").lastElementChild.textContent==="18:00" && grid.scrollHeight<=grid.clientHeight+1;})()`),
            "the full standard week fits on a desktop window");
        await main.click('[data-calendar-view="day"]');await wait('CKHost.state.options.calendarView==="day"');
        assert.match(await main.read(".pane"),/09:30–11:00/);
        assert.equal(await main.js('document.querySelector(".week-day").classList.contains("has-deadline")'),false,"recurring class alone does not mark a task date");
        await act("calendarToday");assert.match(await main.read(".pane"),/示例项目/);
        await checkCurrentTime();
        assert.ok(await main.js('document.querySelector(".week-day").classList.contains("has-deadline")'));
        await fillsPane(".time-grid-scroll");
        const duration=await main.js(`(()=>{const b=[...document.querySelectorAll(".time-chip")].find(b=>b.textContent.includes("十分钟讨论"));
            const mark=b.parentElement.querySelector(".time-span").getBoundingClientRect(),body=b.closest(".time-track").getBoundingClientRect();
            return [(mark.top-body.top)/body.height*1440,mark.height/body.height*1440];})()`);
        assert.ok(Math.abs(duration[0]-(23*60+49))<.1 && Math.abs(duration[1]-10)<.1,"short course uses its true start and end");
        await main.click('.time-track .time-chip.event[aria-label^="实验课"]');
        const detail=await main.read(".rail .schedule-card[open]");
        assert.match(detail,/实验室 3/);assert.match(detail,/请带实验记录/);
        assert.doesNotMatch(detail,/本地课表|订阅课表/);
        await main.click(".rail .schedule-card[open] .event-task");
        assert.deepEqual(await main.js(`["task-title","field-date","field-time","task-notes","task-repeat"].map(id=>document.getElementById(id).value)`),
            ["实验课 <img>",today,"09:30","实验室 3","none"],"copy only this occurrence's title, local start and location");
        assert.equal(await main.js('document.activeElement.id'),"task-title");
        await main.click("#sheet [data-close]");
        timetable=timetable.replace("实验课 <img>","调课后");
        const beforeRefresh=commands.filter(c=>c.name==="fetchSchedule").length;
        await main.js('CKHost.change(s=>{s.scheduleSources.find(x=>x.url).updatedUtc="2000-01-01T00:00:00Z";})');
        await until(()=>commands.filter(c=>c.name==="fetchSchedule").length>beforeRefresh,"automatic subscription refresh");
        await wait('CKHost.state.scheduleSources.find(s=>s.url).content.includes("调课后")');
        await main.click('[data-action="scheduleSources"]');await main.js("window.confirm=()=>true");
        await main.click("#sources [data-remove]");await wait('CKHost.state.scheduleSources.length===1 && !document.querySelector("#sources [data-file]").disabled');
        await main.click("#sources [data-dismiss]");
        await main.fill("#query","  示例项目  TASK  REVIEW   第一步 会议  ");
        await wait('document.querySelector(".row-excerpt")?.textContent==="子步骤 · 第一步"');
        assert.equal(await main.js('document.querySelectorAll(".task-row").length'),1,"all search terms can match different fields of one task");
        await main.fill("#query","第二步 不存在的关键词");await wait('!!document.querySelector(".pane .empty")');
        await main.fill("#query","会议纪要");await wait('document.querySelector(".row-title")?.textContent==="测试中文输入 task"');
        assert.equal(await main.js('document.querySelector(".row-excerpt")?.textContent'),"备注 · 会议纪要");
        const widgetList=`.edit[data-type="list"][data-id="${listId}"]`,widgetTask=`.edit[data-type="task"][data-id="${first.id}"]`;
        const taskHint=await widget.js(`document.querySelector(${JSON.stringify(widgetTask)}).title`);
        assert.ok(taskHint.includes(first.title) && taskHint.includes(first.due.slice(0,16).replace("T"," ")) &&
            taskHint.includes("示例项目"),"widget tooltip shows the full title, time and list");
        const activeWidgetItem=()=>widget.js('document.querySelector(\'.row.selected .edit[aria-current="true"]\')?.dataset.id || null');
        await widget.click(widgetList);
        await wait('document.querySelector("#sheet").open && Boolean(document.querySelector("#list-title"))');
        assert.equal(await activeWidgetItem(),listId);
        await main.fill("#list-title","示例项目（小组件）");await main.click("[data-save]");
        await until(()=>widget.js('CKHost.state.lists.some(l=>l.title==="示例项目（小组件）") && document.querySelector("#rows").textContent.includes("示例项目（小组件）")'),"updated widget entries");
        assert.equal(await activeWidgetItem(),listId,"selection follows identity across a row rebuild");
        await widget.click(widgetList);await wait('document.querySelector("#sheet").open && Boolean(document.querySelector("#list-title"))');
        await main.fill("#list-title","示例项目");await main.click("[data-save]");await wait('!document.querySelector("#sheet").open');
        await main.js("CKHost.change(s=>{s.options.widgetListDeadlines=false;})");
        await until(()=>widget.js('!document.querySelector(\'.edit[data-type="list"]\')'),"list leaves widget");
        await main.js("CKHost.change(s=>{s.options.widgetListDeadlines=true;})");
        await until(()=>widget.js('Boolean(document.querySelector(\'.edit[data-type="list"]\'))'),"list returns to widget");
        assert.equal(await activeWidgetItem(),null,"returning list starts unselected");
        await widget.click(widgetTask);await wait('document.querySelector("#sheet").open && Boolean(document.querySelector("#task-notes"))');
        assert.equal(await activeWidgetItem(),first.id);
        await main.fill("#task-notes","编辑途中完成");await main.js('document.querySelector("#task-notes").focus()');
        assert.equal(await main.js('document.querySelector("#task-reminder").value'),"45");
        await until(()=>widget.js(`Boolean(document.querySelector('input[data-toggle="${first.id}"]'))`),"widget task");
        await widget.click(`input[data-toggle="${first.id}"]`);await wait("CKHost.state.tasks.length===2");
        await until(async()=>await activeWidgetItem()===null,"completed widget row clears its selection");
        assert.equal(await main.js('document.activeElement.id'),"task-notes");await main.click("[data-save]");await wait('!document.querySelector("#sheet").open');
        const edited=(await main.state()).tasks.find(t=>t.id===first.id);assert.equal(edited.done,true);assert.equal(edited.notes,"编辑途中完成");
        await act("settings");
        await main.js(`(()=>{let el=document.querySelector('[data-pref="fontScalePercent"]');el.value="150";el.dispatchEvent(new Event("change",{bubbles:true}));})()`);
        await wait("CKHost.state.options.fontScalePercent===150");await main.click('[data-tab="2"]');
        await main.js(`(()=>{let el=document.querySelector('[data-pref="widgetScope"]');el.value="today";el.dispatchEvent(new Event("change",{bubbles:true}));})()`);
        await until(()=>widget.js("CKHost.state.options.widgetScope==='today'"),"widget filters");
        await main.click('[data-tab="3"]');await main.click('button[data-native="exportBackup"]');await until(()=>commands.some(c=>c.name==="exportBackup"&&c.payload.xml.includes("示例项目")),"native backup export");
        await main.click("button[data-close]");await widget.click("#add");await wait('document.querySelector("#sheet").open && document.querySelector("#field-date")');
        assert.equal(await main.js('document.querySelector("#field-date").value'),today);await main.click("button[data-close]");
        async function keyPress(key,code,modifiers=0) {
            const params={key,code:key,windowsVirtualKeyCode:code,modifiers};
            await main.send("Input.dispatchKeyEvent",{...params,type:"keyDown",text:key==="Enter"?"\r":""});
            await main.send("Input.dispatchKeyEvent",{...params,type:"keyUp"});
        }
        await act("editTask",first.id);
        await main.fill("#task-title","未保存的名称");await main.fill("#task-notes","取消删除仍可继续编辑");
        await main.js('document.querySelector("#task-notes").focus()');
        await keyPress("Escape",27);
        await wait('document.querySelector("#delete-confirm").open');
        assert.equal(await main.read("#delete-heading"),"放弃更改？");
        assert.equal(await main.read("#delete-object"),"未保存的名称");
        await keyPress("Enter",13);
        await wait('!document.querySelector("#delete-confirm").open && document.querySelector("#sheet").open');
        assert.equal(await main.js('document.activeElement.id'),"task-notes");
        assert.equal(await main.js('document.querySelector("#task-notes").value'),"取消删除仍可继续编辑");
        assert.deepEqual((await main.state()).tasks.find(t=>t.id===first.id),edited);
        await main.click("[data-delete]");
        assert.equal(await main.read("#delete-object"),edited.title);
        assert.match(await main.read("#delete-impact"),/2 个子步骤/);
        assert.ok(await main.js('document.activeElement.matches("[data-cancel-delete]")'));
        await keyPress("Enter",13,4);
        assert.ok(await main.js('document.querySelector("#delete-confirm").open'));
        await keyPress("Enter",13);
        await wait('!document.querySelector("#delete-confirm").open && document.querySelector("#sheet").open');
        assert.equal(await main.js('document.querySelector("#task-title").value'),"未保存的名称");
        assert.equal(await main.js('document.querySelector("#task-notes").value'),"取消删除仍可继续编辑");
        assert.ok(await main.js('document.activeElement.matches("[data-delete]")'));
        await main.click("[data-delete]");await keyPress("Escape",27);
        await wait('!document.querySelector("#delete-confirm").open && document.querySelector("#sheet").open');
        await resize(620,500);
        const longTitle="整理实验记录 <示例> ".repeat(35);
        await main.js(`CKHost.change(s=>{s.tasks.find(t=>t.id===${JSON.stringify(first.id)}).title=${JSON.stringify(longTitle)};})`);
        await main.click("[data-delete]");
        assert.equal((await main.read("#delete-object")).trim(),longTitle.trim());
        assert.ok(await main.js(`(()=>{const title=document.querySelector("#delete-object"), confirm=document.querySelector("[data-confirm-delete]").getBoundingClientRect();
            return title.scrollHeight>title.clientHeight && confirm.bottom<=innerHeight && confirm.right<=innerWidth;})()`));
        await main.click("[data-dismiss-delete]");
        assert.ok(await main.js('document.activeElement.matches("[data-delete]")'));
        await main.click("[data-delete]");await keyPress("Tab",9);
        assert.ok(await main.js('document.activeElement.matches("[data-confirm-delete]")'));
        failNext=true;
        await keyPress("Enter",13);
        await wait('document.querySelector("#sheet .form-error").textContent.includes("测试写入失败")');
        assert.equal(await main.js('document.querySelector("#task-notes").value'),"取消删除仍可继续编辑");
        await main.click("[data-delete]");await keyPress("Tab",9);
        await keyPress("Enter",13);
        await wait('!document.querySelector("#sheet").open');
        await resize(1360,815);
        assert.ok(!(await main.state()).tasks.some(t=>t.id===first.id));
        assert.equal((await main.state()).trash.find(t=>t.id===first.id).title,longTitle);
        const remaining=(await main.state()).tasks.length;assert.ok(remaining>0);
        await act("editList",listId);await main.click("[data-delete]");
        assert.equal(await main.read("#delete-heading"),"删除清单？");
        assert.match(await main.read("#delete-impact"),new RegExp(remaining+" 个任务会移入「收集箱」"));
        await main.click("[data-confirm-delete]");await wait('!document.querySelector("#sheet").open');
        assert.equal((await main.state()).tasks.length,remaining);
        assert.ok((await main.state()).tasks.every(x=>x.listId==="inbox"));
        const dragResult=await main.js(`(()=>{const a=document.querySelector('.nav-row[data-id="calendar"]'),b=document.querySelector('.nav-row[data-id="today"]'),dt=new DataTransfer();a.dispatchEvent(new DragEvent('dragstart',{bubbles:true,dataTransfer:dt}));b.dispatchEvent(new DragEvent('drop',{bubbles:true,clientY:b.getBoundingClientRect().top,dataTransfer:dt}));return true;})()`);
        assert.ok(dragResult);await wait('CKHost.state.options.workspaceOrder[0]==="calendar"');
        await main.js('CKHost.change(s=>{for(let i=0;i<36;i++)s.lists.push({id:"page-"+i,title:"分页 "+i,color:"#6951ab",due:null,hasDueTime:false});})');
        await main.js(`(()=>{
            const nav=document.querySelector("#navigation"),source=nav.querySelector('[data-id="inbox"]'),dt=new DataTransfer();
            window.testDragSource=source;window.testDragTransfer=dt;
            source.dispatchEvent(new DragEvent('dragstart',{bubbles:true,dataTransfer:dt}));
            nav.querySelector('[data-action="navPage"][data-dir="1"]').dispatchEvent(new DragEvent('dragover',{bubbles:true,dataTransfer:dt}));
        })()`);
        await wait('Boolean(document.querySelector(\'.nav-row[data-id="page-35"]\'))');
        assert.ok(await main.js("testDragSource.isConnected"));
        await main.js(`(()=>{const target=document.querySelector('.nav-row[data-id="page-35"]');target.dispatchEvent(new DragEvent('drop',{bubbles:true,clientY:target.getBoundingClientRect().bottom,dataTransfer:testDragTransfer}));})()`);
        await wait('CKHost.state.lists.at(-1).id==="inbox"');
        await resizeMain(main,660,500);
        await main.js("matchMedia('(max-width:720px)').matches");await main.click(".drawer-button");assert.ok(await main.js('document.querySelector(".shell").classList.contains("drawer-open")'));
        await main.click('.nav-row[data-id="calendar"]');assert.ok(await main.js('document.documentElement.scrollWidth<=innerWidth+1'));
        await main.click('[data-calendar-view="week"]');await wait('Boolean(document.querySelector(".time-grid-scroll.week-days"))');
        await fillsPane(".time-grid-scroll");
        assert.ok(await main.js('document.querySelector(".time-grid-scroll").scrollWidth>document.querySelector(".time-grid-scroll").clientWidth'));
        const lastWeekColumn=await main.js('document.querySelector(".time-head .week-day:last-child").dataset.date');
        const chosenInView=()=>main.js(`(()=>{
            const grid=document.querySelector(".time-grid-scroll"), heading=grid.querySelector('.week-day[aria-pressed="true"]');
            const cell=heading.getBoundingClientRect(),axis=grid.querySelector(".time-head .time-label").getBoundingClientRect();
            return cell.left>=axis.right-1 && cell.right<=grid.getBoundingClientRect().left+grid.clientLeft+grid.clientWidth+1;
        })()`);
        await main.js('document.querySelector(".time-grid-scroll").scrollLeft=0');
        await act("calendarDay",{day:lastWeekColumn});
        assert.ok(await chosenInView(),"jumping to the last day reveals its column");
        await main.click('[data-period="1"]');
        assert.ok(await chosenInView(),"week navigation follows the selected weekday");
        assert.ok(await main.js(`(()=>{const head=document.querySelector(".time-head").getBoundingClientRect(),table=document.querySelector(".time-grid-scroll").getBoundingClientRect();
            return head.height<45 && table.bottom-head.bottom>160;})()`),"compact headers leave space for the timetable");
        await main.js('document.querySelector(".time-grid-scroll").scrollLeft=139');
        const left=await main.js('document.querySelector(".time-grid-scroll").scrollLeft');assert.ok(left>0);
        await main.js('CKHost.change(s=>{s.options.calendarCompleted=!s.options.calendarCompleted;})');
        assert.equal(await main.js('document.querySelector(".time-grid-scroll").scrollLeft'),left);
        await checkCurrentTime();
        await main.click(".time-head .week-day");await wait('Boolean(document.querySelector(".agenda-heading"))');
        await main.click(".back-calendar");
        assert.ok(await main.js('document.activeElement.matches(".calendar-pane [data-date]")'));
        assert.ok(await main.js('document.documentElement.scrollWidth<=innerWidth+1'));
        // Exercise the date grid, exact and suggested times, and an advanced
        // weekly series through the same controls exposed to a Mac user.
        await act("newTask");await main.fill("#task-title","隔周工作坊");
        await main.click('[data-day="clear"]');await main.click("#schedule-time summary");
        await main.click('[data-time="14:00"]');
        assert.equal(await main.js('document.querySelector("#field-date").value'),today);
        assert.equal(await main.read("#schedule-time-value"),"14:00");
        await main.click("#schedule-date summary");await main.fill("#field-date","2030-04-06");
        await main.click('[data-shift-month="1"]');await main.click('[data-pick-day="2030-05-06"]');
        assert.equal(await main.read("#schedule-date-value"),"2030 · 5月6日 周一");
        await main.click("#schedule-time summary");await main.js('(()=>{const e=document.querySelector("#schedule-slot");e.value="09:30";e.dispatchEvent(new Event("change",{bubbles:true}));})()');
        assert.equal(await main.read("#schedule-time-value"),"09:30");
        await main.click("#schedule-time summary");await main.fill("#field-time","09:37");await main.click("#schedule-time summary");
        await main.fill("#task-repeat","weekly");await main.fill("#repeat-interval","2");await main.click('[data-weekday="3"]');
        await main.fill("#repeat-end","date");await main.fill("#repeat-until","2030-05-05");await main.click("[data-save]");
        await wait('document.querySelector(".form-error").textContent.includes("不能早于")');
        await main.fill("#repeat-end","count");await main.fill("#repeat-count","3");
        const stamps=()=>main.js('[...document.querySelectorAll("#repeat-preview .date-chip")].map(x=>x.title)');
        assert.deepEqual(await stamps(),["2030-05-06 09:37","2030-05-08 09:37","2030-05-20 09:37"]);
        await resize(400,520);
        assert.ok(await main.js('(()=>{const body=document.querySelector("#sheet .sheet-body"),save=document.querySelector("#sheet [data-save]").getBoundingClientRect();return body.scrollWidth<=body.clientWidth+1 && save.right<=innerWidth && save.bottom<=innerHeight;})()'));
        await main.click("[data-save]");await wait('!document.querySelector("#sheet").open');
        const series=(await main.state()).tasks.find(t=>t.title==="隔周工作坊");
        assert.equal(series.repeatInterval,2);assert.equal(series.repeatWeekdays,10);assert.equal(series.repeatCount,3);
        await act("editTask",series.id);
        assert.deepEqual(await stamps(),["2030-05-06 09:37","2030-05-08 09:37","2030-05-20 09:37"]);
        await main.fill("#task-repeat","monthly");await main.fill("#repeat-interval","1");await main.fill("#repeat-pattern","weekday");
        await main.fill("#repeat-ordinal","-1");await main.fill("#repeat-weekday","5");await main.fill("#repeat-end","date");await main.fill("#repeat-until","2030-06-28");
        assert.deepEqual(await stamps(),["2030-05-06 09:37","2030-05-31 09:37","2030-06-28 09:37"]);
        await main.click("#schedule-time summary");await main.click('[data-time=""]');
        assert.deepEqual(await stamps(),["2030-05-06 全天","2030-05-31 全天","2030-06-28 全天"]);
        await main.fill("#task-repeat","yearly");await main.fill("#repeat-end","count");await main.fill("#repeat-count","3");
        assert.deepEqual(await stamps(),["2030-05-06 全天","2030-05-31 全天","2031-05-30 全天"]);
        await main.fill("#repeat-count","1");assert.match(await main.read("#repeat-preview"),/最后一期/);
        await main.click("#sheet [data-close]");
        assert.equal(await main.read("#delete-heading"),"放弃更改？");
        await main.click("[data-confirm-delete]");
        assert.deepEqual((await main.state()).tasks.find(t=>t.id===series.id),series,"discarding leaves the saved recurrence intact");
        await resize(660,500);
        await widget.send("Emulation.setDeviceMetricsOverride",{width:220,height:160,deviceScaleFactor:2,mobile:false});
        await main.js('CKHost.change(s=>{Object.assign(s.options,{widgetScope:"all",widgetHeightDip:160,fontScalePercent:150});})');
        await until(()=>widget.js('CKHost.state.options.widgetHeightDip===160'),"fixed widget height");
        assert.ok(await widget.js(`(()=>{
            const agenda=document.querySelector("section"),footer=document.querySelector("footer").getBoundingClientRect();
            const last=agenda.querySelector(".row:last-child .edit");last.scrollIntoView({block:"center"});
            const box=last.getBoundingClientRect(), y=(Math.max(box.top,agenda.getBoundingClientRect().top)+Math.min(box.bottom,footer.top))/2;
            return agenda.clientHeight>44 && footer.bottom<=innerHeight && last.contains(document.elementFromPoint(box.left+4,y));
        })()`),"a task remains reachable above the pinned footer at minimum size");
        for(const [language,fallback] of [["zh",false],["zh-Hant",false],["en",false],["zh",true]]){
            await main.js(`CKHost.change(s=>{s.options.language=${JSON.stringify(language)};})`);
            await until(()=>widget.js(`CKHost.state.options.language==="${language}"`),"widget language for layout");
            await widget.js("document.fonts.ready.then(()=>true)");
            if(fallback)await widget.js(`(()=>{
                const style=document.createElement("style");style.id="widget-font-probe";
                style.textContent=":root, #date { font-family: Arial, sans-serif !important; }";
                document.head.append(style);
            })()`);
            for(const [width,height,scale] of [[220,160,150],[220,350,150],[265,350,150],[266,350,150],[270,430,115],[280,350,150],[326,350,100],[326,350,150]]){
                await main.js(`CKHost.change(s=>{s.options.fontScalePercent=${scale};})`);
                await widget.send("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:2,mobile:false});
                await until(()=>widget.js(`innerWidth===${width} && innerHeight===${height} && CKHost.state.options.fontScalePercent===${scale}`),"widget viewport resize");
                const geometry=await widget.js(`(()=>{
                    const map=document.querySelector("#dots"),date=document.querySelector("#date");
                    const today=map.querySelectorAll("i:not(.skip)")[new Date().getDate()-1];
                    const caption=document.querySelector(".date-caption");
                    const singleLines=[...caption.children].every(el=>el.offsetHeight<=parseFloat(getComputedStyle(el).lineHeight)+1);
                    return {viewport:[innerWidth,innerHeight],font:getComputedStyle(date).font,
                        date:date.getBoundingClientRect().toJSON(),map:map.getBoundingClientRect().toJSON(),
                        caption:caption.getBoundingClientRect().toJSON(),singleLines,
                        marker:today?.matches(".now"),markerWidth:today?.getBoundingClientRect().width};
                })()`);
                const {map,viewport,date,caption}=geometry, center=rect=>rect.y+rect.height/2;
                assert.ok(map.width>0 && map.left>=0 && map.right+2<=viewport[0] && map.bottom<=viewport[1] &&
                    geometry.marker && geometry.markerWidth>0,"mini calendar or today marker clipped: "+JSON.stringify(geometry));
                assert.ok(date.left>=0 && date.right<caption.left && caption.right<map.left && geometry.singleLines &&
                    Math.abs(center(date)-center(map))<1 && Math.abs(center(caption)-center(map))<1,
                    "date, caption and month map must share a horizontal row: "+JSON.stringify(geometry));
                if(width===326)assert.ok(map.width>=78 && map.width<=90,"standard-width month map fits the compact header");
            }
        }
        await widget.js('document.querySelector("#widget-font-probe").remove()');
        await widget.send("Emulation.setDeviceMetricsOverride",{width:220,height:160,deviceScaleFactor:2,mobile:false});
        await main.js('CKHost.change(s=>{s.options.widgetHeightDip=0;})');
        await until(()=>widget.js('CKHost.state.options.widgetHeightDip===0 && getComputedStyle(document.querySelector(".bar>b")).display!=="none"'),"automatic widget uses full header when measuring");
        await widget.click("#hide");await wait('CKHost.state.widgetVisible===false');
        await main.click('.nav-row[data-id="today"]');
        await main.js(`CKHost.change(s=>{
            const day=CKModel.localISO().slice(0,10);
            s.tasks=["临摹草图","选定配色","检查样张"].map((title,i)=>({
                id:"art-"+i,title,listId:"study",due:day,done:i===0
            }));
        })`);
        await wait('document.querySelector(".progress-art")?.naturalWidth>0 && document.querySelector(".progress-meter b")?.textContent==="33%"');
        assert.equal(await main.read(".progress-count strong"),"1");assert.equal(await main.read(".progress-count b"),"3");
        assert.ok(await main.js('document.querySelector(".progress-meter progress").position===1/3'));
        await main.click('input[data-toggle="art-1"]');await wait('document.querySelector(".progress-meter b")?.textContent==="67%"');
        await resizeMain(main,400,520);
        await wait('getComputedStyle(document.querySelector(".progress-art")).display==="none"');
        assert.ok(await main.js('document.querySelector(".progress-copy").scrollWidth<=document.querySelector(".progress-card").clientWidth'));
        await act("newList");
        assert.ok(await main.js(`(()=>{
            const grid=document.querySelector(".list-swatches"),colors=[...grid.children];
            return new Set(colors.map(c=>c.offsetTop)).size===2 && colors.every(c=>Math.abs(c.offsetWidth-c.offsetHeight)<=1)
                && grid.scrollWidth<=grid.clientWidth+1;
        })()`),"compact list palette fits two rows of square swatches");
        await main.click(".editor-actions [data-close]");
        // At 150% the language choice remains reachable even on a small screen.
        await act("settings");
        const visibleLanguages=()=>main.js(`(()=>{
            const body=document.querySelector(".sheet-body"),bounds=body.getBoundingClientRect();
            const choices=[...document.querySelectorAll("[data-language]")];
            return choices.length===3 && body.scrollWidth<=body.clientWidth+1 && choices.every(b=>{
                const rect=b.getBoundingClientRect();
                return rect.top>=bounds.top && rect.bottom<=bounds.bottom && rect.right<=bounds.right;
            });
        })()`);
        await resizeMain(main,520,395);
        for (const [code,labels] of [["zh-Hant",["墨白","街機黃"]],["zh",["墨白","街机黄"]],["en",["Mono","Arcade"]]]) {
            await main.click('[data-language="'+code+'"]');
            await wait('CKHost.state.options.language==='+JSON.stringify(code));
            assert.ok(await visibleLanguages(),"all language choices fit at minimum height: "+code);
            await main.click('[data-tab="4"]');
            assert.deepEqual(await main.js('[...document.querySelectorAll(".swatches button")].slice(-2).map(b=>b.textContent)'),labels);
            await main.click('[data-tab="0"]');
        }
        await resizeMain(main,400,520);
        await wait('document.querySelector("#sheet-title").textContent==="Settings"');
        assert.ok(await visibleLanguages(),"language buttons fit in a narrow settings panel");
        await until(()=>widget.js('document.documentElement.lang==="en"'),"narrow widget in English");
        assert.ok(await widget.js('document.querySelector("#hide").getBoundingClientRect().right<=innerWidth'));
        await main.click('[data-tab="4"]');
        assert.deepEqual(await main.js('["gridTemplateColumns","gridTemplateRows"].map(p=>getComputedStyle(document.querySelector(".swatches"))[p].split(" ").length)'),[2,3]);
        assert.ok(await main.js(`[".settings-tabs",".sheet-body"].every(selector=>{
            const el=document.querySelector(selector);
            return el.scrollWidth<=el.clientWidth+1 && el.clientHeight>0;
        })`),"personalization settings fit the narrow panel at 150%");
        await main.click('[data-tab="0"]');
        await main.click('[data-language="zh"]');
        await wait('document.documentElement.lang==="zh-Hans"');
        assert.equal(await main.read('[data-tab="4"]'),"个性化");
        await main.click(".editor-actions [data-close]");
        await checkVoice(main,act);
        assert.equal(exception.join("\n"),"");
        console.log("PASS: pointer edges, press feedback, reduced motion, bundled fonts, language switch and persistence, task and list CRUD, list palette and custom color recovery, date/time pickers, custom recurrence and previews, calendar, Chinese input, write recovery, simultaneous widget completion, editor focus, settings, personalization and scoped reset, backup, sidebar drag, splitters with keyboard, cancel, reset and persistence, narrow Retina layout, desktop-card actions and long-press widget ordering with auto-scroll, cancel, retry and reset.");
    }
    run().catch(e=>{console.error(e);process.exitCode=1;}).finally(async()=>{
        // Edge may relaunch under a different PID. Quit this test profile's
        // browser before removing its temporary font files and user data.
        const live=pages.filter(p=>p.ws.readyState===WebSocket.OPEN);
        if(live.length){
            const closed=Promise.all(live.map(p=>new Promise(resolve=>p.ws.addEventListener("close",resolve,{once:true}))));
            live[0].send("Browser.close").catch(()=>{});
            await Promise.race([closed,new Promise(resolve=>setTimeout(resolve,2000).unref())]);
        }
        for(const p of pages)p.ws.close();
        // DevTools disconnects before Chrome finishes flushing its profile on Windows.
        if(child.exitCode===null && child.signalCode===null){
            const exited=new Promise(resolve=>child.once("exit",resolve));
            await Promise.race([exited,new Promise(resolve=>setTimeout(resolve,4000).unref())]);
            if(child.exitCode===null && child.signalCode===null){
                child.kill();
                await Promise.race([exited,new Promise(resolve=>setTimeout(resolve,2000).unref())]);
            }
        }
        await delay(450);
        const target=path.resolve(dir),tempRoot=path.resolve(os.tmpdir());
        if(path.dirname(target)===tempRoot && /^cky-mac-view-[a-zA-Z0-9]+$/.test(path.basename(target))){
            try{fs.rmSync(target,{recursive:true,force:true,maxRetries:3,retryDelay:200});}
            catch(e){console.error("Could not remove test profile:",e.message);process.exitCode=1;}
        }
    });
})();
