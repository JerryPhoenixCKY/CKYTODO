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
    const pages=[],exception=[],commands=[];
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
            if(msg.type==="ready"){await view.receive({type:"state",revision,xml});return;}
            if(msg.type==="save"){
                if(failNext){failNext=false;await view.receive({type:"error",id:msg.id,message:"测试写入失败"});return;}
                if(msg.base!==revision){await view.receive({type:"conflict",revision,xml,id:msg.id});return;}
                xml=msg.xml;revision++;await Promise.all(pages.map(p=>p.receive({type:"state",xml,revision,id:msg.id})));return;
            }
            if(msg.type==="command"){
                commands.push(msg);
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
        await until(()=>js("Boolean(window.CKHost?.state)"),"window state "+file);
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
    async function run(){
        const portFile=path.join(profile,"DevToolsActivePort");await until(()=>fs.existsSync(portFile),"browser startup");
        const port=Number(fs.readFileSync(portFile,"utf8").split("\n")[0]),main=await page(port,"index.html"),widget=await page(port,"widget.html");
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
        // Start in Chinese, switch in the open settings panel, then restore the
        // original language. None of this changes a task, list or imported event.
        assert.equal((await main.state()).options.language,"zh");
        await main.js(`CKHost.change(s=>{
            s.tasks.push({...CKModel.newTask(s,"study",CKModel.localISO().slice(0,10)),id:"lang-task",title:"今天 <Task>"});
            s.lists.push({id:"lang-list",title:"工作",color:"#a882ff"});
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
        await act("editList",{id:"study"});
        assert.equal(await main.js('document.querySelector("#list-title").value'),"Study");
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
        await main.click('.nav-row[data-id="calendar"]');
        await main.click('[data-calendar-view="week"]');
        await wait('document.querySelector(".week-days")?.getAttribute("aria-label")==="Week schedule"');
        await fontUsed(main,".hour-axis span","Space Mono");
        assert.equal(await main.read(".calendar-actions [data-action=importSchedule]"),"Import");
        await main.click('[data-action="scheduleSources"]');
        assert.equal(await main.read("#sources-title"),"Calendar Sources");
        await main.click("#sources [data-dismiss]");
        await act("settings");
        await main.click('[data-language="zh"]');
        await wait('document.documentElement.lang==="zh-Hans" && document.querySelector("#sheet-title").textContent==="设置"');
        await until(()=>widget.js('document.querySelector("#hide").textContent==="收起"'),"widget language restored");
        assert.match(await widget.js('getComputedStyle(document.querySelector("#date")).fontFamily'),/^CKYLemi/);
        await main.click(".editor-actions [data-close]");
        await main.js('CKHost.change(s=>{s.lists=s.lists.filter(l=>l.id!=="lang-list"); s.tasks=[];s.options.calendarView="month";})');
        await act("today");
        await act("newList");await main.fill("#list-title","示例项目");await main.fill("#field-date",today);await main.fill("#field-time","19:00");
        await main.click("[data-save]");await wait('!document.querySelector("#sheet").open&&CKHost.state.lists.some(l=>l.title==="示例项目")');
        const listId=(await main.state()).lists.find(l=>l.title==="示例项目").id;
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
            await main.send("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:2,mobile:false});
            await wait("innerHeight==="+height);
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
        await resize(1360,815);
        assert.ok(await main.js(`(()=>{const grid=document.querySelector(".time-grid-scroll");
            return document.querySelector(".hour-axis").lastElementChild.textContent==="18:00" && grid.scrollHeight<=grid.clientHeight+1;})()`),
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
        await main.fill("#query","会议纪要");await wait('document.querySelector(".row-title")?.textContent==="测试中文输入 task"');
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
        await main.send("Emulation.setDeviceMetricsOverride",{width:660,height:500,deviceScaleFactor:2,mobile:false});
        await main.js("matchMedia('(max-width:720px)').matches");await main.click(".drawer-button");assert.ok(await main.js('document.querySelector(".shell").classList.contains("drawer-open")'));
        await main.click('.nav-row[data-id="calendar"]');assert.ok(await main.js('document.documentElement.scrollWidth<=innerWidth+1'));
        await main.click('[data-calendar-view="week"]');await wait('Boolean(document.querySelector(".time-grid-scroll.week-days"))');
        await fillsPane(".time-grid-scroll");
        assert.ok(await main.js('document.querySelector(".time-grid-scroll").scrollWidth>document.querySelector(".time-grid-scroll").clientWidth'));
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
        await main.click("#sheet [data-close]");await resize(660,500);
        await widget.send("Emulation.setDeviceMetricsOverride",{width:220,height:160,deviceScaleFactor:2,mobile:false});
        await main.js('CKHost.change(s=>{Object.assign(s.options,{widgetScope:"all",widgetHeightDip:160,fontScalePercent:150});})');
        await until(()=>widget.js('CKHost.state.options.widgetHeightDip===160'),"fixed widget height");
        assert.ok(await widget.js(`(()=>{
            const agenda=document.querySelector("section"),footer=document.querySelector("footer").getBoundingClientRect();
            const last=agenda.querySelector(".row:last-child .edit");last.scrollIntoView({block:"center"});
            const box=last.getBoundingClientRect(), y=(Math.max(box.top,agenda.getBoundingClientRect().top)+Math.min(box.bottom,footer.top))/2;
            return agenda.clientHeight>44 && footer.bottom<=innerHeight && last.contains(document.elementFromPoint(box.left+4,y));
        })()`),"a task remains reachable above the pinned footer at minimum size");
        for(const [language,fallback] of [["zh",false],["en",false],["zh",true]]){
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
        await main.send("Emulation.setDeviceMetricsOverride",{width:400,height:520,deviceScaleFactor:2,mobile:false});
        await wait('getComputedStyle(document.querySelector(".progress-art")).display==="none"');
        assert.ok(await main.js('document.querySelector(".progress-copy").scrollWidth<=document.querySelector(".progress-card").clientWidth'));
        // At 150% the language choice remains reachable even on a small screen.
        await act("settings");
        await main.click('[data-language="en"]');
        await wait('document.querySelector("#sheet-title").textContent==="Settings"');
        assert.ok(await main.js(`(()=>{
            const body=document.querySelector(".sheet-body"),bounds=body.getBoundingClientRect();
            return body.scrollWidth<=body.clientWidth+1 && [...document.querySelectorAll("[data-language]")].every(b=>{
                const rect=b.getBoundingClientRect();
                return rect.top>=bounds.top && rect.bottom<=bounds.bottom && rect.right<=bounds.right;
            });
        })()`),"language buttons fit in a narrow settings panel");
        await until(()=>widget.js('document.documentElement.lang==="en"'),"narrow widget in English");
        assert.ok(await widget.js('document.querySelector("#hide").getBoundingClientRect().right<=innerWidth'));
        await main.click('[data-language="zh"]');
        await wait('document.documentElement.lang==="zh-Hans"');
        await main.click(".editor-actions [data-close]");
        assert.equal(exception.join("\n"),"");
        console.log("PASS: pointer edges, press feedback, reduced motion, bundled fonts, language switch and persistence, task and list CRUD, date/time pickers, custom recurrence and previews, calendar, Chinese input, write recovery, simultaneous widget completion, editor focus, settings, backup, sidebar drag, narrow Retina layout and desktop-card actions.");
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
