import os
import shutil
import stat
import zipfile

ROOT_DIR = r'd:\Program\Program\rea\WhoShot'
DIST_DIR = os.path.join(ROOT_DIR, 'dist')
ICNS_PATH = os.path.join(ROOT_DIR, 'assets', 'icons', 'whoshot.icns')

INFO_PLIST = """<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleExecutable</key>
    <string>whoshot</string>
    <key>CFBundleIconFile</key>
    <string>whoshot.icns</string>
    <key>CFBundleIdentifier</key>
    <string>com.whoshot.desktop</string>
    <key>CFBundleName</key>
    <string>WhoShot</string>
    <key>CFBundleDisplayName</key>
    <string>WhoShot</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleSignature</key>
    <string>????</string>
    <key>CFBundleShortVersionString</key>
    <string>1.0.0</string>
    <key>CFBundleVersion</key>
    <string>1.0.0</string>
    <key>LSMinimumSystemVersion</key>
    <string>11.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSSupportsAutomaticGraphicsSwitching</key>
    <true/>
</dict>
</plist>
"""

PKGINFO = "APPL????"

COMMAND_SCRIPT_TEMPLATE = """#!/bin/bash
# ==============================================================================
# WhoShot macOS Tek Tıkla Kurulum ve Başlatma Sihirbazı
# ==============================================================================
clear
echo ""
echo "  ⚡ WhoShot macOS Otomatik Kurulum Sihirbazı"
echo "  --------------------------------------------------"
echo ""

DIR="$( cd "$( dirname "${BASH_SOURCE[0]}" )" && pwd )"
APP_NAME="WhoShot.app"
DEST="/Applications"
TARGET="$DEST/$APP_NAME"

echo "  [1/4] İndirme karantinası ve güvenlik kilitleri temizleniyor..."
# Bulunduğu klasördeki ve içindeki tüm dosyaların Gatekeeper / Quarantine kilitlerini temizle
xattr -cr "$DIR" 2>/dev/null || true
xattr -dr com.apple.quarantine "$DIR" 2>/dev/null || true

echo "  [2/4] Sistem mimarisi ve uygulama motoru kontrol ediliyor..."
ARCH=$(uname -m)
echo "        -> Tespit edilen mimari: $ARCH"

# Universal paket ise doğru ikiliyi yerleştir
if [ -d "$DIR/bin" ]; then
    if [ "$ARCH" = "arm64" ] && [ -f "$DIR/bin/whoshot-arm64" ]; then
        echo "        -> Apple Silicon (M1/M2/M3/M4) motoru yükleniyor..."
        cp "$DIR/bin/whoshot-arm64" "$DIR/$APP_NAME/Contents/MacOS/whoshot"
    elif [ -f "$DIR/bin/whoshot-x64" ]; then
        echo "        -> Intel motoru yükleniyor..."
        cp "$DIR/bin/whoshot-x64" "$DIR/$APP_NAME/Contents/MacOS/whoshot"
    fi
fi

echo "  [3/4] Uygulama /Applications klasörüne yükleniyor..."
if [ -d "$TARGET" ]; then
    rm -rf "$TARGET"
fi

cp -R "$DIR/$APP_NAME" "$DEST/"
chmod -R 755 "$TARGET"
chmod +x "$TARGET/Contents/MacOS/whoshot"

# macOS Gatekeeper karantinasını ve tüm dylib kilitlerini kaldır (libSkiaSharp.dylib vb.)
xattr -cr "$TARGET" 2>/dev/null || true
xattr -dr com.apple.quarantine "$TARGET" 2>/dev/null || true
find "$TARGET" -name "*.dylib" -exec xattr -d com.apple.quarantine {} + 2>/dev/null || true

# Yerel sertifika ile ad-hoc imzala (Gatekeeper uyarısını tamamen yok eder)
codesign --force --deep -s - "$TARGET" 2>/dev/null || true

# Terminal komutu (/usr/local/bin/whoshot) tanımla
if [ -d "/usr/local/bin" ] && [ -w "/usr/local/bin" ]; then
    ln -sf "$TARGET/Contents/MacOS/whoshot" /usr/local/bin/whoshot 2>/dev/null || true
fi

echo "  [4/4] WhoShot başlatılıyor..."
open "$TARGET"

echo ""
echo "  =================================================="
echo "  ✅ WhoShot başarıyla kuruldu ve başlatıldı!"
echo "  Artık Spotlight (Cmd + Space -> WhoShot) veya"
echo "  Launchpad üzerinden dilediğiniz zaman açabilirsiniz."
echo "  =================================================="
echo ""
sleep 2
exit 0
"""

