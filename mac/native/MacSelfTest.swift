#if CKY_SELF_TEST
import AppKit
import WebKit

// Installed only in the isolated self-test's URLSession. Exercise Foundation's
// real data delegate without contacting a campus service or resolving a host.
final class ScheduleFixtureProtocol: URLProtocol, @unchecked Sendable {
    private static let lock = NSLock()
    private static var requests = 0
    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }

    override func startLoading() {
        guard let url = request.url, url.host == "calendar.example.test", url.scheme == "https" else {
            client?.urlProtocol(self, didFailWithError: URLError(.unsupportedURL))
            return
        }
        var status = 200, chunks = [Data]()
        switch url.path {
        case "/semester":
            Self.lock.lock()
            Self.requests += 1
            let first = Self.requests == 1
            Self.lock.unlock()
            if first {
                chunks = [Data("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//CKYTODO//QA//EN\r\nBEGIN:VEVENT\r\n".utf8),
                          Data("UID:semester\r\nDTSTAMP:20260101T000000Z\r\nDTSTART;VALUE=DATE:20300107\r\nSUMMARY:订阅讲座\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n".utf8)]
            } else { status = 503 }
        case "/oversize":
            chunks = [Data(repeating: 65, count: 1024 * 1024), Data(repeating: 66, count: 1024 * 1024 + 1)]
        case "/partial":
            status = 206
        default:
            status = 404
        }
        guard let response = HTTPURLResponse(url: url, statusCode: status, httpVersion: "HTTP/1.1",
                                             headerFields: ["Content-Type": "text/calendar"]) else {
            client?.urlProtocol(self, didFailWithError: URLError(.badServerResponse))
            return
        }
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        for data in chunks { client?.urlProtocol(self, didLoad: data) }
        client?.urlProtocolDidFinishLoading(self)
    }

    override func stopLoading() {}
}

extension MacHost {
    func scheduleSelfTest() {
        var proposed = URLRequest(url: URL(string: "https://cdn.example.test/class.ics#week")!)
        for header in ["Authorization", "Cookie", "Referer"] {
            proposed.setValue("fixture", forHTTPHeaderField: header)
        }
        guard let next = ScheduleDownload.redirectedRequest(proposed),
              next.url?.absoluteString == "https://cdn.example.test/class.ics",
              next.httpMethod == "GET", !next.httpShouldHandleCookies,
              next.cachePolicy == .reloadIgnoringLocalCacheData,
              next.value(forHTTPHeaderField: "Cache-Control")?.contains("no-store") == true,
              ["Authorization", "Cookie", "Referer"].allSatisfy({ next.value(forHTTPHeaderField: $0) == nil }),
              ScheduleDownload.redirectedRequest(URLRequest(url: URL(string: "http://cdn.example.test/class.ics")!)) == nil else {
            failTest("Subscription redirect privacy policy")
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 110) {
            self.failTest("Timed out waiting for WebKit or the native store. Main ready: \(self.mainReady), widget ready: \(self.cardReady).")
        }
        waitForPages()
    }

