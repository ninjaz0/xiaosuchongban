// Verification driver for two fixture windows and a packaged Xiaosu player.
// Default delivery targets an owned PID. The foreground probes ask WindowServer to route the click.
import AppKit
import ApplicationServices

struct StopInput: Error, CustomStringConvertible {
    let description: String
    init(_ description: String) { self.description = description }
}

struct ListedWindow {
    let pid: pid_t
    let id: Int
    let layer: Int
    let bounds: CGRect
}

func windows() throws -> [ListedWindow] {
    guard let entries = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID)
            as? [[String: Any]] else { throw StopInput("Could not inspect window ownership.") }
    return entries.compactMap { entry in
        guard let pid = entry[kCGWindowOwnerPID as String] as? Int32,
              let id = entry[kCGWindowNumber as String] as? Int,
              let layer = entry[kCGWindowLayer as String] as? Int,
              let alpha = entry[kCGWindowAlpha as String] as? Double, alpha > 0.01,
              let bounds = entry[kCGWindowBounds as String] as? [String: Any],
              let rect = CGRect(dictionaryRepresentation: bounds as CFDictionary) else { return nil }
        return ListedWindow(pid: pid, id: id, layer: layer, bounds: rect)
    }
}

let movementTypes: [CGEventType] = [.mouseMoved, .leftMouseDragged, .rightMouseDragged, .otherMouseDragged]

func hardwareMovement() -> String {
    movementTypes.map {
        String(CGEventSource.counterForEventType(.hidSystemState, eventType: $0))
    }.joined(separator: ",")
}

func requireStill(at expected: CGPoint, movement: String, allowHeldLeft: Bool = false) throws {
    guard let cursor = CGEvent(source: nil)?.location,
          hypot(cursor.x - expected.x, cursor.y - expected.y) < 1.1,
          hardwareMovement() == movement else {
        throw StopInput("Hardware cursor changed. Stopping input.")
    }
    let buttons: [CGMouseButton] = allowHeldLeft ? [.right, .center] : [.left, .right, .center]
    guard !buttons.contains(where: {
        CGEventSource.buttonState(.hidSystemState, button: $0)
    }) else { throw StopInput("A physical mouse button is down.") }
}

struct Targets {
    let fixture: pid_t
    let fixtureWindows: Set<Int>
    let player: pid_t

    func front() -> String {
        let pid = NSWorkspace.shared.frontmostApplication?.processIdentifier
        if pid == fixture { return "fixture" }
        if pid == player { return "xiaosu" }
        return "other"
    }

    func requireOwners() throws {
        guard NSRunningApplication(processIdentifier: fixture)?.executableURL?.lastPathComponent == "testwindow",
              NSRunningApplication(processIdentifier: player)?.bundleIdentifier == "com.xiaosu.companion.prototype" else {
            throw StopInput("A fixture or player PID no longer matches the expected process.")
        }
    }

    func route(_ point: CGPoint, requireFocus: Bool = true) throws -> (overlay: ListedWindow, fixture: ListedWindow) {
        try requireOwners()
        guard !requireFocus || front() != "other" else { throw StopInput("A foreign app is frontmost.") }
        let covering = try windows().filter { $0.bounds.contains(point) }
        guard let top = covering.first, top.pid == player, top.layer > 0,
              let normal = covering.first(where: { $0.layer == 0 }),
              normal.pid == fixture, fixtureWindows.contains(normal.id),
              covering.prefix(while: { $0.id != normal.id }).allSatisfy({
                  $0.pid == player || ($0.pid == fixture && fixtureWindows.contains($0.id))
              }) else {
            throw StopInput("A foreign window covers the route or the verified overlay/fixture is missing.")
        }
        return (top, normal)
    }
}

func post(_ type: CGEventType, point: CGPoint, window: ListedWindow, systemRoute: Bool) throws {
    guard let event = CGEvent(mouseEventSource: CGEventSource(stateID: .privateState),
                              mouseType: type, mouseCursorPosition: point, mouseButton: .left) else {
        throw StopInput("Could not create a scoped mouse event.")
    }
    event.setIntegerValueField(.mouseEventClickState, value: 1)
    if systemRoute {
        event.post(tap: .cgSessionEventTap)
    } else {
        event.setIntegerValueField(.mouseEventWindowUnderMousePointer, value: Int64(window.id))
        event.setIntegerValueField(.mouseEventWindowUnderMousePointerThatCanHandleThisEvent, value: Int64(window.id))
        event.postToPid(window.pid)
    }
}

