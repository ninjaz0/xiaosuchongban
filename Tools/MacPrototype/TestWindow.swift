// Verification helper for DESK-02 / A05: opens one ordinary app window and moves, minimizes,
// restores and closes it on a fixed schedule, so window following can be checked without
// touching the user's own applications. Writes its PID to the given file.
// Usage: swift TestWindow.swift PIDFILE [START_DELAY_SECONDS | --controlled | --controlled-with-backing]
import AppKit

let arguments = CommandLine.arguments
let pidFile = arguments.count > 1 ? arguments[1] : "/tmp/xiaosu-testwindow.pid"
let control = arguments.count > 2 ? arguments[2] : "12"
let foregroundTest = arguments.contains("--foreground")

let app = NSApplication.shared
app.setActivationPolicy(foregroundTest ? .regular : .accessory)
let window = TestWindow(contentRect: NSRect(x: 360, y: 260, width: 720, height: 420),
                      styleMask: [.titled, .closable, .miniaturizable, .resizable],
                      backing: .buffered, defer: false)
window.title = "Xiaosu test window"
window.isReleasedWhenClosed = false
let label = NSTextField(labelWithString: "FUMI-37 window-follow test. This window moves, minimizes and closes by itself.")
label.frame = NSRect(x: 24, y: 190, width: 680, height: 24)
window.contentView?.addSubview(label)
func log(_ message: String) {
    let stamp = ISO8601DateFormatter().string(from: Date())
    print("[TestWindow] \(stamp) \(message)")
    fflush(stdout)
}

final class TestWindow: NSWindow {
    override func becomeKey() {
        super.becomeKey()
        log("became-key id=\(windowNumber)")
    }

    override func resignKey() {
        super.resignKey()
        log("resigned-key id=\(windowNumber)")
    }

    override func sendEvent(_ event: NSEvent) {
        if event.type == .leftMouseDown {
            log("mouse-down id=\(windowNumber) location=\(event.locationInWindow)")
        }
        if foregroundTest && event.type == .keyDown && event.keyCode == 7 && event.modifierFlags.intersection(.deviceIndependentFlagsMask).isEmpty {
            log("focus-probe id=\(windowNumber) key=\(isKeyWindow) active=\(NSApp.isActive)")
            return
        }
        super.sendEvent(event)
    }
}

func animateMove(by dx: CGFloat, dy: CGFloat, steps: Int, completion: @escaping () -> Void) {
    var step = 0
    let start = window.frame.origin
    Timer.scheduledTimer(withTimeInterval: 1.0 / 30.0, repeats: true) { timer in
        step += 1
        let progress = CGFloat(step) / CGFloat(steps)
        window.setFrameOrigin(NSPoint(x: start.x + dx * progress, y: start.y + dy * progress))
        if step >= steps { timer.invalidate(); completion() }
    }
}

func after(_ seconds: Double, _ block: @escaping () -> Void) {
    DispatchQueue.main.asyncAfter(deadline: .now() + seconds, execute: block)
}

@MainActor
func runControlled(withBacking: Bool) {
    guard let visible = NSScreen.screens.first?.visibleFrame, visible.width >= 900, visible.height >= 720 else {
        log("primary screen is too small for the controlled fixture")
        exit(1)
    }
    // The backing window owns the complete drag path, including the part above the target edge.
    let backing: TestWindow?
    if withBacking {
        let background = TestWindow(contentRect: NSRect(x: visible.maxX - 840, y: visible.minY + 1, width: 800, height: 660),
                                    styleMask: [.titled], backing: .buffered, defer: false)
        background.title = "Xiaosu test backing window"
        background.orderFrontRegardless()
        backing = background
    } else {
        backing = nil
    }
    window.setFrame(NSRect(x: visible.maxX - 710, y: visible.minY + 1, width: 650, height: 420), display: true)
    window.orderFrontRegardless()
    log("controlled ready target=\(window.windowNumber) backing=\(backing?.windowNumber ?? 0) frame=\(window.frame)")

    let commandFile = URL(fileURLWithPath: pidFile).deletingLastPathComponent().appendingPathComponent("window-command")
    Timer.scheduledTimer(withTimeInterval: 0.05, repeats: true) { _ in
        guard let contents = try? String(contentsOf: commandFile, encoding: .utf8) else { return }
        do { try FileManager.default.removeItem(at: commandFile) }
        catch { return }
        switch contents.trimmingCharacters(in: .whitespacesAndNewlines) {
        case "activate":
            window.makeKeyAndOrderFront(nil)
            app.activate()
        case "move":
            window.setFrameOrigin(NSPoint(x: window.frame.minX - 95, y: window.frame.minY + 90))
        case "glide":
            animateMove(by: -185, dy: 90, steps: 45) { log("glide end frame=\(window.frame)") }
        case "minimize": window.miniaturize(nil)
        case "restore": window.deminiaturize(nil)
        case "close":
            window.close()
            if !withBacking {
                log("command=close")
                app.terminate(nil)
            }
        case "quit":
            backing?.close()
            window.close()
            app.terminate(nil)
        default: return
        }
        log("command=\(contents.trimmingCharacters(in: .whitespacesAndNewlines)) frame=\(window.frame)")
    }
}

if control == "--controlled" || control == "--controlled-with-backing" {
    MainActor.assumeIsolated { runControlled(withBacking: control == "--controlled-with-backing") }
} else {
    window.orderFrontRegardless()
    log("opened frame=\(window.frame)")
    after(Double(control) ?? 12) {
        log("move start")
        animateMove(by: 260, dy: 120, steps: 45) {
            log("move end frame=\(window.frame)")
            after(4) {
                log("miniaturize")
                window.miniaturize(nil)
                after(5) {
                    log("deminiaturize")
                    window.deminiaturize(nil)
                    after(4) {
                        log("close")
                        window.close()
                        after(1) { log("exit"); exit(0) }
                    }
                }
            }
        }
    }
}
try String(ProcessInfo.processInfo.processIdentifier).write(toFile: pidFile, atomically: true, encoding: .utf8)
app.run()
