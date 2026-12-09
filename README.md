# 🐾 MochiNotch - Cute Dynamic Island / Notch untuk Windows

Widget **Notch / Dynamic Island** bergaya imut (Kawaii) untuk Windows 10 & Windows 11, lengkap dengan **Installer resmi (`MochiNotchSetup.exe`)** yang terdaftar di Windows **Programs and Features**, **OTA Auto-Updater dari GitHub Releases**, **Deteksi Drag & Drop File maupun Folder Otomatis**, **Deteksi Judul Lagu / Video (Now Playing)**, dan **Multi-Language (ID / EN / JA / KO)**.

## 📦 Instalasi (`MochiNotchSetup.exe`)
- Jalankan **`MochiNotchSetup.exe`** untuk memasang atau memperbarui MochiNotch ke Windows:
  - Terdaftar resmi di **Control Panel -> Programs and Features** & **Settings -> Installed Apps** (lengkap dengan tombol **Uninstall** 1 klik).
  - Pilihan bahasa langsung saat instalasi (**Bahasa Indonesia, English, 日本語, 한국어**).
  - Opsi pembuatan *Shortcut* di **Start Menu** & **Desktop**, serta **Auto-Start** saat Windows menyala.
- Tersedia juga versi *portable* **`MochiNotch.exe`** jika ingin langsung dijalankan tanpa instalasi.

## ✨ Fitur Utama
- **Animasi Pegas Halus (60 FPS)** & transparansi per-piksel (`UpdateLayeredWindow`) — area di luar notch 100% tembus klik!
- **🎵 Deteksi Judul Lagu & Video (*Live Now Playing*)**:
  - Otomatis mendeteksi **judul lagu / video & nama artis / aplikasi** yang sedang diputar di **Spotify, YouTube, YouTube Music, SoundCloud, Chrome, Edge, Brave, Firefox, VLC, Apple Music, foobar2000, PotPlayer, mpv**, dll. melalui *Windows System Media Transport Controls (SMTC)* & *Window Title Scanner*, ditampilkan dengan teks berjalan (*marquee*) yang mulus!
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
- **4 Karakter Peliharaan Lucu** (*Mochi Cat, Sakura Bunny, Boba Bear, Matcha Frog*), **4 Tema Warna Kawaii**, **🍅 Fokus Timer (Pomodoro)**, dan **💻 Status CPU / RAM / Baterai**.
