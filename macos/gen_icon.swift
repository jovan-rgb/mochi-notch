import Cocoa

// Generates a crisp 1024x1024 Retina Kawaii Mochi Cat macOS squircle icon PNG
let outPath = CommandLine.arguments.count > 1 ? CommandLine.arguments[1] : "icon_1024.png"
let size = 1024
let rep = NSBitmapImageRep(
    bitmapDataPlanes: nil,
    pixelsWide: size,
    pixelsHigh: size,
    bitsPerSample: 8,
    samplesPerPixel: 4,
    hasAlpha: true,
    isPlanar: false,
    colorSpaceName: .deviceRGB,
    bytesPerRow: 0,
    bitsPerPixel: 0
)!

NSGraphicsContext.saveGraphicsState()
let g = NSGraphicsContext(bitmapImageRep: rep)!
NSGraphicsContext.current = g
let ctx = g.cgContext

// macOS Big Sur+ rounded squircle background
let inset: CGFloat = 86
let bgRect = CGRect(x: inset, y: inset, width: CGFloat(size) - inset * 2, height: CGFloat(size) - inset * 2)
let bgPath = CGPath(roundedRect: bgRect, cornerWidth: 195, cornerHeight: 195, transform: nil)
ctx.saveGState()
ctx.addPath(bgPath)
ctx.clip()

let colors = [
    NSColor(srgbRed: 0.14, green: 0.10, blue: 0.21, alpha: 1.0).cgColor,
    NSColor(srgbRed: 0.08, green: 0.06, blue: 0.13, alpha: 1.0).cgColor
] as CFArray
let grad = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: colors, locations: [0.0, 1.0])!
ctx.drawLinearGradient(grad, start: CGPoint(x: 512, y: 938), end: CGPoint(x: 512, y: 86), options: [])

// Top notch accent pill inside icon
let notchR = CGRect(x: 332, y: 790, width: 360, height: 150)
let notchP = CGPath(roundedRect: notchR, cornerWidth: 48, cornerHeight: 48, transform: nil)
ctx.addPath(notchP)
ctx.setFillColor(NSColor(srgbRed: 1.0, green: 0.53, blue: 0.72, alpha: 0.28).cgColor)
ctx.fillPath()
ctx.restoreGState()

ctx.addPath(bgPath)
ctx.setStrokeColor(NSColor(srgbRed: 1.0, green: 0.56, blue: 0.75, alpha: 0.85).cgColor)
ctx.setLineWidth(14)
ctx.strokePath()

// Cute Mochi Cat Face in center
let cx: CGFloat = 512
let cy: CGFloat = 455
let r: CGFloat = 235
let white = NSColor(srgbRed: 1.0, green: 0.98, blue: 0.99, alpha: 1.0).cgColor
let pink = NSColor(srgbRed: 1.0, green: 0.58, blue: 0.74, alpha: 1.0).cgColor

for sign: CGFloat in [-1, 1] {
    let ep = CGMutablePath()
    ep.move(to: CGPoint(x: cx + sign * r * 0.86, y: cy + r * 0.15))
    ep.addLine(to: CGPoint(x: cx + sign * r * 0.72, y: cy + r * 1.15))
    ep.addLine(to: CGPoint(x: cx + sign * r * 0.16, y: cy + r * 0.68))
    ep.closeSubpath()
    ctx.addPath(ep); ctx.setFillColor(white); ctx.fillPath()

    let ip = CGMutablePath()
    ip.move(to: CGPoint(x: cx + sign * r * 0.70, y: cy + r * 0.26))
    ip.addLine(to: CGPoint(x: cx + sign * r * 0.63, y: cy + r * 0.92))
    ip.addLine(to: CGPoint(x: cx + sign * r * 0.28, y: cy + r * 0.62))
    ip.closeSubpath()
    ctx.addPath(ip); ctx.setFillColor(pink); ctx.fillPath()
}

ctx.setFillColor(white)
ctx.fillEllipse(in: CGRect(x: cx - r * 1.04, y: cy - r * 0.82, width: r * 2.08, height: r * 1.64))

// Cheeks
ctx.setFillColor(NSColor(srgbRed: 1.0, green: 0.52, blue: 0.69, alpha: 0.72).cgColor)
ctx.fillEllipse(in: CGRect(x: cx - r * 0.84, y: cy - r * 0.26, width: r * 0.42, height: r * 0.25))
ctx.fillEllipse(in: CGRect(x: cx + r * 0.42, y: cy - r * 0.26, width: r * 0.42, height: r * 0.25))

// Sparkling eyes
let eyeCol = NSColor(srgbRed: 0.15, green: 0.09, blue: 0.16, alpha: 1.0).cgColor
let er = r * 0.18
for sign: CGFloat in [-1, 1] {
    let ex = cx + sign * r * 0.42
    let ey = cy + r * 0.10
    ctx.setFillColor(eyeCol)
    ctx.fillEllipse(in: CGRect(x: ex - er, y: ey - er, width: er * 2, height: er * 2.1))
    ctx.setFillColor(NSColor.white.cgColor)
    ctx.fillEllipse(in: CGRect(x: ex - er * 0.5, y: ey + er * 0.15, width: er * 0.85, height: er * 0.85))
}

// 'w' mouth
ctx.setStrokeColor(NSColor(srgbRed: 0.34, green: 0.18, blue: 0.25, alpha: 1.0).cgColor)
ctx.setLineWidth(18)
ctx.setLineCap(.round)
ctx.move(to: CGPoint(x: cx - r * 0.22, y: cy - r * 0.10))
ctx.addQuadCurve(to: CGPoint(x: cx, y: cy - r * 0.06), control: CGPoint(x: cx - r * 0.11, y: cy - r * 0.26))
ctx.addQuadCurve(to: CGPoint(x: cx + r * 0.22, y: cy - r * 0.10), control: CGPoint(x: cx + r * 0.11, y: cy - r * 0.26))
ctx.strokePath()

NSGraphicsContext.restoreGraphicsState()

if let pngData = rep.representation(using: .png, properties: [:]) {
    try pngData.write(to: URL(fileURLWithPath: outPath))
}
