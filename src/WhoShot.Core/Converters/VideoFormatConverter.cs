using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using WhoShot.Core.Capture;

namespace WhoShot.Core.Converters;

public enum TargetVideoFormat
{
    Mp4,
    Mp4LowQuality,
    Webm,
    Mkv,
    Avi,
    Ogv,
    Gif,
    GifLowQuality
}

public static class VideoFormatConverter
{
    public static bool IsVideoFile(string filePath)
    {
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext is ".mp4" or ".mkv" or ".webm" or ".avi" or ".mov" or ".flv" or ".wmv" or ".ogv";
    }

    public static async Task<bool> ConvertVideoAsync(string inputPath, string outputPath, TargetVideoFormat format, string scaleOrRes = "", int rotateDegrees = 0)
    {
        string? ffmpeg = ScreenRecorder.FindFFmpegPath();
        if (string.IsNullOrEmpty(ffmpeg))
        {
            throw new FileNotFoundException("FFmpeg bulunamadı. Lütfen FFmpeg'i sistem PATH'ine ekleyin veya 'winget install Gyan.FFmpeg' komutunu çalıştırın.");
        }

        string filterArgs = BuildVideoFilters(scaleOrRes, rotateDegrees);
        string formatArgs = format switch
        {
            TargetVideoFormat.Mp4 => "-c:v libx264 -crf 20 -preset faster -c:a aac -b:a 128k",
            TargetVideoFormat.Mp4LowQuality => "-c:v libx264 -crf 28 -preset fast -c:a aac -b:a 96k -fs 8M", // Discord budget
            TargetVideoFormat.Webm => "-c:v libvpx-vp9 -crf 30 -b:v 0 -c:a libopus",
            TargetVideoFormat.Mkv => "-c:v copy -c:a copy",
            TargetVideoFormat.Avi => "-c:v mpeg4 -qscale:v 3 -c:a mp3",
            TargetVideoFormat.Ogv => "-c:v libtheora -qscale:v 6 -c:a libvorbis",
            TargetVideoFormat.Gif => "-vf \"split[s0][s1];[s0]palettegen=stats_mode=diff[p];[s1][p]paletteuse=dither=bayer:bayer_scale=5\"",
            TargetVideoFormat.GifLowQuality => "-vf \"scale=iw*0.5:ih*0.5,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse\"",
            _ => "-c:v libx264 -crf 22 -preset faster"
        };

        string vf = "";
        if (!string.IsNullOrEmpty(filterArgs) && format != TargetVideoFormat.Gif && format != TargetVideoFormat.GifLowQuality)
        {
            vf = $"-vf \"{filterArgs}\"";
        }

        string arguments = $"-loglevel error -i \"{inputPath}\" -map_metadata -1 {vf} {formatArgs} -y \"{outputPath}\"";

        var psi = new ProcessStartInfo
        {
            FileName = ffmpeg,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };

        using var process = Process.Start(psi);
        if (process == null) return false;

        await process.WaitForExitAsync();
        return process.ExitCode == 0 && File.Exists(outputPath);
    }

    private static string BuildVideoFilters(string scaleOrRes, int rotateDegrees)
    {
        var filters = new System.Collections.Generic.List<string>();

        if (rotateDegrees == 90)
            filters.Add("transpose=1");
        else if (rotateDegrees == 270)
            filters.Add("transpose=2");
        else if (rotateDegrees == 180)
            filters.Add("hflip,vflip");

        if (!string.IsNullOrEmpty(scaleOrRes))
        {
            if (scaleOrRes == "720p")
                filters.Add("scale=-2:720");
            else if (scaleOrRes == "1080p")
                filters.Add("scale=-2:1080");
            else if (scaleOrRes == "0.75")
                filters.Add("scale=iw*0.75:ih*0.75");
            else if (scaleOrRes == "0.5")
                filters.Add("scale=iw*0.5:ih*0.5");
            else if (scaleOrRes == "0.25")
                filters.Add("scale=iw*0.25:ih*0.25");
        }

        return string.Join(",", filters);
    }

    public static string GetExtension(TargetVideoFormat format)
    {
        return format switch
        {
            TargetVideoFormat.Mp4 or TargetVideoFormat.Mp4LowQuality => ".mp4",
            TargetVideoFormat.Webm => ".webm",
            TargetVideoFormat.Mkv => ".mkv",
            TargetVideoFormat.Avi => ".avi",
            TargetVideoFormat.Ogv => ".ogv",
            TargetVideoFormat.Gif or TargetVideoFormat.GifLowQuality => ".gif",
            _ => ".mp4"
        };
    }
}

