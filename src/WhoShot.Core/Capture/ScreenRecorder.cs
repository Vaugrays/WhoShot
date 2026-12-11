using System;
using System.Buffers;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using WhoShot.Core.Native;

namespace WhoShot.Core.Capture;

public class ScreenRecorder
{
    private Rectangle _captureRegion;
    private int _fps;
    private bool _captureCursor;
    private CancellationTokenSource? _cts;
    private Task? _recordTask;
    private DateTime _startTime;
    private Process? _ffmpegProcess;
    private Stream? _ffmpegStdin;
    private string _outputPath = "";
    private readonly object _lock = new();

    private TimeSpan _totalPauseDuration = TimeSpan.Zero;
    private DateTime? _pauseStartTime;

    public bool IsRecording { get; private set; }
    public bool IsPaused { get; private set; }
    public bool IsMuted { get; set; } = false;

    public TimeSpan Elapsed
    {
        get
        {
            if (!IsRecording) return TimeSpan.Zero;
            var currentPause = IsPaused && _pauseStartTime.HasValue ? DateTime.Now - _pauseStartTime.Value : TimeSpan.Zero;
            return DateTime.Now - _startTime - _totalPauseDuration - currentPause;
        }
    }

    public event Action<TimeSpan>? Tick;
    public event Action<string>? Finished;

    public void Pause()
    {
        lock (_lock)
        {
            if (!IsRecording || IsPaused) return;
            IsPaused = true;
            _pauseStartTime = DateTime.Now;
        }
    }

    public void Resume()
    {
        lock (_lock)
        {
            if (!IsRecording || !IsPaused) return;
            if (_pauseStartTime.HasValue)
            {
                _totalPauseDuration += DateTime.Now - _pauseStartTime.Value;
                _pauseStartTime = null;
            }
            IsPaused = false;
        }
    }

