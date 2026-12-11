import AppKit
import WebKit

private final class CardGrip: NSView {
    var resize: ((NSSize, Bool) -> Void)?
    var beginResize: (() -> Void)?
    private var start = NSPoint.zero
    private var initial = NSRect.zero
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func resetCursorRects() {
        addCursorRect(bounds, cursor: resize == nil ? .openHand : .crosshair)
    }

    override func mouseDown(with event: NSEvent) {
        guard let window = window else { return }
        if resize == nil { window.performDrag(with: event); return }
        beginResize?()
        start = NSEvent.mouseLocation
        initial = window.frame
    }

    override func mouseDragged(with event: NSEvent) {
        guard resize != nil, let window = window else { return }
        let cursor = NSEvent.mouseLocation
        let work = window.screen?.visibleFrame ?? initial
        let width = min(max(220, initial.width + cursor.x - start.x), min(1600, max(220, work.maxX-initial.minX)))
        let height = min(max(160, initial.height + start.y - cursor.y), min(1400, max(160, initial.maxY-work.minY)))
        window.setFrame(NSRect(x: initial.minX, y: initial.maxY-height, width: width, height: height), display: true)
    }

    override func mouseUp(with event: NSEvent) {
        if let window = window { resize?(window.frame.size, initial.size != window.frame.size) }
    }
}

private final class CardContainer: NSView {
    let web: WKWebView
    let grip = CardGrip(), corner = CardGrip()
    init(_ web: WKWebView) {
        self.web = web
        super.init(frame: .zero)
        addSubview(web)
        addSubview(grip)
        addSubview(corner)
    }
    required init?(coder: NSCoder) { fatalError("Unsupported initializer") }
    override func layout() {
        super.layout()
        web.frame = bounds
        grip.frame = NSRect(x: 4, y: bounds.height-29, width: max(32, bounds.width-69), height: 27)
        corner.frame = NSRect(x: bounds.width-28, y: 0, width: 28, height: 24)
    }
}

final class DesktopCard: NSPanel {
    private var requestedWidth = 0, requestedHeight = 0
    private var textScale: CGFloat = 1
    private var measuredHeight: CGFloat = 340
    private let defaults: UserDefaults?
    private var configured = false
    private var resizing = false
    private var moveObserver: NSObjectProtocol?
    private(set) var requestedVisible = false
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    init(web: WKWebView, defaults: UserDefaults?, resized: @escaping (NSSize) -> Void) {
        self.defaults = defaults
        super.init(contentRect: NSRect(x: 0, y: 0, width: 326, height: 340), styleMask: [.borderless, .nonactivatingPanel],
                   backing: .buffered, defer: false)
        isReleasedWhenClosed = false
        hidesOnDeactivate = false
        canHide = false
        isExcludedFromWindowsMenu = true
        hasShadow = false
        isOpaque = false
        backgroundColor = .clear
        level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        animationBehavior = .none
        title = "CKYTODO 小组件"
        let container = CardContainer(web)
        container.corner.beginResize = { [weak self] in self?.resizing = true }
        container.corner.resize = { [weak self] size, changed in
            guard let self = self else { return }
            self.resizing = false
            guard changed else { return }
            self.requestedWidth = Int(size.width.rounded())
            self.requestedHeight = Int(size.height.rounded())
            resized(size)
        }
        contentView = container
        let work = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1024, height: 768)
        var top = NSPoint(x: work.maxX-350, y: work.maxY-24)
        if let saved = defaults?.dictionary(forKey: "widgetTopLeft"), let x = saved["x"] as? Double,
           let y = saved["y"] as? Double, x.isFinite, y.isFinite { top = NSPoint(x: x, y: y) }
        setFrameTopLeftPoint(top)
        moveObserver = NotificationCenter.default.addObserver(forName: NSWindow.didMoveNotification, object: self, queue: .main) { [weak self] _ in
            guard let self = self, self.configured else { return }
            self.defaults?.set(["x": self.frame.minX, "y": self.frame.maxY], forKey: "widgetTopLeft")
        }
    }

    deinit { if let observer = moveObserver { NotificationCenter.default.removeObserver(observer) } }

    func configure(_ value: [String: Any]) {
        requestedVisible = value["visible"] as? Bool ?? true
        requestedWidth = value["width"] as? Int ?? 0
        requestedHeight = value["height"] as? Int ?? 0
        let percent = value["fontScale"] as? Int ?? 100
        textScale = CGFloat(max(85, min(150, percent))) / 100
        if !resizing { fit() }
        configured = true
        if requestedVisible { orderFrontRegardless() } else { orderOut(nil) }
    }

    func measure(height: Double) {
        guard height.isFinite, height > 0, height <= 5000, abs(measuredHeight-CGFloat(height)) > 0.5 else { return }
        measuredHeight = CGFloat(height)
        if configured && requestedHeight == 0 && !resizing { fit() }
    }

    func fit() {
        let target = NSScreen.screens.max { left, right in
            func overlap(_ screen: NSScreen) -> CGFloat {
                let rect = frame.intersection(screen.visibleFrame)
                return rect.isNull ? 0 : rect.width * rect.height
            }
            return overlap(left) < overlap(right)
        }
        let screen = (target?.frame.intersects(frame) == true ? target : NSScreen.main)
        guard let work = screen?.visibleFrame else { return }
        let width = min(work.width, requestedWidth == 0 ? (326 * textScale).rounded() : CGFloat(max(220, min(1600, requestedWidth))))
        let height = min(work.height, requestedHeight == 0 ? max(160, measuredHeight) : CGFloat(max(160, min(1400, requestedHeight))))
        let x = min(max(frame.minX, work.minX), work.maxX-width)
        let y = min(max(frame.maxY-height, work.minY), work.maxY-height)
        let next = NSRect(x: x, y: y, width: width, height: height)
        if frame != next { setFrame(next, display: true) }
    }
}