// If the guard interrupted an owned mouse-down, clear the session button without sending a
// release to another application or moving the hardware cursor. Consume only our tagged event.
let cleanupTag = Int64(0x58534D550000) + Int64(getpid())
func releaseInterruptedClick() {
    guard !CGEventSource.buttonState(.hidSystemState, button: .left),
          CGEventSource.buttonState(.combinedSessionState, button: .left),
          let point = CGEvent(source: nil)?.location,
          let up = CGEvent(mouseEventSource: CGEventSource(stateID: .privateState),
                           mouseType: .leftMouseUp, mouseCursorPosition: point, mouseButton: .left) else { return }
    let callback: CGEventTapCallBack = { _, type, event, _ in
        if type == .leftMouseUp && event.getIntegerValueField(.eventSourceUserData) == cleanupTag { return nil }
        return Unmanaged.passUnretained(event)
    }
    guard let tap = CGEvent.tapCreate(tap: .cgAnnotatedSessionEventTap, place: .headInsertEventTap,
              options: .defaultTap, eventsOfInterest: 1 << CGEventType.leftMouseUp.rawValue,
              callback: callback, userInfo: nil) else { return }
    let runLoop = CFRunLoopGetCurrent()
    let source = CFMachPortCreateRunLoopSource(nil, tap, 0)
    CFRunLoopAddSource(runLoop, source, .commonModes)
    defer {
        CFMachPortInvalidate(tap)
        CFRunLoopRemoveSource(runLoop, source, .commonModes)
    }
    CGEvent.tapEnable(tap: tap, enable: true)
    guard CGEvent.tapIsEnabled(tap: tap), !CGEventSource.buttonState(.hidSystemState, button: .left) else { return }
    up.setIntegerValueField(.eventSourceUserData, value: cleanupTag)
    up.post(tap: .cgSessionEventTap)
    RunLoop.current.run(until: Date().addingTimeInterval(0.15))
}

func performMouse(_ path: [CGPoint], anchor: CGPoint, movement: String, targets: Targets, toFixture: Bool, systemRoute: Bool) throws {
    guard CGPreflightPostEventAccess() else { throw StopInput("CGEvent posting permission is unavailable.") }
    guard targets.front() == "fixture" else { throw StopInput("Fixture must own focus at mouse down.") }
    try requireStill(at: anchor, movement: movement)
    for point in path { _ = try targets.route(point) }

    var expected = anchor
    var holding = false
    defer {
        if holding && systemRoute { releaseInterruptedClick() }
        if expected != anchor, (try? requireStill(at: expected, movement: movement)) != nil,
           (try? targets.route(expected)) != nil {
            _ = CGWarpMouseCursorPosition(anchor)
        }
    }

    func position(_ point: CGPoint) throws {
        try requireStill(at: expected, movement: movement, allowHeldLeft: holding)
        _ = try targets.route(point)
        guard CGWarpMouseCursorPosition(point) == .success else { throw StopInput("Could not position the cursor.") }
        expected = point
    }

    func deliver(_ type: CGEventType) throws {
        try requireStill(at: expected, movement: movement, allowHeldLeft: holding)
        let route = try targets.route(expected)
        let window = toFixture ? route.fixture : route.overlay
        try post(type, point: expected, window: window, systemRoute: systemRoute)
        if type == .leftMouseDown { holding = true }
        if type == .leftMouseUp { holding = false }
        if type != .leftMouseDragged {
            let delivery = systemRoute ? "WindowServer" : "pid:\(window.pid)"
            print("delivery=\(delivery) type=\(type.rawValue) topWindow=\(route.overlay.id) fixtureWindow=\(route.fixture.id) front=\(targets.front())")
        }
    }

    try position(path[0])
    Thread.sleep(forTimeInterval: 0.24)
    try deliver(.leftMouseDown)
    Thread.sleep(forTimeInterval: 0.15)
    try requireStill(at: expected, movement: movement, allowHeldLeft: holding)
    print("after-down front=\(targets.front()) appKitLeftDown=\((NSEvent.pressedMouseButtons & 1) != 0)")
    for point in path.dropFirst() {
        try position(point)
        try deliver(.leftMouseDragged)
        Thread.sleep(forTimeInterval: 0.03)
    }
    try deliver(.leftMouseUp)
    Thread.sleep(forTimeInterval: 0.3)
    try requireStill(at: expected, movement: movement)
    _ = try targets.route(expected)
    print("after-up front=\(targets.front())")
}

