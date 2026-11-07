import Cocoa
import CoreGraphics
import Foundation

// Detect Winamax TABLE windows (not the lobby) using:
// 1. CGWindowListCopyWindowInfo to find Winamax windows and their PID/bounds.
// 2. Accessibility API (AXUIElement) to read real window titles.
// 3. Filter: exclude lobby (title == "Winamax" or empty) and small windows.
// Output: JSON array sorted by area descending.
// Requires: Accessibility permission (granted via System Settings).

// ── Step 1: find Winamax PID and window bounds via CGWindowList ──

guard let cgWindows = CGWindowListCopyWindowInfo(
    [.optionOnScreenOnly, .excludeDesktopElements],
    kCGNullWindowID
) as? [[String: Any]] else {
    print("[]")
    exit(0)
}

// Collect Winamax windows with their CGWindowNumber, bounds, and CG title.
struct CGWin {
    let windowNumber: Int
    let pid: pid_t
    let x: Int
    let y: Int
    let w: Int
    let h: Int
    let cgTitle: String  // kCGWindowName — non-empty only with Screen Recording permission
}

var cgWins: [CGWin] = []
var winamaxPid: pid_t? = nil

for win in cgWindows {
    guard let owner = win[kCGWindowOwnerName as String] as? String,
          owner.contains("Winamax"),
          let bounds = win[kCGWindowBounds as String] as? [String: Any],
          let pid = win[kCGWindowOwnerPID as String] as? pid_t,
          let winNum = win[kCGWindowNumber as String] as? Int else { continue }

    let x = (bounds["X"] as? NSNumber)?.intValue ?? 0
    let y = (bounds["Y"] as? NSNumber)?.intValue ?? 0
    let w = (bounds["Width"] as? NSNumber)?.intValue ?? 0
    let h = (bounds["Height"] as? NSNumber)?.intValue ?? 0

    guard w > 600 && h > 400 else { continue }

    let cgTitle = (win[kCGWindowName as String] as? String) ?? ""
    winamaxPid = pid
    cgWins.append(CGWin(windowNumber: winNum, pid: pid, x: x, y: y, w: w, h: h, cgTitle: cgTitle))
}

guard let pid = winamaxPid, !cgWins.isEmpty else {
    print("[]")
    exit(0)
}

// ── Step 2: read window titles via Accessibility API ──

let appRef = AXUIElementCreateApplication(pid)
var axWindowsRef: CFTypeRef?
let axErr = AXUIElementCopyAttributeValue(appRef, kAXWindowsAttribute as CFString, &axWindowsRef)

// Build a map: (x, y, w, h) → title from AXUIElement.
// We match by position+size since CGWindowNumber is not exposed via AX.
struct WinKey: Hashable {
    let x: Int; let y: Int; let w: Int; let h: Int
}

var titleByBounds: [WinKey: String] = [:]

if axErr == .success, let axWindows = axWindowsRef as? [AXUIElement] {
    for axWin in axWindows {
        var titleRef: CFTypeRef?
        AXUIElementCopyAttributeValue(axWin, kAXTitleAttribute as CFString, &titleRef)
        let title = titleRef as? String ?? ""

        var posRef: CFTypeRef?
        AXUIElementCopyAttributeValue(axWin, kAXPositionAttribute as CFString, &posRef)
        var pos = CGPoint.zero
        if let posVal = posRef { AXValueGetValue(posVal as! AXValue, .cgPoint, &pos) }

        var sizeRef: CFTypeRef?
        AXUIElementCopyAttributeValue(axWin, kAXSizeAttribute as CFString, &sizeRef)
        var size = CGSize.zero
        if let sizeVal = sizeRef { AXValueGetValue(sizeVal as! AXValue, .cgSize, &size) }

        let key = WinKey(x: Int(pos.x), y: Int(pos.y), w: Int(size.width), h: Int(size.height))
        titleByBounds[key] = title
    }
}

// ── Step 3: merge and filter — keep only table windows ──
// Title priority: AX title > CGWindowList title > empty.
// Lobby filtering only when we have a reliable title source.

// Proximity-based AX→CG matching: CGWindowList and Accessibility API may
// report slightly different bounds due to float→int rounding, so exact
// WinKey lookup can fail.  Search with a small tolerance instead.
let kBoundsTolerance = 5

func findClosestAxTitle(x: Int, y: Int, w: Int, h: Int) -> String {
    var bestTitle = ""
    var bestDist = Int.max
    for (key, title) in titleByBounds {
        let dist = abs(key.x - x) + abs(key.y - y) + abs(key.w - w) + abs(key.h - h)
        if dist < bestDist && dist <= kBoundsTolerance * 4 {
            bestDist = dist
            bestTitle = title
        }
    }
    return bestTitle
}

let axAvailable = !titleByBounds.isEmpty

var results: [[String: Any]] = []

for cg in cgWins {
    let axTitle = findClosestAxTitle(x: cg.x, y: cg.y, w: cg.w, h: cg.h)
    let title = !axTitle.isEmpty ? axTitle : cg.cgTitle

    // Filter lobby only when we have titles to distinguish it.
    let hasTitle = !title.isEmpty
    if hasTitle && (title == "Winamax") {
        continue
    }

    results.append(["x": cg.x, "y": cg.y, "w": cg.w, "h": cg.h, "title": title])
}

// Largest first.
results.sort {
    let a = ($0["w"] as! Int) * ($0["h"] as! Int)
    let b = ($1["w"] as! Int) * ($1["h"] as! Int)
    return a > b
}

if let data = try? JSONSerialization.data(withJSONObject: results),
   let json = String(data: data, encoding: .utf8) {
    print(json)
} else {
    print("[]")
}
