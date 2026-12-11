using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using WhoShot.Core.Capture;
using WhoShot.Core.Intelligence;

namespace WhoShot.Core.ReaBridge;

public class ReaHttpServer
{
    public static event Action<string>? ConvertRequested;

    private readonly HttpListener _listener;
    private readonly int _port;
    private CancellationTokenSource? _cts;

    public ReaHttpServer(int port = 24682)
    {
        _port = port;
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
    }

    public void Start()
    {
        try
        {
            _cts = new CancellationTokenSource();
            _listener.Start();
            Task.Run(() => ListenLoop(_cts.Token));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ReaBridge] Could not start server on port {_port}: {ex.Message}");
        }
    }

    private bool _isDisposed = false;

    public void Stop()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        try
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }
        catch { }

        try
        {
            if (_listener.IsListening)
            {
                _listener.Stop();
            }
            _listener.Close();
        }
        catch { }
    }

    private async Task ListenLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested && !_isDisposed)
        {
            try
            {
                if (!_listener.IsListening) break;
                var context = await _listener.GetContextAsync();
                _ = HandleRequestAsync(context);
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (_isDisposed || token.IsCancellationRequested) break;
                Console.WriteLine($"[ReaBridge] Error: {ex.Message}");
            }
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        var req = context.Request;
        var res = context.Response;

        res.Headers.Add("Access-Control-Allow-Origin", "*");
        res.Headers.Add("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
        res.Headers.Add("Access-Control-Allow-Headers", "Content-Type");

        if (req.HttpMethod == "OPTIONS")
        {
            res.StatusCode = 200;
            res.Close();
            return;
        }

        try
        {
            if (req.Url?.AbsolutePath == "/api/status" && req.HttpMethod == "GET")
            {
                var status = new
                {
                    app = "WhoShot",
                    version = "1.0.0",
                    reaCompatible = true,
                    port = _port,
                    timestamp = DateTime.UtcNow
                };
                await SendJsonAsync(res, status);
            }
            else if (req.Url?.AbsolutePath == "/api/capture" && req.HttpMethod == "POST")
            {
                using var fullScreen = ScreenCaptureEngine.CaptureVirtualScreen();
                using var image = SKImage.FromBitmap(fullScreen);
                using var data = image.Encode(SKEncodedImageFormat.Png, 95);
                string base64 = Convert.ToBase64String(data.ToArray());

                var result = new
                {
                    success = true,
                    width = fullScreen.Width,
                    height = fullScreen.Height,
                    format = "image/png",
                    base64
                };
                await SendJsonAsync(res, result);
            }
            else if (req.Url?.AbsolutePath == "/api/ocr" && req.HttpMethod == "POST")
            {
                using var fullScreen = ScreenCaptureEngine.CaptureVirtualScreen();
                string text = await WindowsOcrService.RecognizeTextAsync(fullScreen);

                var result = new
                {
                    success = true,
                    text
                };
                await SendJsonAsync(res, result);
            }
            else if (req.Url?.AbsolutePath == "/api/mockup" && req.HttpMethod == "POST")
            {
                using var fullScreen = ScreenCaptureEngine.CaptureVirtualScreen();
                using var mockup = Pipelines.ImagePipeline.AddSocialMockupCanvas(fullScreen, "purple_mesh", 48, true);
                using var image = SKImage.FromBitmap(mockup);
                using var data = image.Encode(SKEncodedImageFormat.Png, 95);
                string base64 = Convert.ToBase64String(data.ToArray());

                var result = new
                {
                    success = true,
                    width = mockup.Width,
                    height = mockup.Height,
                    base64
                };
                await SendJsonAsync(res, result);
            }
            else if (req.Url?.AbsolutePath == "/api/palette" && req.HttpMethod == "GET")
            {
                using var fullScreen = ScreenCaptureEngine.CaptureVirtualScreen();
                var colors = Pipelines.ImagePipeline.ExtractColorPalette(fullScreen, 6);

                var result = new
                {
                    success = true,
                    colors
                };
                await SendJsonAsync(res, result);
            }
            else if (req.Url?.AbsolutePath == "/api/vault" && req.HttpMethod == "GET")
            {
                var vault = new Storage.LocalVault();
                var records = vault.GetRecent(20);

                var result = new
                {
                    success = true,
                    count = records.Count,
                    records
                };
                await SendJsonAsync(res, result);
            }
            else if (req.Url?.AbsolutePath == "/api/convert")
            {
                string? path = req.QueryString["path"];
                ConvertRequested?.Invoke(path ?? "");
                await SendJsonAsync(res, new { success = true, path = path ?? "" });
            }
            else
            {
                res.StatusCode = 404;
                byte[] notFound = Encoding.UTF8.GetBytes("Not Found");
                await res.OutputStream.WriteAsync(notFound);
            }
        }
        catch (Exception ex)
        {
            res.StatusCode = 500;
            byte[] err = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { error = ex.Message }));
            await res.OutputStream.WriteAsync(err);
        }
        finally
        {
            res.Close();
        }
    }

    private static async Task SendJsonAsync(HttpListenerResponse res, object data)
    {
        res.ContentType = "application/json; charset=utf-8";
        res.StatusCode = 200;
        byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data));
        await res.OutputStream.WriteAsync(bytes);
    }
}
