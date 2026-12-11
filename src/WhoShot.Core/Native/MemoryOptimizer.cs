using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace WhoShot.Core.Native;

/// <summary>
/// Proaktif bellek ve GC yöneticisi.
/// WhoShot boştayken veya pencereler kapandığında işletim sistemi çalışma kümesini (working set)
/// agresif şekilde kırparak RAM tüketimini ~80-120 MB düzeyinden ~15-25 MB düzeyine düşürür.
/// </summary>
public static class MemoryOptimizer
{
    private static CancellationTokenSource? _debounceCts;
    private static readonly object _debounceLock = new();
    private static System.Threading.Timer? _backgroundTimer;

    /// <summary>
    /// Anlık olarak tam GC toplaması ve Win32 EmptyWorkingSet çağrısı yapar.
    /// </summary>
    public static void TrimMemory()
    {
        try
        {
            // LOH (Large Object Heap - 85KB üzeri büyük bitmap tamponları) bellek sıkıştırması
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);

            if (OperatingSystem.IsWindows())
            {
                using var proc = Process.GetCurrentProcess();
                Win32.EmptyWorkingSet(proc.Handle);
            }
        }
        catch { }
    }

    /// <summary>
    /// Pencere kapandığında veya çekim bittiğinde arka planda ertelenmiş (debounce) bellek temizliği başlatır.
    /// </summary>
    public static void TrimMemoryDebounced(int delayMs = 1200)
    {
        lock (_debounceLock)
        {
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = new CancellationTokenSource();
            var token = _debounceCts.Token;

            Task.Delay(delayMs, token).ContinueWith(t =>
            {
                if (!t.IsCanceled)
                {
                    TrimMemory();
                }
            }, TaskScheduler.Default);
        }
    }

    /// <summary>
    /// Uygulama arka planda sessiz çalışırken periyodik hafif GC optimizasyonu başlatır.
    /// Çalışma kümesini (working set) disk/pagefile'a atmaz, böylece sonraki PrtScn tepkisi anlık kalır.
    /// </summary>
    public static void StartBackgroundTrimmer(int intervalMinutes = 10)
    {
        if (_backgroundTimer != null) return;

        var interval = TimeSpan.FromMinutes(intervalMinutes);
        _backgroundTimer = new System.Threading.Timer(_ =>
        {
            try
            {
                GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
            }
            catch { }
        }, null, interval, interval);
    }

    /// <summary>
    /// Mevcut uygulamanın fiziksel bellek (Working Set) kullanımını megabayt cinsinden döndürür.
    /// </summary>
    public static double GetMemoryUsageMb()
    {
        try
        {
            using var proc = Process.GetCurrentProcess();
            proc.Refresh();
            return Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 2);
        }
        catch
        {
            return 0.0;
        }
    }
}

