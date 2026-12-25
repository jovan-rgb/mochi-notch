import Cocoa
import QuartzCore
import IOKit
import IOKit.ps
import CoreWLAN
import IOBluetooth
import Darwin

// ============================================================================
// MochiNotch for macOS (Native AppKit + CoreGraphics Universal Binary)
// Feature parity with Windows MochiNotch:
// - 60 FPS Spring Dynamic Island / Top-Bezel Notch (MacBook Notch-aware!)
// - 4 Kawaii Mascots (Cat, Bunny, Bear, Frog) + Eye Tracking + Snacks
// - 4 Pastel Kawaii Themes + Multi-Language (ID / EN / JA / KO)
// - Now Playing + Multi-Source Synced Lyrics (NetEase + LRCLIB + KuGou + Romaji)
// - Temporary File & Folder Drop Shelf + Finder Drag Approach Auto-Expand
// - Pomodoro Focus Timer + Mac CPU / RAM / Battery Stats
// - Built-in GitHub Releases OTA Auto-Updater (MochiNotch-macOS.zip)
// ============================================================================

let AppVersionString = "1.12.19"
let GitHubLatestApiUrl = "https://api.github.com/repos/jovan-rgb/mochi-notch/releases/latest"
let GitHubFallbackMacZipUrl = "https://github.com/jovan-rgb/mochi-notch/releases/latest/download/MochiNotch-macOS.zip"

enum NotchTab: Int {
    case music = 0
    case lyrics = 1
    case files = 2
    case focus = 3
    case calendar = 4
    case system = 5
}

enum HardwareEventKind: Int {
    case none = 0
    case chargerPlugged = 1
    case chargerUnplugged = 2
    case wifiConnected = 3
    case wifiDisconnected = 4
    case bluetoothConnected = 5
    case bluetoothDisconnected = 6
    case calendarReminder = 7
    case weatherAlert = 8
    case batteryLow = 9
}

struct CalendarActivity: Codable {
    var id: String
    var dateIso: String      // "yyyy-MM-dd"
    var timeText: String     // "" or "HH:mm"
    var title: String
    var isDone: Bool
    var notifiedDay: String  // "yyyy-MM-dd"
    var notifiedTime: String // "yyyy-MM-dd HH:mm"
}

struct NotchTheme {
    let name: String
    let bgTop: NSColor
    let bgBottom: NSColor
    let borderGlow: NSColor
    let accent: NSColor
    let accentSoft: NSColor
    let textPrimary: NSColor
    let textSecondary: NSColor
    let cardBg: NSColor
    let cardHover: NSColor
}

struct HitZone {
    let id: String
    let rect: CGRect
}

final class FloatingParticle {
    var x: CGFloat
    var y: CGFloat
    var vx: CGFloat
    var vy: CGFloat
    var life: CGFloat = 0
    var maxLife: CGFloat
    var symbol: String
    var color: NSColor
    var size: CGFloat

    init(x: CGFloat, y: CGFloat, vx: CGFloat, vy: CGFloat, maxLife: CGFloat, symbol: String, color: NSColor, size: CGFloat) {
        self.x = x; self.y = y; self.vx = vx; self.vy = vy
        self.maxLife = maxLife; self.symbol = symbol; self.color = color; self.size = size
    }
}

struct DroppedFileItem {
    let url: URL
    let displayName: String
    let sizeText: String
    let isDirectory: Bool
    let icon: NSImage
}

struct LyricEntry {
    let timeSec: Double
    let text: String
}

struct CachedLyricsData {
    var found: Bool = false
    var isSynced: Bool = false
    var isInstrumental: Bool = false
    var sourceName: String = ""
    var lines: [LyricEntry] = []
    var romaLines: [LyricEntry] = []
}

enum Loc {
    static let langCodes = ["ID", "EN", "JA", "KO"]
    static let langNames = [
        "Bahasa Indonesia (ID)",
        "English (EN)",
        "日本語 (JA)",
        "한국어 (KO)"
    ]

    static func pick(_ lang: Int, _ id: String, _ en: String, _ ja: String, _ ko: String) -> String {
        switch lang {
        case 1: return en
        case 2: return ja
        case 3: return ko
        default: return id
        }
    }
}

func rgba(_ r: Int, _ g: Int, _ b: Int, _ a: CGFloat = 1.0) -> NSColor {
    return NSColor(srgbRed: CGFloat(r) / 255.0, green: CGFloat(g) / 255.0, blue: CGFloat(b) / 255.0, alpha: a)
}

extension NSColor {
    func withFactor(_ factor: CGFloat) -> NSColor {
        let clamped = max(0.0, min(1.0, factor))
        let rgb = self.usingColorSpace(.sRGB) ?? self
        return NSColor(srgbRed: rgb.redComponent, green: rgb.greenComponent, blue: rgb.blueComponent, alpha: rgb.alphaComponent * clamped)
    }

    func blendedToward(_ other: NSColor, fraction: CGFloat) -> NSColor {
        let k = max(0.0, min(1.0, fraction))
        let a = self.usingColorSpace(.sRGB) ?? self
        let b = other.usingColorSpace(.sRGB) ?? other
        return NSColor(srgbRed: a.redComponent + (b.redComponent - a.redComponent) * k,
                       green: a.greenComponent + (b.greenComponent - a.greenComponent) * k,
                       blue: a.blueComponent + (b.blueComponent - a.blueComponent) * k,
                       alpha: a.alphaComponent + (b.alphaComponent - a.alphaComponent) * k)
    }
}

// MARK: - Non-Activating Top-Bezel Floating Panel
final class NotchPanel: NSPanel {
    override var canBecomeKey: Bool { return true }
    override var canBecomeMain: Bool { return false }
}

// MARK: - Main Interactive Notch Canvas View (Top-Left Flipped Coordinates)
final class NotchCanvasView: NSView, NSDraggingSource {
    override var isFlipped: Bool { return true }
    override var acceptsFirstResponder: Bool { return true }

    weak var controller: MochiNotchController?

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        registerForDraggedTypes([.fileURL])
    }

    required init?(coder: NSCoder) {
        super.init(coder: coder)
        registerForDraggedTypes([.fileURL])
    }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool {
        return true
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let ctx = NSGraphicsContext.current?.cgContext else { return }
        ctx.clear(bounds)
        controller?.renderNotch(in: ctx, size: bounds.size)
    }

    override func mouseDown(with event: NSEvent) {
        let pt = convert(event.locationInWindow, from: nil)
        controller?.handleMouseDown(at: pt, event: event, in: self)
    }

    override func rightMouseDown(with event: NSEvent) {
        controller?.showContextMenu(with: event, in: self)
    }

    override func mouseDragged(with event: NSEvent) {
        let pt = convert(event.locationInWindow, from: nil)
        controller?.handleMouseDragged(at: pt, event: event, in: self)
    }

    override func mouseUp(with event: NSEvent) {
        let pt = convert(event.locationInWindow, from: nil)
        controller?.handleMouseUp(at: pt, event: event)
    }

    override func scrollWheel(with event: NSEvent) {
        controller?.handleScrollWheel(deltaY: event.scrollingDeltaY)
    }

    // MARK: NSDraggingDestination (Incoming Finder Files & Folders)
    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        let urls = extractFileURLs(from: sender.draggingPasteboard)
        if !urls.isEmpty {
            controller?.handleDragEntered(urls: urls)
            return .copy
        }
        return []
    }

    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
        let urls = extractFileURLs(from: sender.draggingPasteboard)
        return urls.isEmpty ? [] : .copy
    }

    override func draggingExited(_ sender: NSDraggingInfo?) {
        controller?.handleDragExited()
    }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        let urls = extractFileURLs(from: sender.draggingPasteboard)
        guard !urls.isEmpty else { return false }
        controller?.handleDragDropped(urls: urls)
        return true
    }

    private func extractFileURLs(from pb: NSPasteboard) -> [URL] {
        guard let objs = pb.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL] else {
            return []
        }
        return objs
    }

    // MARK: NSDraggingSource (Dragging Stored Files Out to Browser / Chat / Finder)
    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation {
        return [.copy, .link, .move]
    }

    func draggingSession(_ session: NSDraggingSession, endedAt screenPoint: NSPoint, operation: NSDragOperation) {
        controller?.isPerformingFileDragOut = false
    }
}

// MARK: - Core MochiNotch Controller
final class MochiNotchController: NSObject {
    let canvasW: CGFloat = 508
    let canvasH: CGFloat = 264

    var panel: NotchPanel!
    var canvasView: NotchCanvasView!
    var statusItem: NSStatusItem!

    // Positioning & Screen
    var screenIndex: Int = 0
    var horizontalOffset: CGFloat = 0
    var hardwareNotchWidth: CGFloat = 0

    // Spring animation state
    var isExpanded: Bool = false
    var isHovering: Bool = false
    var isPinned: Bool = false
    var autoRunAtLogin: Bool = true
    var isHiddenToMenuBar: Bool = false
    var curW: CGFloat = 240
    var curH: CGFloat = 50 // v1.12.6: compact notch taller for the date line under the clock
    var velW: CGFloat = 0
    var velH: CGFloat = 0
    var expandBlend: CGFloat = 0

    // Themes & Mascots & Localization
    let themes: [NotchTheme]
    var themeIndex: Int = 0
    var mascotIndex: Int = 0 // 0: Cat, 1: Bunny, 2: Bear, 3: Frog
    var langIndex: Int = 0   // 0: ID, 1: EN, 2: JA, 3: KO
    var activeTab: NotchTab = .music

    // Dynamic Island-style tab transition (v1.12.1): sliding pill indicator,
    // outgoing/incoming content crossfade + directional slide morph (smooth glide, NO bounce/overshoot since v1.12.1)
    var displayedTab: NotchTab = .music
    var outgoingTab: NotchTab? = nil
    var tabTransitionT: CGFloat = 1 // 0..1 progress of the incoming tab morph (1 = idle)
    var tabTransitionDir: CGFloat = 1 // +1 moving right (next tabs), -1 moving left
    var tabPillX: CGFloat = -1 // animated pill indicator X (exponentially glides to the selected tab, no overshoot)
    var tabPillVelX: CGFloat = 0 // per-frame pill movement (drives the subtle liquid stretch in draw)
    var tabPillW: CGFloat = 0
    var tabPillVelW: CGFloat = 0
    let tabTransitionDurationSec: CGFloat = 0.42 // v1.12.3: slightly longer for a gentler morph

    // Pet states
    var animTime: CGFloat = 0
    var blinkTimer: CGFloat = 3.0
    var blinkProgress: CGFloat = 0
    var happyTimer: CGFloat = 0
    var snackAnimTimer: CGFloat = 0
    var snackType: Int = 0
    var petSquash: CGFloat = 0
    var petSquashVel: CGFloat = 0
    var idleSeconds: CGFloat = 0
    var affectionPoints: Int = 15
    var affectionLevel: Int = 1
    var speechText: String = "Halo! Klik aku buat buka notch yaa~ ♥"
    var particles: [FloatingParticle] = []

    // Hit testing & Mouse
    var hitZones: [HitZone] = []
    var hoveredZoneId: String? = nil
    var localMouse: CGPoint = .zero
    var pendingDragZoneId: String? = nil
    var pendingDragStartPt: CGPoint = .zero
    var isDraggingNotchPos: Bool = false
    var dragStartScreenX: CGFloat = 0
    var dragStartOffset: CGFloat = 0

    // Temporary File & Folder Drop Shelf
    var droppedFiles: [DroppedFileItem] = []
    var incomingPreviewItems: [DroppedFileItem] = []
    var incomingTotalCount: Int = 0
    var shelfScrollRow: Int = 0
    var isDragOverShelf: Bool = false
    var isPerformingFileDragOut: Bool = false
    var autoExpandedByDragApproach: Bool = false
    var lastObservedDragChangeCount: Int = -1
    var globalDragMonitor: Any? = nil
    var globalUpMonitor: Any? = nil
    var globalClickOutsideMonitor: Any? = nil

    // Pomodoro Focus Timer
    var pomoRunning: Bool = false
    var pomoTotalSec: Int = 25 * 60
    var pomoRemainSec: Int = 25 * 60
    var pomoLabel: String = "25m"
    var lastPomoTick: Date = Date()

    // Calendar & Daily Activity + Date Notification
    var calendarActivities: [CalendarActivity] = []
    var calDisplayMonth: Date = Calendar.current.date(from: Calendar.current.dateComponents([.year, .month], from: Date())) ?? Date()
    var calSelectedDate: Date = Calendar.current.startOfDay(for: Date())
    var calListScroll: Int = 0
    var isShowingCalendarDialog: Bool = false
    var lastCalendarCheckDate: Date = .distantPast

    // Mac System Stats (CPU / GPU / RAM / Battery)
    var cpuPercent: CGFloat = 10
    var gpuPercent: CGFloat = 0
    var gpuVramGb: CGFloat = 0
    var ramPercent: Int = 45
    var ramUsedGb: CGFloat = 7.2
    var ramTotalGb: CGFloat = 16.0
    var batteryPercent: Int = 100
    var batteryCharging: Bool = false
    var hasBattery: Bool = false
    var prevCpuTicks: (UInt32, UInt32, UInt32, UInt32) = (0, 0, 0, 0)
    var lastStatsSample: Date = .distantPast

    // Hardware Status Event Toast Animation (Charging, Wi-Fi, Bluetooth)
    let hwEventLock = NSLock()
    var pendingHwEvents: [(HardwareEventKind, String)] = []
    var activeHwEventKind: HardwareEventKind = .none
    var activeHwEventTitle: String = ""
    var activeHwEventSub: String = ""
    var activeHwEventBadge: String = ""
    var activeHwEventColor: NSColor = rgba(78, 236, 152)
    var hwEventTimer: CGFloat = 0
    var hwEventElapsed: CGFloat = 0
    let hwEventDurationSec: CGFloat = 3.6

    // Live Now Playing & Audio Waveform
    let mediaLock = NSLock()
    var nowPlayingTitle: String = ""
    var nowPlayingArtist: String = ""
    var nowPlayingActive: Bool = false
    var lastAnnouncedTrack: String = ""
    var visualizerCalmMode: Bool = false
    var smoothAudioLevel: CGFloat = 0
    var vinylAngle: CGFloat = 0

    // Time-Synced Lyrics Engine (NetEase + LRCLIB + KuGou + Romaji)
    let timelineLock = NSLock()
    var hasPlayerTimeline: Bool = false
    var trackDurationSec: Double = 0
    var anchorPosSec: Double = 0
    var anchorWallTime: Date = Date()
    var fallbackPosSec: Double = 0
    var fallbackLastWall: Date = Date()
    var timelineTrackKey: String = ""
    var lyricOffsetSec: Double = 0

    let lyricsLock = NSLock()
    var lyricsCache: [String: CachedLyricsData] = [:]
    var activeLyricsList: [LyricEntry] = []
    var activeRomaLyricsList: [LyricEntry] = []
    var lyricsCurrentKey: String = ""
    var lyricsSourceName: String = ""
    var lyricsIsFetching: Bool = false
    var lyricsIsSynced: Bool = false
    var lyricsIsInstrumental: Bool = false
    var lyricsNotFound: Bool = false
    var lyricsRequestGen: Int = 0

    var currentLyricIndex: Int = -1
    var prevLyricText: String = ""
    var currentLyricText: String = ""
    var currentOrigSubText: String = ""
    var nextLyricText: String = ""
    var lyricSlideAnim: CGFloat = 1.0
    var lyricMarqueeTimer: CGFloat = 0
    var liveDisplayPosSec: Double = 0
    var liveDisplayDurSec: Double = 0
    var showCompactLyrics: Bool = true
    var preferRomanizedLyrics: Bool = false

    // GitHub Releases OTA Auto-Updater (macOS)
    var otaUpdateAvailable: Bool = false
    var otaLatestVersion: String = ""
    var otaDownloadMacZipUrl: String = ""
    var otaIsChecking: Bool = false
    var otaIsDownloading: Bool = false
    var otaDownloadPercent: Int = 0
    var pendingSpeechFromBg: String? = nil
    var pendingMenuRebuildFromBg: Bool = false

    // Live weather (v1.12.12): IP-based location + Open-Meteo (no API key), refreshed every 30 min.
    // Alerts fire once per day per kind (rain approaching / overcast) via pendingWeatherAlertDetail.
    var weatherReady: Bool = false
    var weatherIsFetching: Bool = false
    var weatherTempC: CGFloat = 0
    var weatherCode: Int = -1
    var weatherCloudCover: Int = -1
    var weatherRainProbNext3h: Int = -1
    var weatherIsDay: Bool = true
    var weatherCity: String = ""
    var weatherRegion: String = "" // prefecture/state/province from IP geolocation (v1.12.13)
    var weatherCountry: String = ""
    var pendingWeatherAlertDetail: String? = nil
    var lowBatt20Notified: Bool = false // v1.12.17: see evaluateLowBatteryAlert()
    var lowBatt10Notified: Bool = false
    var pendingLowBatteryDetail: String? = nil // background -> main thread balloon notification
    var weatherLat: Double = 0
    var weatherLon: Double = 0
    var weatherHasLocation: Bool = false
    var lastWeatherRainAlertDay: String = ""
    var lastWeatherCloudAlertDay: String = ""
    let launchedAfterOta: Bool

    // Cached dashboard fonts (v1.12.4 smoothness fix): reused every frame instead of allocating
    // new NSFonts per rendered frame (header + speech + 6 tabs) — per-frame font churn during
    // tab transitions (old+new content drawn together) caused visible hitching.
    let fontPetName = NSFont.systemFont(ofSize: 12, weight: .bold)
    let fontPetLevel = NSFont.systemFont(ofSize: 10.2, weight: .bold)
    let fontSpeech = NSFont.systemFont(ofSize: 10.6)
    let fontTabBar = NSFont.systemFont(ofSize: 9.4, weight: .bold)

    var frameTimer: Timer?
    var stoppingBg: Bool = false

    init(launchedAfterOta: Bool) {
        self.launchedAfterOta = launchedAfterOta
        self.themes = [
            NotchTheme(
                name: "Sakura Midnight",
                bgTop: rgba(17, 14, 24, 0.98),
                bgBottom: rgba(29, 22, 40, 0.98),
                borderGlow: rgba(255, 143, 188, 0.68),
                accent: rgba(255, 135, 183),
                accentSoft: rgba(255, 135, 183, 0.25),
                textPrimary: rgba(255, 246, 250),
                textSecondary: rgba(195, 175, 192),
                cardBg: rgba(255, 240, 248, 0.10),
                cardHover: rgba(255, 155, 198, 0.23)
            ),
            NotchTheme(
                name: "Matcha Forest",
                bgTop: rgba(15, 22, 18, 0.98),
                bgBottom: rgba(24, 36, 29, 0.98),
                borderGlow: rgba(140, 228, 170, 0.68),
                accent: rgba(134, 226, 165),
                accentSoft: rgba(134, 226, 165, 0.25),
                textPrimary: rgba(244, 255, 248),
                textSecondary: rgba(170, 200, 180),
                cardBg: rgba(255, 255, 255, 0.11),
                cardHover: rgba(134, 226, 165, 0.22)
            ),
            NotchTheme(
                name: "Sky Cinnamoroll",
                bgTop: rgba(14, 20, 32, 0.98),
                bgBottom: rgba(23, 34, 52, 0.98),
                borderGlow: rgba(137, 207, 245, 0.70),
                accent: rgba(132, 206, 252),
                accentSoft: rgba(132, 206, 252, 0.25),
                textPrimary: rgba(245, 251, 255),
                textSecondary: rgba(172, 196, 218),
                cardBg: rgba(255, 255, 255, 0.11),
                cardHover: rgba(132, 206, 252, 0.22)
            ),
            NotchTheme(
                name: "Strawberry Milk",
                bgTop: rgba(255, 240, 246, 0.98),
                bgBottom: rgba(255, 226, 238, 0.98),
                borderGlow: rgba(255, 138, 178, 0.82),
                accent: rgba(238, 92, 145),
                accentSoft: rgba(238, 92, 145, 0.22),
                textPrimary: rgba(78, 38, 56),
                textSecondary: rgba(148, 92, 116),
                cardBg: rgba(255, 255, 255, 0.57),
                cardHover: rgba(255, 130, 175, 0.26)
            )
        ]
        super.init()
    }

    func L(_ id: String, _ en: String, _ ja: String, _ ko: String) -> String {
        return Loc.pick(langIndex, id, en, ja, ko)
    }

    func start() {
        loadSettings()
        loadCalendarActivities()
        syncLaunchAgent()
        setupPanel()
        setupStatusBarItem()
        setupGlobalMonitors()
        sampleSystemStats()

        if launchedAfterOta {
            happyTimer = 2.5
            isExpanded = true
            setSpeech(L(
                "Yeay! Berhasil update OTA ke v\(AppVersionString)~ (^ω^) ♥♥",
                "Yay! Updated via OTA to v\(AppVersionString)~ (^ω^) ♥♥",
                "やったー！ v\(AppVersionString) へOTA更新完了~ (^ω^) ♥♥",
                "야호! v\(AppVersionString) OTA 업데이트 완료~ (^ω^) ♥♥"
            ))
            spawnHearts(12)
        } else {
            updateTimeGreeting()
        }

        NotificationCenter.default.addObserver(
            self,
            selector: #selector(onScreenParamsChanged),
            name: NSApplication.didChangeScreenParametersNotification,
            object: nil
        )

        startMediaAndTimelineScanner()
        startConnectivityWatcher()
        startOtaBackgroundChecker()
        startWeatherBackgroundThread()

        frameTimer = Timer.scheduledTimer(withTimeInterval: 1.0 / 60.0, repeats: true) { [weak self] _ in
            self?.onFrameTick()
        }
        if let ft = frameTimer {
            RunLoop.main.add(ft, forMode: .common)
        }
    }

    @objc private func onScreenParamsChanged() {
        positionOnScreen()
    }

