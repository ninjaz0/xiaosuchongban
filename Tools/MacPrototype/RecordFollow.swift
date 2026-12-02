// Records only the two windows created by the A05 fixture. Requires macOS 15+.
import AVFoundation
import CoreGraphics
import ScreenCaptureKit

private struct CaptureError: LocalizedError {
    let message: String
    var errorDescription: String? { message }
    init(_ message: String) { self.message = message }
}

@available(macOS 15.0, *)
private final class RecordingDelegate: NSObject, SCRecordingOutputDelegate {
    let completion: AsyncThrowingStream<Void, Error>.Continuation
    init(_ completion: AsyncThrowingStream<Void, Error>.Continuation) {
        self.completion = completion
    }
    func recordingOutputDidFinishRecording(_ output: SCRecordingOutput) { completion.finish() }
    func recordingOutput(_ output: SCRecordingOutput, didFailWithError error: Error) {
        completion.finish(throwing: error)
    }
}

@main
private struct RecordFollow {
    static func main() async {
        do { try await record() }
        catch {
            FileHandle.standardError.write(Data((error.localizedDescription + "\n").utf8))
            exit(1)
        }
    }

    static func record() async throws {
        guard #available(macOS 15.0, *) else { throw CaptureError("Recording requires macOS 15+.") }
        let args = CommandLine.arguments
        guard args.count == 4, let player = Int32(args[1]), let helper = Int32(args[2]),
              player > 0, helper > 0, player != helper else {
            throw CaptureError("Usage: record-follow PLAYER_PID HELPER_PID NEW_VIDEO.mp4")
        }
        guard CGPreflightScreenCaptureAccess() else {
            throw CaptureError("Screen recording permission is unavailable.")
        }
        let url = URL(fileURLWithPath: args[3])
        guard !FileManager.default.fileExists(atPath: url.path) else {
            throw CaptureError("The output video already exists.")
        }
        let filter = try await windowFilter(player: player, helper: helper)
        let config = SCStreamConfiguration()
        config.width = Int(filter.contentRect.width) / 2 * 2
        config.height = Int(filter.contentRect.height) / 2 * 2
        config.minimumFrameInterval = CMTime(value: 1, timescale: 30)
        let background = CGColor(srgbRed: 0.87, green: 0.91, blue: 0.90, alpha: 1)
        config.backgroundColor = background
        config.showsCursor = false
        config.capturesAudio = false
        config.captureMicrophone = false
        config.includeChildWindows = false

        let output = SCRecordingOutputConfiguration()
        output.outputURL = url
        output.outputFileType = .mp4
        output.videoCodecType = .h264
        let (finished, completion) = AsyncThrowingStream<Void, Error>.makeStream()
        let delegate = RecordingDelegate(completion)
        defer { withExtendedLifetime((background, delegate)) {} }
        let recording = SCRecordingOutput(configuration: output, delegate: delegate)
        let stream = SCStream(filter: filter, configuration: config, delegate: nil)
        try stream.addRecordingOutput(recording)
        try await stream.startCapture()
        // End when the exact test player exits, with a bound for a failed scenario.
        for _ in 0..<180 {
            try await Task.sleep(nanoseconds: 250_000_000)
            if kill(player, 0) != 0 { break }
        }
        try await stream.stopCapture()
        for try await _ in finished {}
        print("Recorded \(String(format: "%.1f", recording.recordedDuration.seconds)) seconds to \(url.path)")
    }

    @available(macOS 15.0, *)
    static func windowFilter(player: Int32, helper: Int32) async throws -> SCContentFilter {
        for _ in 0..<40 {
            let content = try await SCShareableContent.excludingDesktopWindows(true, onScreenWindowsOnly: true)
            if let display = content.displays.first(where: { $0.displayID == CGMainDisplayID() }),
               let overlay = content.windows.first(where: {
                   $0.owningApplication?.processID == player &&
                   $0.owningApplication?.bundleIdentifier == "com.xiaosu.companion.prototype" &&
                   $0.frame.intersection(display.frame).width >= display.frame.width - 2 &&
                   $0.frame.intersection(display.frame).height >= display.frame.height - 2
               }),
               let fixture = content.windows.first(where: {
                   $0.owningApplication?.processID == helper && $0.title == "Xiaosu test window"
               }) {
                let filter = SCContentFilter(display: display, including: [overlay, fixture])
                filter.includeMenuBar = false
                print("Window IDs: overlay=\(overlay.windowID) fixture=\(fixture.windowID)")
                return filter
            }
            try await Task.sleep(nanoseconds: 200_000_000)
        }
        throw CaptureError("The test overlay and fixture were not both available on the main display.")
    }
}
