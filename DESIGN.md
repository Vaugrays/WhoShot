# WhoShot - Design Direction (DESIGN.md)

## 1. Temel Felsefe (Screen Capture Utility Archetype)
* Kimlik: Düşük gecikmeli, dikkat dağıtmayan, veri odaklı profesyonel ekran yakalama ve açıklama (annotation) aracı.
* Kesin Yasaklar: 
  - Neon mor/mavi gradyanlar, glow/parlama halkaları ve oyun konsolu tarzı radial menü efektleri yasaktır.
  - Sürüm etiketleri ("v2.5 Pro"), kütüphane göstergeleri (".NET 9 SkiaSharp") gibi geliştirici övünç metinleri ana arayüzden kaldırılacak, yalnızca Hakkında sekmesine taşınacaktır.
  - Parantez içi açıklamalar ("(Önerilen)", "(Maksimum)") ve iki dilli karmaşa temizlenecektir.

## 2. Renk Paleti (Nötr Studio Dark)
* Zemin (Canvas): `#0D0D10` (Derin mat siyah)
* Paneller & Sekmeler: `#151518` (Ayrıştırılmış yüzey)
* Tablolar / Kartlar: `#1B1B1F`
* Kenarlıklar: 1px düz `#27272E` (Gölgesiz, keskin hatlar)
* Metin Birincil: `#FAFAFA` (Yüksek kontrastlı beyaz)
* Metin İkincil / Açıklama: `#8E8E93` (Nötr gri)
* Vurgu Rengi: `#3B82F6` (Düz mavi - tek birincil aksiyon)
* Hızlı Eylemler (Çubuk/Radial): Düz `#222227` zemin üstüne beyaz ikonlar, aktif seçimde `#3B82F6`.

## 3. Radial Menü & Kayan Çubuk (Floating Toolbar)
* Radial Menü:
  - Ortadaki devasa parlak WhoShot rozeti kaldırılacak. Merkezde yalnızca seçili piksel boyutu (`1920x1080`) veya küçük iptal ikonu yer alacak.
  - Dilimler: Düz renkli ayrım çizgileri (1px `#27272E`), 14px sade monokrom ikonlar ve 11px net Türkçe etiketler (`Kopyala`, `Kaydet`, `OCR`, `Çizim`, `İğnele`).
* Kayan Çubuk:
  - Aşırı yuvarlak hap (`rounded-full`) yerine `rounded-md` (4px), kompakt yükseklik (`h-8`).
  - İkonlar net ve yüksek kontrastlı olacak, renk karnavalı kaldırılacak.

## 4. Ayarlar Penceresi & Bilgi Yoğunluğu
* Sol Navigasyon (11 Sekme):
  - Hiyerarşik birleştirme: 11 sekme yerine 5 ana grupta toplanacak (`Genel & Kısayollar`, `Yakalama & Önizleme`, `Çizim & Efektler`, `OCR & AI`, `Entegrasyonlar`).
* Kontroller:
  - Her ayar için devasa kartlar açmak yerine, satır içi kompakt tablo/liste düzeni (`h-8`, flex justify-between).
  - Slider'lar: Yanında anlık sayısal kutu (`px`, `%`, `ms`) olan ince 2px düz çizgiler.