FIX_SECURITY_SCRIPT = """#!/bin/bash
# ==============================================================================
# WhoShot macOS Güvenlik ve İzin Onarıcı (libSkiaSharp.dylib Fix)
# ==============================================================================
clear
echo ""
echo "  🛡️ WhoShot macOS Güvenlik & İzin Onarıcı"
echo "  --------------------------------------------------"
echo "  Gatekeeper ve 'libSkiaSharp.dylib' engelleri kaldırılıyor..."
echo ""

DIR="$( cd "$( dirname "${BASH_SOURCE[0]}" )" && pwd )"

# Bulunulan dizindeki karantinayı kaldır
xattr -cr "$DIR" 2>/dev/null || true
xattr -dr com.apple.quarantine "$DIR" 2>/dev/null || true

if [ -d "/Applications/WhoShot.app" ]; then
    echo "  -> /Applications/WhoShot.app izinleri onarılıyor..."
    xattr -cr "/Applications/WhoShot.app" 2>/dev/null || true
    xattr -dr com.apple.quarantine "/Applications/WhoShot.app" 2>/dev/null || true
    find "/Applications/WhoShot.app" -name "*.dylib" -exec xattr -d com.apple.quarantine {} + 2>/dev/null || true
    codesign --force --deep -s - "/Applications/WhoShot.app" 2>/dev/null || true
fi

echo ""
echo "  ✅ İzinler başarıyla onarıldı!"
echo "  Artık WhoShot'ı veya WhoShot-Kurulum.command dosyasını açabilirsiniz."
echo ""
read -p "  Kapatmak için Enter'a basın..."
"""

README_TEXT = """============================================================
 WhoShot macOS Kurulum Kılavuzu
============================================================

Tıkladığınız anda otomatik kurulum yapmak için:
1. 'WhoShot-Kurulum.command' dosyasına ÇİFT TIKLAYIN.
2. Kurulum sihirbazı otomatik olarak WhoShot.app uygulamasını
   /Applications klasörüne yükleyecek, güvenlik izinlerini
   ayarlayacak ve uygulamayı başlatacaktır.

Eğer Apple 'libSkiaSharp.dylib Açılmadı' uyarısı verirse:
- Klasördeki 'Guvenlik-Iznini-Ac.command' dosyasına çift tıklayın
  VEYA
- Mac 'Sistem Ayarları > Gizlilik ve Güvenlik' bölümüne gidip
  en alttan 'Yine de Aç' (Open Anyway) butonuna tıklayın.
"""

def create_app_bundle(bundle_dir, binary_src_dir):
    contents_dir = os.path.join(bundle_dir, 'Contents')
    macos_dir = os.path.join(contents_dir, 'MacOS')
    resources_dir = os.path.join(contents_dir, 'Resources')
    
    os.makedirs(macos_dir, exist_ok=True)
    os.makedirs(resources_dir, exist_ok=True)
    
    with open(os.path.join(contents_dir, 'Info.plist'), 'w', encoding='utf-8') as f:
        f.write(INFO_PLIST)
        
    with open(os.path.join(contents_dir, 'PkgInfo'), 'w', encoding='utf-8') as f:
        f.write(PKGINFO)
        
    if os.path.exists(ICNS_PATH):
        shutil.copy(ICNS_PATH, os.path.join(resources_dir, 'whoshot.icns'))
        
    for item in os.listdir(binary_src_dir):
        s = os.path.join(binary_src_dir, item)
        d = os.path.join(macos_dir, item)
        if os.path.isfile(s):
            shutil.copy2(s, d)

def zip_with_posix_permissions(source_dir, output_zip):
    if os.path.exists(output_zip):
        os.remove(output_zip)
        
    with zipfile.ZipFile(output_zip, 'w', compression=zipfile.ZIP_DEFLATED) as zf:
        for root, dirs, files in os.walk(source_dir):
            rel_dir = os.path.relpath(root, source_dir)
            if rel_dir != '.':
                dir_info = zipfile.ZipInfo(rel_dir + '/')
                dir_info.external_attr = 0o40755 << 16
                zf.writestr(dir_info, '')
                
            for file in files:
                full_path = os.path.join(root, file)
                rel_file = os.path.relpath(full_path, source_dir)
                
                is_executable = (
                    rel_file.endswith('.command') or
                    '/MacOS/' in rel_file.replace('\\', '/') or
                    rel_file.endswith('.dylib')
                )
                
                with open(full_path, 'rb') as f:
                    data = f.read()
                    
                zinfo = zipfile.ZipInfo(rel_file)
                if is_executable:
                    zinfo.external_attr = 0o100755 << 16
                else:
                    zinfo.external_attr = 0o100644 << 16
                zf.writestr(zinfo, data)
                
    size_mb = os.path.getsize(output_zip) / (1024 * 1024)
    print(f"[OK] Generated {output_zip} ({size_mb:.2f} MB)")

