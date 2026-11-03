import CoreGraphics
import Foundation

// Enumerate on-screen windows, find Winamax table windows (> 600×400),
// output JSON sorted by area descending.
// Uses CGWindowListCopyWindowInfo — no Accessibility permission required.

guard let windows = CGWindowListCopyWindowInfo(
    [.optionOnScreenOnly, .excludeDesktopElements],
    kCGNullWindowID
) as? [[String: Any]] else {
    print("[]")
    exit(0)
}

var results: [[String: Int]] = []

for win in windows {
    guard let owner = win[kCGWindowOwnerName as String] as? String,
          owner.contains("Winamax"),
          let bounds = win[kCGWindowBounds as String] as? [String: Any] else { continue }

    let x = (bounds["X"] as? NSNumber)?.intValue ?? 0
    let y = (bounds["Y"] as? NSNumber)?.intValue ?? 0
    let w = (bounds["Width"] as? NSNumber)?.intValue ?? 0
    let h = (bounds["Height"] as? NSNumber)?.intValue ?? 0

    guard w > 600 && h > 400 else { continue }
    results.append(["x": x, "y": y, "w": w, "h": h])
}

// Largest first.
results.sort { ($0["w"]! * $0["h"]!) > ($1["w"]! * $1["h"]!) }

if let data = try? JSONSerialization.data(withJSONObject: results),
   let json = String(data: data, encoding: .utf8) {
    print(json)
} else {
    print("[]")
}
