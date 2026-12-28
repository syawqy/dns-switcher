# DNS Switcher (Windows)

Aplikasi desktop ringan + System Tray untuk mengganti DNS Windows dengan cepat dalam 1 klik — misalnya dari **Automatic (Kosong / DHCP)** ke **AdGuard DNS** dan sebaliknya.

## Cara Pakai

1. Jalankan **`publish\DnsSwitcher.exe`** (akan meminta izin Administrator/UAC sekali saat dibuka agar bisa langsung mengubah pengaturan DNS tanpa prompt berulang).
2. Adapter jaringan fisik aktif (misalnya `Wi-Fi` atau `Ethernet`) otomatis terpilih tanpa mengganggu adapter virtual/VPN seperti `Tailscale`.
3. Klik preset yang diinginkan:
   - **Automatic (Kosong / DHCP)** — reset DNS kembali ke default router/ISP
   - **AdGuard DNS** (`94.140.14.14`, `94.140.15.15`) — blokir iklan & tracker
   - **AdGuard Family** (`94.140.14.15`, `94.140.15.16`) — blokir iklan, tracker & konten dewasa
   - **Cloudflare DNS** (`1.1.1.1`, `1.0.0.1`)
   - **Google DNS** (`8.8.8.8`, `8.8.4.4`)
4. Tutup window (`X`) untuk meminimalkan ke **System Tray** di pojok kanan bawah. Klik kanan ikon tray untuk switch DNS kapan saja tanpa perlu membuka window utama.

## Fitur Utama

- **1-Klik Switch + Auto Flush DNS**: setiap pergantian otomatis menjalankan `ipconfig /flushdns`.
- **Status Real-Time**: membaca konfigurasi DNS langsung dari registry Windows (`Tcpip`/`Tcpip6`) sehingga akurat di Windows bahasa apa pun.
- **Ikon Tray Dinamis**: warna dan ikon berubah mengikuti DNS yang aktif (hijau perisai untuk AdGuard, biru untuk Automatic/DHCP, oranye/amber untuk DNS lain).
- **Single Instance**: mencegah aplikasi terbuka ganda.

## Build Ulang dari Source

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --no-self-contained -p:PublishSingleFile=true -o publish
```

## Tips Auto-Start saat Login Windows (Opsional)

Tekan `Win + R`, ketik `shell:startup`, lalu buat shortcut ke `DnsSwitcher.exe` di folder tersebut jika ingin aplikasi siap di System Tray setiap menyalakan Windows.