def build_macos_packages():
    arm64_publish = os.path.join(DIST_DIR, 'whoshot-macos-arm64')
    x64_publish = os.path.join(DIST_DIR, 'whoshot-macos-x64')
    
    # 1. Apple Silicon Package
    arm64_pkg_dir = os.path.join(DIST_DIR, 'WhoShot-macOS-AppleSilicon')
    if os.path.exists(arm64_pkg_dir): shutil.rmtree(arm64_pkg_dir)
    os.makedirs(arm64_pkg_dir, exist_ok=True)
    
    create_app_bundle(os.path.join(arm64_pkg_dir, 'WhoShot.app'), arm64_publish)
    with open(os.path.join(arm64_pkg_dir, 'WhoShot-Kurulum.command'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(COMMAND_SCRIPT_TEMPLATE)
    with open(os.path.join(arm64_pkg_dir, 'Guvenlik-Iznini-Ac.command'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(FIX_SECURITY_SCRIPT)
    with open(os.path.join(arm64_pkg_dir, 'Beni-Oku.txt'), 'w', encoding='utf-8') as f:
        f.write(README_TEXT)
        
    zip_with_posix_permissions(arm64_pkg_dir, os.path.join(DIST_DIR, 'WhoShot-macOS-AppleSilicon-Installer.zip'))
    
    # 2. Intel Package
    x64_pkg_dir = os.path.join(DIST_DIR, 'WhoShot-macOS-Intel')
    if os.path.exists(x64_pkg_dir): shutil.rmtree(x64_pkg_dir)
    os.makedirs(x64_pkg_dir, exist_ok=True)
    
    create_app_bundle(os.path.join(x64_pkg_dir, 'WhoShot.app'), x64_publish)
    with open(os.path.join(x64_pkg_dir, 'WhoShot-Kurulum.command'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(COMMAND_SCRIPT_TEMPLATE)
    with open(os.path.join(x64_pkg_dir, 'Guvenlik-Iznini-Ac.command'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(FIX_SECURITY_SCRIPT)
    with open(os.path.join(x64_pkg_dir, 'Beni-Oku.txt'), 'w', encoding='utf-8') as f:
        f.write(README_TEXT)
        
    zip_with_posix_permissions(x64_pkg_dir, os.path.join(DIST_DIR, 'WhoShot-macOS-Intel-Installer.zip'))
    
    # 3. Universal Smart Installer Package
    uni_pkg_dir = os.path.join(DIST_DIR, 'WhoShot-macOS-Universal')
    if os.path.exists(uni_pkg_dir): shutil.rmtree(uni_pkg_dir)
    os.makedirs(uni_pkg_dir, exist_ok=True)
    
    create_app_bundle(os.path.join(uni_pkg_dir, 'WhoShot.app'), arm64_publish)
    bin_dir = os.path.join(uni_pkg_dir, 'bin')
    os.makedirs(bin_dir, exist_ok=True)
    shutil.copy2(os.path.join(arm64_publish, 'whoshot'), os.path.join(bin_dir, 'whoshot-arm64'))
    shutil.copy2(os.path.join(x64_publish, 'whoshot'), os.path.join(bin_dir, 'whoshot-x64'))
    
    with open(os.path.join(uni_pkg_dir, 'WhoShot-Kurulum.command'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(COMMAND_SCRIPT_TEMPLATE)
    with open(os.path.join(uni_pkg_dir, 'Guvenlik-Iznini-Ac.command'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(FIX_SECURITY_SCRIPT)
    with open(os.path.join(uni_pkg_dir, 'Beni-Oku.txt'), 'w', encoding='utf-8') as f:
        f.write(README_TEXT)
        
    zip_with_posix_permissions(uni_pkg_dir, os.path.join(DIST_DIR, 'WhoShot-macOS-Universal-Otomatik-Kurulum.zip'))

    # Clean temporary directories
    shutil.rmtree(arm64_pkg_dir, ignore_errors=True)
    shutil.rmtree(x64_pkg_dir, ignore_errors=True)
    shutil.rmtree(uni_pkg_dir, ignore_errors=True)

if __name__ == '__main__':
    build_macos_packages()
