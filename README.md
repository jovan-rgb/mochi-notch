# 🐾 MochiNotch - Cute Dynamic Island / Notch untuk Windows & macOS

[![Support on Trakteer](https://img.shields.io/badge/%E2%9D%A4%EF%B8%8F_Support_di_Trakteer-Trakteer.id-be1e2d?style=for-the-badge)](https://trakteer.id/jovan-jennifer-lohri)

Widget **Notch / Dynamic Island** bergaya imut (Kawaii) untuk **Windows 10 / 11** dan **macOS 12+ (Apple Silicon M1–M4 & Intel Universal)**, lengkap dengan **Installer resmi (`MochiNotchSetup.exe` & `MochiNotch-macOS.dmg`)**, **Lirik Lagu Sinkron Real-Time (`♫ Lirik` — Global, J-Pop & K-Pop)**, **OTA Auto-Updater otomatis di Windows & macOS**, **Deteksi Drag & Drop File/Folder**, dan **Multi-Language (ID / EN / JA / KO)**.

## 📦 Instalasi (Windows & macOS)

### 🪟 Windows 10 & Windows 11
- Jalankan **`MochiNotchSetup.exe`** untuk memasang atau memperbarui MochiNotch ke Windows:
  - Terdaftar resmi di **Control Panel -> Programs and Features** & **Settings -> Installed Apps** (lengkap dengan tombol **Uninstall** 1 klik).
  - Pilihan bahasa langsung saat instalasi (**Bahasa Indonesia, English, 日本語, 한국어**), *Shortcut* **Start Menu** & **Desktop**, serta **Auto-Start**.
- Tersedia juga versi *portable* **`MochiNotch.exe`** jika ingin langsung dijalankan tanpa instalasi.

### 🍎 macOS (Apple Silicon `arm64` & Intel `x86_64` Universal)
- Buka **`MochiNotch-macOS.dmg`** lalu tarik **`MochiNotch.app`** ke folder **`Applications`** (atau ekstrak langsung dari **`MochiNotch-macOS.zip`**).
  - Jika muncul peringatan Gatekeeper saat pertama kali dibuka, klik kanan **`MochiNotch.app` -> Open** (atau jalankan `xattr -cr /Applications/MochiNotch.app`).
  - Otomatis menyatu rapi dengan **Notch kamera fisik MacBook Air/Pro** maupun layar eksternal / iMac tanpa notch!
  - Mendukung **OTA Auto-Update** langsung dari dalam aplikasi (`MochiNotch-macOS.zip`) setiap ada rilis baru di GitHub!

## ✨ Fitur Utama
- **Animasi Pegas Halus (60 FPS)** & transparansi per-piksel (`UpdateLayeredWindow` / `CoreGraphics`) — area di luar notch 100% tembus klik!
- **🌀 Transisi Tab ala Dynamic Island Asli (v1.12.0, diperhalus di v1.12.1)**:
  - Pindah tab (Musik, Lirik, File, Fokus, Agenda, Sistem) kini mulus seperti notch macOS asli: **pill indikator meluncur lembut tanpa mantul** (*exponential damping* — berhenti tepat di tab tujuan, *liquid stretch* halus mengikuti kecepatan), konten lama **meluncur keluar + memudar + menyusut**, konten baru **masuk dari arah yang sama sambil naik & membesar** (*crossfade* 0.34s dengan *easeOutCubic* + *smoothstep*).
  - Berlaku di **semua jalur perpindahan** (klik tab bar, *goto lyrics*, Pomodoro selesai, drop file, pengingat kalender) — di Windows & macOS.
- **⚡ Ringan CPU & RAM, Animasi Tetap 60 FPS (v1.12.2)**:
  - **Adaptive Rendering**: render penuh 60 FPS hanya saat ada yang bergerak (expanded, hover, animasi, toast, partikel, audio live); saat notch *idle* (collapsed), redraw hanya tiap 4 frame (~15 FPS) — CPU idle turun ~75% tanpa mengubah kelancaran animasi apa pun.
  - **Cache GDI Layered Window (Windows)**: DC + bitmap dibuat sekali lalu dipakai ulang dengan `BitBlt`, tidak lagi mengalokasikan DC & salinan bitmap (`GetHbitmap`) setiap frame.
  - **Cache lirik dibatasi 24 lagu** dengan eviksi bertahap (sebelumnya >40 lagu lalu dibersihkan sekaligus), partikel dibatasi 90, font tab hanya dibuat 1× per frame, dan interval polling scanner dilonggarkan sedikit — semua di Windows & macOS.
- **🚀 Auto-Run Otomatis Saat Windows / macOS Menyala**:
  - Otomatis mendaftarkan diri di **Windows Startup (`HKCU\...\Run`)** maupun **macOS Login (`~/Library/LaunchAgents`)** sejak pertama kali dijalankan (bahkan untuk versi portable `MochiNotch.exe` maupun setelah drag `MochiNotch.app` ke `Applications`), serta dapat dinyalakan/dimatikan dalam 1 klik lewat menu **Klik Kanan / Menu Bar**.
- **⚡📶🎧 Animasi Dynamic Island Status Hardware (*Charging, Wi-Fi & Bluetooth*)**:
  - **Charger Plug / Unplug**: Animasi baterai terisi + kilat bercahaya saat *charger* dipasang, serta animasi *unplug* saat beralih ke baterai.
  - **Wi-Fi Connect / Disconnect**: Animasi gelombang sinyal Wi-Fi memancar bertahap beserta nama jaringan/SSID saat tersambung, dan animasi silang saat koneksi terputus.
  - **Bluetooth Connect / Disconnect**: Animasi gelombang radio + ikon Bluetooth beserta nama perangkat (*TWS / AirPods / Headset / Mouse / Controller*) saat tersambung maupun terputus!
- **🎵 Deteksi Lagu Real-Time + ♫ Multi-Source Lirik Sinkron (Global, J-Pop, K-Pop & Anime)**:
  - Otomatis mendeteksi **judul lagu / video, nama artis, dan *timeline* detik lagu** yang sedang diputar di **Spotify, YouTube, YouTube Music, Apple Music, SoundCloud, Chrome, Edge, Brave, Firefox, VLC**, dll., lengkap dengan *waveform* yang bergerak mengikuti suara asli Windows (`IAudioMeterInformation`).
  - **♫ 3 Sumber Lirik `.LRC` Otomatis (NetEase Cloud Music + LRCLIB + KuGou Music)**: Mendukung penuh lagu **J-Pop, Anime, Vocaloid, K-Pop, Indonesia, maupun Barat**, lengkap dengan pembersih judul MV Jepang/Korea (`「...」`, `『...』`, `'...' MV`) serta tombol **`[Roma]`** untuk menampilkan lirik **Romaji / Romanisasi Latin** agar mudah ikut menyanyi!
  - Tampil sinkron baik di **Notch Mini (Lirik Jalan di sebelah jam)** maupun di tab khusus **`♫ Lirik`** (tampilan 3 baris karaoke mulus + pengatur *offset* **`-0.5s` / `+0.5s`**).
- **📁 Drop File & Folder Sementara + *Auto-Expand & Live Incoming Preview***:
  - Saat menarik **file maupun folder** dari File Explorer / Desktop menuju area notch di bagian atas layar, MochiNotch **otomatis mendeteksi gerakan drag (`SysDragImage` & zona pendekatan notch)**, langsung membuka panel **Drop File**, dan **menampilkan *live preview* ikon, nama file/folder, jumlah isi folder, maupun ukuran file** bahkan sebelum tombol mouse dilepas!
  - Dilengkapi manifest `asInvoker` & filter pesan Windows UIPI agar Drag & Drop dari File Explorer berjalan 100% mulus di Windows 10 & Windows 11.
  - Tarik kembali file/folder keluar dari notch langsung ke Browser, WhatsApp, Discord, Email, atau folder Explorer tujuan, atau klik **Salin / Copy** untuk `Ctrl+V` di mana saja!
- **🔄 OTA Auto-Update (GitHub Releases)**:
  - Otomatis mengecek rilis terbaru dari `github.com/jovan-rgb/mochi-notch/releases/latest` di latar belakang.
  - Menampilkan badge **`[OTA]`** di header saat ada versi baru, serta panel **Versi & Cek / Pasang Update OTA** di tab **`• Sistem`** dan menu **Klik Kanan** — mengunduh, mengganti aplikasi secara *in-place*, memperbarui versi di *Programs and Features*, dan menjalankan ulang MochiNotch secara otomatis dalam 1 klik!
- **🌍 Multi-Language (4 Bahasa + Tersimpan Otomatis)**:
  - Mendukung **Bahasa Indonesia (`ID`)**, **English (`EN`)**, **日本語 (`JA`)**, dan **한국어 (`KO`)** — ganti bahasa dalam 1 klik langsung dari tombol `[ID/EN/JA/KO]` di pojok kanan atas notch atau lewat menu Klik Kanan!
- **🌐 Universal Smart Auto-Hide Tab (Semua Aplikasi)**:
  - Mendeteksi otomatis barisan tab atas di **semua aplikasi** (*Browser, Windows 11 File Explorer, Windows Terminal, Notepad, IDE, dll.*), melipat menjadi *Mini-Peek Handle (`5px`)* agar tab tengah bebas diklik namun notch tetap bisa dibuka kapan saja.
- **4 Karakter Peliharaan Lucu** (*Mochi Cat, Sakura Bunny, Boba Bear, Matcha Frog*), **4 Tema Warna Kawaii**, **🍅 Fokus Timer (Pomodoro)**, **📅 Kalender & Agenda Harian (dengan Notifikasi otomatis saat tanggal & jamnya tiba)**, dan **💻 Monitoring Real-Time CPU / GPU (% + Suhu °C / VRAM) / RAM / Baterai**.

## 💖 Dukung Pengembangan (Support via Trakteer)
Suka pakai **MochiNotch**? Kamu bisa mendukung pengembangan fitur-fitur lucu berikutnya lewat **Trakteer** di sini yaa~ Terima kasih banyak! `(^ω^) ♥`

- 🍓 **Trakteer**: [https://trakteer.id/jovan-jennifer-lohri](https://trakteer.id/jovan-jennifer-lohri)

