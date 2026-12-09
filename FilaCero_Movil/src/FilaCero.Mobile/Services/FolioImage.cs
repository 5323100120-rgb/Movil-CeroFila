using QRCoder;
using SkiaSharp;
#if ANDROID || IOS
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Storage;
#endif

namespace FilaCero.Mobile.Services;

internal static class FolioImage
{
    public static byte[] Create(string folio)
    {
        using var generator = new QRCodeGenerator();
        using var qr = generator.CreateQrCode(folio, QRCodeGenerator.ECCLevel.M);
        const int width = 1440, height = 1680;
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque))
            ?? throw new IOException("No se pudo crear el comprobante.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColor.Parse("#F5F7FB"));
        using var paint = new SKPaint { IsAntialias = true };
        void Panel(float x, float y, float w, float h, float radius, string color)
        {
            paint.Color = SKColor.Parse(color);
            canvas.DrawRoundRect(new SKRect(x, y, x + w, y + h), radius, radius, paint);
        }
        using var regular = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Normal);
        using var bold = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Bold);
        void Text(string value, float y, float size, string color, bool strong = false)
        {
            using var font = new SKFont(strong ? bold : regular, size) { Edging = SKFontEdging.Antialias };
            paint.Color = SKColor.Parse(color);
            paint.IsAntialias = true;
            canvas.DrawText(value, width / 2f, y, SKTextAlign.Center, font, paint);
        }
        Panel(64, 64, 1312, 1552, 56, "#FFFFFF");
        Panel(64, 64, 1312, 280, 56, "#087E87");
        Text("FilaCero", 190, 84, "#FFFFFF", true);
        Text("COMPROBANTE DE CITA", 265, 42, "#FFFFFF", true);
        Text("FOLIO DE TU CITA", 432, 40, "#718197", true);
        Text(folio, 530, 96, "#122B42", true);
        Panel(234, 602, 972, 972, 36, "#E6EDF3");
        Panel(246, 614, 948, 948, 24, "#FFFFFF");
        int n = qr.ModuleMatrix.Count;
        int scale = 880 / n;
        int left = (width - n * scale) / 2;
        int top = 1088 - n * scale / 2;
        paint.Color = SKColors.Black;
        paint.IsAntialias = false;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if (qr.ModuleMatrix[y][x]) canvas.DrawRect(left + x * scale, top + y * scale, scale, scale, paint);
        // QR conserva su zona silenciosa y módulos cuadrados sin suavizado.
        Text("Presenta este código en recepción", 1601, 32, "#122B42");
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

#if ANDROID || IOS
    public static async Task<bool> SaveAsync(string folio)
    {
        var bytes = await Task.Run(() => Create(folio));
        var filename = $"FilaCero-{folio}.png";
#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            var resolver = Android.App.Application.Context.ContentResolver!;
            using var values = new Android.Content.ContentValues();
            values.Put("_display_name", filename);
            values.Put("mime_type", "image/png");
            values.Put("relative_path", "Pictures/FilaCero");
            values.Put("is_pending", 1);
            var collection = Android.Provider.MediaStore.Images.Media.ExternalContentUri!;
            var uri = resolver.Insert(collection, values) ?? throw new IOException("No se pudo crear la imagen.");
            try
            {
                using (var target = resolver.OpenOutputStream(uri) ?? throw new IOException("No se pudo abrir el archivo."))
                    await target.WriteAsync(bytes);
                values.Clear(); values.Put("is_pending", 0);
                resolver.Update(uri, values, null, null);
                return true;
            }
            catch { resolver.Delete(uri, null, null); throw; }
        }
#endif
        // iOS y Android antiguo: el usuario elige guardar o compartir desde el menú del sistema.
        var path = Path.Combine(FileSystem.CacheDirectory, filename);
        await File.WriteAllBytesAsync(path, bytes);
        await Share.Default.RequestAsync(new ShareFileRequest { Title = "Guardar comprobante de cita", File = new ShareFile(path, "image/png") });
        return false;
    }
#endif
}

