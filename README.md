# GM IDE Android

Port pribadi IDE GameMaker untuk Android ARM64, dengan integrasi sentuh,
keyboard, kompilasi lokal VM Android, pratinjau dan ekspor APK, WebAssembly dan Windows dengan WebView2.

## Instal atau perbarui

Unduh Rilis APK dari [Rilis](https://github.com/kacerato/gamemaker-ide-android/releases/latest).
Versi 0.2.1 muncul di peluncur sebagai **GM IDE Android**.
Rilis terbaru mencakup [perbaikan instalasi runtime dan F5](docs/release-0.2.1-runtimefix.md),
divalidasi pada ponsel dengan Template Tower Defense.
Untuk memperbarui instalasi dengan tanda tangan yang sama, instal ulang dan pertahankan
datanya. Jangan mencopot pemasangan aplikasi untuk pembaruan normal.

IDE dan runtime sudah disertakan dalam **APK lengkap**. Saat pertama kali dibuka, aplikasi
menginstal konten ini secara otomatis, tanpa internet dan tanpa memilih ZIP.
Cadangan sekitar 1 GB gratis selain APK yang diinstal. APKnya sekitar 500 MB.
Akses ke file mungkin diminta saat membuka atau menyimpan proyek.
Port ini tidak menggantikan lisensi dan ketentuan GameMaker.

## Konten

- `host/`: Host Android .NET, integrasi IDE, Java/SDL dan pembuat paket APK.
- `native/`: kode asli, sumber pihak ketiga, dan dependensi ARM64 yang telah dikompilasi sebelumnya.
- `alat/`: persiapan paket/model, alat analisis dan regresi terfokus.
- `demo/`: kode, skrip, dan video skenario Fazendinha.
- `docs/`: arsitektur, operasi, batasan, dan bukti rekaman.

Font eksternal di `native/src/` disertakan sebagai file normal, dengan fontnya sendiri
lisensi asli. Bangun kunci, kredensial, log, cache, dan perantara
berada di luar Git. Biner dan model ekspor yang dibutuhkan host adalah
termasuk; Rakitan berpemilik IDE disediakan oleh instalasi lokal.

## Kompilasi

Lingkungan saat ini: Windows, .NET SDK 8 dengan beban kerja Android, Android SDK 34/35,
JDK 21, NDK 27.1 dan GameMaker LTS 2026 diinstal. Jalur yang dapat dikonfigurasi adalah
di `host/GmIde.Android.csproj` dan dalam skrip asli.

```sh
# Menghasilkan ketergantungan dari instalasi IDE/runtime lokal:
alat bash/make-package.sh
bash host/build-java.sh
dotnet build host/GmIde.Android.csproj -c Rilis -p:AndroidDebuggable=false
```

Build ini menyematkan `dist/gmide-package.zip` sebagai aset tanpa kompresi eksternal dan gagal
jika file ini hilang. Untuk lokasi lain, masukkan `-p:GmPackage=PATH`.
ZIP ini adalah entri build; pengguna akhir hanya mengunduh APK.

`Release` menyetel konfigurasi build; kunci penandatanganannya adalah a
konfigurasi independen. Untuk memperbarui instalasi sebelumnya, pertahankan
sertifikat yang sama. Jangan menambahkan keystore atau kata sandinya ke repositori.

Untuk mengkompilasi ulang dependensi, lihat `native/build-native.sh`,
`asli/ekstra/README.md`, `asli/magick/`, `asli/ffmpeg/`,
`tools/apk-template/make-template.py` dan `tools/runner-host/make-runner.py`.
Generator template/runner bergantung pada runtime GameMaker 2026.0.0.23.

## Fungsi dan batasan

- [Ekspor dan berlangganan VM Android](docs/apk-export.md).
- [Ekspor web dan Windows melalui ponsel](docs/web-windows-export.md).
- [Pratinjau dan proses debug lokal](docs/run-preview.md).
- [Telemetri opsional penggunaan dan kerusakan](docs/telemetria.md).
- [Interaksi seluler dan validasi terdaftar](docs/mobile-ui.md).
- [Audit pelabuhan](docs/auditoria-port.md).
- [Skenario Fazendinha](docs/teste-fazendinha.md).

Eksportir menawarkan Android VM APK, WebAssembly ZIP, dan satu Windows x64 EXE
berdasarkan WebView2, dengan ekstraksi otomatis file yang disematkan. YYC, AAB dan
VM Windows asli tidak didukung.
Ekstensi Java/Kotlin perlu diintegrasikan ke dalam model runner.
Validasi pada perangkat yang dijelaskan dalam dokumen bersifat historis dan bukan
setara dengan penerimaan setiap APK baru; Lihat catatan rilisnya.