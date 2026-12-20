(() => {
    "use strict";
    const {t}=window.CKLocale,{esc}=window.CKView;
    const requests=new Map();
    let interrupted=null;
    const failure=()=>t("操作未完成，请检查语音与 AI 设置。","Could not finish. Check Voice & AI settings.");

    // The native host owns the recording, API calls and Keychain. Keep results
    // separate from the planner state and ignore replies to cancelled requests.
    function request(name,payload={},signal) {
        const id=window.CKModel.newId();
        return new Promise((resolve,reject)=>{
            const abort=()=>finish({ok:false});
            const timeout=setTimeout(()=>{
                abort();
                if(signal)window.CKHost.command("voiceCancel");
            },160000);
            function finish(result){
                clearTimeout(timeout);
                signal?.removeEventListener("abort",abort);
                requests.delete(id);
                if(result.ok||(name==="voiceStop"&&result.retry))resolve(result);
                else reject(result.message||failure());
            }
            signal?.addEventListener("abort",abort,{once:true});
            requests.set(id,finish);
            try{window.CKHost.command(name,{id,...payload});}
            catch(_){abort();}
        });
    }
    function receive(event) {
        if(event.type==="voiceCancelled"){cancelModels(false);interrupted?.(event.message);}
        else requests.get(event.id)?.(event);
    }

    const mic='<svg aria-hidden="true" viewBox="0 0 16 20" fill="currentColor" fill-rule="evenodd"><path d="M5 0H11V1.5H12.5V10H11V11.5H5V10H3.5V1.5H5Z M6 3H10V4.5H6Z M6 6H10V7.5H6Z M0 8H2V11H4V13H12V11H14V8H16V12H14V14H12V15H9V18H12V20H4V18H7V15H4V14H2V12H0Z"/></svg>';
    function titleInput(title) {
        const label=t("语音输入","Voice input");
        return `<div class="field"><label for="task-title">${t("任务名称","Task name")}</label>
          <div class="voice-field">
            <input id="task-title" type="text" value="${esc(title)}" autocomplete="off" required>
            <button type="button" class="primary" id="task-voice" title="${label}" aria-label="${label}"
              data-phase="idle" aria-pressed="false" aria-expanded="false" aria-controls="voice-popover">${mic}</button>
            <div id="voice-popover" role="region" aria-labelledby="voice-status" hidden>
              <div class="voice-card">
                <div class="voice-top">
                  <strong id="voice-status" role="status"></strong>
                  <span class="voice-duration" aria-hidden="true" hidden></span>
                  <button type="button" id="voice-cancel"></button>
                </div>
                <div class="voice-detail">
                  <ul id="voice-guide" role="list" hidden>
                    <li>${t("任务","Task")}</li>
                    <li>${t("清单","List")}</li>
                    <li>${t("重要程度","Priority")}</li>
                    <li>${t("时间","Time")}</li>
                    <li>${t("重复","Repeat")}</li>
                    <li>${t("提醒","Reminder")}</li>
                    <li>${t("子步骤","Steps")}</li>
                  </ul>
                  <button type="button" id="voice-pref" hidden>${t("前往设置 → 语音与 AI","Open Settings → Voice & AI")}</button>
                  <button type="button" id="voice-retry" hidden></button>
                </div>
              </div>
            </div>
          </div>
          <small id="voice-hint" role="status" hidden></small>
        </div>`;
    }
    // Only recover an omitted weekly rule when the speaker gave one clear weekday.
    function spokenWeekday(words){
        if(!words || words.length>1000)return -1;
        const text=words.normalize("NFKC").toLowerCase().replace(/\s+/g," ");
        const days=[...text.matchAll(/\b(?:(every) )?(sunday|monday|tuesday|wednesday|thursday|friday|saturday)s?\b|(每 ?(?:[个個] ?)?)?(?:周|週|星期|[礼禮]拜) ?([一二三四五六日天])/gu)];
        const day=days[0];
        if(days.length!==1 || !(day[1]||day[3]))return -1;
        const after=text.slice(day.index+day[0].length);
        const other=text.slice(0,day.index)+" "+after;
        if(/\b(?:no|not|never|except|excluding|exclude|without|skip|cancel|stop|only|instead|rather|once|other|until|starting|start|beginning|begin|from|next|today|tomorrow|yesterday|alternate|every|weekly|monthly|yearly|daily|weekends?|weekdays?|weeks?|months?|years?|days?|later|delay|postpone|after|first|second|third|fourth|last|or|mon|tues?|wed|thu(?:rs)?|fri|sat|sun)\b|n['’]t\b/.test(other))return -1;
        if(/\b(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|jun(?:e)?|jul(?:y)?|aug(?:ust)?|sep(?:tember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?|\d+(?:st|nd|rd|th))\b|\d[/.-]\d/.test(other))return -1;
        if(/[不没沒勿非除隔僅仅別别每只周週年月號号從从起後后]|星期|[礼禮]拜|取消|跳[過过]|[開开]始|改成|改[为為]|延[期遲迟]|今天|明天|後天|下次|一次/.test(other))return -1;
        // A frequency such as 每周一次 is not a Monday, and 一、三 is a list.
        if(day[4] && /^ *(?:[次回个個場场遍堂节節]|小[时時]|分[钟鐘]|(?:[、,和及與与至到或/-] *)*[一二三四五六日天1-7](?![\d:點点時时]))/.test(after))return -1;
        return day[2]?["sunday","monday","tuesday","wednesday","thursday","friday","saturday"].indexOf(day[2]):
            "日一二三四五六天".indexOf(day[4])%7;
    }

    // Match the same narrow day + clock + single-action grammar as VoiceDraft.QuickTask.
    function quickTask(text) {
        if(!text || text.length>96)return null;
        const en=/^(today|tomorrow),? (?:at )?(1[0-2]|0?[1-9])(?::([0-5][0-9]))? ([ap])\.?m\.?,? ((?:call|email|text|meet|visit|contact) [a-z][a-z'-]{0,29})[.!]?$/i.exec(text);
        if(en && !/\b(?:today|tomorrow|daily|weekly|monthly|yearly|urgent|important|again|every|later|back|instead|reminder|now)$/i.test(en[5])){
            const hour=Number(en[2])%12+(en[4].toLowerCase()==="p"?12:0);
            return JSON.stringify({title:en[5],date:en[1].toLowerCase(),time:String(hour).padStart(2,"0")+":"+(en[3]||"00")});
        }
        const zh=/^(今天|明天|后天|後天)[，, ]? *(?:(早上|上午|下午|晚上) *(1[0-2]|0?[1-9]|十一|十二|[一二两兩三四五六七八九十]) *[点點](半)?|([01]?[0-9]|2[0-3])[:：]([0-5][0-9]))[，, ]? *((?:去)?(?:[开開](?:[组組]|例)?[会會]|上[课課]|跑步|健身|游泳|[练練]琴|取快[递遞]|[买買]菜|[买買]牛奶|(?:交|提交|[写寫])(?:[报報]告|作[业業]|[论論]文)))[。.!！]?$/.exec(text);
        if(!zh)return null;
        const [,day,period,spoken,half,h,m,title]=zh;
        let time;
        if(period){
            let hour=Number(spoken)||["","一","二","三","四","五","六","七","八","九","十","十一","十二"].indexOf(spoken.replace(/[两兩]/,"二"));
            if(hour===12 || (period==="下午" && hour>7) || (period==="晚上" && hour<5))return null;
            if(period==="下午" || period==="晚上")hour+=12;
            time=String(hour).padStart(2,"0")+(half?":30":":00");
        }else time=h.padStart(2,"0")+":"+m;
        return JSON.stringify({title,date:day==="今天"?"today":day==="明天"?"tomorrow":"in2days",time});
    }

    // No arbitrary model output enters an HTML template or the planner. Reject
    // the entire suggestion before changing any controls if one field is invalid.
    function proposal(raw,currentDate,clock,transcript) {
        function check(valid){if(!valid)throw new Error();}
        check(typeof raw==="string" && raw.length<=64000);
        const fence=/^```(?:json)?\s*([\s\S]*?)\s*```$/i.exec(raw.trim());
        const obj=JSON.parse(fence?fence[1]:raw);
        check(obj && typeof obj==="object" && !Array.isArray(obj));
        const integer=(n,min,max)=>Number.isInteger(n)&&n>=min&&n<=max;
        const string=(s,max,lines=false)=>typeof s==="string" && s.length<=max &&
            !/[\u0000-\u0008\u000b\u000c\u000e-\u001f\ud800-\udfff\ufffe\uffff]/u.test(s) &&
            !!s.trim() && (lines || !/[\u0000-\u001f\u007f-\u009f]/.test(s.trim()));
        const date=s=>typeof s==="string" && /^\d{4}-\d\d-\d\d$/.test(s) && !!window.CKModel.localISO(s);
        const items=(list,max,size)=>Array.isArray(list)&&list.length<=max&&list.every(s=>string(s,size));
        const weekday=n=>integer(n,0,6);
        const rules={
            title:s=>string(s,256), list:s=>string(s,128), notes:s=>string(s,12000,true),
            tags:a=>items(a,32,64), steps:a=>items(a,64,256),
            date:s=>["next","today","tomorrow","in2days"].includes(s)||date(s), time:s=>typeof s==="string"&&(s===""||/^([01]\d|2[0-3]):[0-5]\d$/.test(s)),
            priority:n=>integer(n,0,2), reminderMinutes:n=>integer(n,-1,43200),
            repeat:s=>["none","daily","weekly","monthly","yearly"].includes(s),
            interval:n=>integer(n,1,999), until:date, count:n=>integer(n,1,9999),
            weekdays:a=>Array.isArray(a)&&a.length<=7&&a.every(weekday)&&new Set(a).size===a.length,
            monthDay:n=>integer(n,1,31), ordinal:n=>n===-1||integer(n,1,4), weekday
        };
        const p=Object.create(null);
        for(const [key,value] of Object.entries(obj)){
            check(Object.hasOwn(rules,key));
            if(value==null)continue;
            check(rules[key](value));
            p[key]=typeof value==="string"?value.trim():key==="steps"||key==="tags"?value.map(s=>s.trim()):value;
        }
        check(p.title);
        const offset=["today","tomorrow","in2days"].indexOf(p.date);
        if(offset>=0){
            const day=new Date(clock.slice(0,10)+"T00:00:00Z");
            day.setUTCDate(day.getUTCDate()+offset);
            p.date=day.toISOString().slice(0,10);
            check(date(p.date));
        }
        if(p.date && (!p.repeat || p.repeat==="weekly") &&
            !["weekdays","interval","count","until"].some(key=>Object.hasOwn(obj,key))){
            const n=spokenWeekday(transcript);
            if(n>=0 && (p.date==="next" || new Date(p.date+"T00:00:00Z").getUTCDay()===n)){
                p.repeat="weekly";
                p.weekdays=[n];
            }
        }
        if(p.date==="next"){
            check(p.repeat==="weekly" && p.weekdays?.length>0);
            // Use the local calendar fields captured before the API call. UTC here is
            // only for civil-day arithmetic, independent of a DST offset change.
            const day=new Date(clock.slice(0,10)+"T00:00:00Z");
            const passed=p.time && p.time<clock.slice(11,16);
            const offset=Math.min(...p.weekdays.map(n=>{
                const delta=(n-day.getUTCDay()+7)%7;
                return delta===0 && passed ? 7 : delta;
            }));
            day.setUTCDate(day.getUTCDate()+offset);
            p.date=day.toISOString().slice(0,10);
            check(date(p.date));
        }
        const due=p.date||currentDate,recurring=p.repeat&&p.repeat!=="none";
        if(p.time||p.reminderMinutes>=0||recurring)check(due);
        if(p.interval||p.until||p.count)check(recurring);
        if(p.until)check(!p.count&&p.until>=due);
        if(p.weekdays?.length)check(p.repeat==="weekly");
        if(p.monthDay||p.ordinal||p.weekday!=null){
            check(p.repeat==="monthly"||p.repeat==="yearly");
            check(!!p.ordinal===(p.weekday!=null)&&!(p.monthDay&&p.ordinal));
        }
        return p;
    }

    let pendingModels=null;
    function cancelModels(notify=true){
        if(!pendingModels)return;
        pendingModels.abort();
        pendingModels=null;
        if(notify)window.CKHost.command("voiceCancel");
    }

    // Preview pasted endpoints. Validation and matching saved credentials stay in the native host.
    function endpoint(value,format){
        const parts=value.trim().match(/^(https?:\/\/[^/?#]+)(\/[^?#]*)?$/i);
        if(!parts)return {base:value.trim(),model:""};
        const origin=parts[1].toLowerCase();
        let path=(parts[2]||"").replace(/\/+$/,""),model="";
        if(/\/models$/i.test(path)){
            path=path.slice(0,-"/models".length);
        }else if(format.id==="gemini"){
            const match=path.match(/\/models\/([a-z0-9_.-]{1,256}):generateContent$/i);
            if(match){path=path.slice(0,match.index);model=match[1];}
        }else if(path.toLowerCase().endsWith(format.path)){
            path=path.slice(0,-format.path.length);
        }
        path=path.replace(/\/+$/,"");
        const provider=path?null:window.CKVoiceModels.chat.find(f=>new URL(f.url).origin===origin);
        return {base:provider?.url||origin+path,model};
    }

    function settings(root,close) {
        const $=s=>root.querySelector(s),catalog=window.CKVoiceModels;
        const steps=["speech","chat"],fetchLabel=t("获取模型","Fetch models");
        const section=key=>`<section aria-labelledby="${key}-title">
            <h3 id="${key}-title">${key==="speech"?t("语音转写","Transcription"):t("任务解析","Task extraction")} <code id="${key}-path"></code></h3>
            <label class="field"><span>${t("接口格式","API format")}</span><select id="${key}-format">
                ${catalog[key].map(f=>`<option value="${esc(f.id)}">${esc(t(f.zh,f.en))}</option>`).join("")}
            </select></label>
            ${key==="speech"?"":`<label class="setting-row"><span>${t("使用转写服务的地址和密钥","Use the transcription URL and key")}</span><input type="checkbox" id="voice-shared"></label>
                <p class="setting-note" id="voice-split" hidden>${t("这两种接口格式需要分别配置地址和密钥。","These formats require separate URLs and keys.")}</p>
                <p class="setting-note danger" id="voice-shared-warning" hidden>${t("保存后会清除单独的任务解析密钥。","Saving will clear the separate task extraction key.")}</p>`}
            <div id="${key}-endpoint" class="voice-fields">
                <label class="field"><span>${t("API 地址 · 基础或完整路径","Base URL or full endpoint")}</span><input id="${key}-url" type="url" maxlength="1024" dir="ltr" autocomplete="off" spellcheck="false" autocapitalize="off"></label>
                <label class="field"><span>${t("API 密钥","API key")}</span><input id="${key}-key" type="password" maxlength="4096" dir="ltr" autocomplete="new-password" spellcheck="false" autocapitalize="off"></label>
            </div>
            <div class="voice-fields voice-models">
                <label class="field"><span>${t("选择模型","Choose a model")}</span><select id="${key}-preset"></select></label>
                <label class="field"><span>${t("模型 ID · 可直接输入","Model ID · editable")}</span><input id="${key}-model" maxlength="256" dir="ltr" autocomplete="off" autocapitalize="off" spellcheck="false"></label>
                <button type="button" id="${key}-fetch">${fetchLabel}</button>
            </div>
            <p class="setting-note" id="${key}-status" role="status"></p>
        </section>`;
        $(".sheet-body").innerHTML=`<section id="voice-settings">
          <p class="setting-note">${t("点击「获取模型」会用当前密钥查询服务商。也可以直接输入模型 ID。密钥保存在本机钥匙串中，不随任务备份。","Fetch models queries your provider with the current key. You can also type a model ID. Keys stay in this Mac’s Keychain, outside task backups.")}</p>
          <p class="setting-note">${t("转写服务接收录音。需要解析时，解析服务接收转写文本和本地时间。服务商可能收费。","Audio goes to transcription. When needed, extraction receives the transcript and local time. Provider fees may apply.")}</p>
          <fieldset disabled>${steps.map(section).join("")}</fieldset></section>`;
        $(".editor-actions").innerHTML=`<button type="button" class="delete" id="voice-clear" disabled>${t("清除配置","Clear")}</button>
            <button type="button" id="voice-dismiss">${t("取消","Cancel")}</button>
            <button type="button" class="primary" id="voice-save" disabled>${t("保存配置","Save")}</button>`;
        const panel=$("#voice-settings"),fields=$("fieldset"),shared=$("#voice-shared"),clear=$("#voice-clear"),save=$("#voice-save"),error=$(".form-error");
        const field=(key,name)=>$("#"+key+"-"+name);
        const format=key=>catalog[key].find(f=>f.id===field(key,"format").value)||catalog[key][0];
        let confirming=false,loaded=false;
        error.textContent="";
        $("#voice-dismiss").onclick=()=>close();
        function busy(saving){
            panel.setAttribute("aria-busy",String(saving));
            fields.disabled=save.disabled=saving||!loaded;
            for(const b of root.querySelectorAll("button"))if(b!==save)b.disabled=saving;
        }
        function read(){
            const config={shared:shared.checked};
            for(const key of steps){
                config[key+"Format"]=format(key).id;
                config[key+"Url"]=field(key,"url").value.trim();
                config[key+"Key"]=field(key,"key").value.trim();
                config[key+"Model"]=field(key,"model").value.trim();
            }
            if(config.shared)config.chatKey="";
            return config;
        }
        function syncModel(key){
            const preset=field(key,"preset");
            preset.value=field(key,"model").value.trim();
            if(preset.selectedIndex===-1)preset.value="";
        }
        function showModels(key,remote=[]){
            const preset=field(key,"preset"),f=format(key);
            if(remote.length||preset.dataset.defaults!==f.id){
                const ids=new Set([...remote,...f.models]);
                preset.replaceChildren(...Array.from(ids,id=>new Option(id,id)),new Option(t("自定义模型…","Custom model…"),""));
                preset.dataset.defaults=remote.length?"":f.id;
            }
            syncModel(key);
            field(key,"status").textContent="";
        }
        async function fetchModels(key){
            if(pendingModels){cancelModels();return;}
            const config=read(),speech=key==="speech";
            if(speech||config.shared)config.chatKey="";
            else config.speechKey="";
            const job=pendingModels=new AbortController();
            const button=field(key,"fetch"),other=field(speech?"chat":"speech","fetch"),status=field(key,"status");
            other.disabled=true;
            button.textContent=t("取消获取","Cancel");
            status.classList.remove("danger");
            status.textContent=t("正在获取模型…","Fetching models…");
            try{
                const {models}=await request("voiceModels",{config,speech},job.signal);
                if(job.signal.aborted||!panel.isConnected)return;
                const remote=[...new Set(models.filter(id=>typeof id==="string"&&id.length>0&&id.length<=256&&!/[\s\x00-\x1f\x7f-\x9f]/u.test(id)))];
                if(!remote.length)throw t("服务商未返回模型，请直接输入模型 ID。","No models returned. Type a model ID.");
                showModels(key,remote);
                status.textContent=t(`列表前 ${remote.length} 个模型来自服务商。请选择支持此接口的模型。`,`The first ${remote.length} models came from your provider. Choose one that supports this API.`);
            }catch(message){
                if(!job.signal.aborted){
                    status.classList.add("danger");
                    status.textContent=typeof message==="string"?message:failure();
                }
            }finally{
                if(job.signal.aborted)status.textContent="";
                if(pendingModels===job)pendingModels=null;
                button.textContent=fetchLabel;
                other.disabled=panel.getAttribute("aria-busy")==="true";
                if(status.textContent&&button===document.activeElement)status.scrollIntoView({block:"nearest"});
            }
        }
        async function commit(name) {
            edited();
            busy(true);
            try{
                const {config}=await request(name,name==="voiceSave"?{config:read()}:{});
                if(!panel.isConnected)return;
                busy(false);
                const speech=config.canTranscribe===false,chat=config.canParse===false;
                if(name!=="voiceSave"||(!speech&&!chat)){close(config);return;}
                populate(config);
                const missing=speech&&chat?t("语音转写和任务解析","transcription and task extraction"):
                    speech?t("语音转写","transcription"):t("任务解析","task extraction");
                error.textContent=t(`已保存。请补全${missing}设置后再录音。`,`Saved. Finish ${missing} setup before recording.`);
            }catch(message){
                if(panel.isConnected){busy(false);error.textContent=message;}
            }
        }
        save.onclick=()=>commit("voiceSave");
        clear.onclick=()=>{
            cancelModels();
            if(confirming)return commit("voiceClear");
            confirming=true;
            clear.textContent=t("确认清除","Confirm");
            error.textContent=t("清除本机的两个 API 配置和密钥？","Remove both API configurations and keys on this Mac?");
        };
        function edited(){
            cancelModels();
            error.textContent="";
            confirming=false;clear.textContent=t("清除配置","Clear");
        }
        panel.addEventListener("input",edited);
        panel.addEventListener("change",edited);
        function populate(config){
            if(!panel.isConnected)return;
            function sharing(){
                const compatible=format("speech").id==="transcribe"?["chat","responses"].includes(format("chat").id):format("chat").id==="gemini";
                if(!compatible)shared.checked=false;
                shared.parentElement.hidden=shared.disabled=!compatible;
                $("#voice-split").hidden=compatible;
                if($("#chat-endpoint").hidden!==shared.checked)showModels("chat");
                $("#chat-endpoint").hidden=shared.checked;
                $("#voice-shared-warning").hidden=!shared.checked||!config.hasChatKey;
            }
            for(const key of steps){
                const select=field(key,"format"),url=field(key,"url"),secret=field(key,"key"),preset=field(key,"preset"),model=field(key,"model");
                const saved=config[key==="speech"?"hasSpeechKey":"hasChatKey"];
                select.value=config[key+"Format"]||catalog[key][0].id;
                const savedBase=endpoint(config[key+"Url"]||"",format(key)).base;
                let previous=null;
                function resetChoices(){
                    showModels(key);
                    if(key==="speech"&&shared.checked)showModels("chat");
                }
                function resetKey(){
                    secret.value="";
                    const matches=endpoint(url.value,format(key)).base===savedBase;
                    secret.placeholder=!saved?t("输入密钥","Enter key"):matches?
                        t("已保存，留空沿用","Saved · blank to keep"):t("新地址，请重填密钥","Enter a new key");
                }
                function updateFormat(){
                    const f=format(key);
                    field(key,"path").textContent=f.path;
                    url.placeholder=f.url;
                    if(!previous){
                        url.value=config[key+"Url"]??f.url;
                        model.value=config[key+"Model"]??f.models[0];
                        resetKey();
                    }else{
                        const sameProvider=previous.url===f.url;
                        const nextUrl=sameProvider?endpoint(url.value,previous).base:f.url;
                        if(!sameProvider||url.value!==nextUrl){url.value=nextUrl;resetKey();}
                        if(!sameProvider||!model.value.trim())model.value=f.models[0];
                        sharing();
                    }
                    previous=f;
                    resetChoices();
                }
                select.onchange=updateFormat;
                url.oninput=()=>{
                    const pasted=endpoint(url.value,format(key)).model;
                    if(pasted)model.value=pasted;
                    resetKey();resetChoices();
                };
                secret.oninput=resetChoices;
                model.oninput=()=>syncModel(key);
                preset.onchange=()=>{
                    model.value=preset.value;
                    if(!preset.value)model.focus();
                };
                field(key,"fetch").onclick=()=>fetchModels(key);
                updateFormat();
            }
            shared.checked=config.shared;
            shared.onchange=sharing;
            sharing();
            loaded=true;fields.disabled=save.disabled=clear.disabled=false;
        }
        request("voiceConfig").then(({config})=>populate(config))
            .catch(message=>{if(panel.isConnected){clear.disabled=false;error.textContent=message;}});
    }

    function bind(sheet,openSettings,apply) {
        const $=s=>sheet.querySelector(s),body=$(".sheet-body"),title=$("#task-title"),mic=$("#task-voice");
        const panel=$("#voice-popover"),status=$("#voice-status"),guide=$("#voice-guide");
        const cancel=$("#voice-cancel"),pref=$("#voice-pref"),retry=$("#voice-retry"),duration=$(".voice-duration");
        const save=$("[data-save]"),hint=$("#voice-hint"),input=mic.parentElement;
        const siblings=[...body.children].filter(row=>!row.contains(mic));
        let phase="idle",session=null,timer=null,started=0,transcript="",stoppedAt="";
        const alive=job=>session===job&&!job.signal.aborted&&sheet.open&&mic.isConnected;
        const busy=()=>!!session;
        function fit(){
            if(panel.hidden||!mic.isConnected)return;
            const remaining=body.getBoundingClientRect().bottom-panel.getBoundingClientRect().top-7;
            panel.style.setProperty("--space",Math.max(65,Math.floor(remaining))+"px");
        }
        const observer=new ResizeObserver(fit);
        function display(next,message=""){
            phase=mic.dataset.phase=next;
            const recording=phase==="recording",full=phase==="full",again=phase==="retry"||phase==="retryParse";
            const waiting=["checking","transcribing","parsing"].includes(phase);
            const idle=phase==="idle",setup=phase==="setup";
            const action=recording?t("停止录音并填入草稿","Stop and fill draft"):
                full?t("转写并填入草稿","Transcribe and fill draft"):
                again?t("重试","Retry"):waiting?message:t("语音输入","Voice input");
            mic.title=action;mic.setAttribute("aria-label",action);
            mic.setAttribute("aria-pressed",String(recording));
            mic.setAttribute("aria-expanded",String(!idle));
            mic.setAttribute("aria-disabled",String(waiting));
            panel.hidden=idle;
            status.textContent=message;
            pref.hidden=!(setup||phase==="error");
            retry.hidden=!again;
            retry.textContent=phase==="retry"?t("重试转写","Retry transcription"):t("重试解析","Retry extraction");
            guide.hidden=!recording;
            duration.hidden=!(recording||full);
            cancel.textContent=recording||full||again?t("丢弃","Discard"):waiting?t("取消","Cancel"):t("关闭","Close");
            title.readOnly=save.disabled=busy();
            body.classList.toggle("voice-busy",busy());
            for(const row of siblings)row.inert=busy();
            if(idle){observer.disconnect();return;}
            body.scrollTop=0;
            observer.observe(body);observer.observe(input);fit();
        }
        function reset(notify,message=""){
            if(phase==="idle")return;
            clearInterval(timer);
            if(session){
                session.abort();
                if(notify)window.CKHost.command("voiceCancel");
                session=null;
            }
            interrupted=null;
            transcript="";
            stoppedAt="";
            display("idle");
            if(message){
                hint.hidden=false;hint.classList.add("danger");hint.textContent=message;
            }
        }
        function tick(){
            const seconds=Math.min(300,Math.max(0,Math.floor((performance.now()-started)/1000)));
            duration.textContent=Math.floor(seconds/60)+":"+String(seconds%60).padStart(2,"0")+" / 5:00";
            if(seconds===300){
                clearInterval(timer);
                display("full",t("已录满 5 分钟。点击录音按钮转写并填入草稿。","Five minutes recorded. Click the mic to transcribe and fill."));
            }
        }
        async function start(){
            const job=session=new AbortController();
            interrupted=message=>reset(false,message||t("录音或请求已中止。","Recording or request interrupted."));
            hint.hidden=true;
            display("checking",t("准备录音…","Preparing…"));
            try{
                const {config}=await request("voiceConfig",{},job.signal);
                if(!alive(job))return;
                if(!config?.canTranscribe||!config?.canParse){
                    session=null;interrupted=null;
                    display("setup",t("请先配置语音转写和任务解析 API。","Set up transcription and task extraction first."));
                    return;
                }
                await request("voiceStart",{},job.signal);
                if(!alive(job))return;
                started=performance.now();
                display("recording",t("录音中","Recording"));
                tick();timer=setInterval(tick,250);
            }catch(message){
                if(!alive(job))return;
                session=null;interrupted=null;
                display("error",typeof message==="string"?message:failure());
            }
        }
        async function fill(){
            const job=session;
            clearInterval(timer);
            try{
                if(!stoppedAt)stoppedAt=window.CKModel.localISO();
                const clock=stoppedAt;
                if(!transcript){
                    display("transcribing",t("正在转写…","Transcribing…"));
                    const result=await request("voiceStop",{},job.signal);
                    if(!alive(job))return;
                    if(result.retry){display("retry",result.message||failure());return;}
                    const text=result.text?.trim();
                    if(!text||text.length>32000)throw t("未识别到有效语音，请重新录音。","No usable speech. Record again.");
                    transcript=text;
                }
                let raw=quickTask(transcript);
                if(!raw){
                    display("parsing",t("正在整理任务…","Extracting task details…"));
                    raw=(await request("voiceParse",{text:transcript},job.signal)).text;
                }
                if(!alive(job))return;
                const date=$("#field-date");
                let draft;
                try{draft=proposal(raw,date.validity.valid?date.value:"",clock,transcript);}
                catch(_){throw t("未得到有效草稿，请重试或重新录音。","Invalid task draft. Retry or record again.");}
                reset(false);
                apply(draft);
            }catch(message){
                if(!alive(job))return;
                if(!transcript){session=null;interrupted=null;}
                display(transcript?"retryParse":"error",typeof message==="string"?message:failure());
            }
        }
        mic.onclick=()=>{
            if(phase==="idle"&&!save.disabled)start();
            else if(["recording","full","retry","retryParse"].includes(phase))fill();
            else if(!busy())reset(false);
        };
        retry.onclick=()=>{if(phase==="retry"||phase==="retryParse"){mic.focus();fill();}};
        cancel.onclick=()=>{reset(true);mic.focus();};
        pref.onclick=()=>{reset(true);openSettings();};
        return {
            busy,
            dismiss(){const open=phase!=="idle";reset(true);return open;},
            hide(){if(busy())reset(true,t("录音或请求已中止。","Recording or request interrupted."));},
            outside(target){if(!busy()&&!input.contains(target))reset(false);}
        };
    }

    window.CKVoice=Object.freeze({titleInput,bind,settings,receive,cancelModels});
})();
