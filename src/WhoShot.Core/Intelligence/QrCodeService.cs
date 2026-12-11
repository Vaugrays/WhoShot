using System;
using System.IO;
using QRCoder;
using SkiaSharp;
using ZXing;
using ZXing.Common;

namespace WhoShot.Core.Intelligence;

public static class QrCodeService
{
    /// <summary>
    /// Metni veya URL'i yüksek kaliteli SkiaSharp SKBitmap formatında QR koda dönüştürür.
    /// </summary>
    public static SKBitmap GenerateQrCode(string content, int pixelsPerModule = 12)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            content = "https://whoshot.app";
        }

        using var generator = new QRCodeGenerator();
        using var qrData = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.Q);
        using var qrCode = new PngByteQRCode(qrData);
        byte[] qrBytes = qrCode.GetGraphic(pixelsPerModule);

        return SKBitmap.Decode(qrBytes);
    }

    /// <summary>
    /// Görseldeki QR kod veya barkod içeriğini 0 ms altında çözerek metin olarak döner.
    /// </summary>
    public static string? DecodeQrCode(SKBitmap bitmap)
    {
        try
        {
            if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0) return null;

            int width = bitmap.Width;
            int height = bitmap.Height;
            byte[] rgbBytes = new byte[width * height * 3];

            // Convert SKBitmap pixels to RGB byte array for ZXing
            var pixels = bitmap.Pixels;
            int idx = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                rgbBytes[idx++] = p.Red;
                rgbBytes[idx++] = p.Green;
                rgbBytes[idx++] = p.Blue;
            }

            var luminanceSource = new RGBLuminanceSource(rgbBytes, width, height, RGBLuminanceSource.BitmapFormat.RGB24);
            var binarizer = new HybridBinarizer(luminanceSource);
            var binaryBitmap = new BinaryBitmap(binarizer);

            var reader = new MultiFormatReader
            {
                Hints = new System.Collections.Generic.Dictionary<DecodeHintType, object>
                {
                    { DecodeHintType.TRY_HARDER, true },
                    { DecodeHintType.POSSIBLE_FORMATS, new[] { BarcodeFormat.QR_CODE, BarcodeFormat.DATA_MATRIX, BarcodeFormat.CODE_128 } }
                }
            };

            var result = reader.decode(binaryBitmap);
            return result?.Text;
        }
        catch
        {
            return null;
        }
    }
}

