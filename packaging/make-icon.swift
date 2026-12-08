// Draws the eMule for Mac icon (1024x1024 PNG): a download arrow over a small
// peer-to-peer network, on a blue macOS-style rounded square.
import AppKit

let S: CGFloat = 1024
let img = NSImage(size: NSSize(width: S, height: S))
img.lockFocus()
let ctx = NSGraphicsContext.current!.cgContext

let inset: CGFloat = 100
let rect = CGRect(x: inset, y: inset, width: S - 2*inset, height: S - 2*inset)
let bg = CGPath(roundedRect: rect, cornerWidth: 185, cornerHeight: 185, transform: nil)
ctx.saveGState()
ctx.setShadow(offset: CGSize(width: 0, height: -12), blur: 28, color: NSColor.black.withAlphaComponent(0.35).cgColor)
ctx.addPath(bg); ctx.setFillColor(NSColor.black.cgColor); ctx.fillPath()
ctx.restoreGState()

ctx.saveGState()
ctx.addPath(bg); ctx.clip()
let grad = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [
    NSColor(calibratedRed: 0.20, green: 0.62, blue: 0.98, alpha: 1).cgColor,
    NSColor(calibratedRed: 0.05, green: 0.25, blue: 0.62, alpha: 1).cgColor] as CFArray, locations: [0, 1])!
ctx.drawLinearGradient(grad, start: CGPoint(x: S/2, y: S - inset), end: CGPoint(x: S/2, y: inset), options: [])

// network: nodes on a ring, linked to each other
let center = CGPoint(x: S/2, y: S/2 + 20)
let r: CGFloat = 270
var nodes: [CGPoint] = []
for i in 0..<6 {
    let a = CGFloat(i) * .pi / 3 + .pi / 6
    nodes.append(CGPoint(x: center.x + r * cos(a), y: center.y + r * sin(a)))
}
ctx.setStrokeColor(NSColor.white.withAlphaComponent(0.28).cgColor)
ctx.setLineWidth(10)
for i in 0..<6 {
    for j in (i+1)..<6 where (j - i) % 2 == 1 || j - i == 3 {
        ctx.move(to: nodes[i]); ctx.addLine(to: nodes[j])
    }
}
ctx.strokePath()
ctx.setFillColor(NSColor.white.withAlphaComponent(0.55).cgColor)
for p in nodes { ctx.fillEllipse(in: CGRect(x: p.x - 34, y: p.y - 34, width: 68, height: 68)) }

// download arrow
let arrow = CGMutablePath()
let w: CGFloat = 120, headW: CGFloat = 300, top: CGFloat = 760, neck: CGFloat = 470, tip: CGFloat = 255
arrow.move(to: CGPoint(x: S/2 - w/2, y: top))
arrow.addLine(to: CGPoint(x: S/2 + w/2, y: top))
arrow.addLine(to: CGPoint(x: S/2 + w/2, y: neck))
arrow.addLine(to: CGPoint(x: S/2 + headW/2, y: neck))
arrow.addLine(to: CGPoint(x: S/2, y: tip))
arrow.addLine(to: CGPoint(x: S/2 - headW/2, y: neck))
arrow.addLine(to: CGPoint(x: S/2 - w/2, y: neck))
arrow.closeSubpath()
ctx.saveGState()
ctx.setShadow(offset: CGSize(width: 0, height: -8), blur: 20, color: NSColor.black.withAlphaComponent(0.3).cgColor)
ctx.addPath(arrow); ctx.setFillColor(NSColor.white.cgColor); ctx.fillPath()
ctx.restoreGState()
ctx.restoreGState()
img.unlockFocus()

let rep = NSBitmapImageRep(data: img.tiffRepresentation!)!
try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: CommandLine.arguments[1]))
