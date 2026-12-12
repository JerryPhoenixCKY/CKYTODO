import AppKit
import WebKit
import ServiceManagement
import UserNotifications
import UniformTypeIdentifiers
import CoreText

extension MacHost {
    private func menuItem(_ title: String, _ action: Selector, _ key: String = "", target: AnyObject? = nil) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: key)
        item.target = target
        return item
    }

    func installMenus() {
        let bar = NSMenu()
        func submenu(_ title: String) -> NSMenu {
            let top = NSMenuItem()
            let menu = NSMenu(title: title)
            top.submenu = menu
            bar.addItem(top)
            return menu
        }
        let appMenu = submenu("CKYTODO")
        appMenu.addItem(menuItem("关于 CKYTODO", #selector(NSApplication.orderFrontStandardAboutPanel(_:))))
        appMenu.addItem(menuItem("设置…", #selector(openSettings), ",", target: self))
        appMenu.addItem(.separator())
        appMenu.addItem(menuItem("隐藏 CKYTODO", #selector(NSApplication.hide(_:)), "h"))
        appMenu.addItem(menuItem("退出 CKYTODO", #selector(NSApplication.terminate(_:)), "q"))
        let file = submenu("文件")
        file.addItem(menuItem("新建任务", #selector(newTask), "n", target: self))
        let list = menuItem("新建清单", #selector(newList), "n", target: self)
        list.keyEquivalentModifierMask = [.command, .shift]
        file.addItem(list)
        file.addItem(.separator())
        file.addItem(menuItem("导入或订阅日程…", #selector(openScheduleSources), target: self))
        file.addItem(menuItem("导出备份…", #selector(exportFromMenu), target: self))
        file.addItem(menuItem("恢复备份…", #selector(importFromMenu), target: self))
        file.addItem(menuItem("关闭窗口", #selector(NSWindow.performClose(_:)), "w"))
        let edit = submenu("编辑")
        for (label, selector, key) in [("撤销", "undo:", "z"), ("重做", "redo:", "Z"), ("剪切", "cut:", "x"),
                                      ("复制", "copy:", "c"), ("粘贴", "paste:", "v"), ("全选", "selectAll:", "a")] {
            edit.addItem(menuItem(label, Selector(selector), key))
        }
        edit.addItem(.separator())
        edit.addItem(menuItem("搜索", #selector(focusSearch), "f", target: self))
        let windowMenu = submenu("窗口")
        windowMenu.addItem(menuItem("打开 CKYTODO", #selector(showMain), target: self))
        windowMenu.addItem(menuItem("最小化", #selector(NSWindow.performMiniaturize(_:)), "m"))
        NSApp.windowsMenu = windowMenu
        NSApp.mainMenu = bar

        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        item.button?.image = NSImage(systemSymbolName: "checklist", accessibilityDescription: "CKYTODO 待办")
        item.button?.toolTip = "CKYTODO"
        let menu = NSMenu()
        menu.addItem(menuItem("打开 CKYTODO", #selector(showMain), target: self))
        menu.addItem(menuItem("新建任务", #selector(newTask), target: self))
        menu.addItem(menuItem("今日待办", #selector(openToday), target: self))
        let toggle = menuItem("显示桌面小组件", #selector(toggleWidget), target: self)
        menu.addItem(toggle)
        toggleItem = toggle
        menu.addItem(menuItem("在当前屏幕找回小组件", #selector(recallWidget), target: self))
        menu.addItem(menuItem("设置…", #selector(openSettings), target: self))
        menu.addItem(.separator())
        menu.addItem(menuItem("退出 CKYTODO", #selector(NSApplication.terminate(_:))))
        item.menu = menu
        statusItem = item
    }

    @objc func openSettings() { showMain(); mainAction("settings") }
    @objc func newTask() { showMain(); mainAction("newTask") }
    @objc func newList() { showMain(); mainAction("newList") }
    @objc func focusSearch() { showMain(); mainAction("search") }
    @objc func openScheduleSources() { showMain(); mainAction("scheduleSources") }
    @objc func openToday() { showMain(); mainAction("today") }
    @objc func toggleWidget() {
        if card.requestedVisible { mainAction("widgetVisible", ["visible": false]) } else { recallWidget() }
    }
    @objc func recallWidget() {
        card.recallOnCurrentDisplay()
        mainAction("widgetVisible", ["visible": true])
    }
    @objc func importFromMenu() { importBackup() }
    @objc func exportFromMenu() {
        showMain()
        mainView.callAsyncJavaScript("await window.CKHost.command('exportBackup'); return true", arguments: [:], in: nil, in: .page) { result in
            if case let .failure(error) = result { self.alert(error.localizedDescription) }
        }
    }

    func exportBackup(_ candidate: String?, offline: Bool) {
        guard let candidate = candidate, !candidate.isEmpty else { alert("还没有已保存的数据。"); return }
        showMain()
        let panel = NSSavePanel()
        panel.title = offline ? "导出 CKYTODO 离线副本" : "导出 CKYTODO 备份"
        panel.nameFieldStringValue = (offline ? "CKYTODO-离线-" : "CKYTODO-") + ISO8601DateFormatter().string(from: Date()).prefix(10) + ".ckytodo"
        panel.allowedContentTypes = [UTType(filenameExtension: "ckytodo") ?? .data]
        panel.beginSheetModal(for: window) { response in
            guard response == .OK, let url = panel.url else { return }
            self.fileQueue.async {
                do { try PlannerFiles.writePrivate(Data(candidate.utf8), to: url) }
                catch { DispatchQueue.main.async { self.alert(error.localizedDescription) } }
            }
        }
    }

    func importBackup() {
        showMain()
        let panel = NSOpenPanel()
        panel.title = "恢复 CKYTODO 备份"
        panel.allowsMultipleSelection = false
        panel.canChooseDirectories = false
        panel.allowedContentTypes = ["ckytodo", "dayfold", "xml", "bak"].compactMap { UTType(filenameExtension: $0) }
        panel.beginSheetModal(for: window) { response in
            guard response == .OK, let url = panel.url else { return }
            self.fileQueue.async {
                do {
                    let text = try PlannerFiles.decodeXML(PlannerFiles.readData(url, limit: PlannerFiles.maxXML))
                    DispatchQueue.main.async {
                        let confirm = NSAlert()
                        confirm.messageText = "恢复选中的备份？"
                        confirm.informativeText = "现有待办会替换为备份中的内容，当前数据会另存一份。"
                        confirm.addButton(withTitle: "恢复备份")
                        confirm.addButton(withTitle: "取消")
                        confirm.beginSheetModal(for: self.window) { result in
                            if result == .alertFirstButtonReturn { self.send(self.mainView, ["type": "import", "xml": text]) }
                        }
                    }
                } catch { DispatchQueue.main.async { self.alert(error.localizedDescription) } }
            }
        }
    }

    func sendFont(to view: WKWebView) {
        // A WK content process has its own font environment. Supply the validated font
        // through the bridge without granting read access to Application Support.
        let url = files.font
        fileQueue.async {
            guard FileManager.default.fileExists(atPath: url.path),
                  let data = try? PlannerFiles.readData(url, limit: PlannerFiles.maxFont) else { return }
            let encoded = data.base64EncodedString()
            DispatchQueue.main.async { self.send(view, ["type": "font", "data": encoded]) }
        }
    }

    func importFont() {
        showMain()
        let panel = NSOpenPanel()
        panel.title = "导入本机乐米像素体"
        panel.canChooseDirectories = false
        panel.allowedContentTypes = [UTType(filenameExtension: "ttf") ?? .font]
        let fontFile = files.font
        panel.beginSheetModal(for: window) { response in
            guard response == .OK, let url = panel.url else { return }
            self.fileQueue.async {
                do {
                    let data = try PlannerFiles.readData(url, limit: PlannerFiles.maxFont)
                    guard let provider = CGDataProvider(data: data as CFData), let cg = CGFont(provider) else {
                        throw MacError.message("请选择有效的 TrueType 字体。")
                    }
                    let font = CTFontCreateWithGraphicsFont(cg, 12, nil, nil)
                    let names = [CTFontCopyFamilyName(font) as String, CTFontCopyPostScriptName(font) as String,
                                 CTFontCopyFullName(font) as String]
                    guard names.contains(where: { $0.contains("乐米像素体") || $0.lowercased().contains("lemixiangsuti") }) else {
                        throw MacError.message("所选字体名称与乐米像素体不符。")
                    }
                    try data.write(to: fontFile, options: .atomic)
                    DispatchQueue.main.async {
                        self.sendFont(to: self.mainView)
                        self.sendFont(to: self.cardView)
                    }
                } catch { DispatchQueue.main.async { self.alert(error.localizedDescription) } }
            }
        }
    }

    func setLogin(_ enabled: Bool) {
        guard !testing else { return }
        let service = SMAppService.mainApp
        do {
            if enabled && service.status != .enabled && service.status != .requiresApproval { try service.register() }
            if !enabled && (service.status == .enabled || service.status == .requiresApproval) { try service.unregister() }
        } catch { alert(error.localizedDescription) }
        let needsApproval = service.status == .requiresApproval
        send(mainView, ["type": "environment", "loginEnabled": service.status == .enabled, "pendingApproval": needsApproval])
        if needsApproval {
            alert("请在「系统设置 → 通用 → 登录项」中允许 CKYTODO。")
            SMAppService.openSystemSettingsLoginItems()
        }
    }

    func authorizeNotifications() {
        guard !testing else { return }
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { granted, error in
            if !granted { DispatchQueue.main.async { self.alert(error?.localizedDescription ?? "请在「系统设置 → 通知 → CKYTODO」中允许提醒。") } }
        }
    }

    func scheduleNotification(_ payload: [String: Any]) {
        guard let id = payload["id"] as? String, let title = payload["title"] as? String else { return }
        func finish(_ ok: Bool) {
            DispatchQueue.main.async { self.send(self.mainView, ["type": "notificationResult", "id": id, "ok": ok]) }
        }
        if testing { finish(true); return }
        let center = UNUserNotificationCenter.current()
        center.requestAuthorization(options: [.alert, .sound]) { granted, _ in
            guard granted else { finish(false); return }
            let content = UNMutableNotificationContent()
            content.title = title
            content.body = payload["body"] as? String ?? ""
            content.sound = .default
            if let task = payload["taskId"] as? String { content.userInfo = ["taskId": task] }
            center.add(UNNotificationRequest(identifier: id, content: content, trigger: nil)) { error in finish(error == nil) }
        }
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification,
                                withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void) {
        completionHandler([.banner, .list, .sound])
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse,
                                withCompletionHandler completionHandler: @escaping () -> Void) {
        DispatchQueue.main.async {
            self.showMain()
            if let task = response.notification.request.content.userInfo["taskId"] as? String { self.mainAction("editTask", task) }
            else { self.mainAction("today") }
            completionHandler()
        }
    }
}
