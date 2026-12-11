# WhoShot - Cross-Platform Multi-OS Automated Build & Packaging Pipeline
# Supports: Windows (x64), Linux (x64, ARM64), macOS (ARM64 Apple Silicon, x64 Intel)
param(
    [switch]$SkipInstaller,
    [switch]$WindowsOnly,
    [switch]$CrossPlatformOnly
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RootDir = Split-Path -Parent $ScriptDir
Set-Location $RootDir

Write-Host "================================================================" -ForegroundColor Cyan
Write-Host " WhoShot - Multi-Platform Release Pipeline (.NET 9)" -ForegroundColor Cyan
Write-Host " Windows, macOS (Darwin ARM/Intel) & Linux (x64/ARM64)" -ForegroundColor Cyan
Write-Host "================================================================" -ForegroundColor Cyan

$DistDir = "$RootDir\dist"
if (-not (Test-Path $DistDir)) {
    New-Item -ItemType Directory -Path $DistDir -Force | Out-Null
}

# -------------------------------------------------------------
# 1. WINDOWS BUILD (WPF UI & Installer)
# -------------------------------------------------------------
if (-not $CrossPlatformOnly) {
    Write-Host "`n[Windows] Publishing WhoShot.UI (Self-Contained Win-x64)..." -ForegroundColor Yellow
    $WinPublishDir = "$RootDir\src\WhoShot.UI\bin\Release\net9.0-windows10.0.19041.0\win-x64\publish"
    if (Test-Path $WinPublishDir) {
        Remove-Item -Recurse -Force $WinPublishDir
    }

    dotnet publish "$RootDir\src\WhoShot.UI\WhoShot.UI.csproj" `
        -c Release `
        -r win-x64 `
        -m:1 `
        --no-restore `
        --self-contained true `
        /p:PublishSingleFile=false `
        /p:PublishReadyToRun=true `
        /p:DebugType=None `
        /p:NuGetAudit=false

    if ($LASTEXITCODE -ne 0) {
        Write-Error "Windows UI publish failed."
        exit 1
    }
    Write-Host "[OK] Windows UI publish successful." -ForegroundColor Green

    # Trim unused satellite localization assemblies to reduce installer size
    Write-Host "[Optimization] Trimming redundant satellite culture folders..." -ForegroundColor Gray
    $UnusedCultures = @("cs", "de", "es", "fr", "it", "ja", "ko", "pl", "pt-BR", "ru", "zh-Hans", "zh-Hant")
    foreach ($cult in $UnusedCultures) {
        $cultPath = Join-Path $WinPublishDir $cult
        if (Test-Path $cultPath) {
            Remove-Item -Recurse -Force $cultPath
        }
    }

    # Create Windows Portable Zip
    $WinZipPath = "$DistDir\WhoShot-windows-x64-portable.zip"
    if (Test-Path $WinZipPath) { Remove-Item -Force $WinZipPath }
    Write-Host "Creating portable Windows zip..." -ForegroundColor Gray
    Compress-Archive -Path "$WinPublishDir\*" -DestinationPath $WinZipPath -Force

    # Inno Setup Installer
    if (-not $SkipInstaller) {
        Write-Host "`n[Windows] Compiling Inno Setup 6 Installer..." -ForegroundColor Yellow
        $IsccCandidates = @(
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
            "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
            "C:\Program Files\Inno Setup 6\ISCC.exe"
        )

        $IsccPath = $null
        foreach ($cand in $IsccCandidates) {
            if (Test-Path $cand) {
                $IsccPath = $cand
                break
            }
        }

        if ($IsccPath) {
            & $IsccPath "$RootDir\installer\WhoShot_Setup.iss"
            if ($LASTEXITCODE -eq 0) {
                Write-Host "[OK] Inno Setup installer package generated." -ForegroundColor Green
            } else {
                Write-Warning "Inno Setup compilation had warnings."
            }
        } else {
            Write-Warning "ISCC.exe not found. Skipping Inno Setup packaging."
        }
    }
}

# -------------------------------------------------------------
# 2. CROSS-PLATFORM BUILDS (macOS & Linux via WhoShot.CLI)
# -------------------------------------------------------------
if (-not $WindowsOnly) {
    $Platforms = @(
        @{ RID = "linux-x64";   Name = "whoshot-linux-x64";   Ext = ".tar.gz"; Archive = "tar" },
        @{ RID = "linux-arm64"; Name = "whoshot-linux-arm64"; Ext = ".tar.gz"; Archive = "tar" },
        @{ RID = "osx-arm64";   Name = "whoshot-macos-arm64"; Ext = ".tar.gz"; Archive = "tar" },
        @{ RID = "osx-x64";     Name = "whoshot-macos-x64";   Ext = ".tar.gz"; Archive = "tar" }
    )

    foreach ($p in $Platforms) {
        $rid = $p.RID
        $name = $p.Name
        $targetDir = "$DistDir\$name"
        $archivePath = "$DistDir\$name$($p.Ext)"

        Write-Host "`n[Cross-Platform] Publishing $name ($rid)..." -ForegroundColor Yellow

        if (Test-Path $targetDir) {
            Remove-Item -Recurse -Force $targetDir
        }
        if (Test-Path $archivePath) {
            Remove-Item -Force $archivePath
        }

        dotnet publish "$RootDir\src\WhoShot.CLI\WhoShot.CLI.csproj" `
            -c Release `
            -f net9.0 `
            -r $rid `
            -m:1 `
            --self-contained true `
            /p:PublishSingleFile=true `
            /p:DebugType=None `
            /p:NuGetAudit=false `
            -o $targetDir

        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Failed publishing for $rid. Continuing with next platform..."
            continue
        }

        # Package as tar.gz
        Write-Host "Archiving $name into $($p.Ext)..." -ForegroundColor Gray
        Push-Location $DistDir
        try {
            tar -czf "$name$($p.Ext)" -C "$name" .
            if ($LASTEXITCODE -eq 0) {
                Write-Host "[OK] Created $archivePath" -ForegroundColor Green
            }
        } finally {
            Pop-Location
        }
    }

    # Generate macOS One-Click .app & .command Installer Packages
    Write-Host "`n[macOS] Generating One-Click WhoShot.app and Installer Packages..." -ForegroundColor Yellow
    python "$RootDir\scripts\package_macos.py"
}

# -------------------------------------------------------------
# 3. DISPLAY SUMMARY
# -------------------------------------------------------------
Write-Host "`n================================================================" -ForegroundColor Cyan
Write-Host " Distribution Packages in dist\ :" -ForegroundColor Cyan
Write-Host "================================================================" -ForegroundColor Cyan

Get-ChildItem -Path $DistDir -File | ForEach-Object {
    $sizeMB = [math]::Round($_.Length / 1MB, 2)
    Write-Host ("  -> {0,-35} ({1,6} MB)" -f $_.Name, $sizeMB) -ForegroundColor Magenta
}

Write-Host "`n[WhoShot] Build & packaging pipeline finished successfully!" -ForegroundColor Green
