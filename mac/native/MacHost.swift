import AppKit
import Carbon
import WebKit
import ServiceManagement
import UserNotifications
import UniformTypeIdentifiers
import CoreText

final class MacHost: NSObject, NSApplicationDelegate, NSWindowDelegate, WKNavigationDelegate, WKUIDelegate,
                     WKScriptMessageHandler, UNUserNotificationCenterDelegate {
    #if CKY_SELF_TEST
    let testing = CommandLine.arguments.contains("--self-test")
    #else
    let testing = false
    #endif
    var language = MacLanguage.zh
    var profile: AccountProfile!
    var accountRoot: URL!
    var accountView: WKWebView?
    var authOperation: Task<Void, Never>?
    var authID = UUID()
    var cloudConfig: (config: AccountConfig, api: AccountAPI)?
    var cloud: CloudWorkspace?
    var switching = false
    var files: PlannerFiles!
    var mainView: WKWebView!
    var cardView: WKWebView!
    var window: NSWindow!
    var card: DesktopCard!
    lazy var voice = VoiceInput(testing: testing, profile: profile.id, language: { [weak self] in self?.language ?? .zh }) { [weak self] event in
        guard let self = self, self.mainReady else { return }
        self.send(self.mainView, event)
    }
    let fileQueue = DispatchQueue(label: "CKYTODO.storage", qos: .userInitiated)
    var revision = 0
    var xml: String?, previous: String?
    var mainReady = false, cardReady = false
    var waitingActions = [[String: Any]]()
    var queuedSaves = [([String: Any], WKWebView)]()
    var saving = false, finishing = false
    var statusItem: NSStatusItem?
    var toggleItem: NSMenuItem?
    var timer: Timer?
    var testFolder: URL?
    var testScheduleSelections = [URL]()
    var fontRequests = [String: String]()

    func applicationDidFinishLaunching(_ notification: Notification) {
        // The validated planner settings are authoritative. Keep the last selection
        // for menus and errors shown before the web view can read the planner.
        if !testing, let saved = UserDefaults.standard.string(forKey: "interfaceLanguage") {
            language = MacLanguage(rawValue: saved) ?? .zh
        }
        do {
            let root: URL
            if testing {
                root = FileManager.default.temporaryDirectory.appendingPathComponent("CKYTODO-QA-" + UUID().uuidString)
                testFolder = root
            } else {
                let support = try FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask,
                                                        appropriateFor: nil, create: true)
                root = try AccountStore.directory("CKYTODO", in: support)
            }
            accountRoot = root
            let loginItem = Self.launchedAtLogin && !CommandLine.arguments.contains("--choose-account")
            if !testing {
                let last = UserDefaults.standard.string(forKey: "accountMode")
                let legacy = last == nil && FileManager.default.fileExists(atPath: root.appendingPathComponent("planner.xml").path)
                if !loginItem || (last != "offline" && !legacy) {
                    try showAccounts(background: loginItem)
                    return
                }
            }
            let storage = try PlannerFiles(directory: root)
            try openWorkspace(.offline(root), storage: storage, background: loginItem)
        } catch {
            if testing { failTest(error.localizedDescription) }
            NSApplication.shared.activate(ignoringOtherApps: true)
            let panel = NSAlert()
            panel.messageText = "CKYTODO"
            panel.informativeText = describe(error)
            panel.addButton(withTitle: language("好", "OK"))
            panel.runModal()
            NSApp.terminate(nil)
        }
    }

    func openWorkspace(_ selected: AccountProfile, storage: PlannerFiles, background: Bool = false) throws {
        (xml, previous) = try storage.read()
        profile = selected
        profile.avatar = selected.storedAvatar
        files = storage
        if let login = accountView {
            login.configuration.userContentController.removeScriptMessageHandler(forName: "cky")
            login.navigationDelegate = nil
            login.uiDelegate = nil
            accountView = nil
            window.delegate = nil
            window.close()
        }
        if !testing { UserDefaults.standard.set(selected.kind, forKey: "accountMode") }
        mainView = makeView()
        cardView = makeView()
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1120, height: 730),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        window.title = "CKYTODO"
        window.minSize = NSSize(width: 520, height: 395)
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.contentView = mainView
        window.center()
        if !testing { window.setFrameAutosaveName("CKYTODO.Main" + selected.id) }
        card = DesktopCard(web: cardView, defaults: testing || !selected.id.isEmpty ? nil : .standard, moved: { [weak self] point in
            self?.mainAction("widgetPosition", ["x": Int(point.x), "y": Int(point.y)])
        }) { [weak self] size in
            self?.mainAction("widgetSize", ["width": Int(size.width.rounded()), "height": Int(size.height.rounded())])
        }
        installMenus()
        try loadPage(mainView, "index")
        try loadPage(cardView, "widget")
        if !testing { UNUserNotificationCenter.current().delegate = self }
        // Login items start as an Apple event with a login-item launch property.
        if testing { window.orderFront(nil) }
        else if !background { showMain() }
        timer = Timer.scheduledTimer(withTimeInterval: 15, repeats: true) { [weak self] _ in self?.tick() }
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(tick),
                                                          name: NSWorkspace.didWakeNotification, object: nil)
        #if CKY_SELF_TEST
        if testing { scheduleSelfTest() }
        #endif
    }

    func describe(_ error: Error) -> String {
        (error as? MacError)?.description(in: language) ?? error.localizedDescription
    }

    static var launchedAtLogin: Bool {
        let event = NSAppleEventManager.shared().currentAppleEvent
        return event?.eventID == kAEOpenApplication &&
            event?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == OSType(keyAELaunchedAsLogInItem)
    }

    func failTest(_ message: String) -> Never {
        FileHandle.standardError.write(Data(("FAIL  CKYTODO native self-test: " + message + "\n").utf8))
        exit(1)
    }

    func makeView() -> WKWebView {
        let config = WKWebViewConfiguration()
        config.websiteDataStore = .nonPersistent()
        config.userContentController.add(self, name: "cky")
        let view = WKWebView(frame: .zero, configuration: config)
        view.navigationDelegate = self
        view.uiDelegate = self
        view.allowsBackForwardNavigationGestures = false
        return view
    }

    func loadPage(_ view: WKWebView, _ name: String) throws {
        guard let url = Bundle.main.url(forResource: name, withExtension: "html", subdirectory: "web") else {
            throw MacError.message("安装包中缺少 " + name + ".html。", "The app is missing " + name + ".html.")
        }
        view.loadFileURL(url, allowingReadAccessTo: url.deletingLastPathComponent())
    }

    func isBundledPage(_ url: URL?, in view: WKWebView) -> Bool {
        guard view === mainView || view === cardView || view === accountView, let url = url, url.isFileURL,
              let expected = Bundle.main.url(forResource: view === accountView ? "accounts" : view === mainView ? "index" : "widget",
                                             withExtension: "html", subdirectory: "web") else { return false }
        return url.standardizedFileURL == expected.standardizedFileURL
    }

    func webView(_ webView: WKWebView, decidePolicyFor navigationAction: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        decisionHandler(navigationAction.targetFrame?.isMainFrame == true &&
                        isBundledPage(navigationAction.request.url, in: webView) ? .allow : .cancel)
    }

    func webView(_ webView: WKWebView, didStartProvisionalNavigation navigation: WKNavigation!) {
        if webView === mainView { voice.cancel() }
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) {
        if webView === accountView {
            cancelAuthentication()
            do { try loadPage(webView, "accounts") } catch { alert(describe(error)) }
            return
        }
        if webView === mainView { voice.cancel() }
        if webView === mainView { mainReady = false } else { cardReady = false }
        do { try loadPage(webView, webView === mainView ? "index" : "widget") }
        catch { alert(describe(error)) }
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
        guard (error as NSError).code != NSURLErrorCancelled else { return }
        if testing { failTest(error.localizedDescription) } else { alert(error.localizedDescription) }
    }

    func send(_ web: WKWebView, _ value: [String: Any], completion: (() -> Void)? = nil) {
        web.callAsyncJavaScript("await window.CKReceive(event); return true", arguments: ["event": value],
                                in: nil, in: .page) { result in
            if case let .failure(error) = result {
                if self.testing { self.failTest(error.localizedDescription) }
                NSLog("CKYTODO web: %@ (%ld)", (error as NSError).domain, (error as NSError).code)
            }
            completion?()
        }
    }

    func state(backup: Bool = false, id: Any? = nil) -> [String: Any] {
        var value: [String: Any] = ["type": "state", "revision": revision, "xml": xml as Any? ?? NSNull(),
                                    "language": language.rawValue,
                                    "loginEnabled": SMAppService.mainApp.status == .enabled,
                                    "pendingApproval": SMAppService.mainApp.status == .requiresApproval]
        if backup { value["backup"] = previous as Any? ?? NSNull() }
        value["account"] = accountInfo
        if let id = id { value["id"] = id }
        return value
    }

    func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage) {
        guard message.frameInfo.isMainFrame, let source = message.webView, isBundledPage(message.frameInfo.request.url, in: source),
              let body = message.body as? [String: Any], let type = body["type"] as? String else { return }
        if source === accountView {
            if type == "account" { handleAuthentication(body) }
            return
        }
        switch type {
        case "ready":
            send(source, state(backup: source === mainView)) {
                if source === self.mainView {
                    self.mainReady = true
                    for action in self.waitingActions { self.send(source, action) }
                    self.waitingActions.removeAll()
                } else { self.cardReady = true }
                self.sendLegacyFont(to: source)
                self.sendFonts(to: source)
            }
        case "save":
            if source === cardView && (body["restore"] as? Bool == true || body["recovery"] as? Bool == true) {
                send(source, ["type": "error", "id": body["id"] as? String ?? "", "message": language("请在主窗口恢复备份。", "Restore backups in the main window.")])
                return
            }
            queuedSaves.append((body, source))
            nextSave()
        case "command":
            if let name = body["name"] as? String { command(name, body["payload"] as? [String: Any] ?? [:], from: source) }
        default: break
        }
    }

    private func nextSave() {
        guard !saving, !queuedSaves.isEmpty else { return }
        let (body, source) = queuedSaves.removeFirst()
        let id = body["id"] as? String ?? ""
        guard let base = body["base"] as? Int, base == revision else {
            var conflict = state(backup: source === mainView, id: id)
            conflict["type"] = "conflict"
            send(source, conflict)
            nextSave()
            return
        }
        guard let next = body["xml"] as? String else {
            send(source, ["type": "error", "id": id, "message": language("缺少待保存数据。", "There is no data to save.")])
            nextSave()
            return
        }
        saving = true
        let recovery = body["recovery"] as? Bool == true, restore = body["restore"] as? Bool == true
        let archiveXML = restore ? body["archiveXML"] as? String : nil
        let cleanBackup = source === mainView && !recovery ? body["cleanBackup"] as? String : nil
        let storage = files!
        fileQueue.async {
            do {
                try storage.save(next, recovery: recovery, restore: restore, archiveXML: archiveXML, cleanBackup: cleanBackup)
                DispatchQueue.main.async {
                    if let cleanBackup = cleanBackup { self.previous = cleanBackup }
                    else if !restore && !recovery { self.previous = self.xml ?? next }
                    else if self.previous == nil { self.previous = next }
                    self.xml = next
                    self.revision += 1
                    self.cloud?.saved()
                    for web in [self.mainView!, self.cardView!] {
                        if web === source || (web === self.mainView ? self.mainReady : self.cardReady) {
                            let syncBackup = web === self.mainView && (cleanBackup != nil || recovery || restore)
                            self.send(web, self.state(backup: syncBackup, id: web === source ? id : nil))
                        }
                    }
                    self.saving = false
                    self.nextSave()
                }
            } catch {
                DispatchQueue.main.async {
                    self.send(source, ["type": "error", "message": self.describe(error), "id": id])
                    self.saving = false
                    self.nextSave()
                }
            }
        }
    }

    func mainAction(_ name: String, _ payload: Any = NSNull()) {
        let action: [String: Any] = ["type": "action", "name": name, "payload": payload]
        if mainReady { send(mainView, action) } else { waitingActions.append(action) }
    }

    @objc func tick() {
        guard !switching else { return }
        cloud?.retryIfDue()
        if mainReady { send(mainView, ["type": "tick"]) }
        if cardReady { send(cardView, ["type": "tick"]) }
    }

    @objc func showMain() {
        guard window != nil, !switching else { return }
        NSApp.activate(ignoringOtherApps: true)
        window.deminiaturize(nil)
        window.makeKeyAndOrderFront(nil)
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showMain()
        return true
    }

    func applicationDidChangeScreenParameters(_ notification: Notification) { card?.fit() }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }
    func windowWillClose(_ notification: Notification) {
        if accountView != nil { cancelAuthentication(); NSApp.terminate(nil) } else { voice.cancel(notify: true) }
    }
    func windowWillMiniaturize(_ notification: Notification) { if profile != nil { voice.cancel(notify: true) } }
    func applicationDidHide(_ notification: Notification) { if profile != nil { voice.cancel(notify: true) } }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard profile != nil else { cancelAuthentication(); return .terminateNow }
        voice.cancel(notify: true)
        if finishing || !mainReady { return .terminateNow }
        finishing = true
        let group = DispatchGroup()
        group.enter()
        fileQueue.async { group.leave() }
        var errorMessage: String?
        for web in [mainView!, cardView!] where web === mainView || cardReady {
            group.enter()
            web.callAsyncJavaScript("await window.CKHost.flush(); return true", arguments: [:], in: nil, in: .page) { result in
                if case let .failure(error) = result { errorMessage = error.localizedDescription }
                group.leave()
            }
        }
        group.notify(queue: .main) {
            if let message = errorMessage {
                self.finishing = false
                self.alert(self.language("待办尚未保存。请重试后退出。\n", "Your tasks have not been saved. Try again before quitting.\n") + message)
            }
            sender.reply(toApplicationShouldTerminate: errorMessage == nil)
        }
        return .terminateLater
    }

    func canSendCommand(_ name: String, from web: WKWebView) -> Bool {
        !switching && (web === mainView || (web === cardView && ["openMain", "mainAction", "widgetMeasure", "fontRead"].contains(name)))
    }

    func command(_ name: String, _ payload: [String: Any], from web: WKWebView) {
        guard canSendCommand(name, from: web) else { return }
        switch name {
        case "switchAccount": switchAccount()
        case "accountAvatar": saveAccountAvatar(payload["avatar"])
        case "cloudRetry", "cloudUseLocal", "cloudUseRemote": cloud?.sync(name)
        case "openMain": showMain()
        case "mainAction" where web === cardView:
            if let action = payload["name"] as? String, ["newTask", "editTask", "editList", "calendarDay"].contains(action) {
                if action == "calendarDay", let sheet = NSApp.modalWindow ?? window?.attachedSheet {
                    NSApp.activate(ignoringOtherApps: true)
                    sheet.makeKeyAndOrderFront(nil)
                    return
                }
                showMain()
                mainAction(action, payload["payload"] ?? NSNull())
            }
        case "widgetConfig" where web === mainView:
            card.configure(payload)
            let selected = MacLanguage(rawValue: payload["language"] as? String ?? "") ?? .zh
            if selected != language {
                language = selected
                if !testing { UserDefaults.standard.set(selected.rawValue, forKey: "interfaceLanguage") }
                installMenus()
            }
            toggleItem?.title = widgetMenuTitle
        case "widgetMeasure" where web === cardView:
            if let height = payload["height"] as? Double, let drag = payload["drag"] as? [Double] {
                card.measure(height: height, drag: drag)
            }
        case "alert": if let text = payload["message"] as? String { alert(text) }
        case "exportBackup": exportBackup(payload["xml"] as? String, offline: payload["offline"] as? Bool == true)
        case "importBackup": importBackup()
        case "importSchedule" where web === mainView:
            if let id = payload["id"] as? String { importSchedule(id: id) }
        case "fetchSchedule" where web === mainView:
            if let id = payload["id"] as? String, let address = payload["url"] as? String {
                fetchSchedule(id: id, address: address)
            }
        case "openData": NSWorkspace.shared.open(files.directory)
        case "importFont": importFont()
        case "fontRead": readFont(payload, for: web)
        case "selectFont", "removeFont": changeFont(name, payload)
        case "setLogin": setLogin(payload["enabled"] as? Bool == true)
        case "requestNotifications": authorizeNotifications()
        case "notify": scheduleNotification(payload)
        case "voiceConfig", "voiceSave", "voiceClear", "voiceModels", "voiceStart", "voiceStop", "voiceParse", "voiceCancel":
            voice.command(name, payload, visible: window.isVisible && !window.isMiniaturized && !NSApp.isHidden && !finishing)
        default: break
        }
    }

    func alert(_ text: String) {
        if testing { NSLog("CKYTODO test notice: %@", text); return }
        showMain()
        let panel = NSAlert()
        panel.messageText = "CKYTODO"
        panel.informativeText = text
        panel.addButton(withTitle: language("好", "OK"))
        if window.attachedSheet == nil { panel.beginSheetModal(for: window, completionHandler: nil) }
        else { panel.runModal() }
    }

    func webView(_ webView: WKWebView, runJavaScriptAlertPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping () -> Void) {
        if testing { completionHandler(); return }
        showMain()
        let panel = NSAlert()
        panel.messageText = "CKYTODO"
        panel.informativeText = message
        panel.addButton(withTitle: language("好", "OK"))
        panel.beginSheetModal(for: window) { _ in completionHandler() }
    }

    func webView(_ webView: WKWebView, runJavaScriptConfirmPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping (Bool) -> Void) {
        if testing { completionHandler(true); return }
        showMain()
        let panel = NSAlert()
        panel.messageText = "CKYTODO"
        panel.informativeText = message
        panel.addButton(withTitle: language("确定", "OK"))
        panel.addButton(withTitle: language("取消", "Cancel"))
        panel.beginSheetModal(for: window) { choice in completionHandler(choice == .alertFirstButtonReturn) }
    }
}