func axAttribute(_ element: AXUIElement, _ name: String) -> CFTypeRef? {
    var value: CFTypeRef?
    return AXUIElementCopyAttributeValue(element, name as CFString, &value) == .success ? value : nil
}

func axChildren(_ element: AXUIElement) -> [AXUIElement] {
    axAttribute(element, kAXChildrenAttribute) as? [AXUIElement] ?? []
}

func ownsAccessibilityElement(_ element: AXUIElement, pid: pid_t) -> Bool {
    var owner: pid_t = 0
    return AXUIElementGetPid(element, &owner) == .success && owner == pid
}

func pressMenu(_ title: String, at point: CGPoint, anchor: CGPoint, movement: String, targets: Targets) throws {
    guard ["和晓苏说话", "静音", "暂停"].contains(title), AXIsProcessTrusted() else {
        throw StopInput("The requested Xiaosu menu item or Accessibility permission is unavailable.")
    }
    try requireStill(at: anchor, movement: movement)
    let route = try targets.route(point)
    print("menu guard topPid=\(route.overlay.pid) topWindow=\(route.overlay.id) front=\(targets.front())")

    let app = AXUIElementCreateApplication(targets.player)
    AXUIElementSetMessagingTimeout(app, 1)
    guard let raw = axAttribute(app, kAXExtrasMenuBarAttribute), CFGetTypeID(raw) == AXUIElementGetTypeID() else {
        throw StopInput("Xiaosu's own AXExtrasMenuBar is unavailable.")
    }
    let items = axChildren(raw as! AXUIElement)
    guard items.count == 1, let leaf = items.first, ownsAccessibilityElement(leaf, pid: targets.player) else {
        throw StopInput("Could not establish ownership of Xiaosu's status item.")
    }
    try requireStill(at: anchor, movement: movement)
    _ = try targets.route(point)
    let press = AXUIElementPerformAction(leaf, kAXPressAction as CFString)
    guard press == .success || press == .cannotComplete else {
        throw StopInput("Status item AXPress returned \(press.rawValue).")
    }

    for _ in 0..<20 {
        try requireStill(at: anchor, movement: movement)
        _ = try targets.route(point)
        if let menu = axChildren(leaf).first,
           let item = axChildren(menu).first(where: { axAttribute($0, kAXTitleAttribute) as? String == title }) {
            guard ownsAccessibilityElement(item, pid: targets.player),
                  AXUIElementPerformAction(item, kAXPressAction as CFString) == .success else {
                throw StopInput("Owned menu item AXPress failed.")
            }
            print("player menu AXPress \(title)")
            return
        }
        Thread.sleep(forTimeInterval: 0.05)
    }
    throw StopInput("Requested Xiaosu menu item was not found in its own menu.")
}