    private func waitForPages() {
        guard mainReady && cardReady else {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) { self.waitForPages() }
            return
        }
        guard isBundledPage(mainView.url, in: mainView), isBundledPage(cardView.url, in: cardView),
              !isBundledPage(mainView.url, in: cardView), !isBundledPage(nil, in: mainView),
              canSendCommand("openMain", from: cardView),
              ["setLogin", "importBackup", "exportBackup", "fetchSchedule", "importFont", "openData", "widgetConfig"].allSatisfy({
                  canSendCommand($0, from: mainView) && !canSendCommand($0, from: cardView)
              }) else { failTest("Unexpected document or widget command permissions.") }
        guard card.level.rawValue < NSWindow.Level.normal.rawValue, !card.canBecomeKey,
              card.collectionBehavior.contains(.canJoinAllSpaces),
              NSApp.mainMenu != nil, statusItem != nil else { failTest("Missing desktop or menu integration.") }
        guard let display = NSScreen.screens.first else { failTest("Missing interactive display.") }
        let x = Int(display.visibleFrame.minX - display.frame.minX) + 32
        let y = Int(display.frame.maxY - display.visibleFrame.maxY) + 32
        let seed = """
        await CKHost.change(s => {
            const listID = 'native-qa-list';
            s.lists.push({id:listID,title:'Native QA list',color:'#a882ff',due:null,hasDueTime:false});
            const t = CKModel.newTask(s, listID, null);
            t.id='native-qa-task'; t.title='Native QA task';
            t.due=CKModel.localISO(new Date(Date.now()-60000)); t.hasDueTime=true; t.reminderMinutes=0;
            s.tasks.push(t); s.widgetVisible=true;
            s.widgetX=\(x); s.widgetY=\(y);
            Object.assign(s.options,{widgetWidthDip:220,widgetHeightDip:160,fontScalePercent:150});
        });
        await CKHost.flush();
        return CKHost.state.tasks.some(t=>t.id==='native-qa-task');
        """
        evaluate(seed, in: mainView) { value in
            guard value as? Bool == true else { self.failTest("Task write was not acknowledged.") }
            self.tick()
            self.checkWidget(attempts: 40)
        }
    }

    private func checkWidget(attempts: Int) {
        let probe = """
        const today = document.querySelector('#dots .now');
        return Boolean(CKHost.state?.tasks.some(t=>t.id==='native-qa-task' && t.reminderSent)
          && document.body.textContent.includes('Native QA task') && today
          && getComputedStyle(today).backgroundColor === 'rgb(168, 130, 255)');
        """
        evaluate(probe, in: cardView) { value in
            if value as? Bool != true {
                guard attempts > 0 else { self.failTest("Widget task, reminder acknowledgement or current-day marker missing.") }
                DispatchQueue.main.asyncAfter(deadline: .now()+0.2) { self.checkWidget(attempts: attempts-1) }
                return
            }
            do {
                let committed = try self.files.read()
                guard committed.xml?.contains("Native QA task") == true,
                      committed.backup?.contains("Native QA task") == true else { self.failTest("Missing primary or rotated backup.") }
                try self.checkPrivateFiles()
            } catch { self.failTest(error.localizedDescription) }
            if let work = NSScreen.screens.first?.visibleFrame {
                guard abs(self.card.frame.minX-work.minX-32) <= 1.5,
                      abs(self.card.frame.maxY-work.maxY+32) <= 1.5 else {
                    self.failTest("The native widget did not restore its saved top-left position.")
                }
            }
            self.checkWidgetCalendar(attempts: 40)
        }
    }

    private func checkWidgetCalendar(attempts: Int) {
        let geometry = """
        const box=s=>{const r=document.querySelector(s).getBoundingClientRect();return [r.x,r.y,r.width,r.height];};
        const date=box('#date'),caption=box('.date-caption'),map=box('#dots');
        const center=r=>r[1]+r[3]/2;
        return {width:innerWidth,height:innerHeight,hidden:document.hidden,fixed:document.documentElement.classList.contains('fixed-height'),
            inlineHeader:date[0]+date[2]<caption[0] && caption[0]+caption[2]<map[0]
                && Math.abs(center(date)-center(map))<1 && Math.abs(center(caption)-center(map))<1,
            day:date,map:box('#dots i[data-day]'),drag:caption,bar:box('.bar'),add:box('#add'),card:box('#card')};
        """
        evaluate(geometry, in: cardView) { result in
            guard let rects = result as? [String: Any], let container = self.card.contentView else {
                self.failTest("Missing compact widget geometry.")
            }
            container.layoutSubtreeIfNeeded()
            let web = self.cardView!
            func hit(_ name: String) -> NSView? {
                guard let box = rects[name] as? [NSNumber], box.count == 4 else { return nil }
                let x = box[0].doubleValue + box[2].doubleValue/2
                let y = box[1].doubleValue + box[3].doubleValue/2
                let webPoint = NSPoint(x: web.bounds.minX+x, y: web.isFlipped ? web.bounds.minY+y : web.bounds.maxY-y)
                // NSView.hitTest takes a point in the receiver's superview coordinates.
                return container.hitTest(web.convert(webPoint, to: container.superview))
            }
            func hitsWeb(_ view: NSView?) -> Bool { view === web || view?.isDescendant(of: web) == true }
            func describe(_ view: NSView?) -> String {
                guard let view = view else { return "nil" }
                return "\(type(of: view))[\(view.identifier?.rawValue ?? "-")] frame=\(view.frame) bounds=\(view.bounds) flipped=\(view.isFlipped)"
            }
            let day = hit("day"), map = hit("map"), drag = hit("drag"), add = hit("add")
            guard (rects["width"] as? NSNumber)?.intValue == 220, rects["inlineHeader"] as? Bool == true,
                  hitsWeb(day), hitsWeb(map), hitsWeb(add),
                  drag?.identifier?.rawValue == "WidgetDragHandle" else {
                guard attempts > 0 else {
                    let children = container.subviews.map { describe($0) }.joined(separator: " | ")
                    let panel = self.card!
                    self.failTest("""
                    Compact native drag handle or calendar button missed its target.
                    CSS \(rects)
                    Panel frame=\(panel.frame) shown=\(panel.isVisible) occlusion=\(panel.occlusionState.rawValue) key=\(panel.isKeyWindow) scale=\(panel.backingScaleFactor)
                    Content \(describe(container)) parent=\(describe(container.superview))
                    Children \(children)
                    Hits day=\(describe(day)) map=\(describe(map)) drag=\(describe(drag)) add=\(describe(add))
                    """)
                }
                DispatchQueue.main.asyncAfter(deadline: .now()+0.1) { self.checkWidgetCalendar(attempts: attempts-1) }
                return
            }
            self.evaluate("const first=document.querySelector('#dots i[data-day]'); first.click(); return first.dataset.day", in: self.cardView) { day in
                guard let day = day as? String else { self.failTest("Missing widget calendar day.") }
                let verify = """
                const active=()=>document.querySelector('.calendar-pane .day.selected')?.dataset.date;
                for(let i=0;i<60 && active()!=='\(day)';i++)await new Promise(r=>setTimeout(r,50));
                if(active()!=='\(day)')throw Error('Widget date did not reach the main calendar');
                await CKHost.change(s=>Object.assign(s,CKModel.fresh())); await CKHost.flush();
                CKMain.action('today'); return true;
                """
                self.evaluate(verify, in: self.mainView) { _ in self.checkLanguage(.en) }
            }
        }
    }

    private func checkLanguage(_ target: MacLanguage) {
        let originalItem = statusItem
        let select = """
        if (!document.querySelector('#sheet').open) CKMain.action('settings');
        const selector = '#sheet [data-language="\(target.rawValue)"]';
        document.querySelector(selector).click();
        await CKHost.flush();
        for (let n=0; n<60; n++) {
            if (CKHost.state.options.language === '\(target.rawValue)' &&
                document.querySelector(selector)?.getAttribute('aria-pressed') === 'true') return true;
            await new Promise(r=>setTimeout(r,50));
        }
        return false;
        """
        evaluate(select, in: mainView) { saved in
            let expected = target("新建任务", "New Task")
            guard saved as? Bool == true, self.language == target,
                  self.statusItem === originalItem,
                  self.statusItem?.menu?.item(withTitle: expected) != nil,
                  NSApp.mainMenu?.items.contains(where: { $0.submenu?.item(withTitle: expected) != nil }) == true,
                  self.card.title == target("CKYTODO 小组件", "CKYTODO Widget"),
                  self.xml?.contains("<Language>\(target.rawValue)</Language>") == true else {
                self.failTest("Language was not synchronized across settings, menus, widget and disk.")
            }
            let widget = "return CKHost.state.options.language === '\(target.rawValue)'"
            self.evaluate(widget, in: self.cardView) { value in
                guard value as? Bool == true else { self.failTest("Language not propagated to the desktop widget.") }
                if target == .en { self.checkLanguage(.zh); return }
                self.evaluate("document.querySelector('#sheet [data-close]').click(); return true", in: self.mainView) { _ in
                    self.runExtraChecks()
                }
            }
        }
    }

    private func checkPrivateFiles() throws {
        let root = files.directory.appendingPathComponent("storage-checks")
        let store = try PlannerFiles(directory: root)
        let fm = FileManager.default
        let original = "<snapshot>first</snapshot>", restored = "<snapshot>second</snapshot>"
        try store.save(original, recovery: false, restore: false)
        try store.save(restored, recovery: false, restore: true)
        let entries = try fm.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)
        let snapshots = entries.filter { $0.lastPathComponent.hasPrefix("before-restore") }
        guard snapshots.count == 2 else { failTest("Missing pre-restore snapshots.") }
        for file in snapshots + [store.primary, store.backup] {
            let attributes = try fm.attributesOfItem(atPath: file.path)
            let content = try PlannerFiles.readData(file, limit: 512)
            guard (attributes[.posixPermissions] as? NSNumber)?.intValue == 0o600,
                  content == Data((file == store.primary ? restored : original).utf8)
            else { failTest("Private store snapshot permissions or contents changed.") }
        }
        do {
            _ = try PlannerFiles.readData(root, limit: 512)
            failTest("A directory was accepted as an import file.")
        } catch MacError.message(_, _) { /* expected */ }
        let emptyDirectory = root.appendingPathComponent("existing-folder")
        try fm.createDirectory(at: emptyDirectory, withIntermediateDirectories: false)
        do {
            try PlannerFiles.writePrivate(Data(original.utf8), to: emptyDirectory)
            failTest("A directory was replaced by a backup export.")
        } catch let e as NSError where e.domain == NSPOSIXErrorDomain { /* expected */ }
        let leftovers = try fm.contentsOfDirectory(atPath: root.path)
        guard !leftovers.contains(where: { $0.hasSuffix(".tmp") }) else { failTest("A failed export left temporary data.") }
    }

    private func runExtraChecks() {
        let args = CommandLine.arguments
        if let flag = args.firstIndex(of: "--self-test"),
           let url = Bundle.main.url(forResource: "NativeSelfTest", withExtension: "js") {
            do {
                let stamp = DateFormatter()
                stamp.locale = Locale(identifier: "en_US_POSIX")
                stamp.dateFormat = "yyyyMMdd"
                let day = stamp.string(from: Date())
                let timetable = [
                    "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//CKYTODO//QA//EN", "BEGIN:VEVENT",
                    "UID:qa-lecture@ckytodo", "DTSTAMP:20260101T000000Z", "DTSTART:\(day)T100000",
                    "DTEND:\(day)T113000", "RRULE:FREQ=WEEKLY;COUNT=2", "SUMMARY:音乐基础",
                    "LOCATION:教室 A", "END:VEVENT", "END:VCALENDAR"
                ].joined(separator: "\r\n")
                let plain = files.directory.appendingPathComponent("课表.ics")
                try timetable.write(to: plain, atomically: true, encoding: .utf8)
                testScheduleSelections = [plain] + args.dropFirst(flag + 1).map { URL(fileURLWithPath: $0) }
                let script = try String(contentsOf: url, encoding: .utf8)
                evaluate(script, in: mainView) { result in
                    if let ok = result as? Bool, !ok { self.failTest("Application-level fixture returned false.") }
                    self.finishTest()
                }
            } catch { failTest(error.localizedDescription) }
        } else { failTest("Missing bundled test fixture.") }
    }

    private func evaluate(_ script: String, in view: WKWebView, then next: @escaping (Any?) -> Void) {
        view.callAsyncJavaScript(script, arguments: [:], in: nil, in: .page) { result in
            switch result {
            case .success(let value): next(value)
            case .failure(let error): self.failTest("\(error) \((error as NSError).userInfo)")
            }
        }
    }

    private func finishTest() {
        guard let root = testFolder, root.deletingLastPathComponent().standardizedFileURL == FileManager.default.temporaryDirectory.standardizedFileURL,
              root.lastPathComponent.hasPrefix("CKYTODO-QA-") else { failTest("Unexpected self-test data directory.") }
        do { try FileManager.default.removeItem(at: root) } catch { failTest(error.localizedDescription) }
        print("PASS  Real WKWebViews, native menus, desktop-level window, native write/backup, reminder acknowledgement, task and widget synchronization.")
        exit(0)
    }
}
#endif
