import AppKit
import WebKit
import UserNotifications

extension MacHost {
    var accountInfo: [String: Any] {
        var info: [String: Any] = ["kind": profile.kind, "name": profile.name, "avatar": profile.avatar]
        if let cloud = cloud {
            info["status"] = cloud.status
            if let error = cloud.message { info["message"] = error.description(in: language) }
        }
        return info
    }

    func updateAccount() {
        if mainReady && !switching { send(mainView, ["type": "account", "account": accountInfo]) }
    }

    func saveAccountAvatar(_ value: Any?) {
        guard let current = profile, !finishing else { return }
        guard let avatar = AccountStore.avatarID(value) else {
            send(mainView, ["type": "account", "account": accountInfo, "avatarSaved": false])
            return
        }
        fileQueue.async {
            let saved = (try? current.saveAvatar(avatar)) != nil
            DispatchQueue.main.async {
                guard !self.switching, self.profile.directory == current.directory else { return }
                if saved { self.profile.avatar = avatar }
                self.send(self.mainView, ["type": "account", "account": self.accountInfo, "avatarSaved": saved])
            }
        }
    }

    // The chooser owns a separate, nonpersistent WebKit view. It cannot invoke
    // planner commands or read profile data, even during a cancelled sign-in.
    func showAccounts(background: Bool) throws {
        cloudConfig = AccountConfig.load()
        let view = makeView()
        accountView = view
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 532, height: cloudConfig == nil ? 708 : 800),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        window.title = "CKYTODO"
        window.minSize = NSSize(width: 380, height: 400)
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.contentView = view
        window.center()
        let bar = NSMenu()
        for title in ["CKYTODO", language("编辑", "Edit")] {
            let item = NSMenuItem()
            let submenu = NSMenu(title: title)
            item.submenu = submenu
            bar.addItem(item)
            if title == "CKYTODO" {
                submenu.addItem(withTitle: language("退出 CKYTODO", "Quit CKYTODO"),
                                action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
            } else {
                for (text, selector, shortcut) in [(language("剪切", "Cut"),"cut:","x"), (language("复制", "Copy"),"copy:","c"),
                                                   (language("粘贴", "Paste"),"paste:","v"), (language("全选", "Select All"),"selectAll:","a")] {
                    submenu.addItem(withTitle: text, action: Selector(selector), keyEquivalent: shortcut)
                }
            }
        }
        NSApp.mainMenu = bar
        try loadPage(view, "accounts")
        if !background { showMain() }
    }

    func cancelAuthentication() {
        authID = UUID()
        authOperation?.cancel()
        authOperation = nil
    }

    func handleAuthentication(_ payload: [String: Any]) {
        guard let view = accountView, let kind = payload["kind"] as? String, !testing else { return }
        if kind == "ready" {
            send(view, ["type": "account", "language": language.rawValue, "providers": cloudConfig?.config.providers ?? []])
            return
        }
        if kind == "cancel" {
            cancelAuthentication()
            send(view, ["type": "account"])
            return
        }
        guard authOperation == nil, let root = accountRoot else { return }
        language = MacLanguage(rawValue: payload["language"] as? String ?? "") ?? language
        let token = UUID()
        authID = token
        func text(_ key: String) -> String { payload[key] as? String ?? "" }
        authOperation = Task { @MainActor in
            defer { if self.authID == token { self.authOperation = nil } }
            do {
                let selected: AccountProfile
                var session: CloudWorkspace?
                switch kind {
                case "offline":
                    selected = .offline(root)
                case "register", "login":
                    let username = text("username"), password = text("password")
                    guard let avatar = AccountStore.avatarID(payload["avatar"] ?? 0) else { throw AccountStore.invalid }
                    selected = try await Task.detached(priority: .userInitiated) {
                        try AccountStore.local(root: root, username: username, password: password,
                                               create: kind == "register", avatar: avatar)
                    }.value
                case "code", "phone", "oauth":
                    let provider = kind == "oauth" ? text("provider") : "phone"
                    guard let cloud = self.cloudConfig, cloud.config.providers.contains(provider) else {
                        throw MacError.message("云端登录尚未启用。", "Cloud sign-in is not enabled.")
                    }
                    if kind == "code" {
                        try await cloud.api.sendCode(text("phone"))
                        try Task.checkCancellation()
                        self.send(view, ["type":"account", "sent":true, "message":self.language("验证码已发送。","Verification code sent.")])
                        return
                    }
                    let user: CloudUser
                    if kind == "phone" { user = try await cloud.api.verify(text("phone"), text("code")) }
                    else { user = try await cloud.api.signIn(provider) }
                    try Task.checkCancellation()
                    selected = try .cloud(root, project: cloud.config.url, user: user)
                    session = CloudWorkspace(host: self, api: cloud.api, user: user)
                default: throw AccountStore.invalid
                }
                try Task.checkCancellation()
                let storage = try PlannerFiles(directory: selected.directory)
                if let session = session { try await session.start(storage: storage, view: view) }
                try Task.checkCancellation()
                guard token == self.authID, view === self.accountView else { return }
                self.cloud = session
                try self.openWorkspace(selected, storage: storage)
            } catch {
                guard token == self.authID else { return }
                guard self.accountView === view else {
                    self.alert(self.describe(error))
                    return
                }
                let fallback = self.language("登录失败，请重试。","Sign-in failed. Try again.")
                self.send(view, ["type":"account", "message": error is CancellationError ? "" :
                                 (error as? MacError)?.description(in: self.language) ?? fallback])
            }
        }
    }

    // Restart with a clean address space so detached imports, pending reminders,
    // web views and Keychain requests can never target the next workspace.
    func switchAccount() {
        guard !testing, !switching, !finishing, mainReady else { return }
        switching = true
        voice.cancel()
        window.ignoresMouseEvents = true
        card.ignoresMouseEvents = true
        Task { @MainActor in
            do {
                for web in [mainView!, cardView!] where web === mainView || cardReady {
                    _ = try await web.callAsyncJavaScript("await CKHost.flush(); return true", arguments: [:], in: nil, contentWorld: .page)
                }
                guard !saving, queuedSaves.isEmpty else { throw AccountStore.invalid }
                let config = NSWorkspace.OpenConfiguration()
                config.createsNewApplicationInstance = true
                config.arguments = ["--choose-account"]
                let opened = try await NSWorkspace.shared.openApplication(at: Bundle.main.bundleURL, configuration: config)
                guard opened.processIdentifier != ProcessInfo.processInfo.processIdentifier else { throw AccountStore.invalid }
                UserDefaults.standard.set("signedOut", forKey: "accountMode")
                UNUserNotificationCenter.current().removeAllDeliveredNotifications()
                timer?.invalidate()
                window.orderOut(nil)
                card.orderOut(nil)
                finishing = true
                await cloud?.signOut()
                NSApp.terminate(nil)
            } catch {
                switching = false
                window.ignoresMouseEvents = false
                card.ignoresMouseEvents = false
                updateAccount()
                alert(language("无法安全切换账号。请保存后重试。", "Could not switch accounts safely. Please save and retry."))
            }
        }
    }
}
