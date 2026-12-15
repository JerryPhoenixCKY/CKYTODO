import AppKit
import Foundation
import UniformTypeIdentifiers

private let scheduleByteLimit = ScheduleArchive.calendarLimit

// Read the body incrementally. Content-Length can be absent or refer to a
// compressed body, so the limit must also apply to the delivered bytes.
final class ScheduleDownload: NSObject, URLSessionDataDelegate, @unchecked Sendable {
    private var bytes = Data()
    private var redirects = 0
    private var failure: MacError?
    private let complete: (Result<String, Error>) -> Void
    init(complete: @escaping (Result<String, Error>) -> Void) { self.complete = complete }

    static func subscriptionURL(_ input: String) -> URL? {
        guard input.utf16.count <= 8192, !input.contains("\\"), input.rangeOfCharacter(from: .controlCharacters) == nil,
              var parts = URLComponents(string: input),
              let scheme = parts.scheme?.lowercased(), ["webcal", "https"].contains(scheme),
              let host = parts.host, !host.isEmpty,
              parts.user == nil, parts.password == nil else { return nil }
        parts.scheme = "https"
        parts.fragment = nil
        guard let url = parts.url, url.absoluteString.utf16.count <= 8192 else { return nil }
        return url
    }

    private static func anonymousRequest(_ url: URL) -> URLRequest {
        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData)
        request.httpShouldHandleCookies = false
        request.setValue("no-cache, no-store", forHTTPHeaderField: "Cache-Control")
        request.setValue("text/calendar, application/octet-stream;q=0.7, */*;q=0.2", forHTTPHeaderField: "Accept")
        return request
    }

    static func redirectedRequest(_ proposed: URLRequest) -> URLRequest? {
        guard let url = proposed.url, url.scheme?.lowercased() == "https",
              let target = subscriptionURL(url.absoluteString) else { return nil }
        // The proposed redirect may carry headers such as Referer from the private feed.
        return anonymousRequest(target)
    }

    func fetch(_ url: URL, configuration config: URLSessionConfiguration) {
        config.timeoutIntervalForRequest = 20
        config.timeoutIntervalForResource = 30
        config.httpShouldSetCookies = false
        config.httpCookieStorage = nil
        config.urlCredentialStorage = nil
        config.urlCache = nil
        let session = URLSession(configuration: config, delegate: self, delegateQueue: nil)
        session.dataTask(with: Self.anonymousRequest(url)).resume()
        session.finishTasksAndInvalidate()
    }

    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) {
        redirects += 1
        guard redirects <= 5, let next = Self.redirectedRequest(request) else {
            failure = .message("订阅地址的重定向无效。", "The calendar subscription redirected to an invalid address.")
            completionHandler(nil)
            return
        }
        completionHandler(next)
    }

    func urlSession(_ session: URLSession, dataTask: URLSessionDataTask,
                    didReceive response: URLResponse, completionHandler: @escaping (URLSession.ResponseDisposition) -> Void) {
        guard let http = response as? HTTPURLResponse, http.statusCode == 200 else {
            if failure == nil { failure = .message("日历服务没有返回可读取的日程，请检查订阅链接。", "The calendar service did not return a readable calendar. Check the subscription link.") }
            completionHandler(.cancel)
            return
        }
        guard response.expectedContentLength <= Int64(scheduleByteLimit) else {
            failure = .message("单个日历最多可导入 2 MiB。", "A calendar file cannot exceed 2 MiB.")
            completionHandler(.cancel)
            return
        }
        completionHandler(.allow)
    }

    func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive data: Data) {
        guard failure == nil else { return }
        guard bytes.count + data.count <= scheduleByteLimit else {
            failure = .message("单个日历最多可导入 2 MiB。", "A calendar file cannot exceed 2 MiB.")
            dataTask.cancel()
            return
        }
        bytes.append(data)
    }

    func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        if let failure = failure { complete(.failure(failure)) }
        else if error != nil { complete(.failure(MacError.message("暂时无法读取日历，请检查网络及订阅链接后重试。", "The calendar is unavailable. Check your connection and subscription link, then try again."))) }
        else { complete(Result { try PlannerFiles.decodeXML(bytes) }) }
    }
}

extension MacHost {
    func importSchedule(id: String) {
        #if CKY_SELF_TEST
        if testing {
            guard !testScheduleSelections.isEmpty else { failTest("Missing schedule fixture for the open panel.") }
            readSchedule(id: id, file: testScheduleSelections.removeFirst())
            return
        }
        #endif
        showMain()
        let panel = NSOpenPanel()
        panel.title = language("导入课程表或日历", "Import a Timetable or Calendar")
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false
        panel.allowedContentTypes = [UTType(filenameExtension: "ics") ?? .data, .zip]
        panel.beginSheetModal(for: window) { result in
            guard result == .OK, let url = panel.url else {
                self.send(self.mainView, ["type": "scheduleResult", "id": id, "cancelled": true])
                return
            }
            self.readSchedule(id: id, file: url)
        }
    }

    private func readSchedule(id: String, file: URL) {
        fileQueue.async {
            let text = Result { () throws -> String in
                if file.pathExtension.lowercased() == "zip" { return try ScheduleArchive.read(file) }
                return try PlannerFiles.decodeXML(PlannerFiles.readData(file, limit: scheduleByteLimit))
            }
            DispatchQueue.main.async {
                self.scheduleResult(id, name: file.deletingPathExtension().lastPathComponent, result: text)
            }
        }
    }

    func fetchSchedule(id: String, address: String) {
        guard let url = ScheduleDownload.subscriptionURL(address) else {
            scheduleResult(id, name: "", result: .failure(MacError.message("请粘贴 HTTPS 或 webcal 日历订阅链接。", "Paste an HTTPS or webcal subscription link.")))
            return
        }
        let download = ScheduleDownload { result in
            DispatchQueue.main.async { self.scheduleResult(id, name: url.host ?? self.language("日历", "Calendar"), result: result) }
        }
        let config = URLSessionConfiguration.ephemeral
        #if CKY_SELF_TEST
        if testing { config.protocolClasses = [ScheduleFixtureProtocol.self] }
        #endif
        download.fetch(url, configuration: config)
    }

    private func scheduleResult(_ id: String, name: String, result: Result<String, Error>) {
        var value: [String: Any] = ["type": "scheduleResult", "id": id]
        switch result {
        case let .success(text): value["content"] = text; value["name"] = name
        case let .failure(error):
            // File system and transport errors may include full paths or private
            // calendar tokens. Only display our own messages.
            value["message"] = (error as? MacError)?.description(in: language)
                ?? language("无法读取所选日历。", "The selected calendar could not be read.")
        }
        send(mainView, value)
    }
}
