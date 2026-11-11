import Cocoa
import CoreGraphics
import Foundation

// Detect Winamax TABLE windows (not the lobby).
//
// Strategy — AX-first:
// 1. CGWindowListCopyWindowInfo → find Winamax PID + on-screen window bounds.
// 2. Accessibility API → read each window's title directly from its AXUIElement.
//    No cross-matching by position needed: each AX window carries its own title.
// 3. Filter: exclude lobby (title == "Winamax"), small/minimized windows,
//    windows not on the current Space (verified against CGWindowList).
// 4. Fallback: if AX unavailable, use CG titles (requires Screen Recording permission).
//
// Output: JSON array of {x, y, w, h, title} sorted by area descending.
// Requires: Accessibility permission (System Settings → Privacy & Security).

// ── Step 1: find Winamax PID and on-screen windows via CGWindowList ──

guard let cgWindows = CGWindowListCopyWindowInfo(
    [.optionOnScreenOnly, .excludeDesktopElements],
    kCGNullWindowID
) as? [[String: Any]] else {
    print("[]")
    exit(0)
}

struct CGWin {
    let x: Int; let y: Int; let w: Int; let h: Int
    let cgTitle: String  // non-empty only with Screen Recording permission
}

var winamaxPid: pid_t? = nil
var cgWins: [CGWin] = []

for win in cgWindows {
    guard let owner = win[kCGWindowOwnerName as String] as? String,
          owner.contains("Winamax"),
          let bounds = win[kCGWindowBounds as String] as? [String: Any],
          let pid = win[kCGWindowOwnerPID as String] as? pid_t else { continue }

    let x = (bounds["X"] as? NSNumber)?.intValue ?? 0
    let y = (bounds["Y"] as? NSNumber)?.intValue ?? 0
    let w = (bounds["Width"] as? NSNumber)?.intValue ?? 0
    let h = (bounds["Height"] as? NSNumber)?.intValue ?? 0

    guard w > 600 && h > 400 else { continue }

    winamaxPid = pid
    let cgTitle = (win[kCGWindowName as String] as? String) ?? ""
    cgWins.append(CGWin(x: x, y: y, w: w, h: h, cgTitle: cgTitle))
}

guard let pid = winamaxPid else {
    print("[]")
    exit(0)
}

// ── Step 2: read windows from Accessibility API (title is native per window) ──

struct TableWindow {
    let x: Int; let y: Int; let w: Int; let h: Int
    let title: String
}

var axResults: [TableWindow] = []

let appRef = AXUIElementCreateApplication(pid)
var axWindowsRef: CFTypeRef?
let axErr = AXUIElementCopyAttributeValue(appRef, kAXWindowsAttribute as CFString, &axWindowsRef)

if axErr == .success, let axElements = axWindowsRef as? [AXUIElement] {
    for axWin in axElements {
        var titleRef: CFTypeRef?
        AXUIElementCopyAttributeValue(axWin, kAXTitleAttribute as CFString, &titleRef)
        let title = titleRef as? String ?? ""

        // Skip untitled or lobby windows.
        if title.isEmpty || title == "Winamax" { continue }

        // Normalize AX title to match CGWindowList / HH format.
        // AX returns: "Winamax CRYSTAL MYSTERY(1199062350)(#0015)"
        // Expected:   "CRYSTAL MYSTERY(1199062350)#0015"  or similar.
        var cleanTitle = title
        if cleanTitle.hasPrefix("Winamax ") {
            cleanTitle = String(cleanTitle.dropFirst(8))
        }
        // Unwrap table number: "(#0015)" → "#0015".
        cleanTitle = cleanTitle.replacingOccurrences(
            of: #"\(#(\d+)\)$"#,
            with: "#$1",
            options: .regularExpression
        )

        // After normalization the lobby window (originally "Winamax") was already
        // skipped above, but guard again in case a title collapsed to empty.
        if cleanTitle.isEmpty { continue }

        // Skip minimized windows.
        var minimizedRef: CFTypeRef?
        AXUIElementCopyAttributeValue(axWin, kAXMinimizedAttribute as CFString, &minimizedRef)
        if let minimized = minimizedRef as? Bool, minimized { continue }

        var posRef: CFTypeRef?
        AXUIElementCopyAttributeValue(axWin, kAXPositionAttribute as CFString, &posRef)
        var pos = CGPoint.zero
        if let posVal = posRef { AXValueGetValue(posVal as! AXValue, .cgPoint, &pos) }

        var sizeRef: CFTypeRef?
        AXUIElementCopyAttributeValue(axWin, kAXSizeAttribute as CFString, &sizeRef)
        var size = CGSize.zero
        if let sizeVal = sizeRef { AXValueGetValue(sizeVal as! AXValue, .cgSize, &size) }

        let w = Int(size.width)
        let h = Int(size.height)
        guard w > 600 && h > 400 else { continue }

        axResults.append(TableWindow(x: Int(pos.x), y: Int(pos.y), w: w, h: h, title: cleanTitle))
    }
}

// ── Step 3: build output ──
// AX windows carry correct titles natively.  We only need to guard against
// phantom windows from other Spaces (AX returns all, CGWindowList only
// the current Space).  When AX count ≤ CG count there can be no phantoms.

var results: [[String: Any]] = []

if !axResults.isEmpty {
    var accepted = axResults

    // If AX returned MORE windows than CG, some may be from other Spaces.
    // Keep only those with a nearby CG counterpart.
    if axResults.count > cgWins.count {
        let filtered = axResults.filter { tw in
            cgWins.contains { cg in
                abs(cg.x - tw.x) + abs(cg.y - tw.y) + abs(cg.w - tw.w) + abs(cg.h - tw.h) <= 200
            }
        }
        if !filtered.isEmpty { accepted = filtered }
        // If filter empties the list, keep all — better extra than none.
    }

    for tw in accepted {
        results.append(["x": tw.x, "y": tw.y, "w": tw.w, "h": tw.h, "title": tw.title])
    }
} else if !cgWins.isEmpty {
    // AX unavailable — fall back to CG titles (Screen Recording permission required).
    // Without Screen Recording, titles are empty. Use fallback titles so overlays
    // still work (positioned correctly, just can't differentiate tables by name).
    var tableIndex = 0
    for cg in cgWins {
        if cg.cgTitle == "Winamax" { continue }  // Skip lobby
        tableIndex += 1
        let title = cg.cgTitle.isEmpty ? "Table-\(tableIndex)" : cg.cgTitle
        results.append(["x": cg.x, "y": cg.y, "w": cg.w, "h": cg.h, "title": title])
    }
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
