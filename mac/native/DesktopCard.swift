import AppKit
import WebKit

private final class CardGrip: NSView {
    var resize: ((NSSize, Bool) -> Void)?
    var beginGesture: (() -> Void)?
    var endMove: ((Bool) -> Void)?
    private var start = NSPoint.zero
    private var initial = NSRect.zero
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func resetCursorRects() {
        addCursorRect(bounds, cursor: resize == nil ? .openHand : .crosshair)
    }

    override func mouseDown(with event: NSEvent) {
        guard let window = window else { return }
        beginGesture?()
        start = NSEvent.mouseLocation
        initial = window.frame
    }

    override func mouseDragged(with event: NSEvent) {
        guard let window = window else { return }
        let cursor = NSEvent.mouseLocation
        if resize == nil {
            window.setFrameOrigin(NSPoint(x: initial.minX + cursor.x - start.x, y: initial.minY + cursor.y - start.y))
            return
        }
        let work = window.screen?.visibleFrame ?? initial
        let width = min(max(220, initial.width + cursor.x - start.x), min(1600, max(220, work.maxX-initial.minX)))
        let height = min(max(160, initial.height + start.y - cursor.y), min(1400, max(160, initial.maxY-work.minY)))
        window.setFrame(NSRect(x: initial.minX, y: initial.maxY-height, width: width, height: height), display: true)
    }

    override func mouseUp(with event: NSEvent) {
        guard let window = window else { return }
        resize?(window.frame.size, initial.size != window.frame.size)
        endMove?(initial.origin != window.frame.origin)
    }
}

private final class CardContainer: NSView {
    let web: WKWebView
    let grip = CardGrip(), corner = CardGrip()
    var dragArea = NSRect.zero { didSet { if oldValue != dragArea { layoutHandles() } } }
    init(_ web: WKWebView) {
        self.web = web
        super.init(frame: .zero)
        web.autoresizingMask = [.width, .height]
        grip.identifier = NSUserInterfaceItemIdentifier("WidgetDragHandle")
        corner.identifier = NSUserInterfaceItemIdentifier("WidgetResizeHandle")
        addSubview(web)
        addSubview(grip)
        addSubview(corner)
    }
    required init?(coder: NSCoder) { fatalError("Unsupported initializer") }
    override func resizeSubviews(withOldSize oldSize: NSSize) {
        super.resizeSubviews(withOldSize: oldSize)
        web.frame = bounds
        layoutHandles()
    }
    private func layoutHandles() {
        // WebKit reports the active header handle in top-left CSS coordinates.
        let handle = NSRect(x: dragArea.minX, y: bounds.height-dragArea.maxY, width: dragArea.width, height: dragArea.height)
        let clipped = bounds.intersection(handle)
        grip.frame = clipped.isEmpty ? .zero : clipped
        corner.frame = NSRect(x: bounds.width-28, y: 0, width: 28, height: 24)
    }
}

final class DesktopCard: NSPanel {
    private var requestedWidth = 0, requestedHeight = 0
    private var textScale: CGFloat = 1
    private var measuredHeight: CGFloat = 340
    private let defaults: UserDefaults?
    private var configured = false
    private var inGesture = false
    private var lastPosition: NSPoint?
    private let moved: (NSPoint) -> Void
    private(set) var requestedVisible = false
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    init(web: WKWebView, defaults: UserDefaults?, moved: @escaping (NSPoint) -> Void, resized: @escaping (NSSize) -> Void) {
        self.defaults = defaults
        self.moved = moved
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
        let container = CardContainer(web)
        container.corner.beginGesture = { [weak self] in self?.inGesture = true }
        container.grip.beginGesture = container.corner.beginGesture
        container.grip.endMove = { [weak self] changed in
            guard let self = self else { return }
            self.inGesture = false
            if changed { self.fit(); self.rememberPosition() }
        }
        container.corner.resize = { [weak self] size, changed in
            guard let self = self else { return }
            self.inGesture = false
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
    }

    func localize(_ language: MacLanguage) {
        title = language("CKYTODO 小组件", "CKYTODO Widget")
        let container = contentView as? CardContainer
        container?.grip.toolTip = language("拖动以移动小组件", "Drag to move the widget")
        container?.corner.toolTip = language("拖动以调整小组件大小", "Drag to resize the widget")
    }

    private func rememberPosition() {
        guard let main = NSScreen.screens.first?.frame else { return }
        let point = NSPoint(x: (frame.minX-main.minX).rounded(), y: (main.maxY-frame.maxY).rounded())
        lastPosition = point
        defaults?.set(["x": frame.minX, "y": frame.maxY], forKey: "widgetTopLeft")
        moved(point)
    }

    func recallOnCurrentDisplay() {
        guard let screen = NSScreen.screens.first(where: { $0.frame.contains(NSEvent.mouseLocation) }) ?? NSScreen.main else { return }
        let work = screen.visibleFrame
        setFrameTopLeftPoint(NSPoint(x: max(work.minX, work.maxX-frame.width-24), y: work.maxY-24))
        fit()
        rememberPosition()
    }

    func configure(_ value: [String: Any]) {
        requestedVisible = value["visible"] as? Bool ?? true
        requestedWidth = value["width"] as? Int ?? 0
        requestedHeight = value["height"] as? Int ?? 0
        let percent = value["fontScale"] as? Int ?? 100
        textScale = CGFloat(max(85, min(150, percent))) / 100
        if !inGesture {
            if let x = value["x"] as? Double, let y = value["y"] as? Double, x.isFinite, y.isFinite,
               abs(x) <= 2147483647, abs(y) <= 2147483647, let main = NSScreen.screens.first?.frame {
                let position = NSPoint(x: x, y: y)
                if position != lastPosition {
                    setFrameTopLeftPoint(NSPoint(x: main.minX+x, y: main.maxY-y))
                    lastPosition = position
                }
            } else { lastPosition = nil }
            fit()
        }
        configured = true
        if requestedVisible { orderFrontRegardless() } else { orderOut(nil) }
    }

    func measure(height: Double, drag: [Double]) {
        if drag.count == 4, drag.allSatisfy({ $0.isFinite && abs($0) <= 5000 }), drag[2] >= 0, drag[3] >= 0 {
            (contentView as? CardContainer)?.dragArea = NSRect(x: drag[0], y: drag[1], width: drag[2], height: drag[3])
        }
        guard height.isFinite, height > 0, height <= 5000, abs(measuredHeight-CGFloat(height)) > 0.5 else { return }
        measuredHeight = CGFloat(height)
        if configured && requestedHeight == 0 && !inGesture { fit() }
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