    public static string? FindFFmpegPath()
    {
        // 1. PATH'te ara
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = "-version",
                CreateNoWindow = true,
                UseShellExecute = false
            });
            if (p != null)
            {
                p.WaitForExit(1000);
                if (p.ExitCode == 0) return "ffmpeg";
            }
        }
        catch { }

        // 2. WinGet Links klasöründe ara
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string wingetPath = Path.Combine(localAppData, @"Microsoft\WinGet\Links\ffmpeg.exe");
        if (File.Exists(wingetPath)) return wingetPath;

        // 3. Program Files & Diğer yollar
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pfPath = Path.Combine(pf, @"ffmpeg\bin\ffmpeg.exe");
        if (File.Exists(pfPath)) return pfPath;

        return null;
    }

    private static string? _cachedH264EncoderArgs;
    private static readonly object _encoderCheckLock = new();

    private static string GetBestH264EncoderArgs(string ffmpegPath)
    {
        if (_cachedH264EncoderArgs != null) return _cachedH264EncoderArgs;

        lock (_encoderCheckLock)
        {
            if (_cachedH264EncoderArgs != null) return _cachedH264EncoderArgs;

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = "-hide_banner -encoders",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using var p = Process.Start(psi);
                if (p != null)
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(1500);

                    // 1. NVIDIA NVENC (GPU Donanım Hızlandırma)
                    if (output.Contains("h264_nvenc", StringComparison.OrdinalIgnoreCase) && TestH264Encoder(ffmpegPath, "h264_nvenc"))
                    {
                        _cachedH264EncoderArgs = "-c:v h264_nvenc -preset p1 -tune zerolatency -pix_fmt yuv420p -movflags +faststart";
                        return _cachedH264EncoderArgs;
                    }

                    // 2. Intel QuickSync (QSV)
                    if (output.Contains("h264_qsv", StringComparison.OrdinalIgnoreCase) && TestH264Encoder(ffmpegPath, "h264_qsv"))
                    {
                        _cachedH264EncoderArgs = "-c:v h264_qsv -preset veryfast -pix_fmt nv12 -movflags +faststart";
                        return _cachedH264EncoderArgs;
                    }

                    // 3. AMD AMF
                    if (output.Contains("h264_amf", StringComparison.OrdinalIgnoreCase) && TestH264Encoder(ffmpegPath, "h264_amf"))
                    {
                        _cachedH264EncoderArgs = "-c:v h264_amf -quality speed -pix_fmt yuv420p -movflags +faststart";
                        return _cachedH264EncoderArgs;
                    }
                }
            }
            catch { }

            // 4. CPU UltraFast Fallback
            _cachedH264EncoderArgs = "-c:v libx264 -preset ultrafast -tune zerolatency -pix_fmt yuv420p -movflags +faststart";
            return _cachedH264EncoderArgs;
        }
    }

    private static bool TestH264Encoder(string ffmpegPath, string encoderName)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffmpegPath,
                Arguments = $"-loglevel error -f lavfi -i color=c=black:s=64x64:d=0.04 -c:v {encoderName} -f null -",
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p != null)
            {
                bool exited = p.WaitForExit(1200);
                return exited && p.ExitCode == 0;
            }
        }
        catch { }
        return false;
    }

    public void Start(Rectangle region, int fps = 24, bool captureCursor = true, string outputDir = "", string format = "mp4")
    {
        lock (_lock)
        {
            if (IsRecording) return;

            // Ensure dimensions are even numbers (requirement for H.264/yuv420p)
            int width = (region.Width % 2 != 0) ? region.Width + 1 : region.Width;
            int height = (region.Height % 2 != 0) ? region.Height + 1 : region.Height;
            _captureRegion = new Rectangle(region.X, region.Y, width, height);

            _fps = Math.Clamp(fps, 10, 60);
            _captureCursor = captureCursor;

            if (string.IsNullOrWhiteSpace(outputDir))
            {
                outputDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "WhoShot");
            }
            Directory.CreateDirectory(outputDir);

            string ext = format.ToLower() == "gif" ? "gif" : "mp4";
            string filename = $"WhoShot_Record_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}";
            _outputPath = Path.Combine(outputDir, filename);

            string? ffmpegPath = FindFFmpegPath();
            if (ffmpegPath != null)
            {
                string ffmpegArgs;
                if (ext == "gif")
                {
                    ffmpegArgs = $"-loglevel error -f rawvideo -pix_fmt bgra -s {_captureRegion.Width}x{_captureRegion.Height} -r {_fps} -i - -map_metadata -1 -vf \"split[s0][s1];[s0]palettegen=stats_mode=diff[p];[s1][p]paletteuse=dither=bayer:bayer_scale=5\" -y \"{_outputPath}\"";
                }
                else
                {
                    string encoderArgs = GetBestH264EncoderArgs(ffmpegPath);
                    ffmpegArgs = $"-loglevel error -f rawvideo -pix_fmt bgra -s {_captureRegion.Width}x{_captureRegion.Height} -r {_fps} -i - -map_metadata -1 -vf \"pad=ceil(iw/2)*2:ceil(ih/2)*2\" {encoderArgs} -y \"{_outputPath}\"";
                }

                var psi = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = ffmpegArgs,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    CreateNoWindow = true
                };

                _ffmpegProcess = Process.Start(psi);
                _ffmpegStdin = _ffmpegProcess?.StandardInput.BaseStream;
            }

            _cts = new CancellationTokenSource();
            _startTime = DateTime.Now;
            IsRecording = true;

            _recordTask = Task.Run(() => RecordLoop(_cts.Token));
        }
    }

    private void RecordLoop(CancellationToken token)
    {
        int width = _captureRegion.Width;
        int height = _captureRegion.Height;
        int requiredBytes = width * height * 4;
        byte[] rawBytes = ArrayPool<byte>.Shared.Rent(requiredBytes);

        // Windows Zero-Copy DIBSection Donanım Akış Tanımlayıcıları
        IntPtr hdcScreen = IntPtr.Zero;
        IntPtr hdcMem = IntPtr.Zero;
        IntPtr hBmp = IntPtr.Zero;
        IntPtr hOld = IntPtr.Zero;
        IntPtr pBits = IntPtr.Zero;

        Bitmap? screenBmp = null;
        Graphics? g = null;

        try
        {
            if (OperatingSystem.IsWindows())
            {
                hdcScreen = Win32.GetDC(IntPtr.Zero);
                hdcMem = Win32.CreateCompatibleDC(hdcScreen);
                var bmi = new Win32.BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf<Win32.BITMAPINFOHEADER>();
                bmi.bmiHeader.biWidth = width;
                bmi.bmiHeader.biHeight = -height; // Top-down DIB (Doğrudan FFmpeg rawvideo uyumlu)
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = Win32.BI_RGB;

                hBmp = Win32.CreateDIBSection(hdcMem, ref bmi, Win32.DIB_RGB_COLORS, out pBits, IntPtr.Zero, 0);
                if (hBmp != IntPtr.Zero && pBits != IntPtr.Zero)
                {
                    hOld = Win32.SelectObject(hdcMem, hBmp);
                }
            }
            else
            {
                screenBmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                g = Graphics.FromImage(screenBmp);
            }

            var sw = Stopwatch.StartNew();
            long ticksPerFrame = Stopwatch.Frequency / _fps;
            long nextTargetTicks = sw.ElapsedTicks + ticksPerFrame;

            while (!token.IsCancellationRequested)
            {
                if (IsPaused)
                {
                    Thread.Sleep(40);
                    nextTargetTicks = sw.ElapsedTicks + ticksPerFrame;
                    continue;
                }

                // 1. Kare Yakalama & Sıfır Kopyalama Doğrudan Akış
                if (OperatingSystem.IsWindows() && hdcMem != IntPtr.Zero && pBits != IntPtr.Zero)
                {
                    Win32.BitBlt(hdcMem, 0, 0, width, height, hdcScreen, _captureRegion.X, _captureRegion.Y, Win32.SRCCOPY | Win32.CAPTUREBLT);
                    if (_captureCursor)
                    {
                        DrawCursorDirect(hdcMem);
                    }

                    // Zero-copy: DIBSection bellek işaretçisi doğrudan FFmpeg stdin borusuna yazılır
                    if (_ffmpegStdin != null)
                    {
                        try
                        {
                            unsafe
                            {
                                var span = new ReadOnlySpan<byte>((void*)pBits, requiredBytes);
                                _ffmpegStdin.Write(span);
                            }
                        }
                        catch
                        {
                            break;
                        }
                    }
                }
                else if (g != null && screenBmp != null)
                {
                    g.CopyFromScreen(_captureRegion.X, _captureRegion.Y, 0, 0, _captureRegion.Size, CopyPixelOperation.SourceCopy);
                    if (_captureCursor)
                    {
                        DrawCursor(g);
                    }

                    var bmpData = screenBmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        Marshal.Copy(bmpData.Scan0, rawBytes, 0, requiredBytes);
                    }
                    finally
                    {
                        screenBmp.UnlockBits(bmpData);
                    }

                    if (_ffmpegStdin != null)
                    {
                        try
                        {
                            _ffmpegStdin.Write(rawBytes, 0, requiredBytes);
                        }
                        catch
                        {
                            break;
                        }
                    }
                }

                Tick?.Invoke(Elapsed);

                // Yüksek hassasiyetli mikro zamanlayıcı (Stopwatch frame pacing)
                long currentTicks = sw.ElapsedTicks;
                long remaining = nextTargetTicks - currentTicks;
                if (remaining > 0)
                {
                    int ms = (int)((remaining * 1000) / Stopwatch.Frequency);
                    if (ms > 2)
                    {
                        Thread.Sleep(ms - 1);
                    }
                    while (sw.ElapsedTicks < nextTargetTicks)
                    {
                        Thread.SpinWait(8);
                    }
                }

                nextTargetTicks += ticksPerFrame;
                if (sw.ElapsedTicks > nextTargetTicks + ticksPerFrame * 2)
                {
                    nextTargetTicks = sw.ElapsedTicks + ticksPerFrame;
                }
            }
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                if (hOld != IntPtr.Zero) Win32.SelectObject(hdcMem, hOld);
                if (hBmp != IntPtr.Zero) Win32.DeleteObject(hBmp);
                if (hdcMem != IntPtr.Zero) Win32.DeleteDC(hdcMem);
                if (hdcScreen != IntPtr.Zero) Win32.ReleaseDC(IntPtr.Zero, hdcScreen);
            }

            g?.Dispose();
            screenBmp?.Dispose();
            ArrayPool<byte>.Shared.Return(rawBytes);
        }
    }

    private void DrawCursorDirect(IntPtr hdc)
    {
        try
        {
            var ci = new Win32.CURSORINFO { cbSize = Marshal.SizeOf<Win32.CURSORINFO>() };
            if (Win32.GetCursorInfo(out ci) && (ci.flags & Win32.CURSOR_SHOWING) != 0 && ci.hCursor != IntPtr.Zero)
            {
                if (_captureRegion.Contains(ci.ptScreenPos.X, ci.ptScreenPos.Y))
                {
                    if (Win32.GetIconInfo(ci.hCursor, out Win32.ICONINFO iconInfo))
                    {
                        int cursorX = ci.ptScreenPos.X - _captureRegion.X - iconInfo.xHotspot;
                        int cursorY = ci.ptScreenPos.Y - _captureRegion.Y - iconInfo.yHotspot;
                        try
                        {
                            Win32.DrawIconEx(hdc, cursorX, cursorY, ci.hCursor, 0, 0, 0, IntPtr.Zero, Win32.DI_NORMAL);
                        }
                        finally
                        {
                            if (iconInfo.hbmColor != IntPtr.Zero) Win32.DeleteObject(iconInfo.hbmColor);
                            if (iconInfo.hbmMask != IntPtr.Zero) Win32.DeleteObject(iconInfo.hbmMask);
                        }
                    }
                }
            }
        }
        catch { }
    }

    private void DrawCursor(Graphics g)
    {
        try
        {
            var ci = new Win32.CURSORINFO { cbSize = Marshal.SizeOf<Win32.CURSORINFO>() };
            if (Win32.GetCursorInfo(out ci) && (ci.flags & Win32.CURSOR_SHOWING) != 0 && ci.hCursor != IntPtr.Zero)
            {
                if (_captureRegion.Contains(ci.ptScreenPos.X, ci.ptScreenPos.Y))
                {
                    if (Win32.GetIconInfo(ci.hCursor, out Win32.ICONINFO iconInfo))
                    {
                        int cursorX = ci.ptScreenPos.X - _captureRegion.X - iconInfo.xHotspot;
                        int cursorY = ci.ptScreenPos.Y - _captureRegion.Y - iconInfo.yHotspot;

                        IntPtr hdc = g.GetHdc();
                        try
                        {
                            Win32.DrawIconEx(hdc, cursorX, cursorY, ci.hCursor, 0, 0, 0, IntPtr.Zero, Win32.DI_NORMAL);
                        }
                        finally
                        {
                            g.ReleaseHdc(hdc);
                            if (iconInfo.hbmColor != IntPtr.Zero) Win32.DeleteObject(iconInfo.hbmColor);
                            if (iconInfo.hbmMask != IntPtr.Zero) Win32.DeleteObject(iconInfo.hbmMask);
                        }
                    }
                }
            }
        }
        catch { }
    }

    public async Task<string> StopAsync(string outputDir = "", string format = "")
    {
        lock (_lock)
        {
            if (!IsRecording) return _outputPath;
            IsRecording = false;
        }

        _cts?.Cancel();
        if (_recordTask != null)
        {
            await _recordTask;
        }

        if (_ffmpegStdin != null)
        {
            try
            {
                _ffmpegStdin.Flush();
                _ffmpegStdin.Close();
                _ffmpegStdin = null;
            }
            catch { }
        }

        if (_ffmpegProcess != null)
        {
            try
            {
                await _ffmpegProcess.WaitForExitAsync();
                _ffmpegProcess.Dispose();
                _ffmpegProcess = null;
            }
            catch { }
        }

        Finished?.Invoke(_outputPath);
        return _outputPath;
    }

    public async Task CancelAsync()
    {
        lock (_lock)
        {
            if (!IsRecording) return;
            IsRecording = false;
        }

        _cts?.Cancel();
        if (_recordTask != null)
        {
            await _recordTask;
        }

        if (_ffmpegStdin != null)
        {
            try { _ffmpegStdin.Close(); _ffmpegStdin = null; } catch { }
        }

        if (_ffmpegProcess != null)
        {
            try
            {
                if (!_ffmpegProcess.HasExited)
                {
                    _ffmpegProcess.Kill();
                }
                _ffmpegProcess.Dispose();
                _ffmpegProcess = null;
            }
            catch { }
        }

        if (File.Exists(_outputPath))
        {
            try { File.Delete(_outputPath); } catch { }
        }
    }
}