    private func setupPanel() {
        let rect = NSRect(x: 0, y: 0, width: canvasW, height: canvasH)
        panel = NotchPanel(
            contentRect: rect,
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.statusWindow)) + 2)
        panel.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle, .fullScreenAuxiliary]
        panel.hidesOnDeactivate = false
        panel.acceptsMouseMovedEvents = true

        canvasView = NotchCanvasView(frame: NSRect(x: 0, y: 0, width: canvasW, height: canvasH))
        canvasView.controller = self
        panel.contentView = canvasView

        positionOnScreen()
        panel.orderFrontRegardless()
    }

    func positionOnScreen() {
        let screens = NSScreen.screens
        guard !screens.isEmpty else { return }
        if screenIndex < 0 || screenIndex >= screens.count { screenIndex = 0 }
        let scr = screens[screenIndex]
        let frame = scr.frame

        // Detect physical MacBook camera notch width if present (macOS 12+)
        hardwareNotchWidth = 0
        if #available(macOS 12.0, *) {
            if scr.safeAreaInsets.top > 0,
               let leftAux = scr.auxiliaryTopLeftArea,
               let rightAux = scr.auxiliaryTopRightArea {
                let gap = rightAux.minX - leftAux.maxX
                if gap > 80 && gap < 320 {
                    hardwareNotchWidth = gap
                }
            }
        }

        var targetX = frame.midX - (canvasW * 0.5) + horizontalOffset
        let minX = frame.minX - canvasW * 0.25
        let maxX = frame.maxX - canvasW * 0.75
        targetX = max(minX, min(maxX, targetX))
        let targetY = frame.maxY - canvasH

        panel?.setFrame(NSRect(x: targetX, y: targetY, width: canvasW, height: canvasH), display: true)
    }

    private func setupStatusBarItem() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let btn = statusItem.button {
            btn.title = "🐾"
            btn.toolTip = "MochiNotch v\(AppVersionString)"
        }
        rebuildStatusMenu()
    }

    func rebuildStatusMenu() {
        let menu = buildContextMenu()
        statusItem?.menu = menu
    }

    func showContextMenu(with event: NSEvent, in view: NSView) {
        let menu = buildContextMenu()
        NSMenu.popUpContextMenu(menu, with: event, for: view)
    }

    private func buildContextMenu() -> NSMenu {
        let menu = NSMenu()

        let toggleItem = NSMenuItem(
            title: L("♥ Buka / Kecilkan Notch", "♥ Open / Collapse Notch", "♥ ノッチを開く / 閉じる", "♥ 노치 열기 / 접기"),
            action: #selector(menuToggleExpand),
            keyEquivalent: ""
        )
        toggleItem.target = self
        menu.addItem(toggleItem)

        let pinItem = NSMenuItem(
            title: L("• Selalu Buka (Pin)", "• Keep Expanded (Pin)", "• 常に開く (ピン留め)", "• 항상 열기 (고정)"),
            action: #selector(menuTogglePin),
            keyEquivalent: ""
        )
        pinItem.target = self
        pinItem.state = isPinned ? .on : .off
        menu.addItem(pinItem)

        let autoRunItem = NSMenuItem(
            title: L(
                "• Jalankan Otomatis Saat Mac Menyala",
                "• Run Automatically at macOS Startup",
                "• Mac起動時に自動実行",
                "• Mac 시작 시 자동 실행"
            ),
            action: #selector(menuToggleLoginItem),
            keyEquivalent: ""
        )
        autoRunItem.target = self
        autoRunItem.state = autoRunAtLogin ? .on : .off
        menu.addItem(autoRunItem)

        menu.addItem(NSMenuItem.separator())

        // Language submenu
        let langItem = NSMenuItem(title: L("• Bahasa / Language", "• Language / Bahasa", "• 言語 / Language", "• 언어 / Language"), action: nil, keyEquivalent: "")
        let langSub = NSMenu()
        for i in 0..<Loc.langNames.count {
            let sub = NSMenuItem(title: Loc.langNames[i], action: #selector(menuSelectLang(_:)), keyEquivalent: "")
            sub.target = self
            sub.tag = i
            sub.state = (langIndex == i) ? .on : .off
            langSub.addItem(sub)
        }
        langItem.submenu = langSub
        menu.addItem(langItem)

        // Pet submenu
        let petItem = NSMenuItem(title: L("♥ Ganti Karakter Lucu", "♥ Switch Cute Pet", "♥ キャラクター変更", "♥ 귀여운 캐릭터 변경"), action: nil, keyEquivalent: "")
        let petSub = NSMenu()
        let petLabels = [
            L("Kucing Mochi (^ω^)", "Mochi Cat (^ω^)", "もちネコ (^ω^)", "모찌 고양이 (^ω^)"),
            L("Kelinci Sakura (•ω•)", "Sakura Bunny (•ω•)", "さくらウサギ (•ω•)", "사쿠라 토끼 (•ω^)"),
            L("Beruang Boba (ᵔᴥᵔ)", "Boba Bear (ᵔᴥᵔ)", "ボバクマ (ᵔᴥᵔ)", "보바 곰돌이 (ᵔᴥᵔ)"),
            L("Kodok Matcha (^o^)", "Matcha Frog (^o^)", "抹茶カエル (^o^)", "말차 개구리 (^o^)")
        ]
        for i in 0..<petLabels.count {
            let sub = NSMenuItem(title: petLabels[i], action: #selector(menuSelectPet(_:)), keyEquivalent: "")
            sub.target = self
            sub.tag = i
            sub.state = (mascotIndex == i) ? .on : .off
            petSub.addItem(sub)
        }
        petItem.submenu = petSub
        menu.addItem(petItem)

        // Theme submenu
        let themeItem = NSMenuItem(title: L("♪ Ganti Tema Warna", "♪ Switch Color Theme", "♪ テーマカラー変更", "♪ 테마 색상 변경"), action: nil, keyEquivalent: "")
        let themeSub = NSMenu()
        for i in 0..<themes.count {
            let sub = NSMenuItem(title: themes[i].name, action: #selector(menuSelectTheme(_:)), keyEquivalent: "")
            sub.target = self
            sub.tag = i
            sub.state = (themeIndex == i) ? .on : .off
            themeSub.addItem(sub)
        }
        themeItem.submenu = themeSub
        menu.addItem(themeItem)

        // Lyrics toggles
        let miniLyrItem = NSMenuItem(
            title: L("♫ Tampilkan Lirik Sinkron di Notch Mini", "♫ Show Synced Lyrics on Compact Notch", "♫ ミニノッチに同期歌詞を表示", "♫ 미니 노치에 싱크 가사 표시"),
            action: #selector(menuToggleMiniLyrics),
            keyEquivalent: ""
        )
        miniLyrItem.target = self
        miniLyrItem.state = showCompactLyrics ? .on : .off
        menu.addItem(miniLyrItem)

        let romaItem = NSMenuItem(
            title: L("♫ Lirik Romaji / Latin (J-Pop & K-Pop)", "♫ Romaji / Romanized Lyrics (J-Pop & K-Pop)", "♫ ローマ字歌詞表示 (J-POP / K-POP)", "♫ 로마자 발음 가사 표시 (J-Pop / K-Pop)"),
            action: #selector(menuToggleRomaLyrics),
            keyEquivalent: ""
        )
        romaItem.target = self
        romaItem.state = preferRomanizedLyrics ? .on : .off
        menu.addItem(romaItem)

        // Preview Status Animations submenu
        let animItem = NSMenuItem(title: L("✦ Tes Animasi Status (Charger / Wi-Fi / BT)", "✦ Preview Status Animations (Power / Wi-Fi / BT)", "✦ ステータス通知アニメをテスト", "✦ 상태 알림 애니메이션 미리보기"), action: nil, keyEquivalent: "")
        let animSub = NSMenu()
        let animChoices: [(String, Int)] = [
            (L("⚡ Charger Dipasang (Plug In)", "⚡ Charger Plugged In", "⚡ 充電器を接続", "⚡ 충전기 연결됨"), HardwareEventKind.chargerPlugged.rawValue),
            (L("• Charger Dilepas (Unplug)", "• Charger Unplugged", "• 充電器を取り外し", "• 충전기 분리됨"), HardwareEventKind.chargerUnplugged.rawValue),
            (L("• Wi-Fi Tersambung (Connect)", "• Wi-Fi Connected", "• Wi-Fi 接続", "• Wi-Fi 연결됨"), HardwareEventKind.wifiConnected.rawValue),
            (L("× Wi-Fi Terputus (Disconnect)", "× Wi-Fi Disconnected", "× Wi-Fi 切断", "× Wi-Fi 연결 끊김"), HardwareEventKind.wifiDisconnected.rawValue),
            (L("• Bluetooth Tersambung (Connect)", "• Bluetooth Connected", "• Bluetooth 接続", "• Bluetooth 연결됨"), HardwareEventKind.bluetoothConnected.rawValue),
            (L("× Bluetooth Terputus (Disconnect)", "× Bluetooth Disconnected", "× Bluetooth 切断", "× Bluetooth 연결 해제"), HardwareEventKind.bluetoothDisconnected.rawValue),
            (L("♥ Baterai Lemah (20%)", "♥ Low Battery (20%)", "♥ バッテリー残量低下 (20%)", "♥ 배터리 부족 (20%)"), HardwareEventKind.batteryLow.rawValue),
            (L("▲ Baterai Kritis (10%)", "! Critical Battery (10%)", "! バッテリー残量わずか (10%)", "! 배터리 매우 부족 (10%)"), HardwareEventKind.batteryLow.rawValue + 100)
        ]
        for (lbl, tagVal) in animChoices {
            let sub = NSMenuItem(title: lbl, action: #selector(menuPreviewHwAnim(_:)), keyEquivalent: "")
            sub.target = self
            sub.tag = tagVal
            animSub.addItem(sub)
        }
        animItem.submenu = animSub
        menu.addItem(animItem)

        // Monitor & Startup
        let posItem = NSMenuItem(title: L("• Posisi & Layar", "• Position & Display", "• 位置とディスプレイ", "• 위치 및 모니터"), action: nil, keyEquivalent: "")
        let posSub = NSMenu()
        let resetPos = NSMenuItem(title: L("Reset ke Tengah Atas", "Reset to Top Center", "上部中央にリセット", "상단 중앙으로 초기화"), action: #selector(menuResetPosition), keyEquivalent: "")
        resetPos.target = self
        posSub.addItem(resetPos)

        let nextMon = NSMenuItem(title: L("Pindah ke Layar Berikutnya", "Move to Next Display", "次のディスプレイへ移動", "다음 모니터로 이동"), action: #selector(menuNextScreen), keyEquivalent: "")
        nextMon.target = self
        posSub.addItem(nextMon)

        posItem.submenu = posSub
        menu.addItem(posItem)

        let hideItem = NSMenuItem(
            title: L("• Sembunyikan Notch", "• Hide Notch", "• ノッチを隠す", "• 노치 숨기기"),
            action: #selector(menuToggleHide),
            keyEquivalent: ""
        )
        hideItem.target = self
        hideItem.state = isHiddenToMenuBar ? .on : .off
        menu.addItem(hideItem)

        let otaLabel = otaUpdateAvailable
            ? L("♥ Update Baru v\(otaLatestVersion) Tersedia! (Klik Install OTA)",
                "♥ New Update v\(otaLatestVersion) Available! (Click to OTA Update)",
                "♥ 新バージョン v\(otaLatestVersion) あり！(クリックでOTA更新)",
                "♥ 새 버전 v\(otaLatestVersion) 출시! (클릭하여 OTA 업데이트)")
            : L("• Cek Update OTA GitHub (v\(AppVersionString))",
                "• Check GitHub OTA Update (v\(AppVersionString))",
                "• GitHub OTAアップデート確認 (v\(AppVersionString))",
                "• GitHub OTA 업데이트 확인 (v\(AppVersionString))")
        let otaItem = NSMenuItem(title: otaLabel, action: #selector(menuTriggerOta), keyEquivalent: "")
        otaItem.target = self
        menu.addItem(otaItem)

        menu.addItem(NSMenuItem.separator())

        let quitItem = NSMenuItem(
            title: L("× Keluar (Quit)", "× Quit MochiNotch", "× 終了 (Quit)", "× 종료 (Quit)"),
            action: #selector(menuQuit),
            keyEquivalent: "q"
        )
        quitItem.target = self
        menu.addItem(quitItem)

        return menu
    }

    @objc private func menuToggleExpand() {
        if isHiddenToMenuBar {
            isHiddenToMenuBar = false
            panel.orderFrontRegardless()
        }
        isExpanded.toggle()
        triggerPetBounce(0.28)
    }

    @objc private func menuTogglePin() {
        isPinned.toggle()
        if isPinned { isExpanded = true }
        rebuildStatusMenu()
    }

    @objc private func menuSelectLang(_ sender: NSMenuItem) {
        switchLanguage(sender.tag)
    }

    @objc private func menuSelectPet(_ sender: NSMenuItem) {
        switchMascot(sender.tag)
    }

    @objc private func menuSelectTheme(_ sender: NSMenuItem) {
        themeIndex = max(0, min(themes.count - 1, sender.tag))
        saveSettings()
        rebuildStatusMenu()
        spawnSparkles(6)
    }

    @objc private func menuToggleMiniLyrics() {
        showCompactLyrics.toggle()
        saveSettings()
        rebuildStatusMenu()
    }

    @objc private func menuToggleRomaLyrics() {
        preferRomanizedLyrics.toggle()
        saveSettings()
        rebuildStatusMenu()
    }

    @objc private func menuPreviewHwAnim(_ sender: NSMenuItem) {
        let isCriticalPreview = (sender.tag == HardwareEventKind.batteryLow.rawValue + 100)
        guard let kind = HardwareEventKind(rawValue: isCriticalPreview ? HardwareEventKind.batteryLow.rawValue : sender.tag) else { return }
        let detail: String
        switch kind {
        case .chargerPlugged, .chargerUnplugged: detail = "\(batteryPercent)%"
        case .batteryLow: detail = isCriticalPreview ? "10" : "20"
        case .wifiConnected: detail = "Wi-Fi 5G"
        case .bluetoothConnected, .bluetoothDisconnected: detail = "AirPods"
        default: detail = ""
        }
        isHiddenToMenuBar = false
        panel.orderFrontRegardless()
        triggerHardwareEventToast(kind: kind, detail: detail)
    }

    @objc private func menuResetPosition() {
        horizontalOffset = 0
        positionOnScreen()
        saveSettings()
    }

    @objc private func menuNextScreen() {
        let count = max(1, NSScreen.screens.count)
        screenIndex = (screenIndex + 1) % count
        positionOnScreen()
        saveSettings()
    }

    @objc private func menuToggleLoginItem() {
        setLaunchAgentEnabled(!autoRunAtLogin)
        rebuildStatusMenu()
        spawnSparkles(4)
        triggerPetBounce(0.22)
        setSpeech(autoRunAtLogin
            ? L("Siap! MochiNotch akan jalan otomatis saat Mac nyala~ (^ω^) ♥",
                "Got it! MochiNotch will auto-start with macOS~ (^ω^) ♥",
                "了解！Mac起動時に自動で起動するよ~ (^ω^) ♥",
                "알겠어요! Mac 시작 시 자동으로 실행될게요~ (^ω^) ♥")
            : L("Oke~ auto-run saat Mac nyala dimatikan ya (•ω•)",
                "Okay~ macOS login auto-run turned off (•ω•)",
                "了解〜Macの自動起動をオフにしたよ (•ω•)",
                "알겠어요~ Mac 자동 실행을 껐어요 (•ω•)"))
    }

    @objc private func menuToggleHide() {
        isHiddenToMenuBar.toggle()
        if isHiddenToMenuBar {
            panel.orderOut(nil)
        } else {
            panel.orderFrontRegardless()
        }
        rebuildStatusMenu()
    }

    @objc private func menuTriggerOta() {
        isHiddenToMenuBar = false
        panel.orderFrontRegardless()
        isExpanded = true
        activeTab = .system
        if otaUpdateAvailable {
            startOtaDownloadAndApply()
        } else {
            triggerManualOtaCheck()
        }
    }

    @objc private func menuQuit() {
        stoppingBg = true
        saveSettings()
        NSApp.terminate(nil)
    }

    // MARK: - macOS LaunchAgent (Auto-Start at Login)
    private func launchAgentPlistURL() -> URL {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return home.appendingPathComponent("Library/LaunchAgents/com.jovan.mochinotch.plist")
    }

    private func isLaunchAgentInstalled() -> Bool {
        return FileManager.default.fileExists(atPath: launchAgentPlistURL().path)
    }

    private func isPersistentAppLocation(_ execPath: String) -> Bool {
        if execPath.hasPrefix("/Volumes/") { return false }
        if execPath.contains("/AppTranslocation/") { return false }
        if execPath.hasPrefix("/private/var/folders/") || execPath.hasPrefix("/var/folders/") { return false }
        return true
    }

    private func syncLaunchAgent() {
        let plistURL = launchAgentPlistURL()
        if !autoRunAtLogin {
            try? FileManager.default.removeItem(at: plistURL)
            return
        }
        guard let execPath = Bundle.main.executablePath else { return }
        guard isPersistentAppLocation(execPath) else { return }
        let dir = plistURL.deletingLastPathComponent()
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let escapedExec = execPath
            .replacingOccurrences(of: "&", with: "&amp;")
            .replacingOccurrences(of: "<", with: "&lt;")
            .replacingOccurrences(of: ">", with: "&gt;")
        let plist = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
            <key>Label</key>
            <string>com.jovan.mochinotch</string>
            <key>ProgramArguments</key>
            <array>
                <string>\(escapedExec)</string>
            </array>
            <key>RunAtLoad</key>
            <true/>
            <key>ProcessType</key>
            <string>Interactive</string>
        </dict>
        </plist>
        """
        try? plist.write(to: plistURL, atomically: true, encoding: .utf8)
    }

    private func setLaunchAgentEnabled(_ enabled: Bool) {
        autoRunAtLogin = enabled
        syncLaunchAgent()
        saveSettings()
    }

    // MARK: - Persistent Settings (UserDefaults)
    private func loadSettings() {
        let d = UserDefaults.standard
        if d.object(forKey: "Language") != nil {
            langIndex = max(0, min(3, d.integer(forKey: "Language")))
        } else {
            let pref = Locale.preferredLanguages.first?.lowercased() ?? "id"
            if pref.hasPrefix("ja") { langIndex = 2 }
            else if pref.hasPrefix("ko") { langIndex = 3 }
            else if pref.hasPrefix("en") { langIndex = 1 }
            else { langIndex = 0 }
        }
        themeIndex = max(0, min(themes.count - 1, d.integer(forKey: "Theme")))
        mascotIndex = max(0, min(3, d.integer(forKey: "Mascot")))
        horizontalOffset = CGFloat(d.double(forKey: "HorizontalOffset"))
        screenIndex = max(0, d.integer(forKey: "ScreenIndex"))
        if d.object(forKey: "AffectionLevel") != nil {
            affectionLevel = max(1, min(99, d.integer(forKey: "AffectionLevel")))
        }
        if d.object(forKey: "AffectionPoints") != nil {
            affectionPoints = max(0, min(99, d.integer(forKey: "AffectionPoints")))
        }
        if d.object(forKey: "ShowCompactLyrics") != nil {
            showCompactLyrics = d.bool(forKey: "ShowCompactLyrics")
        }
        if d.object(forKey: "PreferRomanizedLyrics") != nil {
            preferRomanizedLyrics = d.bool(forKey: "PreferRomanizedLyrics")
        }
        if d.object(forKey: "AutoStartEnabled") != nil {
            autoRunAtLogin = d.bool(forKey: "AutoStartEnabled")
        } else {
            autoRunAtLogin = true
        }
    }

    private func saveSettings() {
        let d = UserDefaults.standard
        d.set(langIndex, forKey: "Language")
        d.set(themeIndex, forKey: "Theme")
        d.set(mascotIndex, forKey: "Mascot")
        d.set(Double(horizontalOffset), forKey: "HorizontalOffset")
        d.set(screenIndex, forKey: "ScreenIndex")
        d.set(affectionLevel, forKey: "AffectionLevel")
        d.set(affectionPoints, forKey: "AffectionPoints")
        d.set(showCompactLyrics, forKey: "ShowCompactLyrics")
        d.set(preferRomanizedLyrics, forKey: "PreferRomanizedLyrics")
        d.set(autoRunAtLogin, forKey: "AutoStartEnabled")
    }

    // MARK: - Global Drag & Click-Outside Monitors (Finder File/Folder Proximity Auto-Open!)
    private func setupGlobalMonitors() {
        globalDragMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDragged]) { [weak self] _ in
            self?.checkGlobalFinderFileDrag()
        }
        globalUpMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseUp]) { [weak self] _ in
            guard let self = self else { return }
            if self.autoExpandedByDragApproach && !self.isDragOverShelf {
                self.autoExpandedByDragApproach = false
                self.incomingPreviewItems.removeAll()
                self.incomingTotalCount = 0
                if !self.isPinned && !self.isCursorInsideActiveNotch() {
                    self.isExpanded = false
                }
            }
        }
        globalClickOutsideMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
            guard let self = self else { return }
            if self.isExpanded && !self.isPinned && !self.isPerformingFileDragOut && !self.isShowingCalendarDialog && !self.isCursorInsideActiveNotch() {
                self.isExpanded = false
            }
        }
    }

    private func checkGlobalFinderFileDrag() {
        guard !isHiddenToMenuBar && !isPerformingFileDragOut && !isDraggingNotchPos else { return }
        let pb = NSPasteboard(name: .drag)
        guard let types = pb.types, types.contains(.fileURL) else { return }

        let mouseScreen = NSEvent.mouseLocation
        let panelFrame = panel.frame
        let approachRect = NSRect(
            x: panelFrame.midX - 248,
            y: panelFrame.maxY - 244,
            width: 496,
            height: 248
        )

        if approachRect.contains(mouseScreen) {
            panel.ignoresMouseEvents = false
            if !isExpanded || activeTab != .files {
                isExpanded = true
                activeTab = .files
                autoExpandedByDragApproach = true
                triggerPetBounce(0.24)
            }
            if pb.changeCount != lastObservedDragChangeCount || incomingPreviewItems.isEmpty {
                lastObservedDragChangeCount = pb.changeCount
                if let urls = pb.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL], !urls.isEmpty {
                    populateIncomingPreview(urls: urls)
                }
            }
        } else if autoExpandedByDragApproach && !isDragOverShelf {
            let farRect = approachRect.insetBy(dx: -36, dy: -36)
            if !farRect.contains(mouseScreen) && !isPinned {
                autoExpandedByDragApproach = false
                isExpanded = false
                incomingPreviewItems.removeAll()
                incomingTotalCount = 0
            }
        }
    }

    private func screenToFlippedLocal(_ screenPt: NSPoint) -> CGPoint {
        let pf = panel.frame
        return CGPoint(x: screenPt.x - pf.minX, y: pf.maxY - screenPt.y)
    }

    private func isCursorInsideActiveNotch() -> Bool {
        let local = screenToFlippedLocal(NSEvent.mouseLocation)
        let cx = canvasW * 0.5
        return local.x >= cx - curW * 0.5 - 10 &&
               local.x <= cx + curW * 0.5 + 10 &&
               local.y >= -4 &&
               local.y <= curH + 8
    }

    // MARK: - 60 FPS Spring & State Loop
    private func onFrameTick() {
        guard !isHiddenToMenuBar else { return }
        let dt: CGFloat = 1.0 / 60.0
        animTime += dt

        if let msg = pendingSpeechFromBg {
            pendingSpeechFromBg = nil
            triggerPetBounce(0.26)
            spawnSparkles(6)
            setSpeech(msg)
        }
        if pendingMenuRebuildFromBg {
            pendingMenuRebuildFromBg = false
            rebuildStatusMenu()
        }
        if let wAlert = pendingWeatherAlertDetail {
            pendingWeatherAlertDetail = nil
            enqueueHardwareEvent(.weatherAlert, detail: wAlert)
            sendMacNotification(
                title: L("MochiNotch • Info Cuaca", "MochiNotch • Weather Info", "MochiNotch • 天気情報", "MochiNotch • 날씨 정보"),
                body: wAlert
            )
        }
        if let bAlert = pendingLowBatteryDetail {
            pendingLowBatteryDetail = nil
            enqueueHardwareEvent(.batteryLow, detail: bAlert.hasPrefix("Baterai kritis") || bAlert.hasPrefix("Critical") || bAlert.hasPrefix("バッテリー残量わずか") || bAlert.hasPrefix("배터리 매우") ? "10" : "20")
            sendMacNotification(
                title: L("MochiNotch • Baterai Lemah", "MochiNotch • Low Battery", "MochiNotch • バッテリー残量低下", "MochiNotch • 배터리 부족"),
                body: bAlert
            )
        }

        // Dequeue Hardware Status Events (Charging Plug/Unplug, Wi-Fi Connect/Disconnect, Bluetooth Connect/Disconnect)
        var nextHw: (HardwareEventKind, String)? = nil
        hwEventLock.lock()
        if !pendingHwEvents.isEmpty && hwEventTimer <= hwEventDurationSec - 0.65 {
            nextHw = pendingHwEvents.removeFirst()
        }
        hwEventLock.unlock()
        if let (k, det) = nextHw {
            triggerHardwareEventToast(kind: k, detail: det)
        }
        if hwEventTimer > 0 {
            hwEventTimer = max(0, hwEventTimer - dt)
            hwEventElapsed += dt
        }

        if animTime > 2.2 && Date().timeIntervalSince(lastCalendarCheckDate) >= 10.0 {
            lastCalendarCheckDate = Date()
            checkCalendarNotifications()
        }

        let mouseScreen = NSEvent.mouseLocation
        localMouse = screenToFlippedLocal(mouseScreen)
        let inside = isCursorInsideActiveNotch()

        // Dynamic click-through outside the active notch silhouette!
        let shouldAcceptMouse = inside || isDragOverShelf || autoExpandedByDragApproach
        if panel.ignoresMouseEvents == shouldAcceptMouse {
            panel.ignoresMouseEvents = !shouldAcceptMouse
        }

        if inside {
            if !isHovering { idleSeconds = 0 }
            isHovering = true
            updateHoveredZone(at: localMouse)
        } else {
            isHovering = false
            hoveredZoneId = nil
        }

        if !isHovering && !isExpanded {
            idleSeconds += dt
        }

        // Announce newly playing track
        mediaLock.lock()
        let curTitle = nowPlayingTitle
        let curArtist = nowPlayingArtist
        let playingNow = nowPlayingActive
        mediaLock.unlock()

        if !curTitle.isEmpty && playingNow && curTitle != lastAnnouncedTrack {
            lastAnnouncedTrack = curTitle
            triggerPetBounce(0.18)
            let disp = curArtist.isEmpty ? curTitle : "\(curArtist) - \(curTitle)"
            setSpeech(L("♪ Diputar: ", "♪ Playing: ", "♪ 再生中: ", "♪ 재생 중: ") + disp)
        } else if curTitle.isEmpty {
            lastAnnouncedTrack = ""
        }

        // Dynamic Island tab morph state: catches every activeTab change (tab bar, goto lyrics, pomodoro finish, file drop, calendar reminder...)
        if activeTab != displayedTab {
            outgoingTab = displayedTab
            tabTransitionDir = (activeTab.rawValue > displayedTab.rawValue) ? 1 : -1
            displayedTab = activeTab
            tabTransitionT = 0
        }
        if tabTransitionT < 1 {
            tabTransitionT = min(1, tabTransitionT + dt / tabTransitionDurationSec)
            if tabTransitionT >= 1 { outgoingTab = nil }
        }

        // Compute target notch dimensions (MacBook physical notch aware!)
        let minNotchW = max(236, hardwareNotchWidth + 68)
        let targetW: CGFloat
        let targetH: CGFloat
        if isExpanded {
            targetW = 456
            targetH = 232
        } else if hwEventTimer > 0 {
            targetW = max(384, minNotchW + 124)
            targetH = 55
        } else if isHovering {
            targetW = max(316, minNotchW + 46)
            targetH = 54
        } else {
            if hasActiveCompactMiniLyric() && !pomoRunning {
                targetW = max(374, minNotchW + 110)
            } else if pomoRunning || !droppedFiles.isEmpty {
                targetW = max(268, minNotchW + 24)
            } else {
                targetW = minNotchW
            }
            targetH = 50 // v1.12.6: room for date line under the clock (was 38)
        }

        let stiffness: CGFloat = autoExpandedByDragApproach ? 0.34 : ((hwEventTimer > 0 && !isExpanded) ? 0.27 : (isExpanded ? 0.20 : 0.22))
        let damping: CGFloat = autoExpandedByDragApproach ? 0.70 : ((hwEventTimer > 0 && !isExpanded) ? 0.72 : (isExpanded ? 0.72 : 0.74))
        velW = (velW + (targetW - curW) * stiffness) * damping
        velH = (velH + (targetH - curH) * stiffness) * damping
        curW += velW
        curH += velH

        expandBlend = max(0, min(1, (curH - 56) / 155))

        // Sliding tab-pill indicator: exponential glide toward the selected tab (monotonic approach, settles ~0.3s, NO bounce/overshoot)
        do {
            let pLeft = canvasW * 0.5 - curW * 0.5 + 16
            let pGap: CGFloat = 3.5
            let pTabW = ((curW - 32) - pGap * 5) / 6
            let goalX = pLeft + CGFloat(activeTab.rawValue) * (pTabW + pGap)
            if tabPillX < 0 || expandBlend < 0.05 {
                tabPillX = goalX
                tabPillW = pTabW
                tabPillVelX = 0
                tabPillVelW = 0
            } else {
                tabPillVelX = (goalX - tabPillX) * 0.22
                tabPillX += tabPillVelX
                tabPillVelW = (pTabW - tabPillW) * 0.22
                tabPillW += tabPillVelW
            }
        }

        petSquashVel = (petSquashVel + (0 - petSquash) * 0.28) * 0.78
        petSquash += petSquashVel

        blinkTimer -= dt
        if blinkTimer <= 0 {
            blinkProgress = 0.18
            blinkTimer = 2.4 + CGFloat.random(in: 0...3.4)
        }
        if blinkProgress > 0 { blinkProgress = max(0, blinkProgress - dt) }
        if happyTimer > 0 { happyTimer = max(0, happyTimer - dt) }
        if snackAnimTimer > 0 { snackAnimTimer = max(0, snackAnimTimer - dt) }

        // Waveform & spinning vinyl strictly follow actual playback state
        let wantWave = playingNow && !visualizerCalmMode
        let targetAudio: CGFloat = wantWave ? (0.58 + 0.35 * abs(sin(animTime * 3.1))) : 0.0
        let lerpAmt: CGFloat = (targetAudio > smoothAudioLevel) ? 0.32 : 0.16
        smoothAudioLevel += (targetAudio - smoothAudioLevel) * lerpAmt
        if smoothAudioLevel < 0.005 { smoothAudioLevel = 0 }
        if smoothAudioLevel > 0.02 {
            vinylAngle = (vinylAngle + dt * 95 * min(1.0, smoothAudioLevel * 1.3))
                .truncatingRemainder(dividingBy: 360)
        }

        updateActiveSyncedLyricFrame(dt: dt)

        // Floating particles
        for i in stride(from: particles.count - 1, through: 0, by: -1) {
            let p = particles[i]
            p.life += dt
            p.x += p.vx * dt
            p.y += p.vy * dt
            p.vy *= 0.97
            if p.life >= p.maxLife {
                particles.remove(at: i)
            }
        }

        // Bound particle RAM: hearts/sparkles self-expire, this is just a hard safety cap
        if particles.count > 90 { particles.removeFirst(particles.count - 90) }

        if !isExpanded && !pomoRunning && idleSeconds > 45 && Double.random(in: 0...1) < 0.014 {
            let petX = canvasW * 0.5 - curW * 0.5 + 36
            particles.append(FloatingParticle(
                x: petX + 10, y: 16, vx: 8, vy: -14,
                maxLife: 1.6, symbol: "z", color: themes[themeIndex].accent, size: 9
            ))
        }

        // Pomodoro countdown
        if pomoRunning {
            let now = Date()
            let diff = Int(now.timeIntervalSince(lastPomoTick))
            if diff >= 1 {
                lastPomoTick = lastPomoTick.addingTimeInterval(TimeInterval(diff))
                pomoRemainSec = max(0, pomoRemainSec - diff)
                if pomoRemainSec == 0 {
                    pomoRunning = false
                    isExpanded = true
                    activeTab = .focus
                    happyTimer = 3.0
                    triggerPetBounce(0.5)
                    spawnHearts(14)
                    setSpeech(L(
                        "Yeay!! Waktu \(pomoLabel) selesai! Istirahat dulu yaa~ (^ω^) ♥♥",
                        "Yay!! \(pomoLabel) timer finished! Take a nice break~ (^ω^) ♥♥",
                        "やったー！ \(pomoLabel) タイマー終了！少し休んでね~ (^ω^) ♥♥",
                        "야호!! \(pomoLabel) 타이머 완료! 잠깐 푹 쉬어요~ (^ω^) ♥♥"
                    ))
                    NSSound.beep()
                }
            }
        }

        if Date().timeIntervalSince(lastStatsSample) >= 2.0 {
            sampleSystemStats()
        }

        // v1.12.4: tab transitions render at FULL 60 FPS again. The v1.12.3 30 FPS cap felt laggy/heavy
        // (33ms frame steps are visibly choppy); the cost difference is only during the ~0.42s morph,
        // and RAM is identical either way (same canvas). Easing/duration from v1.12.3 stay.
        canvasView.needsDisplay = true
    }

    private func updateHoveredZone(at pt: CGPoint) {
        hoveredZoneId = nil
        for z in hitZones.reversed() {
            if z.rect.contains(pt) {
                hoveredZoneId = z.id
                break
            }
        }
    }

    // MARK: - Mouse & Interaction Handlers
    func handleMouseDown(at pt: CGPoint, event: NSEvent, in view: NSView) {
        idleSeconds = 0
        if autoExpandedByDragApproach || isDragOverShelf {
            autoExpandedByDragApproach = false
            isDragOverShelf = false
            incomingPreviewItems.removeAll()
            incomingTotalCount = 0
        }

        if event.modifierFlags.contains(.option) {
            isDraggingNotchPos = true
            dragStartScreenX = NSEvent.mouseLocation.x
            dragStartOffset = horizontalOffset
            return
        }

        if !isExpanded {
            isExpanded = true
            triggerPetBounce(0.32)
            return
        }

        updateHoveredZone(at: pt)
        guard let zid = hoveredZoneId else { return }

        if zid == "shelf_drag_all" || zid.hasPrefix("shelf_item_") {
            pendingDragZoneId = zid
            pendingDragStartPt = pt
            return
        }

        handleZoneClick(zid)
    }

    func handleMouseDragged(at pt: CGPoint, event: NSEvent, in view: NotchCanvasView) {
        if isDraggingNotchPos {
            let curScreenX = NSEvent.mouseLocation.x
            horizontalOffset = dragStartOffset + (curScreenX - dragStartScreenX)
            positionOnScreen()
            return
        }

        if let dragId = pendingDragZoneId {
            let dx = pt.x - pendingDragStartPt.x
            let dy = pt.y - pendingDragStartPt.y
            if (dx * dx + dy * dy) >= 25 {
                pendingDragZoneId = nil
                startShelfDragOut(zoneId: dragId, event: event, in: view)
            }
        }
    }

    func handleMouseUp(at pt: CGPoint, event: NSEvent) {
        if isDraggingNotchPos {
            isDraggingNotchPos = false
            saveSettings()
        }
        if let clickId = pendingDragZoneId {
            pendingDragZoneId = nil
            if clickId == "shelf_drag_all" {
                setSpeech(L(
                    "Tahan & tarik tombol ini ke aplikasi tujuan yaa~ ♥",
                    "Hold & drag this button into your target app~ ♥",
                    "このボタンを押したまま目的のアプリへドラッグしてね~ ♥",
                    "이 버튼을 누른 채로 원하는 앱으로 드래그하세요~ ♥"
                ))
            } else if clickId.hasPrefix("shelf_item_"),
                      let idx = Int(clickId.dropFirst("shelf_item_".count)),
                      idx >= 0 && idx < droppedFiles.count {
                NSWorkspace.shared.activateFileViewerSelecting([droppedFiles[idx].url])
            }
        }
    }

    func handleScrollWheel(deltaY: CGFloat) {
        if isExpanded && activeTab == .files && droppedFiles.count > 4 {
            let totalRows = (droppedFiles.count + 1) / 2
            let maxRow = max(0, totalRows - 2)
            if deltaY > 0.5 { shelfScrollRow = max(0, shelfScrollRow - 1) }
            else if deltaY < -0.5 { shelfScrollRow = min(maxRow, shelfScrollRow + 1) }
        } else if isExpanded && activeTab == .calendar {
            let dayList = activitiesForDate(calSelectedDate)
            if dayList.count > 3 {
                let maxScroll = dayList.count - 3
                if deltaY > 0.5 { calListScroll = max(0, calListScroll - 1) }
                else if deltaY < -0.5 { calListScroll = min(maxScroll, calListScroll + 1) }
            }
        }
    }

    private func handleZoneClick(_ id: String) {
        switch id {
        case "pet":
            petMascot()
        case "speech":
            if hwEventTimer > 0 && activeHwEventKind == .calendarReminder {
                activeTab = .calendar
                calSelectedDate = Calendar.current.startOfDay(for: Date())
                calDisplayMonth = Calendar.current.date(from: Calendar.current.dateComponents([.year, .month], from: Date())) ?? Date()
                calListScroll = 0
            } else {
                setSpeech(randomCuteQuote())
                triggerPetBounce(0.20)
            }
        case "btn_lang":
            switchLanguage(langIndex + 1)
        case "btn_ota":
            if otaUpdateAvailable { startOtaDownloadAndApply() }
            else { triggerManualOtaCheck() }
        case "btn_pet_switch":
            switchMascot(mascotIndex + 1)
        case "btn_theme":
            themeIndex = (themeIndex + 1) % themes.count
            saveSettings()
            rebuildStatusMenu()
            setSpeech(L(
                "Ganti baju tema \(themes[themeIndex].name)~ ♥",
                "Switched theme to \(themes[themeIndex].name)~ ♥",
                "テーマを \(themes[themeIndex].name) に変更したよ~ ♥",
                "테마를 \(themes[themeIndex].name)(으)로 바꿨어요~ ♥"
            ))
            spawnSparkles(7)
        case "btn_pin":
            isPinned.toggle()
            rebuildStatusMenu()
            setSpeech(isPinned
                ? L("Notch dikunci tetap terbuka yaa~ ♥", "Notch pinned open~ ♥", "ノッチを開いたまま固定したよ~ ♥", "노치를 열린 상태로 고정했어요~ ♥")
                : L("Pin dilepas, klik luar buat nutup~ ♪", "Unpinned! Click outside to collapse~ ♪", "ピン解除！外側クリックで閉じるよ~ ♪", "고정 해제! 바깥을 클릭하면 접혀요~ ♪"))
        case "btn_close":
            isPinned = false
            isExpanded = false
        case "tab_0": activeTab = .music
        case "tab_1": activeTab = .lyrics
        case "tab_2": activeTab = .files
        case "tab_3": activeTab = .focus
        case "tab_4": activeTab = .calendar
        case "tab_5":
            activeTab = .system
            sampleSystemStats()
        case "cal_prev_month":
            calDisplayMonth = Calendar.current.date(byAdding: .month, value: -1, to: calDisplayMonth) ?? calDisplayMonth
        case "cal_next_month":
            calDisplayMonth = Calendar.current.date(byAdding: .month, value: 1, to: calDisplayMonth) ?? calDisplayMonth
        case "cal_today":
            calSelectedDate = Calendar.current.startOfDay(for: Date())
            calDisplayMonth = Calendar.current.date(from: Calendar.current.dateComponents([.year, .month], from: Date())) ?? Date()
            calListScroll = 0
        case "cal_add":
            openAddActivityDialog()
        case "cal_scroll_up":
            if calListScroll > 0 { calListScroll -= 1 }
        case "cal_scroll_down":
            calListScroll += 1
        case "goto_lyrics":
            activeTab = .lyrics
            triggerPetBounce(0.18)
        case "lyric_minus":
            lyricOffsetSec = max(-30.0, ((lyricOffsetSec - 0.5) * 10.0).rounded() / 10.0)
            setSpeech(L(
                "Sinkron lirik digeser \(formatSignedOffset(lyricOffsetSec))~ ♫",
                "Lyric sync shifted \(formatSignedOffset(lyricOffsetSec))~ ♫",
                "歌詞タイミングを \(formatSignedOffset(lyricOffsetSec)) に調整~ ♫",
                "가사 싱크 \(formatSignedOffset(lyricOffsetSec)) 조절~ ♫"
            ))
        case "lyric_plus":
            lyricOffsetSec = min(30.0, ((lyricOffsetSec + 0.5) * 10.0).rounded() / 10.0)
            setSpeech(L(
                "Sinkron lirik digeser \(formatSignedOffset(lyricOffsetSec))~ ♫",
                "Lyric sync shifted \(formatSignedOffset(lyricOffsetSec))~ ♫",
                "歌詞タイミングを \(formatSignedOffset(lyricOffsetSec)) に調整~ ♫",
                "가사 싱크 \(formatSignedOffset(lyricOffsetSec)) 조절~ ♫"
            ))
        case "lyric_reset":
            lyricOffsetSec = 0.0
            setSpeech(L("Offset lirik di-reset ke 0.0s~ ♪", "Lyric offset reset to 0.0s~ ♪", "歌詞オフセットをリセットしたよ~ ♪", "가사 싱크 초기화 완료~ ♪"))
        case "lyric_mini_toggle":
            showCompactLyrics.toggle()
            saveSettings()
            rebuildStatusMenu()
        case "lyric_roma_toggle":
            preferRomanizedLyrics.toggle()
            saveSettings()
            rebuildStatusMenu()
        case "weather_refresh":
            triggerWeatherRefresh()
        case "lyric_retry":
            mediaLock.lock()
            let t = nowPlayingTitle
            let a = nowPlayingArtist
            mediaLock.unlock()
            if !t.isEmpty {
                let (_, dur) = currentPlaybackPosition()
                ensureLyricsForTrack(rawTitle: t, rawArtist: a, durationSec: dur, forceRefetch: true)
            }
        case "shelf_add":
            openAddFilesPanel()
        case "shelf_copy":
            copyShelfFilesToPasteboard()
        case "shelf_clear":
            droppedFiles.removeAll()
            shelfScrollRow = 0
            setSpeech(L("Kantong file sementara sudah dikosongkan~ ♪", "Temporary file shelf cleared~ ♪", "一時ポケットを空にしたよ~ ♪", "임시 보관함을 비웠어요~ ♪"))
        case "shelf_prev_page":
            if shelfScrollRow > 0 { shelfScrollRow -= 1 }
        case "shelf_next_page":
            let maxR = max(0, ((droppedFiles.count + 1) / 2) - 2)
            if shelfScrollRow < maxR { shelfScrollRow += 1 }
        case "media_prev":
            sendMacMediaCommand("prev")
            setSpeech(L("Putar lagu sebelumnya~ ♪", "Previous track~ ♪", "前の曲へ戻るよ~ ♪", "이전 곡 재생~ ♪"))
        case "media_play":
            mediaLock.lock()
            let wasPlaying = nowPlayingActive
            mediaLock.unlock()
            sendMacMediaCommand("playpause")
            triggerPetBounce(0.24)
            setSpeech(wasPlaying
                ? L("Media dijeda dulu yaa~ ♪", "Media paused~ ♪", "メディアを一時停止したよ~ ♪", "미디어를 일시정지했어요~ ♪")
                : L("Asyik! Putar media~ ♫", "Yay! Playing media~ ♫", "わーい！メディア再生~ ♫", "신난다! 미디어 재생~ ♫"))
        case "media_next":
            sendMacMediaCommand("next")
            setSpeech(L("Lanjut lagu berikutnya~ ♪", "Skipping to next track~ ♪", "次の曲へスキップ~ ♪", "다음 곡으로 넘어가요~ ♪"))
        case "vol_down":
            sendMacMediaCommand("voldown")
            triggerPetBounce(0.14)
        case "vol_up":
            sendMacMediaCommand("volup")
            triggerPetBounce(0.14)
        case "vinyl":
            visualizerCalmMode.toggle()
        case "snack_berry":
            feedMascot(0)
        case "snack_mochi":
            feedMascot(1)
        case "pomo_toggle":
            pomoRunning.toggle()
            lastPomoTick = Date()
            triggerPetBounce(0.25)
        case "pomo_reset":
            pomoRunning = false
            pomoRemainSec = pomoTotalSec
        case "pomo_25":
            pomoRunning = false; pomoTotalSec = 25 * 60; pomoRemainSec = pomoTotalSec; pomoLabel = "25m"
        case "pomo_15":
            pomoRunning = false; pomoTotalSec = 15 * 60; pomoRemainSec = pomoTotalSec; pomoLabel = "15m"
        case "pomo_5":
            pomoRunning = false; pomoTotalSec = 5 * 60; pomoRemainSec = pomoTotalSec; pomoLabel = "5m"
        default:
            if id.hasPrefix("shelf_rm_"),
               let idx = Int(id.dropFirst("shelf_rm_".count)),
               idx >= 0 && idx < droppedFiles.count {
                droppedFiles.remove(at: idx)
                let maxR = max(0, ((droppedFiles.count + 1) / 2) - 2)
                if shelfScrollRow > maxR { shelfScrollRow = maxR }
            } else if id.hasPrefix("cal_day_") {
                let iso = String(id.dropFirst("cal_day_".count))
                let df = DateFormatter()
                df.locale = Locale(identifier: "en_US_POSIX")
                df.dateFormat = "yyyy-MM-dd"
                if let picked = df.date(from: iso) {
                    calSelectedDate = Calendar.current.startOfDay(for: picked)
                    calDisplayMonth = Calendar.current.date(from: Calendar.current.dateComponents([.year, .month], from: picked)) ?? calDisplayMonth
                    calListScroll = 0
                }
            } else if id.hasPrefix("cal_toggle_") {
                let actId = String(id.dropFirst("cal_toggle_".count))
                toggleCalendarActivityDone(actId)
            } else if id.hasPrefix("cal_del_") {
                let actId = String(id.dropFirst("cal_del_".count))
                deleteCalendarActivity(actId)
            }
        }
    }

    // MARK: - Pet & Mascot Helpers
    private func switchLanguage(_ newLang: Int) {
        langIndex = ((newLang % 4) + 4) % 4
        saveSettings()
        rebuildStatusMenu()
        spawnSparkles(6)
        triggerPetBounce(0.28)
        setSpeech(L(
            "Bahasa diganti ke Bahasa Indonesia~ (^ω^) ♥",
            "Language switched to English~ (^ω^) ♥",
            "日本語に切り替えたよ~ (^ω^) ♥",
            "한국어로 변경했어요~ (^ω^) ♥"
        ))
    }

    private func switchMascot(_ idx: Int) {
        mascotIndex = ((idx % 4) + 4) % 4
        saveSettings()
        rebuildStatusMenu()
        triggerPetBounce(0.35)
        spawnHearts(6)
    }

    private func petMascot() {
        happyTimer = 1.6
        triggerPetBounce(0.38)
        gainAffection(4)
        spawnHearts(6)
        setSpeech(L(
            "Hehe~ elusannya hangat banget! (^ω^) ♥",
            "Hehe~ headpats feel so cozy! (^ω^) ♥",
            "えへへ〜なでなで気持ちいいな！ (^ω^) ♥",
            "헤헤~ 쓰다듬어 주니까 너무 좋아요! (^ω^) ♥"
        ))
    }

    private func feedMascot(_ type: Int) {
        snackType = type
        snackAnimTimer = 1.25
        happyTimer = 2.0
        triggerPetBounce(0.42)
        gainAffection(8)
        spawnHearts(8)
        setSpeech(type == 0
            ? L("Nyam nyam! Stroberinya manis segar~ ♥", "Yum yum! Fresh sweet strawberry~ ♥", "もぐもぐ！いちご甘くておいしい~ ♥", "냠냠! 딸기가 정말 달콤해요~ ♥")
            : L("Mochi dango kenyal kesukaanku! Makasih yaa~ ♥", "Chewy dango mochi is my favorite! Thank you~ ♥", "もちもち団子だいすき！ありがとう~ ♥", "쫄깃한 당고 모찌 최고! 고마워요~ ♥"))
    }

    private func gainAffection(_ pts: Int) {
        affectionPoints += pts
        if affectionPoints >= 100 {
            affectionPoints -= 100
            affectionLevel = min(99, affectionLevel + 1)
            spawnSparkles(10)
        }
        saveSettings()
    }

    func triggerPetBounce(_ amount: CGFloat) {
        petSquashVel += amount
    }

    func setSpeech(_ text: String) {
        speechText = text
    }

    func spawnHearts(_ count: Int) {
        let cx = canvasW * 0.5
        for _ in 0..<count {
            particles.append(FloatingParticle(
                x: cx + CGFloat.random(in: -90...90),
                y: isExpanded ? 54 : 20,
                vx: CGFloat.random(in: -26...26),
                vy: CGFloat.random(in: -44 ... -18),
                maxLife: CGFloat.random(in: 0.9...1.6),
                symbol: "♥",
                color: themes[themeIndex].accent,
                size: CGFloat.random(in: 9...13)
            ))
        }
    }

    func spawnSparkles(_ count: Int) {
        let cx = canvasW * 0.5
        for _ in 0..<count {
            particles.append(FloatingParticle(
                x: cx + CGFloat.random(in: -110...110),
                y: isExpanded ? 64 : 22,
                vx: CGFloat.random(in: -30...30),
                vy: CGFloat.random(in: -40 ... -14),
                maxLife: CGFloat.random(in: 0.8...1.4),
                symbol: "✦",
                color: themes[themeIndex].accent,
                size: CGFloat.random(in: 8...12)
            ))
        }
    }

    private func updateTimeGreeting() {
        let hr = Calendar.current.component(.hour, from: Date())
        if hr >= 23 || hr < 4 {
            speechText = L("Udah larut malam nih, jangan begadang terus yaa~ ♪", "It's late at night~ don't stay up too late! ♪", "もう夜遅いよ〜夜更かししすぎないでね♪", "밤이 늦었어요~ 너무 늦게까지 무리하지 마세요♪")
        } else if hr < 11 {
            speechText = L("Selamat pagi! Semangat mulai harinya yaa~ (^ω^) ♥", "Good morning! Have a wonderful day~ (^ω^) ♥", "おはよう！今日も元気にがんばろうね~ (^ω^) ♥", "좋은 아침이에요! 오늘도 힘차게 시작해요~ (^ω^) ♥")
        } else if hr < 18 {
            speechText = L("Semangat kerjanya di Mac hari ini yaa~ (^ω^) ♥", "Hope your work on Mac goes smoothly~ (^ω^) ♥", "今日もMacでのお仕事がんばってね~ (^ω^) ♥", "오늘도 Mac에서 화이팅이에요~ (^ω^) ♥")
        } else {
            speechText = L("Selamat malam! Santai dulu sambil dengerin lagu yuk~ ♫", "Good evening! Relax and enjoy some music~ ♫", "こんばんは！音楽を聴きながらゆっくりしよう~ ♫", "좋은 저녁이에요! 음악 들으며 편히 쉬어요~ ♫")
        }
    }

    private func randomCuteQuote() -> String {
        let quotes = [
            L("Semangat kerjanya hari ini yaa! (^ω^) ♥", "You're doing amazing today! (^ω^) ♥", "今日もお仕事がんばってね！ (^ω^) ♥", "오늘도 화이팅이에요! (^ω^) ♥"),
            L("Jangan lupa minum air putih dulu~ ♪", "Don't forget to drink some water~ ♪", "お水を飲むのも忘れないでね~ ♪", "물 한 잔 마시는 거 잊지 마세요~ ♪"),
            L("Istirahatin mata sebentar yuk! (^o^)", "Rest your eyes for a moment! (^o^)", "少し目を休めてリラックスしよう！ (^o^)", "잠깐 눈도 쉬어 주세요! (^o^)"),
            L("Elus kepala aku kalau lagi pusing~ (>ω<)", "Pet my head whenever you feel stressed~ (>ω<)", "疲れたら頭をなでてね~ (>ω<)", "힘들 땐 내 머리를 쓰다듬어 주세요~ (>ω<)")
        ]
        return quotes.randomElement() ?? quotes[0]
    }

    // MARK: - Temporary File & Folder Drop Shelf (macOS Finder Drag & Drop)
    func handleDragEntered(urls: [URL]) {
        guard !isPerformingFileDragOut else { return }
        isDragOverShelf = true
        isExpanded = true
        activeTab = .files
        triggerPetBounce(0.26)
        populateIncomingPreview(urls: urls)
    }

    func handleDragExited() {
        isDragOverShelf = false
        if !autoExpandedByDragApproach {
            incomingPreviewItems.removeAll()
            incomingTotalCount = 0
        }
    }

    func handleDragDropped(urls: [URL]) {
        isDragOverShelf = false
        autoExpandedByDragApproach = false
        incomingPreviewItems.removeAll()
        incomingTotalCount = 0
        guard !isPerformingFileDragOut else { return }

        let added = addDroppedURLs(urls)
        isExpanded = true
        activeTab = .files
        happyTimer = 1.6
        triggerPetBounce(0.36)
        spawnHearts(7)
        setSpeech(added > 0
            ? L("Asyik! \(droppedFiles.count) item tersimpan di kantong sementara~ ♥",
                "Yay! \(droppedFiles.count) items stored in temporary shelf~ ♥",
                "やった！ \(droppedFiles.count)個を一時ポケットに保存したよ~ ♥",
                "야호! \(droppedFiles.count)개 항목이 임시 보관함에 저장됐어요~ ♥")
            : L("File/folder ini sudah ada di kantong sementara yaa~ ♪",
                "This file/folder is already in your temporary shelf~ ♪",
                "このアイテムはもうポケットに入っているよ~ ♪",
                "이 항목은 이미 임시 보관함에 있어요~ ♪"))
    }

    private func populateIncomingPreview(urls: [URL]) {
        incomingPreviewItems.removeAll()
        incomingTotalCount = 0
        var firstName = ""
        var firstIsDir = false

        for u in urls {
            var isDir: ObjCBool = false
            guard FileManager.default.fileExists(atPath: u.path, isDirectory: &isDir) else { continue }
            incomingTotalCount += 1
            let name = u.lastPathComponent.isEmpty ? u.path : u.lastPathComponent
            if firstName.isEmpty {
                firstName = name
                firstIsDir = isDir.boolValue
            }
            if incomingPreviewItems.count < 4 {
                incomingPreviewItems.append(makeDroppedItem(from: u, isDir: isDir.boolValue))
            }
        }

        if incomingTotalCount == 1 {
            let kind = firstIsDir ? "Folder" : "File"
            setSpeech(L(
                "Terdeteksi \(kind): \"\(firstName)\" — Lepas buat simpan! ♥",
                "Detected \(kind): \"\(firstName)\" — Drop to save! ♥",
                "\(kind)検出: 「\(firstName)」 — 離して保存！ ♥",
                "\(kind) 감지됨: \"\(firstName)\" — 놓아서 저장! ♥"
            ))
        } else if incomingTotalCount > 1 {
            setSpeech(L(
                "Terdeteksi \(incomingTotalCount) item (\"\(firstName)\" +\(incomingTotalCount - 1)) — Lepas di sini! ♥",
                "Detected \(incomingTotalCount) items (\"\(firstName)\" +\(incomingTotalCount - 1)) — Drop here! ♥",
                "\(incomingTotalCount)個を検出 — ここにドロップ！ ♥",
                "\(incomingTotalCount)개 항목 감지 — 여기에 드롭! ♥"
            ))
        }
    }

    private func makeDroppedItem(from url: URL, isDir: Bool) -> DroppedFileItem {
        let name = url.lastPathComponent.isEmpty ? url.path : url.lastPathComponent
        var sizeStr = "File"
        if isDir {
            let count = (try? FileManager.default.contentsOfDirectory(atPath: url.path).count) ?? 0
            sizeStr = "Folder (\(count))"
        } else if let attrs = try? FileManager.default.attributesOfItem(atPath: url.path),
                  let bytes = attrs[.size] as? Int64 {
            sizeStr = formatByteSize(bytes)
        }
        let icon = NSWorkspace.shared.icon(forFile: url.path)
        icon.size = NSSize(width: 24, height: 24)
        return DroppedFileItem(url: url, displayName: name, sizeText: sizeStr, isDirectory: isDir, icon: icon)
    }

    private func addDroppedURLs(_ urls: [URL]) -> Int {
        var added = 0
        for u in urls {
            var isDir: ObjCBool = false
            guard FileManager.default.fileExists(atPath: u.path, isDirectory: &isDir) else { continue }
            if droppedFiles.contains(where: { $0.url.standardizedFileURL == u.standardizedFileURL }) { continue }
            droppedFiles.append(makeDroppedItem(from: u, isDir: isDir.boolValue))
            added += 1
        }
        return added
    }

    private func openAddFilesPanel() {
        let panelDlg = NSOpenPanel()
        panelDlg.canChooseFiles = true
        panelDlg.canChooseDirectories = true
        panelDlg.allowsMultipleSelection = true
        NSApp.activate(ignoringOtherApps: true)
        if panelDlg.runModal() == .OK {
            _ = addDroppedURLs(panelDlg.urls)
            isExpanded = true
            activeTab = .files
        }
    }

    private func copyShelfFilesToPasteboard() {
        guard !droppedFiles.isEmpty else { return }
        let pb = NSPasteboard.general
        pb.clearContents()
        let urls = droppedFiles.map { $0.url as NSURL }
        pb.writeObjects(urls)
        spawnSparkles(5)
        setSpeech(L(
            "\(urls.count) item disalin! Tinggal Cmd+V di Finder/Chat~ ♥",
            "\(urls.count) items copied! Press Cmd+V anywhere~ ♥",
            "\(urls.count)個コピーしたよ！ Cmd+V で貼り付けてね~ ♥",
            "\(urls.count)개 복사 완료! Cmd+V로 붙여넣으세요~ ♥"
        ))
    }

    private func startShelfDragOut(zoneId: String, event: NSEvent, in view: NotchCanvasView) {
        var itemsToDrag: [DroppedFileItem] = []
        if zoneId == "shelf_drag_all" {
            itemsToDrag = droppedFiles.filter { FileManager.default.fileExists(atPath: $0.url.path) }
        } else if zoneId.hasPrefix("shelf_item_"),
                  let idx = Int(zoneId.dropFirst("shelf_item_".count)),
                  idx >= 0 && idx < droppedFiles.count,
                  FileManager.default.fileExists(atPath: droppedFiles[idx].url.path) {
            itemsToDrag = [droppedFiles[idx]]
        }
        guard !itemsToDrag.isEmpty else { return }

        var draggingItems: [NSDraggingItem] = []
        let pt = view.convert(event.locationInWindow, from: nil)
        for (i, item) in itemsToDrag.enumerated() {
            let di = NSDraggingItem(pasteboardWriter: item.url as NSURL)
            let frame = NSRect(x: pt.x - 16 + CGFloat(i * 6), y: pt.y - 16 + CGFloat(i * 6), width: 32, height: 32)
            di.setDraggingFrame(frame, contents: item.icon)
            draggingItems.append(di)
        }
        isPerformingFileDragOut = true
        if !isPinned { isExpanded = false }
        view.beginDraggingSession(with: draggingItems, event: event, source: view)
    }

    private func formatByteSize(_ len: Int64) -> String {
        if len < 1024 { return "\(len) B" }
        if len < 1024 * 1024 { return String(format: "%.1f KB", Double(len) / 1024.0) }
        if len < 1024 * 1024 * 1024 { return String(format: "%.1f MB", Double(len) / (1024.0 * 1024.0)) }
        return String(format: "%.2f GB", Double(len) / (1024.0 * 1024.0 * 1024.0))
    }

    // MARK: - Mac CPU / RAM / Battery Sampler
    private func sampleSystemStats() {
        lastStatsSample = Date()

        // 1. CPU Load via Mach host_statistics
        var size = mach_msg_type_number_t(MemoryLayout<host_cpu_load_info_data_t>.stride / MemoryLayout<integer_t>.stride)
        var cpuLoad = host_cpu_load_info()
        let kr = withUnsafeMutablePointer(to: &cpuLoad) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(size)) {
                host_statistics(mach_host_self(), HOST_CPU_LOAD_INFO, $0, &size)
            }
        }
        if kr == KERN_SUCCESS {
            let user = cpuLoad.cpu_ticks.0
            let sys = cpuLoad.cpu_ticks.1
            let idle = cpuLoad.cpu_ticks.2
            let nice = cpuLoad.cpu_ticks.3
            if prevCpuTicks.0 != 0 || prevCpuTicks.2 != 0 {
                let dUser = UInt64(user &- prevCpuTicks.0)
                let dSys = UInt64(sys &- prevCpuTicks.1)
                let dIdle = UInt64(idle &- prevCpuTicks.2)
                let dNice = UInt64(nice &- prevCpuTicks.3)
                let total = dUser + dSys + dIdle + dNice
                if total > 0 {
                    let busy = 100.0 * CGFloat(dUser + dSys + dNice) / CGFloat(total)
                    cpuPercent = max(0, min(100, cpuPercent * 0.4 + busy * 0.6))
                }
            }
            prevCpuTicks = (user, sys, idle, nice)
        }

        // 2. Physical RAM via Mach host_statistics64
        let totalBytes = ProcessInfo.processInfo.physicalMemory
        ramTotalGb = CGFloat(Double(totalBytes) / (1024.0 * 1024.0 * 1024.0))
        var vmStats = vm_statistics64()
        var vmCount = mach_msg_type_number_t(MemoryLayout<vm_statistics64_data_t>.stride / MemoryLayout<integer_t>.stride)
        let vmKr = withUnsafeMutablePointer(to: &vmStats) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(vmCount)) {
                host_statistics64(mach_host_self(), HOST_VM_INFO64, $0, &vmCount)
            }
        }
        if vmKr == KERN_SUCCESS && totalBytes > 0 {
            let pageSize = UInt64(vm_kernel_page_size)
            let usedBytes = UInt64(vmStats.active_count + vmStats.wire_count + vmStats.compressor_page_count) * pageSize
            ramUsedGb = CGFloat(Double(usedBytes) / (1024.0 * 1024.0 * 1024.0))
            ramPercent = max(1, min(100, Int((Double(usedBytes) / Double(totalBytes)) * 100.0)))
        }

        // 3. Battery via IOKit Power Sources
        hasBattery = false
        if let snap = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
           let list = IOPSCopyPowerSourcesList(snap)?.takeRetainedValue() as? [CFTypeRef] {
            for ps in list {
                if let desc = IOPSGetPowerSourceDescription(snap, ps)?.takeUnretainedValue() as? [String: Any],
                   let curCap = desc[kIOPSCurrentCapacityKey as String] as? Int,
                   let maxCap = desc[kIOPSMaxCapacityKey as String] as? Int,
                   maxCap > 0 {
                    hasBattery = true
                    batteryPercent = max(0, min(100, (curCap * 100) / maxCap))
                    let state = desc[kIOPSPowerSourceStateKey as String] as? String
                    let isChg = (desc[kIOPSIsChargingKey as String] as? Bool) ?? false
                    batteryCharging = isChg || (state == (kIOPSACPowerValue as String))
                    break
                }
            }
        }

        // 4. GPU Utilization % & Active GPU Memory via IOKit IOAccelerator (Apple Silicon M1-M4 & Intel/AMD)
        sampleMacGpuStats()

        evaluateLowBatteryAlert()
    }

    // Low-battery alerts (v1.12.17): fires once per discharging session at <=20% and again at
    // <=10%. Flags reset when charging starts or the level recovers above 20%, so it never spams
    // on every stats sample.
    private func evaluateLowBatteryAlert() {
        if !hasBattery {
            lowBatt20Notified = false
            lowBatt10Notified = false
            return
        }
        if batteryCharging || batteryPercent > 20 {
            lowBatt20Notified = false
            lowBatt10Notified = false
            return
        }
        if batteryPercent <= 10 && !lowBatt10Notified {
            lowBatt10Notified = true
            lowBatt20Notified = true
            pendingLowBatteryDetail = L(
                "Baterai kritis • \(batteryPercent)%! Segera colok charger sekarang juga~!",
                "Critical battery • \(batteryPercent)%! Plug in the charger right now~!",
                "バッテリー残量わずかです • \(batteryPercent)%！今すぐ充電してください!",
                "배터리 매우 부족 • \(batteryPercent)%! 지금 바로 충전하세요!")
            return
        }
        if batteryPercent <= 20 && !lowBatt20Notified {
            lowBatt20Notified = true
            pendingLowBatteryDetail = L(
                "Baterai lemah • \(batteryPercent)% — colok charger sebentar lagi yaa~ ♥",
                "Low battery • \(batteryPercent)% — plug in the charger soon~ ♥",
                "バッテリー残量低下 • \(batteryPercent)% — もうすぐ充電してね~ ♥",
                "배터리 부족 • \(batteryPercent)% — 곧 충전하세요~ ♥")
        }
    }

    private func sampleMacGpuStats() {
        var iterator: io_iterator_t = 0
        guard let matching = IOServiceMatching("IOAccelerator") else { return }
        let kr = IOServiceGetMatchingServices(mach_port_t(0), matching, &iterator)
        guard kr == KERN_SUCCESS else { return }
        defer { IOObjectRelease(iterator) }

        var maxUtil: CGFloat = 0
        var vramBytes: Int64 = 0
        var foundUtil = false

        var entry: io_object_t = IOIteratorNext(iterator)
        while entry != 0 {
            var propsRef: Unmanaged<CFMutableDictionary>? = nil
            if IORegistryEntryCreateCFProperties(entry, &propsRef, kCFAllocatorDefault, 0) == KERN_SUCCESS,
               let props = propsRef?.takeRetainedValue() as? [String: Any],
               let perf = props["PerformanceStatistics"] as? [String: Any] {
                let utilKeys = ["Device Utilization %", "GPU Activity(%)", "Renderer Utilization %", "Tiler Utilization %"]
                for k in utilKeys {
                    if let num = perf[k] as? NSNumber {
                        let v = CGFloat(num.doubleValue)
                        if v >= 0 && v <= 100 {
                            foundUtil = true
                            if v > maxUtil { maxUtil = v }
                        }
                    }
                }
                if let memNum = (perf["In use system memory"] ?? perf["vramUsedBytes"]) as? NSNumber {
                    let b = memNum.int64Value
                    if b > vramBytes { vramBytes = b }
                }
            }
            IOObjectRelease(entry)
            entry = IOIteratorNext(iterator)
        }

        if foundUtil {
            gpuPercent = max(0, min(100, gpuPercent * 0.35 + maxUtil * 0.65))
        }
        if vramBytes > 0 {
            gpuVramGb = CGFloat(Double(vramBytes) / (1024.0 * 1024.0 * 1024.0))
        }
    }

    // MARK: - macOS Media Now Playing + Timeline + Media Key Controls
    private func sendMacMediaCommand(_ cmd: String) {
        // Post hardware media key via NSSystemDefined event (works universally across Spotify, Apple Music, Safari/Chrome/Arc YouTube, VLC!)
        let keyCode: Int32
        switch cmd {
        case "playpause": keyCode = 16 // NX_KEYTYPE_PLAY
        case "next":      keyCode = 17 // NX_KEYTYPE_NEXT
        case "prev":      keyCode = 18 // NX_KEYTYPE_PREVIOUS
        case "volup":     keyCode = 0  // NX_KEYTYPE_SOUND_UP
        case "voldown":   keyCode = 1  // NX_KEYTYPE_SOUND_DOWN
        default: return
        }

        func postMediaKey(_ code: Int32, down: Bool) {
            let flags = NSEvent.ModifierFlags(rawValue: down ? 0xa00 : 0xb00)
            let data1 = Int((code << 16) | ((down ? 0xa : 0xb) << 8))
            if let ev = NSEvent.otherEvent(
                with: .systemDefined,
                location: .zero,
                modifierFlags: flags,
                timestamp: 0,
                windowNumber: 0,
                context: nil,
                subtype: 8,
                data1: data1,
                data2: -1
            ) {
                ev.cgEvent?.post(tap: .cghidEventTap)
            }
        }

        postMediaKey(keyCode, down: true)
        postMediaKey(keyCode, down: false)
    }

    private func startMediaAndTimelineScanner() {
        DispatchQueue.global(qos: .utility).async { [weak self] in
            let spotifyScript = """
            tell application "Spotify"
                set st to player state as string
                if st is "playing" or st is "paused" then
                    set tName to name of current track
                    set tArt to artist of current track
                    set pPos to player position
                    set tDur to (duration of current track) / 1000.0
                    return st & "||" & tName & "||" & tArt & "||" & (pPos as string) & "||" & (tDur as string)
                end if
            end tell
            return ""
            """

            let musicScript = """
            tell application "Music"
                set st to player state as string
                if st is "playing" or st is "paused" then
                    set tName to name of current track
                    set tArt to artist of current track
                    set pPos to player position
                    set tDur to duration of current track
                    return st & "||" & tName & "||" & tArt & "||" & (pPos as string) & "||" & (tDur as string)
                end if
            end tell
            return ""
            """

            while let self = self, !self.stoppingBg {
                let runningBundleIds = Set(NSWorkspace.shared.runningApplications.compactMap { $0.bundleIdentifier })
                var raw = ""

                if runningBundleIds.contains("com.spotify.client") {
                    raw = Self.runOsascript(spotifyScript)
                }
                if raw.isEmpty && runningBundleIds.contains("com.apple.Music") {
                    raw = Self.runOsascript(musicScript)
                }

                var foundTitle = ""
                var foundArtist = ""
                var isPlaying = false
                var hasTl = false
                var posSec = 0.0
                var durSec = 0.0

                if !raw.isEmpty {
                    let parts = raw.components(separatedBy: "||")
                    if parts.count >= 5 {
                        let st = parts[0].lowercased()
                        isPlaying = (st == "playing")
                        foundTitle = parts[1].trimmingCharacters(in: .whitespacesAndNewlines)
                        foundArtist = parts[2].trimmingCharacters(in: .whitespacesAndNewlines)
                        let pStr = parts[3].replacingOccurrences(of: ",", with: ".")
                        let dStr = parts[4].replacingOccurrences(of: ",", with: ".")
                        posSec = Double(pStr) ?? 0.0
                        durSec = Double(dStr) ?? 0.0
                        hasTl = (durSec > 1.0 || posSec > 0.05)
                    }
                }

                // Fallback: Check visible browser window titles via CGWindowListCopyWindowInfo (0 permissions needed!)
                if foundTitle.isEmpty {
                    if let (bTitle, bSite) = Self.detectBrowserMediaFromWindowList() {
                        foundTitle = bTitle
                        foundArtist = bSite
                        isPlaying = true
                        hasTl = false
                    }
                }

                self.mediaLock.lock()
                self.nowPlayingTitle = foundTitle
                self.nowPlayingArtist = foundArtist
                self.nowPlayingActive = isPlaying
                self.mediaLock.unlock()

                self.updateTimelineState(
                    title: foundTitle,
                    artist: foundArtist,
                    isPlaying: isPlaying,
                    hasTimeline: hasTl,
                    posSec: posSec,
                    durSec: durSec
                )

                Thread.sleep(forTimeInterval: 1.0)
            }
        }
    }

    private static func detectBrowserMediaFromWindowList() -> (String, String)? {
        guard let infoList = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else {
            return nil
        }
        let browsers = Set(["Google Chrome", "Safari", "Arc", "Brave Browser", "Microsoft Edge", "Firefox", "Zen", "Opera", "Vivaldi"])
        let suffixes = [" - Google Chrome", " - Microsoft Edge", " - Brave", " - Mozilla Firefox", " — Mozilla Firefox", " - Arc", " - Safari", " - Opera", " - Vivaldi"]
        let sites: [(String, String)] = [
            (" - YouTube Music", "YouTube Music"),
            (" - YouTube", "YouTube"),
            (" | Spotify", "Spotify Web"),
            (" - SoundCloud", "SoundCloud")
        ]

        for win in infoList {
            guard let owner = win[kCGWindowOwnerName as String] as? String,
                  browsers.contains(owner),
                  var wName = win[kCGWindowName as String] as? String,
                  !wName.isEmpty else { continue }

            // Strip leading "(1) " notification count
            if let rx = try? NSRegularExpression(pattern: "^\\(\\d{1,3}\\)\\s*") {
                wName = rx.stringByReplacingMatches(in: wName, range: NSRange(wName.startIndex..., in: wName), withTemplate: "")
            }
            for suf in suffixes where wName.lowercased().hasSuffix(suf.lowercased()) {
                wName = String(wName.dropLast(suf.count)).trimmingCharacters(in: .whitespaces)
                break
            }
            for (siteSuf, siteName) in sites where wName.lowercased().hasSuffix(siteSuf.lowercased()) {
                let clean = String(wName.dropLast(siteSuf.count)).trimmingCharacters(in: .whitespaces)
                if !clean.isEmpty && clean.caseInsensitiveCompare("YouTube") != .orderedSame {
                    return (clean, siteName)
                }
            }
        }
        return nil
    }

    private static func runOsascript(_ source: String) -> String {
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
        proc.arguments = ["-e", source]
        let outPipe = Pipe()
        proc.standardOutput = outPipe
        proc.standardError = Pipe()
        do {
            try proc.run()
            proc.waitUntilExit()
            let data = outPipe.fileHandleForReading.readDataToEndOfFile()
            return String(data: data, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        } catch {
            return ""
        }
    }

    // MARK: - Multi-Source Synced Lyrics Engine (NetEase + LRCLIB + KuGou + Romaji)
    private func updateTimelineState(title: String, artist: String, isPlaying: Bool, hasTimeline: Bool, posSec: Double, durSec: Double) {
        if title.isEmpty {
            timelineLock.lock()
            timelineTrackKey = ""
            hasPlayerTimeline = false
            trackDurationSec = 0
            anchorPosSec = 0
            fallbackPosSec = 0
            timelineLock.unlock()

            lyricsLock.lock()
            lyricsCurrentKey = ""
            lyricsSourceName = ""
            activeLyricsList.removeAll()
            activeRomaLyricsList.removeAll()
            lyricsIsFetching = false
            lyricsIsInstrumental = false
            lyricsNotFound = false
            lyricsLock.unlock()
            return
        }

        let key = "\(title)||\(artist)"
        var isNew = false
        let now = Date()

        timelineLock.lock()
        if timelineTrackKey.caseInsensitiveCompare(key) != .orderedSame {
            timelineTrackKey = key
            fallbackPosSec = 0
            fallbackLastWall = now
            isNew = true
        }
        if hasTimeline {
            hasPlayerTimeline = true
            trackDurationSec = durSec
            anchorPosSec = posSec
            anchorWallTime = now
        } else {
            hasPlayerTimeline = false
            let dt = now.timeIntervalSince(fallbackLastWall)
            fallbackLastWall = now
            if isPlaying && dt > 0 && dt < 3.0 {
                fallbackPosSec += dt
            }
        }
        timelineLock.unlock()

        if isNew {
            lyricOffsetSec = 0.0
        }
        ensureLyricsForTrack(rawTitle: title, rawArtist: artist, durationSec: durSec, forceRefetch: false)
    }

    func currentPlaybackPosition() -> (Double, Double) {
        mediaLock.lock()
        let playing = nowPlayingActive
        mediaLock.unlock()

        timelineLock.lock()
        defer { timelineLock.unlock() }
        let dur = trackDurationSec
        if hasPlayerTimeline {
            var pos = anchorPosSec
            if playing {
                pos += max(0.0, Date().timeIntervalSince(anchorWallTime))
            }
            if dur > 1.0 && pos > dur { pos = dur }
            return (max(0.0, pos), dur)
        }
        return (max(0.0, fallbackPosSec), dur)
    }

    private func hasActiveCompactMiniLyric() -> Bool {
        mediaLock.lock()
        let playing = nowPlayingActive
        let title = nowPlayingTitle
        mediaLock.unlock()
        return showCompactLyrics && playing && !title.isEmpty && !currentLyricText.isEmpty && currentLyricText != "♪ • • • ♪"
    }

    private func updateActiveSyncedLyricFrame(dt: CGFloat) {
        if lyricSlideAnim < 1.0 {
            lyricSlideAnim = min(1.0, lyricSlideAnim + dt * 4.4)
        }
        mediaLock.lock()
        let playing = nowPlayingActive
        let title = nowPlayingTitle
        mediaLock.unlock()

        if playing { lyricMarqueeTimer += dt }

        if title.isEmpty {
            currentLyricIndex = -1
            prevLyricText = ""
            currentLyricText = ""
            currentOrigSubText = ""
            nextLyricText = ""
            liveDisplayPosSec = 0
            liveDisplayDurSec = 0
            return
        }

        let (posSec, durSec) = currentPlaybackPosition()
        liveDisplayPosSec = posSec
        liveDisplayDurSec = durSec
        let effectiveTime = posSec + lyricOffsetSec + 0.08

        lyricsLock.lock()
        defer { lyricsLock.unlock() }

        let useRoma = preferRomanizedLyrics && !activeRomaLyricsList.isEmpty
        let primary = useRoma ? activeRomaLyricsList : activeLyricsList
        guard !primary.isEmpty else {
            currentLyricIndex = -1
            prevLyricText = ""
            currentLyricText = ""
            currentOrigSubText = ""
            nextLyricText = ""
            return
        }

        let idx = Self.binarySearchLyric(primary, time: effectiveTime)
        if idx != currentLyricIndex {
            currentLyricIndex = idx
            lyricSlideAnim = 0
            lyricMarqueeTimer = 0
        }

        prevLyricText = (idx > 0) ? primary[idx - 1].text : ""
        currentLyricText = (idx >= 0) ? primary[idx].text : "♪ • • • ♪"
        nextLyricText = (idx + 1 < primary.count) ? primary[idx + 1].text : ""

        if useRoma && !activeLyricsList.isEmpty {
            let origIdx = Self.binarySearchLyric(activeLyricsList, time: effectiveTime)
            let orig = (origIdx >= 0) ? activeLyricsList[origIdx].text : ""
            currentOrigSubText = (orig != "♪ • • • ♪" && orig.caseInsensitiveCompare(currentLyricText) != .orderedSame) ? orig : ""
        } else {
            currentOrigSubText = ""
        }
    }

    private static func binarySearchLyric(_ lines: [LyricEntry], time: Double) -> Int {
        var lo = 0
        var hi = lines.count - 1
        var ans = -1
        while lo <= hi {
            let mid = (lo + hi) >> 1
            if lines[mid].timeSec <= time {
                ans = mid
                lo = mid + 1
            } else {
                hi = mid - 1
            }
        }
        return ans
    }

    private func ensureLyricsForTrack(rawTitle: String, rawArtist: String, durationSec: Double, forceRefetch: Bool) {
        guard !rawTitle.isEmpty else { return }
        let key = "\(rawTitle.trimmingCharacters(in: .whitespaces))||\(rawArtist.trimmingCharacters(in: .whitespaces))".lowercased()

        lyricsLock.lock()
        if !forceRefetch && lyricsCurrentKey == key {
            lyricsLock.unlock()
            return
        }
        lyricsCurrentKey = key
        if !forceRefetch, let cached = lyricsCache[key] {
            applyCachedLyricsLocked(cached)
            lyricsLock.unlock()
            return
        }
        activeLyricsList.removeAll()
        activeRomaLyricsList.removeAll()
        lyricsSourceName = ""
        lyricsIsFetching = true
        lyricsIsSynced = false
        lyricsIsInstrumental = false
        lyricsNotFound = false
        lyricsRequestGen += 1
        let myGen = lyricsRequestGen
        lyricsLock.unlock()

        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let fetched = Self.fetchBestLyricsMultiSource(rawTitle: rawTitle, rawArtist: rawArtist, durationSec: durationSec)
            guard let self = self else { return }
            self.lyricsLock.lock()
            // Bound lyrics RAM: keep at most 24 tracks, evict one entry at a time. (Safe subset of v1.12.2, kept in v1.12.4)
            if self.lyricsCache[key] == nil {
                while self.lyricsCache.count >= 24, let victim = self.lyricsCache.keys.first {
                    self.lyricsCache.removeValue(forKey: victim)
                }
            }
            self.lyricsCache[key] = fetched
            if self.lyricsRequestGen == myGen && self.lyricsCurrentKey == key {
                self.applyCachedLyricsLocked(fetched)
            }
            self.lyricsLock.unlock()
        }
    }

    private func applyCachedLyricsLocked(_ data: CachedLyricsData) {
        lyricsIsFetching = false
        activeLyricsList.removeAll()
        activeRomaLyricsList.removeAll()
        lyricsSourceName = data.sourceName
        if data.isInstrumental {
            lyricsIsInstrumental = true
            lyricsIsSynced = true
            lyricsNotFound = false
            return
        }
        if data.found && !data.lines.isEmpty {
            activeLyricsList = data.lines
            activeRomaLyricsList = data.romaLines
            lyricsIsSynced = data.isSynced
            lyricsIsInstrumental = false
            lyricsNotFound = false
        } else {
            lyricsSourceName = ""
            lyricsIsSynced = false
            lyricsIsInstrumental = false
            lyricsNotFound = true
        }
    }

    private static func containsJapaneseOrKorean(_ s: String) -> Bool {
        for scalar in s.unicodeScalars {
            let v = scalar.value
            if (v >= 0x3040 && v <= 0x30FF) || (v >= 0x4E00 && v <= 0x9FFF) ||
               (v >= 0x3130 && v <= 0x318F) || (v >= 0xAC00 && v <= 0xD7AF) {
                return true
            }
        }
        return false
    }

    private static func fetchBestLyricsMultiSource(rawTitle: String, rawArtist: String, durationSec: Double) -> CachedLyricsData {
        let (cleanTrack, cleanArtist, altTrack) = cleanTrackAndArtist(rawTitle: rawTitle, rawArtist: rawArtist)
        guard !cleanTrack.isEmpty else { return CachedLyricsData() }

        let isAsian = containsJapaneseOrKorean(cleanTrack) || containsJapaneseOrKorean(cleanArtist) ||
                      containsJapaneseOrKorean(rawTitle) || containsJapaneseOrKorean(rawArtist)
        var plainFallback: CachedLyricsData? = nil

        if isAsian {
            if let ne = fetchFromNetEase(track: cleanTrack, artist: cleanArtist, altTrack: altTrack, dur: durationSec) {
                if ne.isSynced { return ne }
                plainFallback = ne
            }
        }

        if var lrc = fetchFromLrclib(track: cleanTrack, artist: cleanArtist, altTrack: altTrack, dur: durationSec) {
            if lrc.isSynced {
                if !lrc.isInstrumental && lrc.lines.prefix(15).contains(where: { containsJapaneseOrKorean($0.text) }) {
                    if let neRoma = fetchFromNetEase(track: cleanTrack, artist: cleanArtist, altTrack: altTrack, dur: durationSec),
                       neRoma.romaLines.count >= 2 {
                        lrc.romaLines = neRoma.romaLines
                    }
                }
                return lrc
            }
            if plainFallback == nil { plainFallback = lrc }
        }

        if !isAsian {
            if let ne = fetchFromNetEase(track: cleanTrack, artist: cleanArtist, altTrack: altTrack, dur: durationSec) {
                if ne.isSynced { return ne }
                if plainFallback == nil { plainFallback = ne }
            }
        }

        if let kg = fetchFromKuGou(track: cleanTrack, artist: cleanArtist, altTrack: altTrack, dur: durationSec), kg.isSynced {
            return kg
        }

        return plainFallback ?? CachedLyricsData()
    }

    private static func cleanTrackAndArtist(rawTitle: String, rawArtist: String) -> (String, String, String) {
        var t = rawTitle.trimmingCharacters(in: .whitespacesAndNewlines)
        var a = rawArtist.trimmingCharacters(in: .whitespacesAndNewlines)

        let noisePattern = "[\\(\\[\\{][^\\)\\]\\}]*\\b(official|lyric|lyrics|lirik|video|audio|mv|m\\/v|visualizer|live|hd|4k|hq|remaster|remastered|karaoke|performance|dance\\s+practice|special\\s+clip|ver\\.)\\b[^\\)\\]\\}]*[\\)\\]\\}]"
        if let rx = try? NSRegularExpression(pattern: noisePattern, options: .caseInsensitive) {
            t = rx.stringByReplacingMatches(in: t, range: NSRange(t.startIndex..., in: t), withTemplate: "")
        }
        if let rx2 = try? NSRegularExpression(pattern: "(?:\\s+|(?<=[」』】'\"”’]))(official\\s+music\\s+video|official\\s+lyric\\s+video|official\\s+m\\/v|official\\s+mv|official\\s+video|official\\s+audio|music\\s+video|performance\\s+video|special\\s+clip|dance\\s+practice|m\\/v|mv)\\s*$", options: .caseInsensitive) {
            t = rx2.stringByReplacingMatches(in: t, range: NSRange(t.startIndex..., in: t), withTemplate: "")
        }
        t = t.trimmingCharacters(in: .whitespacesAndNewlines)

        let platforms = Set(["youtube", "youtube music", "spotify", "soundcloud", "chrome", "safari", "arc", "brave", "vlc", "hybe labels", "smtown", "jyp entertainment", "yg entertainment", "starship", "1thek"])
        if platforms.contains(a.lowercased()) { a = "" }
        if a.lowercased().hasSuffix(" - topic") { a = String(a.dropLast(8)).trimmingCharacters(in: .whitespaces) }
        if a.count > 5 && a.lowercased().hasSuffix("vevo") { a = String(a.dropLast(4)).trimmingCharacters(in: .whitespaces) }

        // J-Pop corner brackets: YOASOBI「アイドル」
        if let rxJp = try? NSRegularExpression(pattern: "^([^「『【]+?)\\s*[「『]([^」』]+)[」』]\\s*$"),
           let m = rxJp.firstMatch(in: t, range: NSRange(t.startIndex..., in: t)),
           let r1 = Range(m.range(at: 1), in: t),
           let r2 = Range(m.range(at: 2), in: t) {
            a = String(t[r1]).trimmingCharacters(in: .whitespaces)
            t = String(t[r2]).trimmingCharacters(in: .whitespaces)
        } else if let rxKp = try? NSRegularExpression(pattern: "^(.+?)\\s+['\"“‘]([^'\"”’]{1,80})['\"”’]\\s*$"),
                  let m = rxKp.firstMatch(in: t, range: NSRange(t.startIndex..., in: t)),
                  let r1 = Range(m.range(at: 1), in: t),
                  let r2 = Range(m.range(at: 2), in: t) {
            a = String(t[r1]).trimmingCharacters(in: .whitespaces)
            t = String(t[r2]).trimmingCharacters(in: .whitespaces)
        } else if let range = t.range(of: " - ") {
            let left = String(t[..<range.lowerBound]).trimmingCharacters(in: .whitespaces)
            let right = String(t[range.upperBound...]).trimmingCharacters(in: .whitespaces)
            if a.isEmpty { a = left; t = right }
            else if left.localizedCaseInsensitiveContains(a) || a.localizedCaseInsensitiveContains(left) { t = right }
        }

        let alt = t.replacingOccurrences(of: "\\s*[\\(\\[]?(feat\\.?|ft\\.?)[^\\)\\]]*[\\)\\]]?", with: "", options: [.regularExpression, .caseInsensitive]).trimmingCharacters(in: .whitespaces)
        return (t, a, alt)
    }

    private static func scoreCandidate(candTrack: String, candArtist: String, candDur: Double, track: String, artist: String, altTrack: String, targetDur: Double) -> Int {
        var sc = 0
        if candTrack.caseInsensitiveCompare(track) == .orderedSame || (!altTrack.isEmpty && candTrack.caseInsensitiveCompare(altTrack) == .orderedSame) {
            sc += 260
        } else if candTrack.localizedCaseInsensitiveContains(track) || track.localizedCaseInsensitiveContains(candTrack) {
            sc += 145
        }
        if !artist.isEmpty && !candArtist.isEmpty {
            if candArtist.localizedCaseInsensitiveContains(artist) || artist.localizedCaseInsensitiveContains(candArtist) { sc += 240 }
            else { sc -= 85 }
        }
        if targetDur > 10 && candDur > 10 {
            let diff = abs(candDur - targetDur)
            if diff <= 3.5 { sc += 280 }
            else if diff <= 10.0 { sc += 150 }
            else if diff > 22.0 { sc -= 110 }
        }
        return sc
    }

    private static func httpRequestSync(url: String, method: String = "GET", body: Data? = nil, referer: String? = nil) -> Data? {
        guard let u = URL(string: url) else { return nil }
        var req = URLRequest(url: u, timeoutInterval: 7.5)
        req.httpMethod = method
        req.setValue(referer == nil ? "MochiNotch-macOS/\(AppVersionString)" : "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")
        if let ref = referer { req.setValue(ref, forHTTPHeaderField: "Referer") }
        if let b = body {
            req.httpBody = b
            req.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        }
        let sem = DispatchSemaphore(value: 0)
        var outData: Data? = nil
        URLSession.shared.dataTask(with: req) { data, _, _ in
            outData = data
            sem.signal()
        }.resume()
        _ = sem.wait(timeout: .now() + 8.5)
        return outData
    }

    private static func fetchFromNetEase(track: String, artist: String, altTrack: String, dur: Double) -> CachedLyricsData? {
        let q = artist.isEmpty ? track : "\(artist) \(track)"
        guard let enc = q.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed),
              let body = "s=\(enc)&type=1&offset=0&limit=6".data(using: .utf8),
              let data = httpRequestSync(url: "https://music.163.com/api/search/get", method: "POST", body: body, referer: "https://music.163.com/"),
              let root = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let result = root["result"] as? [String: Any],
              let songs = result["songs"] as? [[String: Any]] else { return nil }

        var ranked: [(Int, Int)] = []
        for s in songs {
            guard let sid = s["id"] as? Int else { continue }
            let sName = (s["name"] as? String) ?? ""
            let sDur = Double((s["duration"] as? Int) ?? 0) / 1000.0
            let arts = (s["artists"] as? [[String: Any]])?.compactMap { $0["name"] as? String }.joined(separator: "/") ?? ""
            ranked.append((scoreCandidate(candTrack: sName, candArtist: arts, candDur: sDur, track: track, artist: artist, altTrack: altTrack, targetDur: dur), sid))
        }
        ranked.sort { $0.0 > $1.0 }

        for (sc, sid) in ranked.prefix(3) where sc >= -60 {
            guard let lData = httpRequestSync(url: "https://music.163.com/api/song/lyric?os=pc&id=\(sid)&lv=-1&kv=-1&tv=-1&rv=-1", referer: "https://music.163.com/"),
                  let lRoot = (try? JSONSerialization.jsonObject(with: lData)) as? [String: Any],
                  let lrcObj = lRoot["lrc"] as? [String: Any],
                  let rawLrc = lrcObj["lyric"] as? String, !rawLrc.isEmpty else { continue }

            let parsed = parseSyncedLrc(rawLrc)
            let rawRoma = (lRoot["romalrc"] as? [String: Any])?["lyric"] as? String ?? ""
            var parsedRoma = parseSyncedLrc(rawRoma)
            if parsedRoma.count < 2 { parsedRoma.removeAll() }

            if parsed.count >= 2 {
                return CachedLyricsData(found: true, isSynced: true, isInstrumental: false, sourceName: "NetEase", lines: parsed, romaLines: parsedRoma)
            }
        }
        return nil
    }

    private static func fetchFromLrclib(track: String, artist: String, altTrack: String, dur: Double) -> CachedLyricsData? {
        var urls: [String] = []
        let tEnc = track.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? ""
        let aEnc = artist.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? ""
        if !artist.isEmpty {
            urls.append("https://lrclib.net/api/search?track_name=\(tEnc)&artist_name=\(aEnc)")
            let qEnc = "\(artist) \(track)".addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? ""
            urls.append("https://lrclib.net/api/search?q=\(qEnc)")
        } else {
            urls.append("https://lrclib.net/api/search?q=\(tEnc)")
        }

        var plainBest: CachedLyricsData? = nil
        for u in urls {
            guard let data = httpRequestSync(url: u),
                  let arr = (try? JSONSerialization.jsonObject(with: data)) as? [[String: Any]] else { continue }
            var bestScore = Int.min
            var bestSynced: CachedLyricsData? = nil

            for item in arr {
                let cTrack = (item["trackName"] as? String) ?? ""
                let cArtist = (item["artistName"] as? String) ?? ""
                let cDur = (item["duration"] as? Double) ?? 0.0
                let inst = (item["instrumental"] as? Bool) ?? false
                let sc = scoreCandidate(candTrack: cTrack, candArtist: cArtist, candDur: cDur, track: track, artist: artist, altTrack: altTrack, targetDur: dur)

                if let synced = item["syncedLyrics"] as? String, !synced.isEmpty {
                    let parsed = parseSyncedLrc(synced)
                    if parsed.count >= 2 && (sc + 1000) > bestScore {
                        bestScore = sc + 1000
                        bestSynced = CachedLyricsData(found: true, isSynced: true, isInstrumental: false, sourceName: "LRCLIB", lines: parsed)
                    }
                } else if inst && sc >= 220 && bestSynced == nil {
                    bestSynced = CachedLyricsData(found: true, isSynced: true, isInstrumental: true, sourceName: "LRCLIB")
                } else if let plain = item["plainLyrics"] as? String, !plain.isEmpty, plainBest == nil, sc >= 120 {
                    let est = buildEstimatedPlainLyrics(plain, durationSec: dur > 20 ? dur : (cDur > 20 ? cDur : 200))
                    if est.count >= 2 {
                        plainBest = CachedLyricsData(found: true, isSynced: false, isInstrumental: false, sourceName: "LRCLIB", lines: est)
                    }
                }
            }
            if let s = bestSynced { return s }
        }
        return plainBest
    }

    private static func fetchFromKuGou(track: String, artist: String, altTrack: String, dur: Double) -> CachedLyricsData? {
        let kw = (artist.isEmpty ? track : "\(artist) \(track)").addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? ""
        guard let sData = httpRequestSync(url: "http://mobilecdn.kugou.com/api/v3/search/song?format=json&keyword=\(kw)&page=1&pagesize=5&showtype=1"),
              let sRoot = (try? JSONSerialization.jsonObject(with: sData)) as? [String: Any],
              let dObj = sRoot["data"] as? [String: Any],
              let infos = dObj["info"] as? [[String: Any]] else { return nil }

        var bestSc = Int.min
        var bestHash = ""
        var bestDurMs = 200000
        for info in infos {
            guard let h = info["hash"] as? String, !h.isEmpty else { continue }
            let sn = (info["songname"] as? String) ?? ""
            let ar = (info["singername"] as? String) ?? ""
            let d = Double((info["duration"] as? Int) ?? 0)
            let sc = scoreCandidate(candTrack: sn, candArtist: ar, candDur: d, track: track, artist: artist, altTrack: altTrack, targetDur: dur)
            if sc > bestSc {
                bestSc = sc
                bestHash = h
                bestDurMs = Int(max(1.0, d) * 1000.0)
            }
        }
        guard !bestHash.isEmpty && bestSc >= -60,
              let kData = httpRequestSync(url: "https://krcs.kugou.com/search?ver=1&man=yes&client=mobi&keyword=&duration=\(bestDurMs)&hash=\(bestHash)&album_audio_id="),
              let kRoot = (try? JSONSerialization.jsonObject(with: kData)) as? [String: Any],
              let cands = kRoot["candidates"] as? [[String: Any]],
              let c0 = cands.first,
              let cid = c0["id"],
              let akey = c0["accesskey"] as? String,
              let dlData = httpRequestSync(url: "https://lyrics.kugou.com/download?ver=1&client=pc&id=\(cid)&accesskey=\(akey)&fmt=lrc&charset=utf8"),
              let dlRoot = (try? JSONSerialization.jsonObject(with: dlData)) as? [String: Any],
              let b64 = dlRoot["content"] as? String,
              let rawBytes = Data(base64Encoded: b64),
              let lrcStr = String(data: rawBytes, encoding: .utf8) else { return nil }

        let parsed = parseSyncedLrc(lrcStr)
        if parsed.count >= 2 {
            return CachedLyricsData(found: true, isSynced: true, isInstrumental: false, sourceName: "KuGou", lines: parsed)
        }
        return nil
    }

    private static func parseSyncedLrc(_ rawLrc: String) -> [LyricEntry] {
        guard !rawLrc.isEmpty else { return [] }
        guard let tagRx = try? NSRegularExpression(pattern: "\\[(\\d{1,3}):(\\d{2})(?:[\\.:](\\d{1,3}))?\\]"),
              let wordRx = try? NSRegularExpression(pattern: "<\\d{1,3}:\\d{2}(?:[\\.:]\\d{1,3})?>"),
              let creditRx = try? NSRegularExpression(pattern: "^\\s*(作词|作詞|作曲|编曲|編曲|制作人|製作人|混音|母带|录音|和声|词|曲|プロデューサー|작사|작곡|편곡|lyrics\\s+by|composed\\s+by)\\s*[:：]", options: .caseInsensitive) else {
            return []
        }

        var entries: [LyricEntry] = []
        let lines = rawLrc.replacingOccurrences(of: "\u{FEFF}", with: "").components(separatedBy: .newlines)
        for line in lines where !line.isEmpty {
            let nsRange = NSRange(line.startIndex..., in: line)
            let matches = tagRx.matches(in: line, range: nsRange)
            guard let lastMatch = matches.last, let afterRange = Range(lastMatch.range, in: line) else { continue }

            var body = String(line[afterRange.upperBound...])
            body = wordRx.stringByReplacingMatches(in: body, range: NSRange(body.startIndex..., in: body), withTemplate: "")
            body = body.trimmingCharacters(in: .whitespacesAndNewlines)
            if !body.isEmpty && creditRx.firstMatch(in: body, range: NSRange(body.startIndex..., in: body)) != nil {
                continue
            }

            for m in matches {
                guard let r1 = Range(m.range(at: 1), in: line),
                      let r2 = Range(m.range(at: 2), in: line) else { continue }
                let mins = Double(line[r1]) ?? 0
                let secs = Double(line[r2]) ?? 0
                var frac = 0.0
                if m.range(at: 3).location != NSNotFound, let r3 = Range(m.range(at: 3), in: line) {
                    let fs = String(line[r3])
                    let fv = Double(fs) ?? 0
                    frac = (fs.count == 1) ? (fv / 10.0) : ((fs.count == 2) ? (fv / 100.0) : (fv / 1000.0))
                }
                entries.append(LyricEntry(timeSec: max(0.0, mins * 60.0 + secs + frac), text: body))
            }
        }
        entries.sort { $0.timeSec < $1.timeSec }

        var cleaned: [LyricEntry] = []
        for i in 0..<entries.count {
            let cur = entries[i]
            if cur.text.isEmpty {
                let nextT = (i + 1 < entries.count) ? entries[i + 1].timeSec : (cur.timeSec + 10.0)
                if (nextT - cur.timeSec) >= 4.0 && cleaned.last?.text != "♪ • • • ♪" {
                    cleaned.append(LyricEntry(timeSec: cur.timeSec, text: "♪ • • • ♪"))
                }
            } else {
                cleaned.append(cur)
            }
        }
        return cleaned
    }

    private static func buildEstimatedPlainLyrics(_ plain: String, durationSec: Double) -> [LyricEntry] {
        let valid = plain.components(separatedBy: .newlines).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        guard !valid.isEmpty else { return [] }
        let span = max(60.0, durationSec - 10.0)
        let step = span / Double(valid.count)
        return valid.enumerated().map { LyricEntry(timeSec: 4.0 + Double($0.offset) * step, text: $0.element) }
    }

    // MARK: - GitHub Releases OTA Auto-Updater (macOS .app Bundle Swap & Relaunch)
    // MARK: - Live Weather Engine (v1.12.12): IP location + Open-Meteo, refreshed every 30 min
    private func startWeatherBackgroundThread() {
        DispatchQueue.global(qos: .utility).async { [weak self] in
            Thread.sleep(forTimeInterval: 5.0)
            while let self = self, !self.stoppingBg {
                self.fetchWeatherOnce()
                for _ in 0..<1800 {
                    if self.stoppingBg { return }
                    Thread.sleep(forTimeInterval: 1.0)
                }
            }
        }
    }

    private func triggerWeatherRefresh() {
        if weatherIsFetching { return }
        DispatchQueue.global(qos: .utility).async { [weak self] in self?.fetchWeatherOnce() }
    }

    private func wxHttpJson(_ urlStr: String) -> [String: Any]? {
        guard let url = URL(string: urlStr) else { return nil }
        var req = URLRequest(url: url)
        req.timeoutInterval = 12
        req.setValue("MochiNotch-Weather/\(AppVersionString)", forHTTPHeaderField: "User-Agent")
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        let sem = DispatchSemaphore(value: 0)
        var result: [String: Any]? = nil
        URLSession.shared.dataTask(with: req) { data, _, _ in
            if let data = data, let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
                result = obj
            }
            sem.signal()
        }.resume()
        _ = sem.wait(timeout: .now() + 15)
        return result
    }

    private func isRainWeatherCode(_ code: Int) -> Bool {
        return code == 51 || code == 53 || code == 55 || code == 56 || code == 57 ||
               code == 61 || code == 63 || code == 65 || code == 66 || code == 67 ||
               code == 80 || code == 81 || code == 82 || code == 95 || code == 96 || code == 99
    }

    private func tryUpdateWeatherLocation() {
        if let j = wxHttpJson("https://ipwho.is/"),
           (j["success"] as? Bool) == true,
           let lat = (j["latitude"] as? NSNumber)?.doubleValue,
           let lon = (j["longitude"] as? NSNumber)?.doubleValue {
            weatherLat = lat
            weatherLon = lon
            weatherHasLocation = true
            weatherCity = (j["city"] as? String) ?? ""
            weatherRegion = (j["region"] as? String) ?? ""
            weatherCountry = (j["country"] as? String) ?? ""
            return
        }
        if let j = wxHttpJson("https://get.geojs.io/v1/ip/geo.json"),
           let latS = j["latitude"] as? String, let lonS = j["longitude"] as? String,
           let lat = Double(latS), let lon = Double(lonS) {
            weatherLat = lat
            weatherLon = lon
            weatherHasLocation = true
            weatherCity = (j["city"] as? String) ?? ""
            weatherRegion = (j["region_name"] as? String) ?? ""
            weatherCountry = (j["country_name"] as? String) ?? ""
        }
    }

    private func fetchWeatherOnce() {
        if weatherIsFetching { return }
        weatherIsFetching = true
        defer { weatherIsFetching = false }
        if !weatherHasLocation { tryUpdateWeatherLocation() }
        guard weatherHasLocation else { return }

        let urlStr = String(format: "https://api.open-meteo.com/v1/forecast?latitude=%.4f&longitude=%.4f&current=temperature_2m,weather_code,cloud_cover,is_day&hourly=precipitation_probability,weather_code&forecast_days=2&timezone=auto", weatherLat, weatherLon)
        guard let j = wxHttpJson(urlStr), let cur = j["current"] as? [String: Any],
              let temp = (cur["temperature_2m"] as? NSNumber)?.doubleValue else { return }

        // v1.12.19: never publish an unknown/missing weather code ('-1' used to render as
        // permanent cloudiness). Keep the last valid condition instead.
        guard let codeNum = cur["weather_code"] as? NSNumber else { return }
        let parsedCode = Int(codeNum.doubleValue.rounded())
        guard parsedCode >= 0 else { return }

        weatherTempC = CGFloat(temp)
        weatherCode = parsedCode
        if let cloudNum = cur["cloud_cover"] as? NSNumber {
            weatherCloudCover = Int(cloudNum.doubleValue.rounded())
        } else {
            weatherCloudCover = inferCloudCoverFromCode(parsedCode)
        }
        weatherIsDay = ((cur["is_day"] as? NSNumber)?.doubleValue ?? 1) > 0.5

        var maxProb = -1
        var rainSoonCode = false
        if let hourly = j["hourly"] as? [String: Any],
           let times = hourly["time"] as? [String] {
            let curTime = (cur["time"] as? String) ?? ""
            var idx = 0
            // Current timestamps use 15-minute steps (07:15) while hourly entries are on the
            // hour (07:00), so floor to the hour before exact matching (v1.12.19).
            if !curTime.isEmpty {
                let hourPrefix = curTime.count >= 13 ? String(curTime.prefix(13)) : curTime
                var found: Int? = nil
                for (i, t) in times.enumerated() where t == curTime { found = i; break }
                if found == nil && hourPrefix != curTime {
                    // hourPrefix is "yyyy-MM-ddTHH" (13 chars): match the hourly entry in that hour.
                    for (i, t) in times.enumerated() where t.count >= 13 && String(t.prefix(13)) == hourPrefix { found = i; break }
                }
                if let f = found {
                    idx = f
                } else {
                    var bestDist = Int.max
                    for (i, t) in times.enumerated() {
                        var dist = 0
                        let ta = Array(t.utf8)
                        let cb = Array(curTime.utf8)
                        let n = max(ta.count, cb.count)
                        for k in 0..<n {
                            let av = k < ta.count ? Int(ta[k]) : 0
                            let bv = k < cb.count ? Int(cb[k]) : 0
                            if av != bv { dist = abs(av - bv) + (n - k); break }
                            if k == n - 1 { dist = 0 }
                        }
                        if dist < bestDist { bestDist = dist; idx = i }
                    }
                }
            }
            if let probs = hourly["precipitation_probability"] as? [Any] {
                for k in idx..<min(idx + 3, probs.count) {
                    if let pn = probs[k] as? NSNumber {
                        maxProb = max(maxProb, Int(pn.doubleValue.rounded()))
                    }
                }
            }
            if let codes = hourly["weather_code"] as? [Any] {
                for k in idx..<min(idx + 3, codes.count) {
                    if let cn = codes[k] as? NSNumber, isRainWeatherCode(Int(cn.doubleValue)) {
                        rainSoonCode = true
                    }
                }
            }
        }
        weatherRainProbNext3h = maxProb
        weatherReady = true
        evaluateWeatherAlerts(rainSoonCode: rainSoonCode)
    }

    private func evaluateWeatherAlerts(rainSoonCode: Bool) {
        guard weatherReady else { return }
        let today = isoDateString(Date())
        let locText = weatherLocationText()
        let citySuffix = locText.isEmpty ? "" : " • \(locText)"

        let rainingNow = isRainWeatherCode(weatherCode)
        let rainComing = rainingNow || rainSoonCode || weatherRainProbNext3h >= 60
        if rainComing && lastWeatherRainAlertDay != today {
            lastWeatherRainAlertDay = today
            if rainingNow {
                pendingWeatherAlertDetail = L("Sedang hujan sekarang — hati-hati jalan licin~ ☂", "It's raining now — slippery roads, careful~ ☂", "現在雨が降っています — 足元に注意してね~ ☂", "현재 비가 내리고 있어요 — 미끄러운 길 조심하세요~ ☂") + citySuffix
            } else {
                let p = max(0, weatherRainProbNext3h)
                pendingWeatherAlertDetail = L(
                    "Hujan diperkirakan dalam 1-3 jam (probabilitas \(p)%) — bawa payung yaa~ ☂",
                    "Rain expected within 1-3 hours (\(p)%) — bring an umbrella~ ☂",
                    "1〜3時間以内に雨の予報（確率\(p)%）— 傘を持ってね~ ☂",
                    "1~3시간 이내 비 예보 (확률 \(p)%) — 우산을 챙기세요~ ☂") + citySuffix
            }
            return
        }

        let cloudy = (weatherCode == 3) || weatherCloudCover >= 85
        if cloudy && lastWeatherCloudAlertDay != today {
            lastWeatherCloudAlertDay = today
            let cc = max(0, weatherCloudCover)
            pendingWeatherAlertDetail = L(
                "Langit mendung (tutupan awan \(cc)%) — mungkin hujan, tetap waspada yaa~ ☁",
                "Overcast skies (cloud cover \(cc)%) — rain possible, stay alert~ ☁",
                "曇り空です（雲量\(cc)%）— 雨の可能性も、注意してね~ ☁",
                "흐린 하늘입니다 (구름량 \(cc)%) — 비가 올 수 있으니 조심하세요~ ☁") + citySuffix
        }
    }

    private func inferCloudCoverFromCode(_ code: Int) -> Int {
        if code == 0 { return 5 }
        if code == 1 { return 20 }
        if code == 2 { return 50 }
        if code == 3 || code == 45 || code == 48 { return 100 }
        if code == 95 || code == 96 || code == 99 { return 90 }
        if isRainWeatherCode(code) { return 85 }
        if code == 71 || code == 73 || code == 75 || code == 77 || code == 85 || code == 86 { return 80 }
        return 50
    }

    private func weatherConditionText() -> String {
        let c = weatherCode
        if c == 0 { return weatherIsDay ? L("Cerah", "Clear", "快晴", "맑음") : L("Malam Cerah", "Clear Night", "晴れた夜", "맑은 밤") }
        if c == 1 { return L("Cerah Berawan", "Mostly Clear", "ほぼ快晴", "대체로 맑음") }
        if c == 2 { return L("Berawan Sebagian", "Partly Cloudy", "ところにより曇り", "부분적 흐림") }
        if c == 3 { return L("Mendung", "Overcast", "曇り", "흐림") }
        if c == 45 || c == 48 { return L("Kabut", "Foggy", "霧", "안개") }
        if c == 51 || c == 53 || c == 55 || c == 56 || c == 57 { return L("Gerimis", "Drizzle", "霧雨", "이슬비") }
        if c == 61 || c == 63 || c == 65 || c == 66 || c == 67 { return L("Hujan", "Rain", "雨", "비") }
        if c == 80 || c == 81 || c == 82 { return L("Hujan Lokal", "Rain Showers", "にわか雨", "소나기") }
        if c == 71 || c == 73 || c == 75 || c == 77 || c == 85 || c == 86 { return L("Salju", "Snow", "雪", "눈") }
        if c == 95 || c == 96 || c == 99 { return L("Badai Petir", "Thunderstorm", "雷雨", "천둥번개") }
        return L("Berawan", "Cloudy", "曇り", "흐림")
    }

    // Location label (v1.12.13): "Region • City" (e.g. prefecture • city in Japan) when they
    // differ, otherwise just the city (or the region alone).
    private func weatherLocationText() -> String {
        if weatherCity.isEmpty { return weatherRegion }
        if !weatherRegion.isEmpty && weatherRegion.caseInsensitiveCompare(weatherCity) != .orderedSame {
            return "\(weatherRegion) • \(weatherCity)"
        }
        return weatherCity
    }

    private func weatherSymbolText() -> String {
        let c = weatherCode
        if c == 0 { return weatherIsDay ? "☀" : "☾" }
        if c == 95 || c == 96 || c == 99 { return "⚡" }
        if c == 71 || c == 73 || c == 75 || c == 77 || c == 85 || c == 86 { return "❄" }
        if isRainWeatherCode(c) { return "☂" }
        return "☁"
    }

    private func startOtaBackgroundChecker() {
        DispatchQueue.global(qos: .background).async { [weak self] in
            Thread.sleep(forTimeInterval: 6.0)
            while let self = self, !self.stoppingBg {
                self.checkGitHubReleaseOnce(manual: false)
                for _ in 0..<1800 {
                    if self.stoppingBg { return }
                    Thread.sleep(forTimeInterval: 1.0)
                }
            }
        }
    }

    private func triggerManualOtaCheck() {
        guard !otaIsChecking && !otaIsDownloading else { return }
        setSpeech(L(
            "Mengecek rilis terbaru di GitHub... ♪",
            "Checking latest release on GitHub... ♪",
            "GitHubで最新リリースを確認中... ♪",
            "GitHub에서 최신 릴리스 확인 중... ♪"
        ))
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            self?.checkGitHubReleaseOnce(manual: true)
        }
    }

    private func checkGitHubReleaseOnce(manual: Bool) {
        guard !otaIsChecking && !otaIsDownloading else { return }
        otaIsChecking = true
        defer { otaIsChecking = false }

        guard let data = Self.httpRequestSync(url: GitHubLatestApiUrl),
              let root = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let rawTag = root["tag_name"] as? String else {
            if manual {
                pendingSpeechFromBg = L(
                    "Gagal cek GitHub (periksa koneksi internet yaa)~",
                    "Could not reach GitHub (check internet connection)~",
                    "GitHubに接続できなかったよ~",
                    "GitHub에 연결할 수 없어요~"
                )
            }
            return
        }

        let cleanRemote = Self.normalizeVer(rawTag)
        var foundMacZip = ""
        if let assets = root["assets"] as? [[String: Any]] {
            for a in assets {
                if let u = a["browser_download_url"] as? String,
                   u.lowercased().hasSuffix("mochinotch-macos.zip") {
                    foundMacZip = u
                    break
                }
            }
        }

        if Self.isNewerVersion(remote: cleanRemote, local: AppVersionString) {
            let alreadyNotified = otaUpdateAvailable && (otaLatestVersion == cleanRemote)
            otaLatestVersion = cleanRemote
            otaDownloadMacZipUrl = foundMacZip.isEmpty ? GitHubFallbackMacZipUrl : foundMacZip
            otaUpdateAvailable = true
            pendingMenuRebuildFromBg = true
            if manual || !alreadyNotified {
                pendingSpeechFromBg = L(
                    "Rilis baru v\(cleanRemote) tersedia di GitHub! Klik OTA buat update~ ♥",
                    "New release v\(cleanRemote) on GitHub! Click OTA to update~ ♥",
                    "新バージョン v\(cleanRemote) が公開中！OTAで更新できるよ~ ♥",
                    "새 버전 v\(cleanRemote) 출시! OTA 버튼으로 업데이트하세요~ ♥"
                )
            }
        } else {
            otaUpdateAvailable = false
            if manual {
                pendingSpeechFromBg = L(
                    "MochiNotch v\(AppVersionString) sudah versi paling baru! (^ω^) ♥",
                    "MochiNotch v\(AppVersionString) is already the latest version! (^ω^) ♥",
                    "MochiNotch v\(AppVersionString) は最新バージョンだよ！ (^ω^) ♥",
                    "MochiNotch v\(AppVersionString) 이미 최신 버전이에요! (^ω^) ♥"
                )
            }
        }
    }

    private static func normalizeVer(_ s: String) -> String {
        var clean = s.trimmingCharacters(in: .whitespacesAndNewlines)
        if clean.lowercased().hasPrefix("v") { clean.removeFirst() }
        if let dash = clean.firstIndex(of: "-") { clean = String(clean[..<dash]) }
        return clean
    }

    private static func isNewerVersion(remote: String, local: String) -> Bool {
        let rParts = normalizeVer(remote).split(separator: ".").compactMap { Int($0) }
        let lParts = normalizeVer(local).split(separator: ".").compactMap { Int($0) }
        let n = max(rParts.count, lParts.count)
        for i in 0..<n {
            let rv = i < rParts.count ? rParts[i] : 0
            let lv = i < lParts.count ? lParts[i] : 0
            if rv > lv { return true }
            if rv < lv { return false }
        }
        return false
    }

    private func startOtaDownloadAndApply() {
        guard !otaIsDownloading else { return }
        otaIsDownloading = true
        otaDownloadPercent = 5
        let targetVer = otaLatestVersion.isEmpty ? "latest" : otaLatestVersion
        setSpeech(L(
            "Mengunduh update OTA macOS v\(targetVer) dari GitHub... ♥",
            "Downloading macOS OTA update v\(targetVer) from GitHub... ♥",
            "GitHubからmacOS版 v\(targetVer) をダウンロード中... ♥",
            "GitHub에서 macOS용 v\(targetVer) 다운로드 중... ♥"
        ))

        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            guard let self = self else { return }
            let urlStr = self.otaDownloadMacZipUrl.isEmpty ? GitHubFallbackMacZipUrl : self.otaDownloadMacZipUrl
            let tempDir = FileManager.default.temporaryDirectory.appendingPathComponent("MochiNotchOTA_\(UUID().uuidString.prefix(8))")
            try? FileManager.default.createDirectory(at: tempDir, withIntermediateDirectories: true)
            let zipPath = tempDir.appendingPathComponent("MochiNotch-macOS.zip")
            let extractDir = tempDir.appendingPathComponent("extracted")

            guard let url = URL(string: urlStr),
                  let zipData = try? Data(contentsOf: url),
                  zipData.count > 30000 else {
                self.otaIsDownloading = false
                self.pendingSpeechFromBg = self.L("Gagal mengunduh update OTA macOS~", "macOS OTA download failed~", "OTAダウンロードに失敗したよ~", "OTA 다운로드 실패~")
                return
            }

            self.otaDownloadPercent = 75
            do {
                try zipData.write(to: zipPath)
                try FileManager.default.createDirectory(at: extractDir, withIntermediateDirectories: true)

                let ditto = Process()
                ditto.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
                ditto.arguments = ["-x", "-k", zipPath.path, extractDir.path]
                try ditto.run()
                ditto.waitUntilExit()

                let newAppURL = extractDir.appendingPathComponent("MochiNotch.app")
                let newExec = newAppURL.appendingPathComponent("Contents/MacOS/MochiNotch")
                guard FileManager.default.fileExists(atPath: newExec.path) else {
                    throw NSError(domain: "MochiOTA", code: 2)
                }

                // Clear quarantine attribute on extracted bundle
                let xattr = Process()
                xattr.executableURL = URL(fileURLWithPath: "/usr/bin/xattr")
                xattr.arguments = ["-cr", newAppURL.path]
                try? xattr.run()
                xattr.waitUntilExit()

                self.otaDownloadPercent = 100
                self.saveSettings()

                let curBundlePath = Bundle.main.bundlePath
                if curBundlePath.hasSuffix(".app") {
                    let pid = ProcessInfo.processInfo.processIdentifier
                    let script = """
                    while kill -0 \(pid) 2>/dev/null; do sleep 0.2; done
                    rm -rf "\(curBundlePath).old"
                    mv "\(curBundlePath)" "\(curBundlePath).old" && mv "\(newAppURL.path)" "\(curBundlePath)"
                    rm -rf "\(curBundlePath).old" "\(tempDir.path)"
                    open -n "\(curBundlePath)" --args --ota-relaunch
                    """
                    let sh = Process()
                    sh.executableURL = URL(fileURLWithPath: "/bin/sh")
                    sh.arguments = ["-c", script]
                    try sh.run()
                    DispatchQueue.main.async {
                        NSApp.terminate(nil)
                    }
                } else {
                    // Running standalone binary outside .app -> reveal extracted .app
                    DispatchQueue.main.async {
                        NSWorkspace.shared.activateFileViewerSelecting([newAppURL])
                        self.otaIsDownloading = false
                    }
                }
            } catch {
                self.otaIsDownloading = false
                self.pendingSpeechFromBg = self.L("Gagal memasang update OTA macOS~", "Failed to apply macOS OTA update~", "OTA更新の適用に失敗したよ~", "OTA 업데이트 적용 실패~")
            }
        }
    }

    // MARK: - CoreGraphics Vector Rendering (Flipped Top-Left Coordinates)
    func renderNotch(in ctx: CGContext, size: CGSize) {
        hitZones.removeAll(keepingCapacity: true)
        let th = themes[themeIndex]
        let cx = size.width * 0.5
        let w = max(80, min(size.width - 34, curW))
        let h = max(6, min(size.height - 14, curH))

        // Soft pastel outer shadow
        for layer in stride(from: 3, through: 1, by: -1) {
            let pad = CGFloat(layer) * 2.0
            let shadowPath = buildNotchCGPath(cx: cx, w: w + pad * 2, h: h + pad)
            ctx.saveGState()
            ctx.addPath(shadowPath)
            ctx.setFillColor(rgba(0, 0, 0, CGFloat(4 - layer) * 0.08).cgColor)
            ctx.fillPath()
            ctx.restoreGState()
        }

        // Main Notch Silhouette
        let mainPath = buildNotchCGPath(cx: cx, w: w, h: h)
        ctx.saveGState()
        ctx.addPath(mainPath)
        ctx.clip()

        let colors = [th.bgTop.cgColor, th.bgBottom.cgColor] as CFArray
        if let grad = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: colors, locations: [0.0, 1.0]) {
            ctx.drawLinearGradient(grad, start: CGPoint(x: cx, y: 0), end: CGPoint(x: cx, y: h), options: [])
        }

        if expandBlend < 0.35 {
            drawCompactOrHoverContent(ctx: ctx, th: th, cx: cx, w: w, h: h)
        }
        if expandBlend > 0.12 {
            drawExpandedDashboard(ctx: ctx, th: th, cx: cx, w: w, h: h, alpha: expandBlend)
        }
        ctx.restoreGState()

        // Glowing rim border (tints dynamically with Hardware Status Event color!)
        ctx.saveGState()
        ctx.addPath(mainPath)
        let rimColor = (hwEventTimer > 0) ? activeHwEventColor.withFactor(0.88) : th.borderGlow
        ctx.setStrokeColor(rimColor.cgColor)
        ctx.setLineWidth(hwEventTimer > 0 ? 1.7 : 1.4)
        ctx.strokePath()

        // Hide top y=0 seam so it merges into top Mac screen bezel
        ctx.setStrokeColor(th.bgTop.cgColor)
        ctx.setLineWidth(2.4)
        ctx.move(to: CGPoint(x: cx - w * 0.5 - 14, y: 0))
        ctx.addLine(to: CGPoint(x: cx + w * 0.5 + 14, y: 0))
        ctx.strokePath()
        ctx.restoreGState()

        drawParticles(ctx: ctx)
    }

    private func buildNotchCGPath(cx: CGFloat, w: CGFloat, h: CGFloat) -> CGPath {
        let er = max(1.0, min(13.0, h * 0.36))
        let br = max(2.0, min(20.0, min(w * 0.25, h * 0.48)))
        let left = cx - w * 0.5
        let right = cx + w * 0.5

        let p = CGMutablePath()
        p.move(to: CGPoint(x: left - er, y: 0))
        p.addQuadCurve(to: CGPoint(x: left, y: er), control: CGPoint(x: left, y: 0))
        p.addLine(to: CGPoint(x: left, y: h - br))
        p.addQuadCurve(to: CGPoint(x: left + br, y: h), control: CGPoint(x: left, y: h))
        p.addLine(to: CGPoint(x: right - br, y: h))
        p.addQuadCurve(to: CGPoint(x: right, y: h - br), control: CGPoint(x: right, y: h))
        p.addLine(to: CGPoint(x: right, y: er))
        p.addQuadCurve(to: CGPoint(x: right + er, y: 0), control: CGPoint(x: right, y: 0))
        p.closeSubpath()
        return p
    }

    private func fillRoundRect(_ ctx: CGContext, _ r: CGRect, radius: CGFloat, fill: NSColor, stroke: NSColor? = nil, lineWidth: CGFloat = 1.0) {
        let rad = max(0, min(radius, min(r.width, r.height) * 0.5))
        let path = CGPath(roundedRect: r, cornerWidth: rad, cornerHeight: rad, transform: nil)
        ctx.saveGState()
        ctx.addPath(path)
        ctx.setFillColor(fill.cgColor)
        ctx.fillPath()
        if let st = stroke {
            ctx.addPath(path)
            ctx.setStrokeColor(st.cgColor)
            ctx.setLineWidth(lineWidth)
            ctx.strokePath()
        }
        ctx.restoreGState()
    }

    private func drawText(_ text: String, in rect: CGRect, font: NSFont, color: NSColor, align: NSTextAlignment = .left, truncate: Bool = true) {
        let style = NSMutableParagraphStyle()
        style.alignment = align
        if truncate { style.lineBreakMode = .byTruncatingTail }
        let attrs: [NSAttributedString.Key: Any] = [
            .font: font,
            .foregroundColor: color,
            .paragraphStyle: style
        ]
        let nsStr = text as NSString
        let sz = nsStr.size(withAttributes: attrs)
        let drawR = CGRect(x: rect.minX, y: rect.minY + (rect.height - sz.height) * 0.5, width: rect.width, height: sz.height + 2)
        nsStr.draw(with: drawR, options: [.usesLineFragmentOrigin], attributes: attrs)
    }

    private func measureText(_ text: String, font: NSFont) -> CGSize {
        return (text as NSString).size(withAttributes: [.font: font])
    }

    private func drawCompactOrHoverContent(ctx: CGContext, th: NotchTheme, cx: CGFloat, w: CGFloat, h: CGFloat) {
        let alpha = max(0, min(1, 1.0 - expandBlend * 2.8))
        guard alpha > 0.02 else { return }

        let left = cx - w * 0.5
        let right = cx + w * 0.5
        let midY = h * 0.52

        if hwEventTimer > 0 && !isExpanded && w > 270 {
            drawHardwareEventToastCompact(ctx: ctx, th: th, left: left, right: right, w: w, h: h, alpha: alpha)
            return
        }

        drawKawaiiMascot(ctx: ctx, cx: left + 28, cy: midY + 2, radius: 13.5, alpha: alpha)

        let fmt = DateFormatter()
        fmt.dateFormat = "HH:mm"
        let timeStr = fmt.string(from: Date())
        let timeFont = NSFont.systemFont(ofSize: 12.5, weight: .bold)
        let ts = measureText(timeStr, font: timeFont)

        // If MacBook has a physical camera notch in the center, place clock nicely on left wing when compact
        let tx = left + 50
        drawText(timeStr, in: CGRect(x: tx, y: 7, width: ts.width + 8, height: 20), font: timeFont, color: th.textPrimary.withFactor(alpha))

        // Calendar date under the clock (v1.12.6)
        let dateFmt = DateFormatter()
        dateFmt.locale = Locale(identifier: langIndex == 1 ? "en_US" : (langIndex == 2 ? "ja_JP" : (langIndex == 3 ? "ko_KR" : "id_ID")))
        dateFmt.dateFormat = "EEE, d MMM yyyy"
        let dateStr = dateFmt.string(from: Date())
        let dateFont = NSFont.systemFont(ofSize: 9.5)
        let dateW = measureText(dateStr, font: dateFont).width
        drawText(dateStr, in: CGRect(x: tx + 1, y: 28, width: 150, height: 13), font: dateFont, color: th.textSecondary.withFactor(alpha * 0.92))
        // Right edge of the wider of clock/date — lyric pill starts after this (v1.12.15)
        let clockBlockRight = tx + max(ts.width, dateW + 1)

        mediaLock.lock()
        let npTitle = nowPlayingTitle
        let npPlaying = nowPlayingActive
        mediaLock.unlock()

        if isHovering && !isExpanded && w > 275 {
            let hint = (!npTitle.isEmpty && npPlaying)
                ? "♪ \(npTitle)"
                : L("Klik aku ♥", "Click me ♥", "クリック ♥", "클릭해줘 ♥")
            let hf = NSFont.systemFont(ofSize: 10.5, weight: .bold)
            let hs = measureText(hint, font: hf)
            // v1.12.16: cap by the date-aware clock block right, not clock width (hover pill anchored right could overlap the date)
            let maxPW = max(80, right - (clockBlockRight + 16) - 14)
            let pillW = min(maxPW, hs.width + 18)
            let pill = CGRect(x: right - pillW - 14, y: midY - 11, width: pillW, height: 22)
            fillRoundRect(ctx, pill, radius: 11, fill: th.accentSoft.withFactor(alpha))
            drawText(hint, in: pill.insetBy(dx: 6, dy: 0), font: hf, color: th.accent.withFactor(alpha), align: .center)
        } else if pomoRunning {
            let pStr = String(format: "🍅 %02d:%02d", pomoRemainSec / 60, pomoRemainSec % 60)
            let pf = NSFont.systemFont(ofSize: 10.5, weight: .bold)
            let ps = measureText(pStr, font: pf)
            let pillW = ps.width + 16
            let pill = CGRect(x: right - pillW - 14, y: midY - 10.5, width: pillW, height: 21)
            fillRoundRect(ctx, pill, radius: 10, fill: th.accentSoft.withFactor(alpha))
            drawText(pStr, in: pill, font: pf, color: th.accent.withFactor(alpha), align: .center)
        } else if hasActiveCompactMiniLyric() && w > 295 {
            let eqRight = right - 14
            drawMiniEqualizer(ctx: ctx, x: eqRight - 24, midY: midY, w: 22, maxH: 13, color: th.accent, alpha: alpha)

            let pillLeft = max(clockBlockRight + 8, (hardwareNotchWidth > 0 ? (cx + hardwareNotchWidth * 0.5 + 6) : (clockBlockRight + 8)))
            let pillRight = eqRight - 30
            if pillRight - pillLeft >= 55 {
                let pill = CGRect(x: pillLeft, y: midY - 10.5, width: pillRight - pillLeft, height: 21)
                fillRoundRect(ctx, pill, radius: 10, fill: th.accentSoft.withFactor(alpha * 0.85))

                let ease = 1.0 - pow(1.0 - max(0, min(1, lyricSlideAnim)), 3.0)
                let miniLine = "♫ " + currentLyricText
                let lf = NSFont.systemFont(ofSize: 10.2, weight: .bold)
                let ls = measureText(miniLine, font: lf)
                let clipBox = pill.insetBy(dx: 7, dy: 0)

                ctx.saveGState()
                ctx.clip(to: clipBox)
                if ls.width <= clipBox.width + 2 {
                    drawText(miniLine, in: clipBox.offsetBy(dx: 0, dy: (1.0 - ease) * 6.0), font: lf, color: th.accent.withFactor(alpha * (0.35 + 0.65 * ease)), align: .center)
                } else {
                    let wait = max(0, lyricMarqueeTimer - 0.85)
                    let loop = miniLine + "     •     "
                    let unitW = max(40, measureText(loop, font: lf).width)
                    let scrollX = (wait * 28).truncatingRemainder(dividingBy: unitW)
                    drawText(loop + miniLine, in: CGRect(x: clipBox.minX - scrollX, y: clipBox.minY, width: unitW * 2.5, height: clipBox.height), font: lf, color: th.accent.withFactor(alpha), align: .left, truncate: false)
                }
                ctx.restoreGState()
            }
        } else if !droppedFiles.isEmpty {
            let fStr = "\(droppedFiles.count)" + L(" File", " Files", " 個", "개")
            let ff = NSFont.systemFont(ofSize: 10.5, weight: .bold)
            let fs = measureText(fStr, font: ff)
            let pill = CGRect(x: right - fs.width - 28, y: midY - 10.5, width: fs.width + 16, height: 21)
            fillRoundRect(ctx, pill, radius: 10, fill: th.accentSoft.withFactor(alpha))
            drawText(fStr, in: pill, font: ff, color: th.accent.withFactor(alpha), align: .center)
        } else {
            let eqRight = right - 16
            if weatherReady {
                // Live weather temp (v1.12.12) left of the equalizer on the compact notch
                let weatherTxt = "\(weatherSymbolText()) \(Int(weatherTempC.rounded()))°"
                let tw = measureText(weatherTxt, font: fontPetLevel).width
                drawText(weatherTxt, in: CGRect(x: eqRight - 30 - tw - 6, y: midY - 7, width: tw + 4, height: 14), font: fontPetLevel, color: th.textSecondary.withFactor(alpha))
            }
            drawMiniEqualizer(ctx: ctx, x: eqRight - 30, midY: midY, w: 24, maxH: 14, color: th.accent, alpha: alpha)
            drawText("♥", in: CGRect(x: eqRight - 4, y: 0, width: 14, height: h), font: NSFont.systemFont(ofSize: 10.5), color: th.accent.withFactor(alpha))
        }
    }

    private func drawExpandedDashboard(ctx: CGContext, th: NotchTheme, cx: CGFloat, w: CGFloat, h: CGFloat, alpha: CGFloat) {
        let left = cx - w * 0.5 + 16
        let right = cx + w * 0.5 - 16
        let innerW = right - left

        let petBox = CGRect(x: left, y: 12, width: 64, height: 64)
        hitZones.append(HitZone(id: "pet", rect: petBox))
        let petHov = (hoveredZoneId == "pet")
        fillRoundRect(ctx, petBox, radius: 16, fill: (petHov ? th.cardHover : th.accentSoft).withFactor(alpha), stroke: th.accent.withFactor(alpha * (petHov ? 0.85 : 0.35)))
        drawKawaiiMascot(ctx: ctx, cx: petBox.midX, cy: petBox.minY + petBox.height * 0.55, radius: 22, alpha: alpha)

        // Top-right mini action pills
        let topIds = (otaUpdateAvailable || otaIsDownloading)
            ? ["btn_close", "btn_pin", "btn_theme", "btn_pet_switch", "btn_lang", "btn_ota"]
            : ["btn_close", "btn_pin", "btn_theme", "btn_pet_switch", "btn_lang"]
        var curRight = right
        for tid in topIds {
            let bw: CGFloat = (tid == "btn_ota") ? 46 : ((tid == "btn_lang") ? 28 : 24)
            let br = CGRect(x: curRight - bw, y: 12, width: bw, height: 24)
            hitZones.append(HitZone(id: tid, rect: br))
            let active = (tid == "btn_pin" && isPinned) || (tid == "btn_ota")
            let label: String
            switch tid {
            case "btn_close": label = "×"
            case "btn_pin": label = "•"
            case "btn_theme": label = "✦"
            case "btn_pet_switch": label = "♥"
            case "btn_lang": label = Loc.langCodes[langIndex]
            case "btn_ota": label = otaIsDownloading ? "\(otaDownloadPercent)%" : "OTA"
            default: label = "•"
            }
            drawActionButton(ctx: ctx, th: th, r: br, text: label, hover: hoveredZoneId == tid, primary: active, alpha: alpha, fontSize: 9.5)
            curRight -= (bw + 4)
        }

        let mascotNames = [
            L("Mochi Cat", "Mochi Cat", "もちネコ", "모찌 고양이"),
            L("Sakura Bunny", "Sakura Bunny", "さくらウサギ", "사쿠라 토끼"),
            L("Boba Bear", "Boba Bear", "ボバクマ", "보바 곰돌이"),
            L("Matcha Frog", "Matcha Frog", "抹茶カエル", "말차 개구리")
        ]
        let infoLeft = petBox.maxX + 10
        let petName = mascotNames[mascotIndex]
        let ns = measureText(petName, font: fontPetName)
        drawText(petName, in: CGRect(x: infoLeft, y: 11, width: ns.width + 6, height: 20), font: fontPetName, color: th.textPrimary.withFactor(alpha))
        drawText("♥ Lv.\(affectionLevel)", in: CGRect(x: infoLeft + ns.width + 6, y: 12, width: 70, height: 18), font: fontPetLevel, color: th.accent.withFactor(alpha))

        // Live wall clock with seconds in the expanded header (v1.12.7).
        // v1.12.8: never overlap the top-right button row (the OTA badge extends that row
        // leftwards): draw HH:mm:ss only if it fits before the buttons, else the shorter
        // HH:mm, else skip the clock entirely (the OTA badge takes priority).
        let lvlText = "♥ Lv.\(affectionLevel)"
        let lvlW = measureText(lvlText, font: fontPetLevel).width
        var buttonsTotalWCalc: CGFloat = 0
        for tid in topIds {
            let bw: CGFloat = (tid == "btn_ota") ? 46 : ((tid == "btn_lang") ? 28 : 24)
            buttonsTotalWCalc += bw + 4
        }
        if !topIds.isEmpty { buttonsTotalWCalc -= 4 }
        let buttonsLeft = right - buttonsTotalWCalc
        let clockX = infoLeft + ns.width + 16 + lvlW
        let clockFmt = DateFormatter()
        clockFmt.dateFormat = "HH:mm:ss"
        var clockStr = clockFmt.string(from: Date())
        var clockW = measureText(clockStr, font: fontPetLevel).width
        if clockX + clockW > buttonsLeft - 8 {
            clockFmt.dateFormat = "HH:mm"
            clockStr = clockFmt.string(from: Date())
            clockW = measureText(clockStr, font: fontPetLevel).width
        }
        if clockX + clockW <= buttonsLeft - 8 {
            drawText(clockStr, in: CGRect(x: clockX, y: 12, width: max(10, buttonsLeft - clockX - 2), height: 18), font: fontPetLevel, color: th.textSecondary.withFactor(alpha))
        }

        let bubbleRect = CGRect(x: infoLeft, y: 39, width: max(100, right - infoLeft), height: 37)
        hitZones.append(HitZone(id: "speech", rect: bubbleRect))
        if hwEventTimer > 0 && activeHwEventKind != .none {
            fillRoundRect(ctx, bubbleRect, radius: 11, fill: activeHwEventColor.withFactor(0.18 * alpha), stroke: activeHwEventColor.withFactor(0.78 * alpha), lineWidth: 1.3)
            drawHardwareEventVectorIcon(ctx: ctx, kind: activeHwEventKind, cx: bubbleRect.minX + 20, cy: bubbleRect.midY, r: 12.5, col: activeHwEventColor, elapsed: hwEventElapsed, alpha: alpha)
            let tx = bubbleRect.minX + 38
            let tw = max(40, bubbleRect.maxX - tx - 8)
            drawText(activeHwEventTitle, in: CGRect(x: tx, y: bubbleRect.minY + 3, width: tw, height: 16), font: NSFont.systemFont(ofSize: 10.4, weight: .bold), color: th.textPrimary.withFactor(alpha))
            drawText(activeHwEventSub, in: CGRect(x: tx, y: bubbleRect.minY + 19, width: tw, height: 14), font: NSFont.systemFont(ofSize: 9.2, weight: .semibold), color: activeHwEventColor.withFactor(alpha))
        } else {
            fillRoundRect(ctx, bubbleRect, radius: 11, fill: (hoveredZoneId == "speech" ? th.cardHover : th.cardBg).withFactor(alpha), stroke: th.accent.withFactor(alpha * 0.3))
            drawText(speechText, in: bubbleRect.insetBy(dx: 9, dy: 2), font: fontSpeech, color: th.textPrimary.withFactor(alpha))
        }

        // 6 Localized Tabs
        let fileTitle = !droppedFiles.isEmpty
            ? L("• File (\(droppedFiles.count))", "• Files (\(droppedFiles.count))", "• ファイル(\(droppedFiles.count))", "• 파일 (\(droppedFiles.count))")
            : L("• Drop File", "• File Drop", "• ファイル", "• 파일")
        let todayPendingCal = countPendingActivities(on: Date())
        let calTitle = todayPendingCal > 0
            ? L("✦ Agenda(\(todayPendingCal))", "✦ Plan(\(todayPendingCal))", "✦ 予定(\(todayPendingCal))", "✦ 일정(\(todayPendingCal))")
            : L("✦ Agenda", "✦ Calendar", "✦ カレンダー", "✦ 일정")
        let tabTitles = [
            L("♪ Musik", "♪ Music", "♪ 音楽", "♪ 음악"),
            L("♫ Lirik", "♫ Lyrics", "♫ 歌詞", "♫ 가사"),
            fileTitle,
            L("♥ Fokus", "♥ Focus", "♥ 集中", "♥ 집중"),
            calTitle,
            L("• Sistem", "• System", "• システム", "• 시스템")
        ]
        let tabGap: CGFloat = 3.5
        let tabW = (innerW - tabGap * 5) / 6.0

        // Sliding selection pill (glides smoothly to the active tab, no bounce; stretches slightly with velocity like liquid)
        var pillRect: CGRect
        if tabPillX >= 0 && tabPillW > 1 {
            pillRect = CGRect(x: tabPillX, y: 84, width: max(10, tabPillW), height: 26)
        } else {
            pillRect = CGRect(x: left + CGFloat(activeTab.rawValue) * (tabW + tabGap), y: 84, width: tabW, height: 26)
        }
        let pillStretch = min(9.0, abs(tabPillVelX) * 0.55)
        pillRect = CGRect(x: pillRect.minX - pillStretch * 0.5, y: 84, width: pillRect.width + pillStretch, height: 26)
        fillRoundRect(ctx, pillRect, radius: 12, fill: th.accent.withFactor(alpha * 0.94), stroke: th.accent.withFactor(alpha * 0.35))

        for i in 0..<6 {
            let tr = CGRect(x: left + CGFloat(i) * (tabW + tabGap), y: 84, width: tabW, height: 26)
            let tid = "tab_\(i)"
            hitZones.append(HitZone(id: tid, rect: tr))
            let overlapW = min(tr.maxX, pillRect.maxX) - max(tr.minX, pillRect.minX)
            let cover = max(0.0, min(1.0, overlapW / max(1.0, tabW)))
            let tabBg = (hoveredZoneId == tid && cover < 0.5) ? th.cardHover : th.cardBg
            let tabFg = th.textPrimary.blendedToward(rgba(24, 16, 28), fraction: cover)
            fillRoundRect(ctx, tr, radius: 12, fill: tabBg.withFactor(alpha * (1 - cover * 0.85)))
            drawText(tabTitles[i], in: tr, font: fontTabBar, color: tabFg.withFactor(alpha), align: .center)
        }

        // Dynamic Island morph: outgoing slides/fades/scales out, incoming springs in
        let contentRect = CGRect(x: left, y: 117, width: innerW, height: 99)
        if let outgoing = outgoingTab, outgoing != activeTab, tabTransitionT < 1 {
            let t = max(0.0, min(1.0, tabTransitionT))
            // v1.12.3 smoother motion: easeInOutCubic (gentle start AND gentle landing) instead of easeOutCubic
            let ease: CGFloat
            if t < 0.5 {
                ease = 4 * t * t * t
            } else {
                let u = -2 * t + 2
                ease = 1 - (u * u * u) / 2
            }
            let fadeIn = t * t * (3 - 2 * t) // smoothstep for opacity crossfade

            // Outgoing tab first (directional slide + shrink); its hit zones are discarded afterwards
            let zoneMark = hitZones.count
            drawTabContentTransformed(ctx: ctx, th: th, tab: outgoing, area: contentRect, alpha: alpha * (1 - fadeIn),
                                      offX: -tabTransitionDir * ease * 16, offY: -ease * 3, scale: 1 - 0.025 * ease)
            if hitZones.count > zoneMark {
                hitZones.removeLast(hitZones.count - zoneMark)
            }

            // Incoming tab slides in from the travel direction, rising + settling to full size
            drawTabContentTransformed(ctx: ctx, th: th, tab: activeTab, area: contentRect, alpha: alpha * fadeIn,
                                      offX: tabTransitionDir * (1 - ease) * 16, offY: (1 - ease) * 5, scale: 0.97 + 0.03 * ease)
        } else {
            drawTabContent(ctx: ctx, th: th, tab: activeTab, area: contentRect, alpha: alpha)
        }
    }

    private func drawTabContent(ctx: CGContext, th: NotchTheme, tab: NotchTab, area: CGRect, alpha: CGFloat) {
        switch tab {
        case .music:    drawMusicTab(ctx: ctx, th: th, area: area, alpha: alpha)
        case .lyrics:   drawLyricsTab(ctx: ctx, th: th, area: area, alpha: alpha)
        case .files:    drawFilesTab(ctx: ctx, th: th, area: area, alpha: alpha)
        case .focus:    drawFocusTab(ctx: ctx, th: th, area: area, alpha: alpha)
        case .calendar: drawCalendarTab(ctx: ctx, th: th, area: area, alpha: alpha)
        case .system:   drawSystemTab(ctx: ctx, th: th, area: area, alpha: alpha)
        }
    }

    private func drawTabContentTransformed(ctx: CGContext, th: NotchTheme, tab: NotchTab, area: CGRect, alpha: CGFloat, offX: CGFloat, offY: CGFloat, scale: CGFloat) {
        ctx.saveGState()
        if abs(offX) > 0.01 || abs(offY) > 0.01 {
            ctx.translateBy(x: offX, y: offY)
        }
        if abs(scale - 1) > 0.001 {
            let ccx = area.midX
            let ccy = area.midY
            ctx.translateBy(x: ccx, y: ccy)
            ctx.scaleBy(x: scale, y: scale)
            ctx.translateBy(x: -ccx, y: -ccy)
        }
        drawTabContent(ctx: ctx, th: th, tab: tab, area: area, alpha: alpha)
        ctx.restoreGState()
    }

    private func drawMusicTab(ctx: CGContext, th: NotchTheme, area: CGRect, alpha: CGFloat) {
        let leftW = area.width * 0.61
        let musicCard = CGRect(x: area.minX, y: area.minY, width: leftW, height: area.height)
        fillRoundRect(ctx, musicCard, radius: 14, fill: th.cardBg.withFactor(alpha))

        // Spinning Vinyl
        let discR: CGFloat = 19
        let discCX = musicCard.minX + 28
        let discCY = musicCard.minY + 27
        hitZones.append(HitZone(id: "vinyl", rect: CGRect(x: discCX - discR, y: discCY - discR, width: discR * 2, height: discR * 2)))

        ctx.saveGState()
        ctx.translateBy(x: discCX, y: discCY)
        ctx.rotate(by: vinylAngle * .pi / 180.0)
        ctx.setFillColor(rgba(32, 28, 42, alpha).cgColor)
        ctx.fillEllipse(in: CGRect(x: -discR, y: -discR, width: discR * 2, height: discR * 2))
        ctx.setFillColor(th.accent.withFactor(alpha).cgColor)
        ctx.fillEllipse(in: CGRect(x: -discR * 0.4, y: -discR * 0.4, width: discR * 0.8, height: discR * 0.8))
        ctx.setFillColor(th.bgBottom.withFactor(alpha).cgColor)
        ctx.fillEllipse(in: CGRect(x: -2.5, y: -2.5, width: 5, height: 5))
        ctx.restoreGState()

        mediaLock.lock()
        let curTitle = nowPlayingTitle
        let curArtist = nowPlayingArtist
        let playing = nowPlayingActive
        mediaLock.unlock()

        let npLeft = musicCard.minX + 53
        let npWidth = max(60, musicCard.maxX - npLeft - 10)

        if !curTitle.isEmpty {
            hitZones.append(HitZone(id: "goto_lyrics", rect: CGRect(x: npLeft, y: musicCard.minY + 6, width: npWidth, height: 38)))
            drawText(curTitle, in: CGRect(x: npLeft, y: musicCard.minY + 8, width: npWidth, height: 17), font: NSFont.systemFont(ofSize: 10.8, weight: .bold), color: th.textPrimary.withFactor(alpha))
            let artStr = playing
                ? "♪ " + (curArtist.isEmpty ? L("Sedang Diputar", "Now Playing", "再生中", "재생 중") : curArtist)
                : "• " + (curArtist.isEmpty ? L("Dijeda", "Paused", "一時停止", "일시정지") : "\(curArtist) (Paused)")
            drawText(artStr, in: CGRect(x: npLeft, y: musicCard.minY + 26, width: npWidth - 38, height: 16), font: NSFont.systemFont(ofSize: 9.5, weight: .bold), color: (playing ? th.accent : th.textSecondary).withFactor(alpha))
        } else {
            let df = DateFormatter()
            df.dateFormat = "HH:mm • dd MMM"
            drawText(df.string(from: Date()), in: CGRect(x: npLeft, y: musicCard.minY + 8, width: npWidth, height: 17), font: NSFont.systemFont(ofSize: 10.8, weight: .bold), color: th.textPrimary.withFactor(alpha))
            drawText(L("Belum ada media", "No media playing", "再生なし", "재생 없음"), in: CGRect(x: npLeft, y: musicCard.minY + 26, width: npWidth - 38, height: 16), font: NSFont.systemFont(ofSize: 9.3), color: th.textSecondary.withFactor(alpha))
        }
        drawMiniEqualizer(ctx: ctx, x: musicCard.maxX - 40, midY: musicCard.minY + 34, w: 28, maxH: 14, color: th.accent, alpha: alpha)

        let mIds = ["media_prev", "media_play", "media_next", "vol_down", "vol_up"]
        let mLabels = ["|◄", playing ? "||" : "►", "►|", "−", "+"]
        let mGap: CGFloat = 5
        let mBtnW = (musicCard.width - 20 - mGap * 4) / 5.0
        for i in 0..<5 {
            let mr = CGRect(x: musicCard.minX + 10 + CGFloat(i) * (mBtnW + mGap), y: musicCard.maxY - 31, width: mBtnW, height: 24)
            hitZones.append(HitZone(id: mIds[i], rect: mr))
            drawActionButton(ctx: ctx, th: th, r: mr, text: mLabels[i], hover: hoveredZoneId == mIds[i], primary: i == 1, alpha: alpha, fontSize: 9.8)
        }

        // Right card: Cute Snacks & Affection
        let rightX = musicCard.maxX + 8
        let careCard = CGRect(x: rightX, y: area.minY, width: area.maxX - rightX, height: area.height)
        fillRoundRect(ctx, careCard, radius: 14, fill: th.cardBg.withFactor(alpha))
        drawText(L("Kasih Sayang ♥ ", "Affection ♥ ", "仲良し度 ♥ ", "호감도 ♥ ") + "\(affectionPoints)%", in: CGRect(x: careCard.minX + 10, y: careCard.minY + 8, width: careCard.width - 20, height: 15), font: NSFont.systemFont(ofSize: 9.8, weight: .bold), color: th.textSecondary.withFactor(alpha))
        drawProgressBar(ctx: ctx, th: th, r: CGRect(x: careCard.minX + 10, y: careCard.minY + 26, width: careCard.width - 20, height: 7), value: CGFloat(affectionPoints) / 100.0, alpha: alpha)

        let berryR = CGRect(x: careCard.minX + 9, y: careCard.minY + 40, width: careCard.width - 18, height: 23)
        let mochiR = CGRect(x: careCard.minX + 9, y: careCard.minY + 68, width: careCard.width - 18, height: 23)
        hitZones.append(HitZone(id: "snack_berry", rect: berryR))
        hitZones.append(HitZone(id: "snack_mochi", rect: mochiR))
        drawActionButton(ctx: ctx, th: th, r: berryR, text: L("♥ Kasih Stroberi", "♥ Feed Berry", "♥ いちごをあげる", "♥ 딸기 주기"), hover: hoveredZoneId == "snack_berry", primary: false, alpha: alpha, fontSize: 9.4)
        drawActionButton(ctx: ctx, th: th, r: mochiR, text: L("• Kasih Mochi", "• Feed Mochi", "• お餅をあげる", "• 모찌 주기"), hover: hoveredZoneId == "snack_mochi", primary: false, alpha: alpha, fontSize: 9.4)
    }

    private func drawLyricsTab(ctx: CGContext, th: NotchTheme, area: CGRect, alpha: CGFloat) {
        let barH: CGFloat = 21
        var curRight = area.maxX
        let gap: CGFloat = 3.5

        let retryR = CGRect(x: curRight - 22, y: area.minY, width: 22, height: barH)
        hitZones.append(HitZone(id: "lyric_retry", rect: retryR))
        drawActionButton(ctx: ctx, th: th, r: retryR, text: "↻", hover: hoveredZoneId == "lyric_retry", primary: false, alpha: alpha, fontSize: 10)
        curRight = retryR.minX - gap

        let miniTxt = showCompactLyrics ? "Mini:ON" : "Mini:OFF"
        let miniR = CGRect(x: curRight - 52, y: area.minY, width: 52, height: barH)
        hitZones.append(HitZone(id: "lyric_mini_toggle", rect: miniR))
        drawActionButton(ctx: ctx, th: th, r: miniR, text: miniTxt, hover: hoveredZoneId == "lyric_mini_toggle", primary: showCompactLyrics, alpha: alpha, fontSize: 8.8)
        curRight = miniR.minX - gap

        lyricsLock.lock()
        let hasRoma = !activeRomaLyricsList.isEmpty
        let totalLines = activeLyricsList.count
        let srcName = lyricsSourceName
        let fetching = lyricsIsFetching
        let inst = lyricsIsInstrumental
        let notFound = lyricsNotFound
        lyricsLock.unlock()

        if hasRoma {
            let romaR = CGRect(x: curRight - 40, y: area.minY, width: 40, height: barH)
            hitZones.append(HitZone(id: "lyric_roma_toggle", rect: romaR))
            drawActionButton(ctx: ctx, th: th, r: romaR, text: "Roma", hover: hoveredZoneId == "lyric_roma_toggle", primary: preferRomanizedLyrics, alpha: alpha, fontSize: 8.8)
            curRight = romaR.minX - gap
        }

        let plusR = CGRect(x: curRight - 34, y: area.minY, width: 34, height: barH)
        hitZones.append(HitZone(id: "lyric_plus", rect: plusR))
        drawActionButton(ctx: ctx, th: th, r: plusR, text: "+0.5s", hover: hoveredZoneId == "lyric_plus", primary: false, alpha: alpha, fontSize: 8.5)
        curRight = plusR.minX - gap

        let minusR = CGRect(x: curRight - 34, y: area.minY, width: 34, height: barH)
        hitZones.append(HitZone(id: "lyric_minus", rect: minusR))
        drawActionButton(ctx: ctx, th: th, r: minusR, text: "-0.5s", hover: hoveredZoneId == "lyric_minus", primary: false, alpha: alpha, fontSize: 8.5)
        curRight = minusR.minX - gap

        if abs(lyricOffsetSec) >= 0.05 {
            let offR = CGRect(x: curRight - 36, y: area.minY, width: 36, height: barH)
            hitZones.append(HitZone(id: "lyric_reset", rect: offR))
            drawActionButton(ctx: ctx, th: th, r: offR, text: formatSignedOffset(lyricOffsetSec), hover: hoveredZoneId == "lyric_reset", primary: true, alpha: alpha, fontSize: 8.5)
            curRight = offR.minX - gap
        }

        mediaLock.lock()
        let curTitle = nowPlayingTitle
        mediaLock.unlock()

        let headerInfo: String
        if curTitle.isEmpty {
            headerInfo = L("♫ Lirik Sinkron (LRCLIB • NetEase • KuGou)", "♫ Synced Lyrics (LRCLIB • NetEase • KuGou)", "♫ 同期歌詞 (LRCLIB • NetEase • KuGou)", "♫ 싱크 가사 (LRCLIB • NetEase • KuGou)")
        } else {
            var tb = formatMmSs(liveDisplayPosSec)
            if liveDisplayDurSec > 1.0 { tb += "/" + formatMmSs(liveDisplayDurSec) }
            let srcBadge = srcName.isEmpty ? "" : " [\(srcName)]"
            headerInfo = "♫ \(tb)\(srcBadge) • \(curTitle)"
        }
        drawText(headerInfo, in: CGRect(x: area.minX + 2, y: area.minY, width: max(50, curRight - area.minX - 4), height: barH), font: NSFont.systemFont(ofSize: 9.5, weight: .bold), color: th.textSecondary.withFactor(alpha))

        let stage = CGRect(x: area.minX, y: area.minY + 25, width: area.width, height: area.height - 25)
        fillRoundRect(ctx, stage, radius: 14, fill: th.cardBg.withFactor(alpha), stroke: th.accent.withFactor(alpha * 0.25))

        if curTitle.isEmpty {
            drawText(L("Putar lagu di Spotify atau Apple Music~ ♫", "Play a song on Spotify or Apple Music~ ♫", "SpotifyやApple Musicで曲を再生してね~ ♫", "Spotify나 Apple Music에서 음악을 재생해 보세요~ ♫"), in: CGRect(x: stage.minX + 10, y: stage.minY + 14, width: stage.width - 20, height: 22), font: NSFont.systemFont(ofSize: 10.6, weight: .bold), color: th.textPrimary.withFactor(alpha), align: .center)
            drawText(L("Lirik otomatis dicari (J-Pop, K-Pop, Global) & sinkron mengikuti lagu ♥", "Auto-fetches J-Pop, K-Pop & Global lyrics synced in real-time ♥", "J-POP・K-POP・洋楽の歌詞を自動同期するよ ♥", "J-Pop • K-Pop • 글로벌 가사를 실시간 싱크로 보여줘요 ♥"), in: CGRect(x: stage.minX + 10, y: stage.minY + 38, width: stage.width - 20, height: 20), font: NSFont.systemFont(ofSize: 9.4), color: th.textSecondary.withFactor(alpha), align: .center)
            return
        }
        if fetching {
            drawText(L("♫ Mencari lirik sinkron...", "♫ Searching synced lyrics...", "♫ 同期歌詞を検索中...", "♫ 싱크 가사 검색 중..."), in: stage, font: NSFont.systemFont(ofSize: 10.8, weight: .bold), color: th.accent.withFactor(alpha), align: .center)
            return
        }
        if inst {
            drawText(L("♪ Lagu Instrumental (Tanpa Vokal) ♪", "♪ Instrumental Track (No Vocals) ♪", "♪ インストゥルメンタル曲 ♪", "♪ 연주곡 (가사 없음) ♪"), in: stage, font: NSFont.systemFont(ofSize: 10.8, weight: .bold), color: th.accent.withFactor(alpha), align: .center)
            return
        }
        if notFound || totalLines == 0 {
            drawText(L("Lirik belum ditemukan~ Klik ↻ untuk coba lagi", "Lyrics not found~ Click ↻ to retry", "歌詞が見つからなかったよ~ ↻で再検索", "가사를 찾지 못했어요~ ↻ 버튼으로 재검색"), in: stage, font: NSFont.systemFont(ofSize: 10.4, weight: .bold), color: th.textSecondary.withFactor(alpha), align: .center)
            return
        }

        let ease = 1.0 - pow(1.0 - max(0, min(1, lyricSlideAnim)), 3.0)
        let slideY = (1.0 - ease) * 8.0
        fillRoundRect(ctx, CGRect(x: stage.minX + 8, y: stage.minY + 24, width: stage.width - 16, height: 26), radius: 10, fill: th.accentSoft.withFactor(alpha * 0.55))

        let topLine = !currentOrigSubText.isEmpty ? currentOrigSubText : prevLyricText
        if !topLine.isEmpty {
            let tAlpha: CGFloat = !currentOrigSubText.isEmpty ? 0.74 : 0.44
            drawText(topLine, in: CGRect(x: stage.minX + 14, y: stage.minY + 4 + slideY * 0.5, width: stage.width - 28, height: 18), font: NSFont.systemFont(ofSize: 9.6), color: th.textSecondary.withFactor(alpha * tAlpha), align: .center)
        }

        let activeDisp = currentLyricText.isEmpty ? "♪ • • • ♪" : currentLyricText
        drawText(activeDisp, in: CGRect(x: stage.minX + 14, y: stage.minY + 24 + slideY, width: stage.width - 28, height: 26), font: NSFont.systemFont(ofSize: 11.6, weight: .bold), color: th.accent.withFactor(alpha * (0.45 + 0.55 * ease)), align: .center)

        if !nextLyricText.isEmpty {
            drawText(nextLyricText, in: CGRect(x: stage.minX + 14, y: stage.minY + 52 + slideY * 0.6, width: stage.width - 28, height: 18), font: NSFont.systemFont(ofSize: 9.8), color: th.textSecondary.withFactor(alpha * 0.66), align: .center)
        }
    }

    private func drawFilesTab(ctx: CGContext, th: NotchTheme, area: CGRect, alpha: CGFloat) {
        if isDragOverShelf || autoExpandedByDragApproach {
            fillRoundRect(ctx, area, radius: 14, fill: th.accentSoft.withFactor(alpha * 0.8), stroke: th.accent.withFactor(alpha), lineWidth: 1.5)
            let hdr = incomingTotalCount > 0
                ? L("♥ Lepas di Sini untuk Simpan (\(incomingTotalCount) Item)", "♥ Drop Here to Hold (\(incomingTotalCount) Items)", "♥ ここにドロップして保管 (\(incomingTotalCount)個)", "♥ 여기에 놓아서 보관 (\(incomingTotalCount)개)")
                : L("♥ Geser & Lepas File / Folder dari Finder ke Sini!", "♥ Drop Finder Files / Folders Here!", "♥ ファイルやフォルダをここにドロップ！", "♥ 파일이나 폴더를 여기에 드롭하세요!")
            drawText(hdr, in: CGRect(x: area.minX + 12, y: area.minY + 10, width: area.width - 24, height: 22), font: NSFont.systemFont(ofSize: 10.8, weight: .bold), color: th.textPrimary.withFactor(alpha), align: .center)
            if !incomingPreviewItems.isEmpty {
                let names = incomingPreviewItems.map { $0.displayName }.joined(separator: "  •  ")
                drawText(names, in: CGRect(x: area.minX + 14, y: area.minY + 42, width: area.width - 28, height: 22), font: NSFont.systemFont(ofSize: 10.0, weight: .semibold), color: th.accent.withFactor(alpha), align: .center)
            }
            return
        }

        if droppedFiles.isEmpty {
            fillRoundRect(ctx, area, radius: 14, fill: th.cardBg.withFactor(alpha), stroke: th.accent.withFactor(alpha * 0.45))
            drawText(L("Tarik File / Folder Sementara dari Finder ke Sini ♥", "Drag & Drop Temporary Files / Folders Here ♥", "一時ファイル・フォルダをここにドロップ ♥", "임시 파일/폴더를 여기에 드롭하세요 ♥"), in: CGRect(x: area.minX + 16, y: area.minY + 24, width: area.width - 114, height: 20), font: NSFont.systemFont(ofSize: 10.8, weight: .bold), color: th.textPrimary.withFactor(alpha))
            drawText(L("Titip dari Finder, lalu tarik keluar ke Browser / Chat", "Hold from Finder, then drag out to Browser / Chat", "Finderから預けてブラウザやチャットへ引き出せるよ", "Finder에서 맡겨두고 브라우저나 채팅으로 꺼내 쓰세요"), in: CGRect(x: area.minX + 16, y: area.minY + 48, width: area.width - 114, height: 18), font: NSFont.systemFont(ofSize: 9.4), color: th.textSecondary.withFactor(alpha))
            let addBtn = CGRect(x: area.maxX - 88, y: area.midY - 14, width: 76, height: 28)
            hitZones.append(HitZone(id: "shelf_add", rect: addBtn))
            drawActionButton(ctx: ctx, th: th, r: addBtn, text: L("+ Pilih", "+ Add", "+ 追加", "+ 추가"), hover: hoveredZoneId == "shelf_add", primary: false, alpha: alpha, fontSize: 9.6)
            return
        }

        let barH: CGFloat = 22
        drawText("\(droppedFiles.count) " + L("Item Tersimpan", "Items Stored", "個を保管中", "개 보관 중"), in: CGRect(x: area.minX + 6, y: area.minY, width: 150, height: barH), font: NSFont.systemFont(ofSize: 10.2, weight: .bold), color: th.textPrimary.withFactor(alpha))

        var curRight = area.maxX
        let clearR = CGRect(x: curRight - 48, y: area.minY, width: 48, height: barH)
        hitZones.append(HitZone(id: "shelf_clear", rect: clearR))
        drawActionButton(ctx: ctx, th: th, r: clearR, text: L("Hapus", "Clear", "クリア", "비우기"), hover: hoveredZoneId == "shelf_clear", primary: false, alpha: alpha, fontSize: 9.2)
        curRight = clearR.minX - 4

        let addR = CGRect(x: curRight - 24, y: area.minY, width: 24, height: barH)
        hitZones.append(HitZone(id: "shelf_add", rect: addR))
        drawActionButton(ctx: ctx, th: th, r: addR, text: "+", hover: hoveredZoneId == "shelf_add", primary: false, alpha: alpha, fontSize: 10.5)
        curRight = addR.minX - 4

        let copyR = CGRect(x: curRight - 48, y: area.minY, width: 48, height: barH)
        hitZones.append(HitZone(id: "shelf_copy", rect: copyR))
        drawActionButton(ctx: ctx, th: th, r: copyR, text: L("Salin", "Copy", "コピー", "복사"), hover: hoveredZoneId == "shelf_copy", primary: false, alpha: alpha, fontSize: 9.2)
        curRight = copyR.minX - 4

        let dragAllR = CGRect(x: curRight - 84, y: area.minY, width: 84, height: barH)
        hitZones.append(HitZone(id: "shelf_drag_all", rect: dragAllR))
        drawActionButton(ctx: ctx, th: th, r: dragAllR, text: L("Tarik Semua", "Drag All", "全てドラッグ", "전체 드래그"), hover: hoveredZoneId == "shelf_drag_all", primary: true, alpha: alpha, fontSize: 9.2)

        let gridTop = area.minY + 27
        let cardW = (area.width - 6) * 0.5
        let cardH = (area.maxY - gridTop - 5) * 0.5
        let startIdx = shelfScrollRow * 2

        for slot in 0..<4 {
            let idx = startIdx + slot
            if idx >= droppedFiles.count { break }
            let item = droppedFiles[idx]
            let col = slot % 2
            let row = slot / 2
            let cardR = CGRect(x: area.minX + CGFloat(col) * (cardW + 6), y: gridTop + CGFloat(row) * (cardH + 5), width: cardW, height: cardH)
            let itemId = "shelf_item_\(idx)"
            let rmId = "shelf_rm_\(idx)"
            let rmR = CGRect(x: cardR.maxX - 22, y: cardR.midY - 9, width: 18, height: 18)

            hitZones.append(HitZone(id: itemId, rect: cardR))
            hitZones.append(HitZone(id: rmId, rect: rmR))

            fillRoundRect(ctx, cardR, radius: 10, fill: (hoveredZoneId == itemId ? th.cardHover : th.cardBg).withFactor(alpha))
            item.icon.draw(in: CGRect(x: cardR.minX + 8, y: cardR.midY - 11, width: 22, height: 22), from: .zero, operation: .sourceOver, fraction: alpha, respectFlipped: true, hints: nil)
            drawText(item.displayName, in: CGRect(x: cardR.minX + 35, y: cardR.minY + 3, width: cardW - 60, height: 15), font: NSFont.systemFont(ofSize: 9.6, weight: .bold), color: th.textPrimary.withFactor(alpha))
            drawText(item.sizeText, in: CGRect(x: cardR.minX + 35, y: cardR.minY + 17, width: cardW - 60, height: 13), font: NSFont.systemFont(ofSize: 8.5), color: th.accent.withFactor(alpha))
            drawActionButton(ctx: ctx, th: th, r: rmR, text: "×", hover: hoveredZoneId == rmId, primary: false, alpha: alpha, fontSize: 9.5)
        }
    }

    private func drawFocusTab(ctx: CGContext, th: NotchTheme, area: CGRect, alpha: CGFloat) {
        fillRoundRect(ctx, area, radius: 14, fill: th.cardBg.withFactor(alpha))
        let mm = pomoRemainSec / 60
        let ss = pomoRemainSec % 60
        drawText(String(format: "%02d:%02d", mm, ss), in: CGRect(x: area.minX + 16, y: area.minY + 14, width: 130, height: 38), font: NSFont.monospacedDigitSystemFont(ofSize: 27, weight: .bold), color: th.textPrimary.withFactor(alpha))
        let frac = pomoTotalSec > 0 ? CGFloat(pomoTotalSec - pomoRemainSec) / CGFloat(pomoTotalSec) : 0
        drawProgressBar(ctx: ctx, th: th, r: CGRect(x: area.minX + 16, y: area.minY + 62, width: 140, height: 8), value: frac, alpha: alpha)

        let startR = CGRect(x: area.minX + 172, y: area.minY + 16, width: 118, height: 32)
        let resetR = CGRect(x: area.minX + 298, y: area.minY + 16, width: 110, height: 32)
        hitZones.append(HitZone(id: "pomo_toggle", rect: startR))
        hitZones.append(HitZone(id: "pomo_reset", rect: resetR))
        drawActionButton(ctx: ctx, th: th, r: startR, text: pomoRunning ? L("Jeda", "Pause", "一時停止", "일시정지") : L("Mulai Fokus ♥", "Start Focus ♥", "集中スタート ♥", "집중 시작 ♥"), hover: hoveredZoneId == "pomo_toggle", primary: true, alpha: alpha, fontSize: 10.2)
        drawActionButton(ctx: ctx, th: th, r: resetR, text: "Reset", hover: hoveredZoneId == "pomo_reset", primary: false, alpha: alpha, fontSize: 10.0)

        let pIds = ["pomo_25", "pomo_15", "pomo_5"]
        let pTxts = ["25m Fokus", "15m Short", "5m Break"]
        let pw: CGFloat = (236 - 12) / 3.0
        for i in 0..<3 {
            let pr = CGRect(x: area.minX + 172 + CGFloat(i) * (pw + 6), y: area.minY + 58, width: pw, height: 26)
            hitZones.append(HitZone(id: pIds[i], rect: pr))
            drawActionButton(ctx: ctx, th: th, r: pr, text: pTxts[i], hover: hoveredZoneId == pIds[i], primary: pomoLabel == ["25m", "15m", "5m"][i], alpha: alpha, fontSize: 9.2)
        }
    }

    private func drawSystemTab(ctx: CGContext, th: NotchTheme, area: CGRect, alpha: CGFloat) {
        // Sleek 2x2 Hardware Monitor Grid (CPU, GPU, RAM, Battery/Power) + Bottom GitHub OTA Bar
        let colGap: CGFloat = 6
        let rowGap: CGFloat = 4
        let cardW = (area.width - colGap) * 0.5
        let cardH: CGFloat = 32.5

        let gpuStr = gpuVramGb >= 0.1
            ? String(format: "%.0f%% • %.1fG", gpuPercent, gpuVramGb)
            : String(format: "%.0f%%", gpuPercent)
        let batTitle = hasBattery
            ? (batteryCharging ? L("• Baterai ⚡", "• Battery ⚡", "• バッテリー ⚡", "• 배터리 ⚡") : L("• Baterai", "• Battery", "• バッテリー", "• 배터리"))
            : L("• Daya Mac", "• AC Power", "• AC電源", "• Mac 전원")
        let batStr = hasBattery ? "\(batteryPercent)%" : L("AC Aktif ♥", "AC Active ♥", "AC接続 ♥", "AC 활성 ♥")

        let cards: [(CGRect, String, String, CGFloat)] = [
            (CGRect(x: area.minX, y: area.minY, width: cardW, height: cardH), "• CPU Mac", String(format: "%.0f%%", cpuPercent), cpuPercent / 100.0),
            (CGRect(x: area.minX + cardW + colGap, y: area.minY, width: cardW, height: cardH), "• GPU Mac", gpuStr, gpuPercent / 100.0),
            (CGRect(x: area.minX, y: area.minY + cardH + rowGap, width: cardW, height: cardH), "• RAM Mac", String(format: "%.1f/%.0fG (%d%%)", ramUsedGb, ramTotalGb, ramPercent), CGFloat(ramPercent) / 100.0),
            (CGRect(x: area.minX + cardW + colGap, y: area.minY + cardH + rowGap, width: cardW, height: cardH), batTitle, batStr, CGFloat(batteryPercent) / 100.0)
        ]

        for (cr, title, val, frac) in cards {
            fillRoundRect(ctx, cr, radius: 10, fill: th.cardBg.withFactor(alpha))
            drawText(title, in: CGRect(x: cr.minX + 9, y: cr.minY + 4, width: cr.width * 0.52, height: 14), font: NSFont.systemFont(ofSize: 9.2, weight: .bold), color: th.textSecondary.withFactor(alpha))
            drawText(val, in: CGRect(x: cr.minX + 9, y: cr.minY + 4, width: cr.width - 18, height: 14), font: NSFont.monospacedDigitSystemFont(ofSize: 9.4, weight: .bold), color: th.textPrimary.withFactor(alpha), align: .right)
            drawProgressBar(ctx: ctx, th: th, r: CGRect(x: cr.minX + 9, y: cr.maxY - 9.5, width: cr.width - 18, height: 5), value: frac, alpha: alpha)
        }

        // Bottom OTA Update Bar (with live weather segment at its left, v1.12.12)
        let otaBar = CGRect(x: area.minX, y: area.minY + 74, width: area.width, height: 25)
        fillRoundRect(ctx, otaBar, radius: 10, fill: th.cardBg.withFactor(alpha))

        let btnR = CGRect(x: otaBar.maxX - 102, y: otaBar.minY + 2, width: 98, height: 21)

        var verX = otaBar.minX + 10
        if weatherReady {
            let weatherTxt = "\(weatherSymbolText()) \(Int(weatherTempC.rounded()))°" + (weatherLocationText().isEmpty ? "" : " • \(weatherLocationText())") + " • \(weatherConditionText())"
            let ww = measureText(weatherTxt, font: fontPetLevel).width
            let maxW = max(60, btnR.minX - verX - 30)
            drawText(weatherTxt, in: CGRect(x: verX, y: otaBar.minY, width: maxW, height: otaBar.height), font: fontPetLevel, color: th.textPrimary.withFactor(alpha))
            let refreshR = CGRect(x: verX + min(ww, maxW) + 4, y: otaBar.minY + 2, width: 18, height: 21)
            hitZones.append(HitZone(id: "weather_refresh", rect: refreshR))
            drawActionButton(ctx: ctx, th: th, r: refreshR, text: "↻", hover: hoveredZoneId == "weather_refresh", primary: weatherIsFetching, alpha: alpha, fontSize: 9.0)
            verX = refreshR.maxX + 6
        }

        let statusTxt = otaIsDownloading
            ? L("Mengunduh OTA macOS... \(otaDownloadPercent)%", "Downloading macOS OTA... \(otaDownloadPercent)%", "macOS OTAダウンロード中... \(otaDownloadPercent)%", "macOS OTA 다운로드 중... \(otaDownloadPercent)%")
            : (otaUpdateAvailable
                ? L("♥ Rilis Baru v\(otaLatestVersion) Tersedia!", "♥ New Release v\(otaLatestVersion) Available!", "♥ 新リリース v\(otaLatestVersion) 公開中！", "♥ 새 버전 v\(otaLatestVersion) 출시!")
                : "MochiNotch macOS v\(AppVersionString) • GitHub OTA")
        drawText(statusTxt, in: CGRect(x: verX, y: otaBar.minY, width: max(20, btnR.minX - verX - 6), height: otaBar.height), font: NSFont.systemFont(ofSize: 9.4, weight: .bold), color: (otaUpdateAvailable ? th.accent : th.textSecondary).withFactor(alpha))
        hitZones.append(HitZone(id: "btn_ota", rect: btnR))
        let btnTxt = otaIsDownloading ? "\(otaDownloadPercent)%" : (otaUpdateAvailable ? "Update OTA ♥" : L("Cek Update", "Check OTA", "更新確認", "업데이트 확인"))
        drawActionButton(ctx: ctx, th: th, r: btnR, text: btnTxt, hover: hoveredZoneId == "btn_ota", primary: otaUpdateAvailable || otaIsDownloading, alpha: alpha, fontSize: 9.0)
    }

    private func drawActionButton(ctx: CGContext, th: NotchTheme, r: CGRect, text: String, hover: Bool, primary: Bool, alpha: CGFloat, fontSize: CGFloat) {
        let bg = primary ? th.accent : (hover ? th.cardHover : rgba(255, 255, 255, 0.13))
        let fg = primary ? rgba(24, 16, 28) : th.textPrimary
        fillRoundRect(ctx, r, radius: 9, fill: bg.withFactor(primary ? alpha * 0.94 : alpha), stroke: primary ? nil : th.accent.withFactor(alpha * (hover ? 0.65 : 0.22)))
        drawText(text, in: r, font: NSFont.systemFont(ofSize: fontSize, weight: .bold), color: fg.withFactor(alpha), align: .center)
    }

    private func drawProgressBar(ctx: CGContext, th: NotchTheme, r: CGRect, value: CGFloat, alpha: CGFloat) {
        fillRoundRect(ctx, r, radius: r.height * 0.5, fill: rgba(255, 255, 255, 0.14).withFactor(alpha))
        let clamped = max(0.04, min(1.0, value))
        fillRoundRect(ctx, CGRect(x: r.minX, y: r.minY, width: r.width * clamped, height: r.height), radius: r.height * 0.5, fill: th.accent.withFactor(alpha))
    }

    private func drawMiniEqualizer(ctx: CGContext, x: CGFloat, midY: CGFloat, w: CGFloat, maxH: CGFloat, color: NSColor, alpha: CGFloat) {
        let bars = 5
        let barW: CGFloat = 3.2
        let gap = (w - CGFloat(bars) * barW) / CGFloat(bars - 1)
        let active = (smoothAudioLevel >= 0.02)
        let effAlpha = active ? alpha * min(1.0, 0.42 + smoothAudioLevel * 0.85) : alpha * 0.26
        let col = color.withFactor(effAlpha)
        let idleH: CGFloat = 2.4

        for i in 0..<bars {
            let bh: CGFloat
            if !active {
                bh = idleH
            } else {
                let osc = 0.24 + 0.76 * abs(sin(animTime * (4.8 + CGFloat(i) * 0.92) + CGFloat(i) * 1.15))
                let boost: CGFloat = (i == 2) ? 1.12 : ((i == 1 || i == 3) ? 1.0 : 0.82)
                bh = max(idleH, maxH * min(1.0, osc * boost * smoothAudioLevel))
            }
            let br = CGRect(x: x + CGFloat(i) * (barW + gap), y: midY - bh * 0.5, width: barW, height: bh)
            fillRoundRect(ctx, br, radius: barW * 0.5, fill: col)
        }
    }

    private func drawKawaiiMascot(ctx: CGContext, cx: CGFloat, cy: CGFloat, radius r: CGFloat, alpha: CGFloat) {
        ctx.saveGState()
        let breathe = sin(animTime * 3.2) * 1.1
        let sx = 1.0 - petSquash * 0.38
        let sy = 1.0 + petSquash * 0.45
        ctx.translateBy(x: cx, y: cy + breathe)
        ctx.scaleBy(x: sx, y: sy)

        let bodyCol: NSColor
        let earCol: NSColor
        switch mascotIndex {
        case 1: bodyCol = rgba(255, 240, 246, alpha); earCol = rgba(255, 145, 185, alpha) // Sakura Bunny
        case 2: bodyCol = rgba(214, 168, 126, alpha); earCol = rgba(158, 110, 74, alpha)  // Boba Bear
        case 3: bodyCol = rgba(164, 228, 152, alpha); earCol = rgba(255, 162, 184, alpha) // Matcha Frog
        default: bodyCol = rgba(255, 250, 252, alpha); earCol = rgba(255, 158, 194, alpha) // Mochi Cat
        }

        if mascotIndex == 0 {
            // Cat ears
            for sign: CGFloat in [-1, 1] {
                let ep = CGMutablePath()
                ep.move(to: CGPoint(x: sign * r * 0.85, y: -r * 0.15))
                ep.addLine(to: CGPoint(x: sign * r * 0.72, y: -r * 1.12))
                ep.addLine(to: CGPoint(x: sign * r * 0.18, y: -r * 0.68))
                ep.closeSubpath()
                ctx.addPath(ep); ctx.setFillColor(bodyCol.cgColor); ctx.fillPath()

                let ip = CGMutablePath()
                ip.move(to: CGPoint(x: sign * r * 0.70, y: -r * 0.25))
                ip.addLine(to: CGPoint(x: sign * r * 0.64, y: -r * 0.90))
                ip.addLine(to: CGPoint(x: sign * r * 0.28, y: -r * 0.62))
                ip.closeSubpath()
                ctx.addPath(ip); ctx.setFillColor(earCol.cgColor); ctx.fillPath()
            }
        } else if mascotIndex == 1 {
            // Long bunny ears
            for sign: CGFloat in [-1, 1] {
                ctx.setFillColor(bodyCol.cgColor)
                ctx.fillEllipse(in: CGRect(x: sign * r * 0.44 - r * 0.22, y: -r * 1.55, width: r * 0.44, height: r * 1.05))
                ctx.setFillColor(earCol.cgColor)
                ctx.fillEllipse(in: CGRect(x: sign * r * 0.44 - r * 0.12, y: -r * 1.40, width: r * 0.24, height: r * 0.76))
            }
        } else if mascotIndex == 2 {
            // Round bear ears
            for sign: CGFloat in [-1, 1] {
                ctx.setFillColor(bodyCol.cgColor)
                ctx.fillEllipse(in: CGRect(x: sign * r * 0.72 - r * 0.32, y: -r * 0.98, width: r * 0.64, height: r * 0.64))
                ctx.setFillColor(earCol.cgColor)
                ctx.fillEllipse(in: CGRect(x: sign * r * 0.72 - r * 0.18, y: -r * 0.84, width: r * 0.36, height: r * 0.36))
            }
        } else {
            // Frog top eye bumps
            for sign: CGFloat in [-1, 1] {
                ctx.setFillColor(bodyCol.cgColor)
                ctx.fillEllipse(in: CGRect(x: sign * r * 0.52 - r * 0.32, y: -r * 0.95, width: r * 0.64, height: r * 0.64))
            }
        }

        // Chubby mochi head
        ctx.setFillColor(bodyCol.cgColor)
        ctx.fillEllipse(in: CGRect(x: -r * 1.02, y: -r * 0.76, width: r * 2.04, height: r * 1.62))

        // Rosy cheeks
        ctx.setFillColor(rgba(255, 132, 174, 0.65 * alpha).cgColor)
        ctx.fillEllipse(in: CGRect(x: -r * 0.82, y: r * 0.04, width: r * 0.40, height: r * 0.24))
        ctx.fillEllipse(in: CGRect(x: r * 0.42, y: r * 0.04, width: r * 0.40, height: r * 0.24))

        // Eye tracking offset toward cursor
        let dx = max(-1, min(1, (localMouse.x - cx) / 140.0)) * r * 0.09
        let dy = max(-1, min(1, (localMouse.y - cy) / 120.0)) * r * 0.08
        let eyeCol = rgba(38, 24, 38, alpha).cgColor

        if blinkProgress > 0 || happyTimer > 0 {
            ctx.setStrokeColor(eyeCol)
            ctx.setLineWidth(max(1.4, r * 0.10))
            ctx.setLineCap(.round)
            for sign: CGFloat in [-1, 1] {
                let ex = sign * r * 0.42 + dx
                let ey = -r * 0.10 + dy
                ctx.move(to: CGPoint(x: ex - r * 0.16, y: ey))
                ctx.addQuadCurve(to: CGPoint(x: ex + r * 0.16, y: ey), control: CGPoint(x: ex, y: ey - (happyTimer > 0 ? r * 0.16 : -r * 0.06)))
                ctx.strokePath()
            }
        } else {
            let er = r * 0.18
            for sign: CGFloat in [-1, 1] {
                let ex = sign * r * 0.42 + dx
                let ey = -r * 0.14 + dy
                ctx.setFillColor(eyeCol)
                ctx.fillEllipse(in: CGRect(x: ex - er, y: ey - er, width: er * 2, height: er * 2.1))
                ctx.setFillColor(rgba(255, 255, 255, alpha).cgColor)
                ctx.fillEllipse(in: CGRect(x: ex - er * 0.5, y: ey - er * 0.6, width: er * 0.85, height: er * 0.85))
            }
        }

        // Cute 'w' mouth
        ctx.setStrokeColor(rgba(85, 45, 62, alpha).cgColor)
        ctx.setLineWidth(max(1.3, r * 0.085))
        ctx.setLineCap(.round)
        ctx.move(to: CGPoint(x: -r * 0.20, y: r * 0.10))
        ctx.addQuadCurve(to: CGPoint(x: 0, y: r * 0.08), control: CGPoint(x: -r * 0.10, y: r * 0.24))
        ctx.addQuadCurve(to: CGPoint(x: r * 0.20, y: r * 0.10), control: CGPoint(x: r * 0.10, y: r * 0.24))
        ctx.strokePath()

        ctx.restoreGState()
    }

    private func drawParticles(ctx: CGContext) {
        for p in particles {
            let a = max(0, min(1, 1.0 - (p.life / p.maxLife)))
            drawText(p.symbol, in: CGRect(x: p.x, y: p.y, width: 24, height: 20), font: NSFont.systemFont(ofSize: p.size, weight: .bold), color: p.color.withFactor(a))
        }
    }

    // MARK: - 60 FPS Hardware Status Event Animations & Connectivity Watcher (macOS)
    private func enqueueHardwareEvent(_ kind: HardwareEventKind, detail: String) {
        hwEventLock.lock()
        if pendingHwEvents.count < 6 {
            pendingHwEvents.append((kind, detail))
        }
        hwEventLock.unlock()
    }

    func triggerHardwareEventToast(kind: HardwareEventKind, detail: String) {
        activeHwEventKind = kind
        hwEventTimer = hwEventDurationSec
        hwEventElapsed = 0

        let positive = (kind == .chargerPlugged || kind == .wifiConnected || kind == .bluetoothConnected || kind == .calendarReminder || kind == .weatherAlert || kind == .batteryLow)
        if positive {
            happyTimer = 2.0
            triggerPetBounce(0.36)
        } else {
            triggerPetBounce(0.24)
        }

        switch kind {
        case .chargerPlugged:
            activeHwEventColor = rgba(78, 236, 152)
            activeHwEventBadge = "\(batteryPercent)%"
            activeHwEventTitle = L("Mengisi Daya • \(batteryPercent)% ⚡", "Charging • \(batteryPercent)% ⚡", "充電中 • \(batteryPercent)% ⚡", "충전 중 • \(batteryPercent)% ⚡")
            activeHwEventSub = L("Adaptor Daya Mac Tersambung ♥", "Mac Power Adapter Connected ♥", "電源アダプタ接続完了 ♥", "전원 어댑터 연결됨 ♥")
            spawnColoredBurst(color: activeHwEventColor, symbol: "✦", count: 8)
        case .chargerUnplugged:
            activeHwEventColor = rgba(255, 184, 88)
            activeHwEventBadge = "\(batteryPercent)%"
            activeHwEventTitle = L("Charger Dilepas • \(batteryPercent)%", "Unplugged • \(batteryPercent)%", "電源オフ • \(batteryPercent)%", "충전기 분리됨 • \(batteryPercent)%")
            activeHwEventSub = L("Beralih ke Baterai Mac", "Running on Mac Battery", "バッテリー駆動に切替", "배터리 모드로 전환")
            spawnColoredBurst(color: activeHwEventColor, symbol: "•", count: 5)
        case .wifiConnected:
            activeHwEventColor = rgba(88, 206, 255)
            activeHwEventBadge = "ON"
            activeHwEventTitle = L("Wi-Fi Tersambung", "Wi-Fi Connected", "Wi-Fi 接続完了", "Wi-Fi 연결됨")
            activeHwEventSub = (detail.isEmpty ? "Wi-Fi" : detail) + L(" • Online ♥", " • Online ♥", " • オンライン ♥", " • 온라인 ♥")
            spawnColoredBurst(color: activeHwEventColor, symbol: "✦", count: 7)
        case .wifiDisconnected:
            activeHwEventColor = rgba(255, 118, 144)
            activeHwEventBadge = "OFF"
            activeHwEventTitle = L("Wi-Fi Terputus", "Wi-Fi Disconnected", "Wi-Fi 切断", "Wi-Fi 연결 끊김")
            activeHwEventSub = L("Koneksi Nirkabel Terputus", "Wireless Network Offline", "ワイヤレス接続オフ", "무선 네트워크 오프라인")
            spawnColoredBurst(color: activeHwEventColor, symbol: "•", count: 5)
        case .bluetoothConnected:
            activeHwEventColor = rgba(124, 166, 255)
            activeHwEventBadge = "BT"
            activeHwEventTitle = L("Bluetooth Tersambung", "Bluetooth Connected", "Bluetooth 接続完了", "Bluetooth 연결됨")
            activeHwEventSub = (detail.isEmpty ? "Bluetooth" : detail) + " ♥"
            spawnColoredBurst(color: activeHwEventColor, symbol: "✦", count: 7)
        case .bluetoothDisconnected:
            activeHwEventColor = rgba(255, 130, 164)
            activeHwEventBadge = "OFF"
            activeHwEventTitle = L("Bluetooth Terputus", "Bluetooth Disconnected", "Bluetooth 切断", "Bluetooth 연결 해제")
            activeHwEventSub = detail.isEmpty ? L("Perangkat Bluetooth Lepas", "Bluetooth Device Disconnected", "デバイス切断", "기기 연결 해제됨") : detail
            spawnColoredBurst(color: activeHwEventColor, symbol: "•", count: 5)
        case .calendarReminder:
            activeHwEventColor = rgba(255, 198, 108)
            activeHwEventBadge = "PLAN"
            activeHwEventTitle = L("Agenda Hari Ini!", "Today's Agenda!", "今日の予定！", "오늘의 일정!")
            activeHwEventSub = detail.isEmpty ? L("Ada aktivitas terjadwal hari ini~ ♥", "Scheduled activity today~ ♥", "今日の予定があるよ~ ♥", "오늘 일정이 있어요~ ♥") : detail
            spawnColoredBurst(color: activeHwEventColor, symbol: "✦", count: 8)
        case .weatherAlert:
            activeHwEventColor = rgba(96, 165, 250)
            activeHwEventBadge = "☂"
            activeHwEventTitle = L("Info Cuaca MochiNotch", "MochiNotch Weather Info", "天気情報", "날씨 정보")
            activeHwEventSub = detail.isEmpty ? L("Cuaca berubah, cek tab Sistem yaa~ ☁", "Weather changed, check the System tab~ ☁", "天気が変わったよ~ システムタブを見てね ☁", "날씨가 바뀌었어요~ 시스템 탭을 확인하세요 ☁") : detail
            spawnColoredBurst(color: activeHwEventColor, symbol: "•", count: 6)
        case .batteryLow:
            let isCritical = (detail == "10")
            activeHwEventColor = isCritical ? rgba(255, 82, 82) : rgba(255, 170, 60)
            activeHwEventBadge = isCritical ? "10%" : "20%"
            activeHwEventTitle = isCritical
                ? L("Baterai Kritis • 10%!", "Critical Battery • 10%!", "バッテリー残量わずか • 10%!", "배터리 매우 부족 • 10%!")
                : L("Baterai Lemah • 20% ♥", "Low Battery • 20% ♥", "バッテリー残量低下 • 20% ♥", "배터리 부족 • 20% ♥")
            activeHwEventSub = isCritical
                ? L("Segera colok charger sekarang juga~!", "Plug in the charger right now~!", "今すぐ充電してください!", "지금 바로 충전하세요!")
                : L("Colok charger sebentar lagi yaa~ ♥", "Plug in the charger soon~ ♥", "もうすぐ充電してね~ ♥", "곧 충전하세요~ ♥")
            spawnColoredBurst(color: activeHwEventColor, symbol: isCritical ? "⚡" : "♥", count: isCritical ? 9 : 7)
        case .none:
            break
        }

        setSpeech("\(activeHwEventTitle) — \(activeHwEventSub)")
    }

    private func spawnColoredBurst(color: NSColor, symbol: String, count: Int) {
        let cx = canvasW * 0.5
        let baseY: CGFloat = isExpanded ? 54 : 26
        for _ in 0..<count {
            particles.append(FloatingParticle(
                x: cx + CGFloat.random(in: -80...80),
                y: baseY + CGFloat.random(in: -6...6),
                vx: CGFloat.random(in: -28...28),
                vy: CGFloat.random(in: -44 ... -18),
                maxLife: CGFloat.random(in: 0.9...1.5),
                symbol: symbol,
                color: color,
                size: CGFloat.random(in: 9...12.5)
            ))
        }
    }

    private func drawHardwareEventToastCompact(ctx: CGContext, th: NotchTheme, left: CGFloat, right: CGFloat, w: CGFloat, h: CGFloat, alpha: CGFloat) {
        let midY = h * 0.50
        let popIn = min(1.0, hwEventElapsed / 0.24)
        let fadeOut = min(1.0, hwEventTimer / 0.25)
        let effAlpha = alpha * min(popIn, fadeOut)
        guard effAlpha > 0.02 else { return }

        drawKawaiiMascot(ctx: ctx, cx: left + 28, cy: midY + 1, radius: 14.5, alpha: effAlpha)
        let iconCX = left + 68
        drawHardwareEventVectorIcon(ctx: ctx, kind: activeHwEventKind, cx: iconCX, cy: midY, r: 15.5, col: activeHwEventColor, elapsed: hwEventElapsed, alpha: effAlpha)

        let badgeW: CGFloat = 44
        let pillR = CGRect(x: right - badgeW - 14, y: midY - 10.5, width: badgeW, height: 21)
        fillRoundRect(ctx, pillR, radius: 10, fill: activeHwEventColor.withFactor(0.20 * effAlpha), stroke: activeHwEventColor.withFactor(0.68 * effAlpha))
        drawText(activeHwEventBadge, in: pillR, font: NSFont.systemFont(ofSize: 9.8, weight: .bold), color: activeHwEventColor.withFactor(effAlpha), align: .center)

        let txtX = iconCX + 22
        let txtW = max(60, pillR.minX - txtX - 8)
        let slideY = (1.0 - (1.0 - pow(1.0 - popIn, 3.0))) * 5.0
        drawText(activeHwEventTitle, in: CGRect(x: txtX, y: midY - 15 + slideY, width: txtW, height: 16), font: NSFont.systemFont(ofSize: 11.0, weight: .bold), color: th.textPrimary.withFactor(effAlpha))
        drawText(activeHwEventSub, in: CGRect(x: txtX, y: midY + 1 + slideY, width: txtW, height: 15), font: NSFont.systemFont(ofSize: 9.3, weight: .semibold), color: activeHwEventColor.withFactor(effAlpha * 0.92))

        let remainFrac = max(0, min(1, hwEventTimer / hwEventDurationSec))
        let barW = max(30, (w - 46)) * remainFrac
        if barW > 2 {
            ctx.setFillColor(activeHwEventColor.withFactor(effAlpha * 0.85).cgColor)
            ctx.fill(CGRect(x: left + 23, y: h - 3.8, width: barW, height: 2.2))
        }
    }

    private func drawHardwareEventVectorIcon(ctx: CGContext, kind: HardwareEventKind, cx origCX: CGFloat, cy: CGFloat, r: CGFloat, col: NSColor, elapsed: CGFloat, alpha: CGFloat) {
        let isDisconnect = (kind == .chargerUnplugged || kind == .wifiDisconnected || kind == .bluetoothDisconnected)
        let shakeX: CGFloat = isDisconnect ? (exp(-elapsed * 4.5) * sin(elapsed * 30.0) * 3.2) : 0
        let pulse: CGFloat = isDisconnect ? 1.0 : (1.0 + 0.08 * sin(elapsed * 7.5))
        let cx = origCX + shakeX

        ctx.saveGState()
        if !isDisconnect {
            let halo = (elapsed * 1.4).truncatingRemainder(dividingBy: 1.0)
            let hr = r * (0.95 + 0.42 * halo)
            ctx.setStrokeColor(col.withFactor(alpha * (1.0 - halo) * 0.55).cgColor)
            ctx.setLineWidth(1.4)
            ctx.strokeEllipse(in: CGRect(x: cx - hr, y: cy - hr, width: hr * 2, height: hr * 2))
        }

        let cr = r * pulse
        ctx.setFillColor(col.withFactor(0.22 * alpha).cgColor)
        ctx.fillEllipse(in: CGRect(x: cx - cr, y: cy - cr, width: cr * 2, height: cr * 2))
        ctx.setStrokeColor(col.withFactor(0.84 * alpha).cgColor)
        ctx.setLineWidth(1.3)
        ctx.strokeEllipse(in: CGRect(x: cx - cr, y: cy - cr, width: cr * 2, height: cr * 2))

        if kind == .chargerPlugged || kind == .chargerUnplugged {
            let bw = r * 1.02
            let bh = r * 0.58
            let bat = CGRect(x: cx - bw * 0.54, y: cy - bh * 0.5, width: bw, height: bh)
            ctx.setStrokeColor(rgba(255, 255, 255, 0.92 * alpha).cgColor)
            ctx.setLineWidth(1.35)
            ctx.stroke(bat)
            ctx.setFillColor(rgba(255, 255, 255, 0.88 * alpha).cgColor)
            ctx.fill(CGRect(x: bat.maxX + 1.0, y: cy - bh * 0.24, width: 2.0, height: bh * 0.48))

            let targetFill = max(0.15, min(1.0, CGFloat(batteryPercent) / 100.0))
            let animFill = (kind == .chargerPlugged)
                ? targetFill * min(1.0, 0.25 + (elapsed * 1.15).truncatingRemainder(dividingBy: 0.95))
                : targetFill
            let innerW = max(2, bat.width - 3.2) * min(1.0, animFill)
            ctx.setFillColor(col.withFactor(0.95 * alpha).cgColor)
            ctx.fill(CGRect(x: bat.minX + 1.6, y: bat.minY + 1.6, width: innerW, height: max(1, bat.height - 3.2)))

            if kind == .chargerPlugged {
                let bolt = CGMutablePath()
                bolt.move(to: CGPoint(x: cx + r * 0.08, y: cy - r * 0.48))
                bolt.addLine(to: CGPoint(x: cx - r * 0.24, y: cy + r * 0.04))
                bolt.addLine(to: CGPoint(x: cx - r * 0.01, y: cy + r * 0.04))
                bolt.addLine(to: CGPoint(x: cx - r * 0.12, y: cy + r * 0.50))
                bolt.addLine(to: CGPoint(x: cx + r * 0.24, y: cy - r * 0.04))
                bolt.addLine(to: CGPoint(x: cx + r * 0.01, y: cy - r * 0.04))
                bolt.closeSubpath()
                ctx.addPath(bolt)
                ctx.setFillColor(rgba(255, 238, 150, alpha).cgColor)
                ctx.fillPath()
            }
        } else if kind == .wifiConnected || kind == .wifiDisconnected {
            let baseY = cy + r * 0.36
            ctx.setFillColor(rgba(255, 255, 255, 0.95 * alpha).cgColor)
            ctx.fillEllipse(in: CGRect(x: cx - 2, y: baseY - 2, width: 4, height: 4))

            let ripple = (elapsed * 2.8).truncatingRemainder(dividingBy: 3.4)
            ctx.setLineWidth(1.55)
            ctx.setLineCap(.round)
            for arc in 1...3 {
                let ar = r * (0.26 * CGFloat(arc))
                let glow: CGFloat = (kind == .wifiConnected)
                    ? max(0.28, min(1.0, 1.15 - abs(ripple - CGFloat(arc)) * 0.65))
                    : 0.36
                ctx.setStrokeColor(rgba(255, 255, 255, alpha * glow).cgColor)
                // Flipped coordinates: -138 deg to -42 deg is upward dome
                ctx.addArc(center: CGPoint(x: cx, y: baseY), radius: ar, startAngle: -2.40, endAngle: -0.74, clockwise: false)
                ctx.strokePath()
            }

            if kind == .wifiDisconnected {
                let sp = min(1.0, elapsed / 0.25)
                ctx.setStrokeColor(col.withFactor(alpha).cgColor)
                ctx.setLineWidth(1.9)
                ctx.move(to: CGPoint(x: cx - r * 0.45, y: cy - r * 0.42))
                ctx.addLine(to: CGPoint(x: cx - r * 0.45 + r * 0.90 * sp, y: cy - r * 0.42 + r * 0.84 * sp))
                ctx.strokePath()
            }
        } else if kind == .bluetoothConnected || kind == .bluetoothDisconnected {
            let rh = r * 0.56
            let rw = r * 0.34
            let rune = CGMutablePath()
            rune.move(to: CGPoint(x: cx - rw * 0.85, y: cy - rh * 0.52))
            rune.addLine(to: CGPoint(x: cx + rw, y: cy + rh * 0.50))
            rune.addLine(to: CGPoint(x: cx, y: cy + rh))
            rune.addLine(to: CGPoint(x: cx, y: cy - rh))
            rune.addLine(to: CGPoint(x: cx + rw, y: cy - rh * 0.50))
            rune.addLine(to: CGPoint(x: cx - rw * 0.85, y: cy + rh * 0.52))

            ctx.addPath(rune)
            ctx.setStrokeColor(rgba(255, 255, 255, alpha * (isDisconnect ? 0.52 : 0.96)).cgColor)
            ctx.setLineWidth(1.5)
            ctx.setLineCap(.round)
            ctx.setLineJoin(.round)
            ctx.strokePath()

            if kind == .bluetoothConnected {
                let wp = 0.45 + 0.55 * abs(sin(elapsed * 6.5))
                let wr = r * 0.62
                ctx.setStrokeColor(col.withFactor(alpha * wp).cgColor)
                ctx.setLineWidth(1.35)
                ctx.addArc(center: CGPoint(x: cx, y: cy), radius: wr, startAngle: -0.65, endAngle: 0.65, clockwise: false)
                ctx.strokePath()
                ctx.addArc(center: CGPoint(x: cx, y: cy), radius: wr, startAngle: 2.49, endAngle: 3.79, clockwise: false)
                ctx.strokePath()
            } else {
                let bx = cx + r * 0.42
                let by = cy + r * 0.36
                ctx.setStrokeColor(col.withFactor(alpha).cgColor)
                ctx.setLineWidth(1.8)
                ctx.move(to: CGPoint(x: bx - 2.5, y: by - 2.5))
                ctx.addLine(to: CGPoint(x: bx + 2.5, y: by + 2.5))
                ctx.move(to: CGPoint(x: bx + 2.5, y: by - 2.5))
                ctx.addLine(to: CGPoint(x: bx - 2.5, y: by + 2.5))
                ctx.strokePath()
            }
        } else if kind == .calendarReminder {
            let cw = r * 0.96
            let ch = r * 0.88
            let calBox = CGRect(x: cx - cw * 0.5, y: cy - ch * 0.44, width: cw, height: ch)
            ctx.setFillColor(col.withFactor(0.92 * alpha).cgColor)
            ctx.fill(CGRect(x: calBox.minX + 0.5, y: calBox.minY + 0.5, width: calBox.width - 1.0, height: ch * 0.30))
            ctx.setStrokeColor(rgba(255, 255, 255, 0.95 * alpha).cgColor)
            ctx.setLineWidth(1.35)
            ctx.stroke(calBox)
            ctx.move(to: CGPoint(x: calBox.minX + cw * 0.28, y: calBox.minY - 2.2))
            ctx.addLine(to: CGPoint(x: calBox.minX + cw * 0.28, y: calBox.minY + 1.5))
            ctx.move(to: CGPoint(x: calBox.minX + cw * 0.72, y: calBox.minY - 2.2))
            ctx.addLine(to: CGPoint(x: calBox.minX + cw * 0.72, y: calBox.minY + 1.5))
            ctx.strokePath()
            ctx.setFillColor(rgba(255, 255, 255, 0.96 * alpha).cgColor)
            ctx.fillEllipse(in: CGRect(x: cx - 2.0, y: cy + ch * 0.14 - 2.0, width: 4.0, height: 4.0))
        } else if kind == .weatherAlert {
            // Cute cloud with rain drops
            ctx.setFillColor(rgba(255, 255, 255, 0.95 * alpha).cgColor)
            ctx.fillEllipse(in: CGRect(x: cx - r * 0.62, y: cy - r * 0.42, width: r * 0.78, height: r * 0.62))
            ctx.fillEllipse(in: CGRect(x: cx - r * 0.18, y: cy - r * 0.66, width: r * 0.85, height: r * 0.82))
            ctx.fillEllipse(in: CGRect(x: cx + r * 0.22, y: cy - r * 0.40, width: r * 0.70, height: r * 0.58))
            ctx.fill(CGRect(x: cx - r * 0.62, y: cy - r * 0.18, width: r * 1.54, height: r * 0.42))
            ctx.setStrokeColor(col.withFactor(alpha * 0.95).cgColor)
            ctx.setLineWidth(1.6)
            ctx.setLineCap(.round)
            let dropY = cy + r * 0.42
            ctx.move(to: CGPoint(x: cx - r * 0.42, y: dropY))
            ctx.addLine(to: CGPoint(x: cx - r * 0.54, y: dropY + r * 0.34))
            ctx.move(to: CGPoint(x: cx, y: dropY))
            ctx.addLine(to: CGPoint(x: cx - r * 0.12, y: dropY + r * 0.34))
            ctx.move(to: CGPoint(x: cx + r * 0.42, y: dropY))
            ctx.addLine(to: CGPoint(x: cx + r * 0.30, y: dropY + r * 0.34))
            ctx.strokePath()
        } else if kind == .batteryLow {
            // Battery outline with a low flashing fill, no bolt (this is the not-charging warning)
            let bw = r * 1.02
            let bh = r * 0.58
            let batBody = CGRect(x: cx - bw * 0.54, y: cy - bh * 0.5, width: bw, height: bh)
            ctx.setStrokeColor(rgba(255, 255, 255, 0.92 * alpha).cgColor)
            ctx.setLineWidth(1.35)
            ctx.stroke(batBody)
            ctx.setFillColor(rgba(255, 255, 255, 0.88 * alpha).cgColor)
            ctx.fill(CGRect(x: batBody.maxX + 1.0, y: cy - bh * 0.24, width: 2.0, height: bh * 0.48))
            let flash: CGFloat = 0.72 + 0.28 * sin(hwEventElapsed * 9.0)
            let frac: CGFloat = (activeHwEventBadge == "10%") ? 0.10 : 0.20
            let innerMaxW = max(2.0, batBody.width - 3.2)
            ctx.setFillColor(col.withFactor(alpha * flash).cgColor)
            ctx.fill(CGRect(x: batBody.minX + 1.6, y: batBody.minY + 1.6, width: max(2.0, innerMaxW * frac), height: max(1.0, batBody.height - 3.2)))
        }
        ctx.restoreGState()
    }

    // MARK: - Calendar & Daily Activity + Date Notification (macOS)
    private func calendarFileURL() -> URL {
        let appSup = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        let dir = appSup.appendingPathComponent("MochiNotch", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir.appendingPathComponent("activities.json")
    }

    private func loadCalendarActivities() {
        let url = calendarFileURL()
        guard let data = try? Data(contentsOf: url) else { return }
        if let decoded = try? JSONDecoder().decode([CalendarActivity].self, from: data) {
            calendarActivities = decoded
        }
    }

    private func saveCalendarActivities() {
        let url = calendarFileURL()
        if let data = try? JSONEncoder().encode(calendarActivities) {
            try? data.write(to: url)
        }
    }

    private func isoDateString(_ date: Date) -> String {
        let df = DateFormatter()
        df.locale = Locale(identifier: "en_US_POSIX")
        df.dateFormat = "yyyy-MM-dd"
        return df.string(from: date)
    }

    private func activitiesForDate(_ date: Date) -> [CalendarActivity] {
        let iso = isoDateString(date)
        return calendarActivities
            .filter { $0.dateIso == iso }
            .sorted { a, b in
                if !a.timeText.isEmpty && !b.timeText.isEmpty { return a.timeText < b.timeText }
                if a.timeText.isEmpty != b.timeText.isEmpty { return !a.timeText.isEmpty }
                return a.id < b.id
            }
    }

    private func countPendingActivities(on date: Date) -> Int {
        let iso = isoDateString(date)
        return calendarActivities.filter { $0.dateIso == iso && !$0.isDone }.count
    }

    private func toggleCalendarActivityDone(_ id: String) {
        if let idx = calendarActivities.firstIndex(where: { $0.id == id }) {
            calendarActivities[idx].isDone.toggle()
            saveCalendarActivities()
            if calendarActivities[idx].isDone {
                gainAffection(3)
                spawnSparkles(5)
                setSpeech(L("Yeay! Aktivitas selesai~ (^ω^) ♥", "Yay! Activity completed~ (^ω^) ♥", "やった！予定完了だよ~ (^ω^) ♥", "야호! 일정 완료했어요~ (^ω^) ♥"))
            }
        }
    }

    private func deleteCalendarActivity(_ id: String) {
        calendarActivities.removeAll { $0.id == id }
        saveCalendarActivities()
        calListScroll = max(0, calListScroll - 1)
    }

    private func sendMacNotification(title: String, body: String) {
        NSSound(named: "Glass")?.play()
        DispatchQueue.global(qos: .utility).async {
            let safeTitle = title.replacingOccurrences(of: "\"", with: "'")
            let safeBody = body.replacingOccurrences(of: "\"", with: "'")
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
            p.arguments = ["-e", "display notification \"\(safeBody)\" with title \"\(safeTitle)\""]
            try? p.run()
        }
    }

    private func checkCalendarNotifications() {
        guard !calendarActivities.isEmpty else { return }
        let now = Date()
        let todayIso = isoDateString(now)
        let hmFmt = DateFormatter()
        hmFmt.locale = Locale(identifier: "en_US_POSIX")
        hmFmt.dateFormat = "HH:mm"
        let nowHm = hmFmt.string(from: now)
        let nowStamp = "\(todayIso) \(nowHm)"
        var changed = false

        for i in 0..<calendarActivities.count {
            if !calendarActivities[i].isDone &&
                calendarActivities[i].dateIso == todayIso &&
                !calendarActivities[i].timeText.isEmpty &&
                calendarActivities[i].timeText == nowHm &&
                calendarActivities[i].notifiedTime != nowStamp {
                calendarActivities[i].notifiedTime = nowStamp
                calendarActivities[i].notifiedDay = todayIso
                changed = true
                let detail = "\(calendarActivities[i].timeText) • \(calendarActivities[i].title)"
                enqueueHardwareEvent(.calendarReminder, detail: detail)
                sendMacNotification(
                    title: L("MochiNotch • Pengingat Jam!", "MochiNotch • Time Reminder!", "MochiNotch • 時間リマインダー", "MochiNotch • 시간 알림"),
                    body: detail
                )
            }
        }

        var dueToday: [CalendarActivity] = []
        for i in 0..<calendarActivities.count {
            if !calendarActivities[i].isDone &&
                calendarActivities[i].dateIso == todayIso &&
                calendarActivities[i].notifiedDay != todayIso {
                calendarActivities[i].notifiedDay = todayIso
                changed = true
                dueToday.append(calendarActivities[i])
            }
        }
        if !dueToday.isEmpty {
            let first = dueToday[0]
            let prefix = first.timeText.isEmpty ? "" : "\(first.timeText) "
            let summary = dueToday.count == 1
                ? "\(prefix)\(first.title)"
                : "\(prefix)\(first.title)" + L(" (+\(dueToday.count - 1) agenda lagi)", " (+\(dueToday.count - 1) more)", " (他\(dueToday.count - 1)件)", " (외 \(dueToday.count - 1)건)")
            enqueueHardwareEvent(.calendarReminder, detail: summary)
            sendMacNotification(
                title: L("MochiNotch • Agenda Hari Ini!", "MochiNotch • Today's Agenda!", "MochiNotch • 今日の予定！", "MochiNotch • 오늘의 일정!"),
                body: summary
            )
        }

        if changed {
            saveCalendarActivities()
        }
    }

    private func openAddActivityDialog() {
        guard !isShowingCalendarDialog else { return }
        isShowingCalendarDialog = true
        defer { isShowingCalendarDialog = false }

        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.messageText = L("Tambah Aktivitas Harian", "Add Daily Activity", "毎日の予定を追加", "일일 활동 추가")
        let df = DateFormatter()
        df.dateFormat = "EEE, dd MMM yyyy"
        alert.informativeText = L("Tanggal: ", "Date: ", "日付: ", "날짜: ") + df.string(from: calSelectedDate)
        alert.addButton(withTitle: L("Simpan ♥", "Save ♥", "保存 ♥", "저장 ♥"))
        alert.addButton(withTitle: L("Batal", "Cancel", "キャンセル", "취소"))

        let container = NSView(frame: NSRect(x: 0, y: 0, width: 300, height: 64))
        let titleField = NSTextField(frame: NSRect(x: 0, y: 36, width: 300, height: 24))
        titleField.placeholderString = L("Nama aktivitas / pengingat...", "Activity / reminder title...", "予定タイトル...", "일정 제목...")

        let timeChk = NSButton(checkboxWithTitle: L("Atur Jam Notif:", "Reminder Time:", "通知時刻:", "알림 시간:"), target: nil, action: nil)
        timeChk.frame = NSRect(x: 0, y: 4, width: 150, height: 22)
        timeChk.state = .off

        let timePicker = NSDatePicker(frame: NSRect(x: 156, y: 2, width: 100, height: 24))
        timePicker.datePickerStyle = .textFieldAndStepper
        timePicker.datePickerElements = .hourMinute
        timePicker.dateValue = Calendar.current.date(bySettingHour: 9, minute: 0, second: 0, of: Date()) ?? Date()

        container.addSubview(titleField)
        container.addSubview(timeChk)
        container.addSubview(timePicker)
        alert.accessoryView = container
        alert.window.initialFirstResponder = titleField

        if alert.runModal() == .alertFirstButtonReturn {
            let title = titleField.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
            if !title.isEmpty {
                var timeText = ""
                if timeChk.state == .on {
                    let tf = DateFormatter()
                    tf.locale = Locale(identifier: "en_US_POSIX")
                    tf.dateFormat = "HH:mm"
                    timeText = tf.string(from: timePicker.dateValue)
                }
                let act = CalendarActivity(
                    id: String(UUID().uuidString.prefix(10)),
                    dateIso: isoDateString(calSelectedDate),
                    timeText: timeText,
                    title: title,
                    isDone: false,
                    notifiedDay: "",
                    notifiedTime: ""
                )
                calendarActivities.append(act)
                saveCalendarActivities()
                calListScroll = 0
                spawnSparkles(5)
                triggerPetBounce(0.24)
                let shortDf = DateFormatter()
                shortDf.dateFormat = "dd MMM"
                let dStr = shortDf.string(from: calSelectedDate)
                setSpeech(L(
                    "Oke! \"\(title)\" dicatat utk \(dStr)~ ♥",
                    "Saved! \"\(title)\" on \(dStr)~ ♥",
                    "了解！「\(title)」を \(dStr) に登録したよ~ ♥",
                    "저장 완료! \(dStr)에 \"\(title)\" 추가했어요~ ♥"
                ))
                if Calendar.current.isDateInToday(calSelectedDate) {
                    checkCalendarNotifications()
                }
            }
        }
    }

    private func drawCalendarTab(ctx: CGContext, th: NotchTheme, area: CGRect, alpha: CGFloat) {
        let leftW: CGFloat = 196
        let gap: CGFloat = 6
        let calCard = CGRect(x: area.minX, y: area.minY, width: leftW, height: area.height)
        let actCard = CGRect(x: calCard.maxX + gap, y: area.minY, width: area.width - leftW - gap, height: area.height)

        fillRoundRect(ctx, calCard, radius: 12, fill: th.cardBg.withFactor(alpha))
        fillRoundRect(ctx, actCard, radius: 12, fill: th.cardBg.withFactor(alpha))

        let cx = calCard.minX + 6
        let cw = calCard.width - 12
        let navY = calCard.minY + 4
        let navH: CGFloat = 15

        let prevR = CGRect(x: cx, y: navY, width: 18, height: navH)
        let nextR = CGRect(x: cx + cw - 18, y: navY, width: 18, height: navH)
        let monthR = CGRect(x: prevR.maxX + 2, y: navY, width: cw - 40, height: navH)
        hitZones.append(HitZone(id: "cal_prev_month", rect: prevR))
        hitZones.append(HitZone(id: "cal_next_month", rect: nextR))
        hitZones.append(HitZone(id: "cal_today", rect: monthR))

        let mFmt = DateFormatter()
        mFmt.dateFormat = "MMM yyyy"
        let navF = NSFont.systemFont(ofSize: 9.8, weight: .bold)
        drawText("<", in: prevR, font: navF, color: (hoveredZoneId == "cal_prev_month" ? th.accent : th.textPrimary).withFactor(alpha), align: .center)
        drawText(">", in: nextR, font: navF, color: (hoveredZoneId == "cal_next_month" ? th.accent : th.textPrimary).withFactor(alpha), align: .center)
        drawText(mFmt.string(from: calDisplayMonth), in: monthR, font: navF, color: (hoveredZoneId == "cal_today" ? th.accent : th.textPrimary).withFactor(alpha), align: .center)

        let wkLabels = [
            L("M", "S", "日", "일"),
            L("S", "M", "月", "월"),
            L("S", "T", "火", "화"),
            L("R", "W", "水", "수"),
            L("K", "T", "木", "목"),
            L("J", "F", "金", "금"),
            L("S", "S", "土", "토")
        ]
        let colW = cw / 7.0
        let wkY = navY + navH + 1
        let wkF = NSFont.systemFont(ofSize: 8.2, weight: .bold)
        for c in 0..<7 {
            drawText(wkLabels[c], in: CGRect(x: cx + CGFloat(c) * colW, y: wkY, width: colW, height: 10), font: wkF, color: th.textSecondary.withFactor(alpha * 0.85), align: .center)
        }

        let cal = Calendar.current
        let firstDay = cal.date(from: cal.dateComponents([.year, .month], from: calDisplayMonth)) ?? calDisplayMonth
        let startWeekday = cal.component(.weekday, from: firstDay) - 1 // 0=Sunday
        let gridStart = cal.date(byAdding: .day, value: -startWeekday, to: firstDay) ?? firstDay
        let targetMonth = cal.component(.month, from: calDisplayMonth)
        let gridTop = wkY + 10.5
        let rowH: CGFloat = 11.2
        let dayF = NSFont.systemFont(ofSize: 8.8, weight: .bold)

        for r in 0..<6 {
            for c in 0..<7 {
                guard let d = cal.date(byAdding: .day, value: r * 7 + c, to: gridStart) else { continue }
                let cell = CGRect(x: cx + CGFloat(c) * colW + 1, y: gridTop + CGFloat(r) * rowH, width: colW - 2, height: rowH - 0.5)
                let iso = isoDateString(d)
                let zid = "cal_day_\(iso)"
                hitZones.append(HitZone(id: zid, rect: cell))

                let inMonth = (cal.component(.month, from: d) == targetMonth)
                let isSel = cal.isDate(d, inSameDayAs: calSelectedDate)
                let isToday = cal.isDateInToday(d)
                let pendingCnt = countPendingActivities(on: d)
                let hasAny = pendingCnt > 0 || !activitiesForDate(d).isEmpty

                if isSel {
                    fillRoundRect(ctx, cell, radius: 4, fill: th.accent.withFactor(alpha * 0.94))
                } else if isToday {
                    fillRoundRect(ctx, cell, radius: 4, fill: .clear, stroke: th.accent.withFactor(alpha * 0.85), lineWidth: 1.0)
                } else if hoveredZoneId == zid {
                    fillRoundRect(ctx, cell, radius: 4, fill: th.cardHover.withFactor(alpha))
                }

                let txtCol = isSel ? rgba(24, 16, 28) : (inMonth ? th.textPrimary : th.textSecondary)
                let txtAlpha = inMonth ? alpha : alpha * 0.42
                drawText("\(cal.component(.day, from: d))", in: cell, font: dayF, color: txtCol.withFactor(txtAlpha), align: .center)

                if hasAny {
                    let dotCol = pendingCnt > 0
                        ? (isSel ? rgba(24, 16, 28) : rgba(255, 198, 108))
                        : th.textSecondary
                    ctx.setFillColor(dotCol.withFactor(alpha * 0.95).cgColor)
                    ctx.fillEllipse(in: CGRect(x: cell.maxX - 4.1, y: cell.maxY - 3.1, width: 2.6, height: 2.6))
                }
            }
        }

        // Right: Selected Date Activities
        let ax = actCard.minX + 8
        let aw = actCard.width - 16
        let topY = actCard.minY + 6

        let dayList = activitiesForDate(calSelectedDate)
        calListScroll = min(calListScroll, max(0, dayList.count - 3))

        let dFmt = DateFormatter()
        dFmt.dateFormat = cal.isDateInToday(calSelectedDate) ? "dd MMM" : "EEE, dd MMM"
        let dayHeader = (cal.isDateInToday(calSelectedDate) ? L("Hari Ini • ", "Today • ", "今日 • ", "오늘 • ") : "") + dFmt.string(from: calSelectedDate)
        let addBtn = CGRect(x: actCard.maxX - 68, y: topY, width: 60, height: 18)
        hitZones.append(HitZone(id: "cal_add", rect: addBtn))

        drawText("\(dayHeader) (\(dayList.count))", in: CGRect(x: ax, y: topY, width: aw - 64, height: 18), font: NSFont.systemFont(ofSize: 10.2, weight: .bold), color: th.textPrimary.withFactor(alpha))
        fillRoundRect(ctx, addBtn, radius: 8, fill: (hoveredZoneId == "cal_add" ? th.accent : th.accentSoft).withFactor(alpha))
        drawText(L("+ Tambah", "+ Add", "+ 追加", "+ 추가"), in: addBtn, font: NSFont.systemFont(ofSize: 9.6, weight: .bold), color: (hoveredZoneId == "cal_add" ? rgba(24, 16, 28) : th.accent).withFactor(alpha), align: .center)

        let listY = topY + 21
        if dayList.isEmpty {
            drawText(
                L("Belum ada aktivitas di tanggal ini~\nKlik '+ Tambah' untuk buat pengingat!",
                  "No activities on this date~\nClick '+ Add' to schedule a reminder!",
                  "この日の予定はありません~\n「+ 追加」から登録できるよ！",
                  "이 날짜에 일정이 없어요~\n'+ 추가'를 눌러 알림을 등록해보세요!"),
                in: CGRect(x: ax, y: listY, width: aw, height: 64),
                font: NSFont.systemFont(ofSize: 9.8),
                color: th.textSecondary.withFactor(alpha * 0.85),
                align: .center
            )
            return
        }

        let itemH: CGFloat = 21
        let itemGap: CGFloat = 2.5
        let hasMore = dayList.count > 3
        let rowW = hasMore ? (aw - 16) : aw

        for r in 0..<3 {
            let idx = calListScroll + r
            if idx >= dayList.count { break }
            let act = dayList[idx]
            let ry = listY + CGFloat(r) * (itemH + itemGap)
            let rowR = CGRect(x: ax, y: ry, width: rowW, height: itemH)
            let chkR = CGRect(x: rowR.minX + 2, y: ry + 2, width: 17, height: 17)
            let delR = CGRect(x: rowR.maxX - 19, y: ry + 2, width: 17, height: 17)
            hitZones.append(HitZone(id: "cal_toggle_\(act.id)", rect: chkR))
            hitZones.append(HitZone(id: "cal_del_\(act.id)", rect: delR))

            fillRoundRect(ctx, rowR, radius: 7, fill: rgba(255, 255, 255, 0.08 * alpha))
            drawText(act.isDone ? "✓" : "○", in: chkR, font: NSFont.systemFont(ofSize: 10.5, weight: .bold), color: (act.isDone ? rgba(118, 232, 168) : th.accent).withFactor(alpha), align: .center)
            drawText("×", in: delR, font: NSFont.systemFont(ofSize: 10.5, weight: .bold), color: (hoveredZoneId == "cal_del_\(act.id)" ? rgba(255, 118, 144) : th.textSecondary).withFactor(alpha), align: .center)

            var textLeft = chkR.maxX + 3
            if !act.timeText.isEmpty {
                let timePill = CGRect(x: textLeft, y: ry + 3, width: 34, height: 15)
                fillRoundRect(ctx, timePill, radius: 5, fill: th.accentSoft.withFactor(alpha))
                drawText(act.timeText, in: timePill, font: NSFont.systemFont(ofSize: 8.6, weight: .bold), color: th.accent.withFactor(alpha), align: .center)
                textLeft = timePill.maxX + 4
            }

            let titleR = CGRect(x: textLeft, y: ry + 2, width: max(30, delR.minX - textLeft - 2), height: 17)
            drawText(act.title, in: titleR, font: NSFont.systemFont(ofSize: 9.8, weight: .regular), color: (act.isDone ? th.textSecondary : th.textPrimary).withFactor(alpha))
        }

        if hasMore {
            let upR = CGRect(x: actCard.maxX - 20, y: listY, width: 14, height: 30)
            let dnR = CGRect(x: actCard.maxX - 20, y: listY + 34, width: 14, height: 30)
            hitZones.append(HitZone(id: "cal_scroll_up", rect: upR))
            hitZones.append(HitZone(id: "cal_scroll_down", rect: dnR))
            drawText("▲", in: upR, font: NSFont.systemFont(ofSize: 8.5, weight: .bold), color: th.textSecondary.withFactor(alpha), align: .center)
            drawText("▼", in: dnR, font: NSFont.systemFont(ofSize: 8.5, weight: .bold), color: th.textSecondary.withFactor(alpha), align: .center)
        }
    }

    private func startConnectivityWatcher() {
        DispatchQueue.global(qos: .utility).async { [weak self] in
            var baselineSet = false
            var prevOnAC = false
            var prevHasBat = false
            var prevWifi = false
            var wifiDownTicks = 0
            var prevBtRadio = false
            var prevBtDevices: [String: String] = [:]

            Thread.sleep(forTimeInterval: 1.0)

            while let self = self, !self.stoppingBg {
                // 1. Charger AC Plug / Unplug via IOKit Power Sources
                var curHasBat = false
                var curOnAC = false
                if let snap = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
                   let list = IOPSCopyPowerSourcesList(snap)?.takeRetainedValue() as? [CFTypeRef] {
                    for ps in list {
                        if let desc = IOPSGetPowerSourceDescription(snap, ps)?.takeUnretainedValue() as? [String: Any],
                           let maxCap = desc[kIOPSMaxCapacityKey as String] as? Int, maxCap > 0 {
                            curHasBat = true
                            let state = desc[kIOPSPowerSourceStateKey as String] as? String
                            curOnAC = (state == (kIOPSACPowerValue as String))
                            break
                        }
                    }
                }

                // 2. Wi-Fi Connect / Disconnect via CoreWLAN
                let iface = CWWiFiClient.shared().interface()
                let curWifi = (iface?.powerOn() == true) && (iface?.wlanChannel() != nil)
                let curSsid = iface?.ssid() ?? "Wi-Fi"

                // 3. Bluetooth Radio & Connected Devices via IOBluetooth
                let curBtRadio = (IOBluetoothHostController.default()?.powerState.rawValue == 1)
                var curBtDevices: [String: String] = [:]
                if curBtRadio, let paired = IOBluetoothDevice.pairedDevices() {
                    for case let dev as IOBluetoothDevice in paired where dev.isConnected() {
                        let key = dev.addressString ?? dev.name ?? "bt"
                        let name = dev.name ?? dev.nameOrAddress ?? "Bluetooth"
                        curBtDevices[key] = name
                    }
                }

                if !baselineSet {
                    prevHasBat = curHasBat
                    prevOnAC = curOnAC
                    prevWifi = curWifi
                    prevBtRadio = curBtRadio
                    prevBtDevices = curBtDevices
                    baselineSet = true
                } else {
                    if curHasBat && prevHasBat && curOnAC != prevOnAC {
                        prevOnAC = curOnAC
                        self.sampleSystemStats()
                        self.enqueueHardwareEvent(curOnAC ? .chargerPlugged : .chargerUnplugged, detail: "\(self.batteryPercent)%")
                    }

                    if curWifi && !prevWifi {
                        wifiDownTicks = 0
                        prevWifi = true
                        self.enqueueHardwareEvent(.wifiConnected, detail: curSsid)
                    } else if !curWifi && prevWifi {
                        wifiDownTicks += 1
                        if wifiDownTicks >= 2 {
                            wifiDownTicks = 0
                            prevWifi = false
                            self.enqueueHardwareEvent(.wifiDisconnected, detail: "")
                        }
                    } else {
                        wifiDownTicks = 0
                    }

                    if let newDev = curBtDevices.first(where: { prevBtDevices[$0.key] == nil }) {
                        self.enqueueHardwareEvent(.bluetoothConnected, detail: newDev.value)
                    } else if let lostDev = prevBtDevices.first(where: { curBtDevices[$0.key] == nil }) {
                        self.enqueueHardwareEvent(.bluetoothDisconnected, detail: lostDev.value)
                    } else if curBtRadio != prevBtRadio {
                        self.enqueueHardwareEvent(
                            curBtRadio ? .bluetoothConnected : .bluetoothDisconnected,
                            detail: curBtRadio ? "Bluetooth ON" : "Bluetooth OFF"
                        )
                    }
                    prevBtRadio = curBtRadio
                    prevBtDevices = curBtDevices
                }

                Thread.sleep(forTimeInterval: 1.8) // connectivity poll 1.2s -> 1.8s (toasts still appear within ~2s)
            }
        }
    }

    private func formatMmSs(_ sec: Double) -> String {
        let s = max(0, Int(sec.rounded(.down)))
        return String(format: "%02d:%02d", s / 60, s % 60)
    }

    private func formatSignedOffset(_ sec: Double) -> String {
        return sec >= 0 ? String(format: "+%.1fs", sec) : String(format: "%.1fs", sec)
    }
}

// MARK: - AppDelegate & Entry Point
final class AppDelegate: NSObject, NSApplicationDelegate {
    var controller: MochiNotchController!

    func applicationDidFinishLaunching(_ notification: Notification) {
        let isOta = CommandLine.arguments.contains("--ota-relaunch")
        controller = MochiNotchController(launchedAfterOta: isOta)
        controller.start()
    }
}

// Single-instance guard unless relaunching via OTA
let isOtaLaunch = CommandLine.arguments.contains("--ota-relaunch")
if !isOtaLaunch {
    let curPid = ProcessInfo.processInfo.processIdentifier
    let running = NSRunningApplication.runningApplications(withBundleIdentifier: "com.jovan.mochinotch")
    if running.contains(where: { $0.processIdentifier != curPid }) {
        exit(0)
    }
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let appDelegate = AppDelegate()
app.delegate = appDelegate
app.run()
