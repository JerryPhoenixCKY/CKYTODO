import Foundation
import WebKit

// Commit the revision and digest together, only after a successful exchange.
// The planner is always saved first. A crash still leaves a dirty local copy.
struct CloudBaseline: Codable {
    let revision: Int64
    let digest: String?
    enum Action { case accept, pull, push, conflict }

    func action(local: String?, remote: String?, version: Int64) -> Action {
        if version < revision { return .conflict }
        if local == remote { return .accept }
        if local == nil { return .pull }
        if remote == nil { return revision == 0 ? .push : .conflict }
        if local == digest && version > revision { return .pull }
        if remote == digest && version == revision { return .push }
        return .conflict
    }
}

@MainActor
final class CloudWorkspace {
    private weak var host: MacHost?
    private let api: AccountAPI
    private var user: CloudUser
    private var baseline = CloudBaseline(revision: 0, digest: nil)
    private var worker: Task<Void, Never>?
    private var dirty = false
    private var stopped = false
    private var conflictVersion: Int64?
    private var retryAfter: Date?
    private(set) var status = "pending"
    private(set) var message: MacError?

    init(host: MacHost, api: AccountAPI, user: CloudUser) {
        self.host = host
        self.api = api
        self.user = user
    }

    private func update(_ state: String, _ detail: MacError? = nil) {
        status = state
        message = detail
        retryAfter = state == "offline" ? Date().addingTimeInterval(30) : nil
        host?.updateAccount()
    }

    private func failed() {
        update("offline", .message("同步未完成。本机副本已保留，将自动重试。",
                                    "Sync is incomplete. Your local copy is safe. CKYTODO will retry."))
    }

    private func conflict(_ version: Int64) {
        conflictVersion = version
        update("conflict", .message("两端都有改动。请确认使用哪个副本，自动上传已暂停。",
                                     "Both copies changed. Choose which copy to keep. Uploads are paused."))
    }

    private func checkpoint(_ storage: PlannerFiles, version: Int64, digest: String?) throws {
        let next = CloudBaseline(revision: version, digest: digest)
        try PlannerFiles.writePrivate(JSONEncoder().encode(next), to: storage.directory.appendingPathComponent("sync.json"))
        baseline = next
    }

    private func accessToken() async throws -> String {
        if user.expiresAt.timeIntervalSinceNow < 120 {
            let refreshed = try await api.refresh(user.refreshToken)
            guard refreshed.id == user.id else { throw AccountStore.invalid }
            user = refreshed
        }
        try Task.checkCancellation()
        return user.accessToken
    }

    private func document(_ xml: String, local: String? = nil, view: WKWebView) async throws -> String {
        let args: [String: Any] = ["xml":xml, "local":local as Any? ?? NSNull()]
        let result = try await view.callAsyncJavaScript("return CKAccountXML(xml, local)", arguments: args, contentWorld: .page)
        guard let value = result as? String else { throw AccountStore.invalid }
        try Task.checkCancellation()
        return value
    }

    func start(storage: PlannerFiles, view: WKWebView) async throws {
        let file = storage.directory.appendingPathComponent("sync.json")
        if FileManager.default.fileExists(atPath: file.path) {
            let data = try PlannerFiles.readData(file, limit: 4096, privateFile: true)
            baseline = try JSONDecoder().decode(CloudBaseline.self, from: data)
            guard baseline.revision >= 0 else { throw AccountStore.invalid }
        }
        let cache = try storage.read()
        do {
            try await reconcile(storage: storage, view: view, local: cache.xml, command: "start")
        } catch {
            try Task.checkCancellation()
            guard cache.xml != nil || cache.backup != nil else { throw error }
            failed()
        }
    }

    private func reconcile(storage: PlannerFiles, view: WKWebView, local: String?, command: String) async throws {
        guard let host = host else { return }
        let before = host.revision
        let remote = try await api.read(accessToken())
        let incoming: String?, current: String?
        if let local = local { current = try await document(local, view: view) } else { current = nil }
        if let xml = remote.xml { incoming = try await document(xml, view: view) } else { incoming = nil }
        let here = current.map(AccountStore.digest), there = incoming.map(AccountStore.digest)
        var action = baseline.action(local: here, remote: there, version: remote.revision)
        if command == "cloudUseLocal" || command == "cloudUseRemote" {
            guard conflictVersion == remote.revision else { conflict(remote.revision); return }
            action = command == "cloudUseLocal" ? .push : .pull
        }
        try Task.checkCancellation()
        switch action {
        case .accept:
            try checkpoint(storage, version: remote.revision, digest: here)
        case .pull:
            guard let incoming = incoming else { conflict(remote.revision); return }
            let merged = try await document(incoming, local: local, view: view)
            // Never overwrite a save that completed while WebKit validated the snapshot.
            guard before == host.revision, !host.saving, host.queuedSaves.isEmpty else { conflict(remote.revision); return }
            let archive = command == "cloudUseRemote"
            try storage.save(merged, recovery: false, restore: archive)
            if command != "start" {
                host.previous = archive ? host.previous ?? merged : local ?? merged
                host.xml = merged
                host.revision += 1
                if host.mainReady { host.send(host.mainView, host.state(backup: true)) }
                if host.cardReady { host.send(host.cardView, host.state()) }
            }
            try checkpoint(storage, version: remote.revision, digest: there)
        case .push:
            guard let current = current else { conflict(remote.revision); return }
            try await upload(current, version: remote.revision, storage: storage)
            return
        case .conflict:
            conflict(remote.revision)
            return
        }
        update("synced")
    }

    private func upload(_ xml: String, version: Int64, storage: PlannerFiles) async throws {
        guard xml.utf8.count <= 8 * 1024 * 1024 else {
            update("unavailable", .message("本机已保存。云端同步上限为 8 MiB。","Saved locally. Cloud sync is limited to 8 MiB."))
            return
        }
        let next = try await api.write(accessToken(), version, xml)
        try Task.checkCancellation()
        guard next >= 0 else {
            let latest = try await api.read(accessToken())
            conflict(latest.revision)
            return
        }
        try checkpoint(storage, version: next, digest: AccountStore.digest(xml))
        update("synced")
    }

    func retryIfDue() {
        if let when = retryAfter, when <= Date() { sync("cloudRetry") }
    }

    func saved() {
        guard !stopped, status != "conflict" else { return }
        dirty = true
        if worker == nil { sync(status == "offline" ? "cloudRetry" : "save") }
    }

    func sync(_ command: String) {
        guard let host = host, worker == nil, !stopped, !host.switching else { return }
        if status == "conflict" && command != "cloudUseRemote" && command != "cloudUseLocal" { return }
        update("pending")
        worker = Task { @MainActor in
            defer { self.worker = nil }
            do {
                if command != "save" {
                    self.dirty = false
                    try await self.reconcile(storage: host.files, view: host.mainView, local: host.xml, command: command)
                }
                while self.dirty && self.status != "conflict" {
                    try await Task.sleep(nanoseconds: 350_000_000)
                    self.dirty = false
                    guard let local = host.xml else { break }
                    let xml = try await self.document(local, view: host.mainView)
                    if AccountStore.digest(xml) != self.baseline.digest {
                        try await self.upload(xml, version: self.baseline.revision, storage: host.files)
                    } else { self.update("synced") }
                }
            } catch {
                if !self.stopped { self.failed() }
            }
        }
    }

    func signOut() async {
        stopped = true
        worker?.cancel()
        try? await api.logout(user.accessToken)
    }
}
