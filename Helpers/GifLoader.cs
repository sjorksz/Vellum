using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;

namespace CanetaMagica.Helpers;

internal static class GifLoader
{
    private const int PropertyTagFrameDelay = 0x5100;

    public static (BitmapSource Primary, List<BitmapSource>? Frames, List<int>? DelaysMs) LoadImageOrGif(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".gif")
        {
            using var img = Image.FromFile(path);
            var dim = new FrameDimension(img.FrameDimensionsList[0]);
            int frameCount = img.GetFrameCount(dim);

            if (frameCount > 1)
            {
                var frames = new List<BitmapSource>(frameCount);
                var delays = new List<int>(frameCount);

                byte[]? delayBytes = null;
                try
                {
                    var prop = img.GetPropertyItem(PropertyTagFrameDelay);
                    delayBytes = prop?.Value;
                }
                catch
                {
                    // Alguns GIFs não possuem tag de delay
                }

                for (int i = 0; i < frameCount; i++)
                {
                    img.SelectActiveFrame(dim, i);
                    using var frameBmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(frameBmp))
                    {
                        g.DrawImage(img, 0, 0, img.Width, img.Height);
                    }
                    frames.Add(ScreenshotHelper.ToBitmapSource(frameBmp));

                    int delayMs = 80;
                    if (delayBytes is not null && (i * 4 + 3) < delayBytes.Length)
                    {
                        int centiseconds = BitConverter.ToInt32(delayBytes, i * 4);
                        delayMs = Math.Max(20, centiseconds * 10);
                    }
                    delays.Add(delayMs);
                }

                return (frames[0], frames, delays);
            }
        }

        // Imagem estática (PNG, JPG, BMP, GIF de 1 quadro)
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(path, UriKind.Absolute);
        bitmap.EndInit();
        bitmap.Freeze();
        return (bitmap, null, null);
    }
}
