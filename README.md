# WhoShot

**WhoShot**, Windows (WPF / .NET 9) için geliştirilmiş düşük gecikmeli, gizlilik odaklı ekran yakalama, çizim (anotasyon), cihaz içi OCR, ekran kaydı ve yerel arşiv (Vault) uygulamasıdır.

<p align="center">
  <img src="assets/icons/whoshot.png" width="112" alt="WhoShot Logo" />
</p>

---

## Temel Özellikler

* **Hızlı Ekran Yakalama (`PrtSc`):** Tüm monitörleri (`VirtualScreen`) anında dondurur; fare altındaki aktif monitörü veya sürüklenen bölgeyi sıfır tahsisatlı (`Zero-Allocation`) kılavuz çizgileri ve piksel büyüteci (`Loupe`) ile yakalar.
* **İki Arayüz Modu:**
  * **Kayan Hızlı Çubuk (Floating Dock):** Sık kullanılan temel aksiyonlar (`Kopyala`, `Kaydet`, `Çizim`, `OCR`, `İğnele`) ve ikincil menü.
  * **Radial Menü:** Merkezinde piksel boyut göstergesi (`1920×1080`) bulunan kompakt dairesel hızlı eylem çarkı.
* **Özelleştirilebilir Kılavuz Çizgileri & Büyüteç:** Çizgi stili (`Düz`, `Kesikli`, `Noktalı`, `Teknik`), özel HEX renk, kalınlık, saydamlık, imleç merkez boşluğu, kontrast gölge hattı ve ayarlarda canlı önizleme.
* **Çizim & Görsel Düzenleyici:** Kalem, ok, dikdörtgen, vurgu, mozaik/bulanıklaştırma, sıralı adım rozetleri, metin, gölge/yuvarlatılmış köşe pipeline'ı ve otomatik hassas veri maskeleme (PII Redact).
* **Cihaz İçi OCR & Kontrollü AI Analiz:**
  * **Yerel OCR (`Ctrl + T`):** `Windows.Media.Ocr` ile tamamen cihaz içinde çalışır; görsel dışarı gönderilmez.
  * **Görsel Analiz (AI):** Harici servise veri göndermeden önce API anahtarı kontrolü ve açık kullanıcı onayı ister.
* **Yerel Arşiv (Vault):** SQLite FTS5 tam metin aramalı geçmiş tarayıcısı; favoriler, etiketler, tarih filtresi, toplu dışa aktarma/silme ve arama eşleşme vurgulama.
* **Ekran Kaydı (GIF / MP4) & Araçlar:** FFmpeg destekli donanım hızlandırmalı kayıt, piksel cetveli, QR kod üretici/okuyucu, piksel diff karşılaştırma ve toplu medya dönüştürücü.
* **Tema Sistemi:** Studio Dark, Light ve Windows sistem temasını destekleyen dinamik XAML kaynak sözlükleri (`Themes/Dark.xaml`, `Themes/Light.xaml`).

---

## Kısayollar

| Kısayol | İşlev |
| :--- | :--- |
| `PrtSc` | Bölge seçimi ile yakala |
| `Shift + PrtSc` | Son bölgeyi tekrar yakala |
| `Alt + PrtSc` | Aktif pencereyi yakala |
| `Ctrl + PrtSc` | Tam ekran yakala |
| `Ctrl + T` | Cihaz içi OCR ile metni kopyala |
| `Ctrl + Shift + R` | Ekran kaydı (GIF / MP4) |
| `Ctrl + Shift + P` | Hızlı Komut Paleti |
| `Ctrl + Shift + M` | Piksel Cetveli |
| `Ctrl + Shift + Q` | QR Kod Stüdyosu |
| `Esc` | İptal / Kapat |

---

## Derleme ve Kurulum

### Gereksinimler
* **.NET 9.0 SDK** (Windows Desktop / WPF)
* **Inno Setup 6** *(opsiyonel, yalnızca `.exe` kurulum paketi üretmek için)*

### Komut Satırından Çalıştırma
```powershell
dotnet run --project src\WhoShot.UI\WhoShot.UI.csproj -c Release
```

### Dağıtım Paketlerini Üretme
```powershell
# Windows kurulum (.exe) ve taşınabilir (.zip) paketlerini üretir
.\scripts\build.ps1 -WindowsOnly
```

---

## Proje Yapısı

```text
WhoShot/
├── assets/          # Uygulama ikonları ve görsel varlıklar
├── installer/       # Inno Setup 6 kurulum betiği (WhoShot_Setup.iss)
├── scripts/         # Derleme ve paketleme betikleri (build.ps1, package_macos.py)
├── src/
│   ├── WhoShot.Core/ # Ekran yakalama, kayıt, OCR, SkiaSharp pipeline, Vault SQLite, ayarlar
│   ├── WhoShot.UI/   # WPF arayüzü, tema token'ları, overlay ve araç pencereleri
│   └── WhoShot.CLI/  # Çoklu platform (Linux / macOS) CLI hedefi
├── DESIGN.md        # Studio Dark tasarım kuralları
└── WhoShot.sln      # Visual Studio / .NET çözüm dosyası
```
