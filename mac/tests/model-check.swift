// Run on macOS from the repository root: swift mac/tests/model-check.swift
import AppKit
import WebKit

let root = URL(fileURLWithPath: FileManager.default.currentDirectoryPath)
let sources = try ["mac/web/model.js", "mac/tests/model-checks.js"].map {
    try String(contentsOf: root.appendingPathComponent($0), encoding: .utf8)
}.joined(separator: "\n")
let fixture = try String(contentsOf: root.appendingPathComponent("mac/tests/model-windows.xml"), encoding: .utf8)
let args = Array(CommandLine.arguments.dropFirst())
guard args.isEmpty || (args.count == 2 && args[0] == "--export") else {
    fatalError("Usage: swift mac/tests/model-check.swift [--export PATH]")
}
let app = NSApplication.shared
app.setActivationPolicy(.prohibited)
let config = WKWebViewConfiguration()
config.websiteDataStore = .nonPersistent()
config.userContentController.addUserScript(WKUserScript(source: sources, injectionTime: .atDocumentEnd, forMainFrameOnly: true))

final class Runner: NSObject, WKNavigationDelegate {
    var finished = false
    var result: Result<String, Error>?

    func webView(_ view: WKWebView, didFinish navigation: WKNavigation!) {
        view.callAsyncJavaScript("return CKRunModelChecks(fixture)", arguments: ["fixture": fixture],
                                 in: nil, in: .page) { [self] outcome in
            result = outcome.flatMap { value in
                guard let xml = value as? String, xml.hasPrefix("<?xml") else {
                    return .failure(NSError(domain: "ModelChecks", code: 1))
                }
                return .success(xml)
            }
            finished = true
        }
    }

    func webView(_ view: WKWebView, didFail navigation: WKNavigation!, withError error: Error) {
        result = .failure(error)
        finished = true
    }
}

let runner = Runner()
let web = WKWebView(frame: NSRect(x: 0, y: 0, width: 10, height: 10), configuration: config)
web.navigationDelegate = runner
web.loadHTMLString("<!doctype html><title>CKYTODO model tests</title>", baseURL: nil)
let end = Date().addingTimeInterval(75)
while !runner.finished && Date() < end { RunLoop.current.run(until: Date().addingTimeInterval(0.05)) }
guard let result = runner.result else { fatalError("Timed out waiting for WebKit model tests") }
switch result {
case .success(let xml):
    if args.count == 2 { try xml.write(to: URL(fileURLWithPath: args[1]), atomically: true, encoding: .utf8) }
    print("PASS  WebKit model, Windows backup fixture, recurrence, reminders, preferences and validation")
case .failure(let error):
    FileHandle.standardError.write(Data(("WebKit model checks failed: " + String(describing: error) + "\n").utf8))
    exit(1)
}