do {
    let args = Array(CommandLine.arguments.dropFirst())
    if args == ["arm"] {
        let quietTypes = movementTypes + [.leftMouseDown, .rightMouseDown, .otherMouseDown, .scrollWheel, .keyDown]
        guard quietTypes.allSatisfy({
            CGEventSource.secondsSinceLastEventType(.hidSystemState, eventType: $0) >= 5
        }), let position = CGEvent(source: nil)?.location else {
            throw StopInput("Recent hardware input or cursor unavailable.")
        }
        let movement = hardwareMovement()
        Thread.sleep(forTimeInterval: 0.2)
        try requireStill(at: position, movement: movement)
        fputs("CGPost=\(CGPreflightPostEventAccess()) AXTrusted=\(AXIsProcessTrusted())\n", stderr)
        print("\(position.x) \(position.y) \(movement)")
    } else if args.count >= 8, let fixture = pid_t(args[1]), let target = Int(args[2]),
              let backing = Int(args[3]), let player = pid_t(args[4]), fixture > 0, player > 0,
              fixture != player, let x = Double(args[5]), let y = Double(args[6]), x.isFinite, y.isFinite {
        let targets = Targets(fixture: fixture, fixtureWindows: [target, backing], player: player)
        let anchor = CGPoint(x: x, y: y)
        let movement = args[7]
        try requireStill(at: anchor, movement: movement)
        try targets.requireOwners()

        switch args[0] {
        case "inspect", "check", "fixture-click", "pet-click", "pet-drag", "os-fixture-click", "os-pet-click", "os-pet-drag", "focus-key", "menu":
            let coordinateCount = args[0].hasSuffix("pet-drag") ? 4 : 2
            let coordinates = args.dropFirst(8).prefix(coordinateCount).compactMap(Double.init)
            guard coordinates.count == coordinateCount, coordinates.allSatisfy(\.isFinite) else {
                throw StopInput("Supply valid test coordinates.")
            }
            let start = CGPoint(x: coordinates[0], y: coordinates[1])
            switch args[0] {
            case "inspect", "check":
                let route = try targets.route(start, requireFocus: args[0] == "check")
                print("front=\(targets.front()) topPid=\(route.overlay.pid) topWindow=\(route.overlay.id) " +
                      "layer=\(route.overlay.layer) overlay=\(route.overlay.bounds) " +
                      "fixturePid=\(route.fixture.pid) fixtureWindow=\(route.fixture.id) fixture=\(route.fixture.bounds)")
            case "menu":
                guard args.count == 11 else { throw StopInput("Supply one Xiaosu menu item title.") }
                try pressMenu(args[10], at: start, anchor: anchor, movement: movement, targets: targets)
            case "focus-key":
                _ = try targets.route(start)
                let app = AXUIElementCreateApplication(targets.fixture)
                guard targets.front() == "fixture", let focused = axAttribute(app, kAXFocusedWindowAttribute),
                      CFGetTypeID(focused) == AXUIElementGetTypeID(), ownsAccessibilityElement(focused as! AXUIElement, pid: targets.fixture)
                      else { throw StopInput("The fixture does not own keyboard focus.") }
                try requireStill(at: anchor, movement: movement)
                guard targets.front() == "fixture" else { throw StopInput("Focus changed before the keyboard probe.") }
                let source = CGEventSource(stateID: .privateState)
                guard let down = CGEvent(keyboardEventSource: source, virtualKey: 7, keyDown: true),
                      let up = CGEvent(keyboardEventSource: source, virtualKey: 7, keyDown: false)
                      else { throw StopInput("Could not create the keyboard probe.") }
                down.flags = []
                up.flags = []
                down.post(tap: .cgSessionEventTap)
                up.post(tap: .cgSessionEventTap)
                print("keyboard probe via WindowServer front=\(targets.front())")
            default:
                var path = [start]
                if coordinateCount == 4 {
                    let end = CGPoint(x: coordinates[2], y: coordinates[3])
                    for step in 1...24 {
                        let fraction = CGFloat(step) / 24
                        path.append(CGPoint(x: start.x + (end.x - start.x) * fraction,
                                            y: start.y + (end.y - start.y) * fraction))
                    }
                }
                try performMouse(path, anchor: anchor, movement: movement, targets: targets,
                                 toFixture: args[0].hasSuffix("fixture-click"), systemRoute: args[0].hasPrefix("os-"))
            }
        default: throw StopInput("Unknown action.")
        }
    } else {
        throw StopInput("Usage: mouse-input arm | ACTION FIXTURE_PID TARGET_ID BACKING_ID PLAYER_PID ANCHOR_X ANCHOR_Y HID_COUNTERS X Y [X2 Y2 | TITLE]")
    }
} catch {
    fputs("guard stopped: \(error)\n", stderr)
    exit(1)
}
