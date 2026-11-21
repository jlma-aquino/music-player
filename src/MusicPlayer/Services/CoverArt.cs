using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MusicPlayer.Services;

public static class CoverArt
{
    /// <summary>Cor de fundo da tela cheia quando a música não tem capa.</summary>
    public static readonly Color DefaultBackground = Color.FromRgb(0x2B, 0x2D, 0x36);

    /// <summary>
    /// Cor de fundo para a tela cheia, tirada da capa (como o YouTube Music faz):
    /// a cor viva que mais aparece, escurecida para o texto branco ficar legível.
    /// Pode rodar fora da thread da interface.
    /// </summary>
    public static Color BackgroundColor(byte[]? data)
    {
        if (data is not { Length: > 0 }) return DefaultBackground;
        try
        {
            var bmp = new BitmapImage();
            using (var ms = new MemoryStream(data))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 48; // poucos pixels bastam para achar a cor
                bmp.StreamSource = ms;
                bmp.EndInit();
            }
            var src = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            int w = src.PixelWidth, h = src.PixelHeight;
            var px = new byte[w * h * 4];
            src.CopyPixels(px, w * 4, 0);

            // Agrupa os pixels por matiz (12 faixas de 30°), pesando pela saturação e brilho.
            var weight = new double[12];
            var sumR = new double[12];
            var sumG = new double[12];
            var sumB = new double[12];
            double grayR = 0, grayG = 0, grayB = 0;
            int grayCount = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
                double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                double s = max == 0 ? 0 : (max - min) / max;
                if (max < 0.12 || s < 0.22)
                {
                    grayR += r; grayG += g; grayB += b; grayCount++;
                    continue;
                }
                double hue = Hue(r, g, b, max, min);
                int bucket = (int)(hue / 30) % 12;
                double wgt = s * max;
                weight[bucket] += wgt;
                sumR[bucket] += r * wgt; sumG[bucket] += g * wgt; sumB[bucket] += b * wgt;
            }

            int best = Array.IndexOf(weight, weight.Max());
            int pixels = w * h;
            (double R, double G, double B) color = weight[best] > pixels * 0.03
                ? (sumR[best] / weight[best], sumG[best] / weight[best], sumB[best] / weight[best])
                : grayCount > 0 ? (grayR / grayCount, grayG / grayCount, grayB / grayCount) : (0.2, 0.2, 0.22);

            return Darken(color.R, color.G, color.B);
        }
        catch
        {
            return DefaultBackground;
        }
    }

    private static double Hue(double r, double g, double b, double max, double min)
    {
        double d = max - min;
        if (d == 0) return 0;
        double h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        h *= 60;
        return h < 0 ? h + 360 : h;
    }

    /// <summary>Mantém o matiz, limita a saturação e fixa a luminosidade em ~30% (HSL).</summary>
    private static Color Darken(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, d = max - min;
        double s = d == 0 ? 0 : d / (1 - Math.Abs(2 * l - 1));
        double h = Hue(r, g, b, max, min);

        s = Math.Min(s, 0.6);
        l = 0.30;

        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = l - c / 2;
        var (r1, g1, b1) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return Color.FromRgb((byte)((r1 + m) * 255), (byte)((g1 + m) * 255), (byte)((b1 + m) * 255));
    }

    private static readonly string[] FolderImageNames = ["cover", "folder", "front", "album"];
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png"];

    /// <summary>Capa embutida no arquivo; se não houver, uma imagem da pasta (cover.jpg, folder.jpg…).</summary>
    public static byte[]? Load(string audioPath)
    {
        try
        {
            using var file = TagLib.File.Create(audioPath);
            var pictures = file.Tag.Pictures;
            if (pictures is { Length: > 0 })
            {
                var pic = pictures.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover) ?? pictures[0];
                if (pic.Data is { Count: > 0 }) return pic.Data.Data;
            }
        }
        catch { }

        try
        {
            var dir = Path.GetDirectoryName(audioPath);
            if (dir is null) return null;
            var image = Directory.EnumerateFiles(dir)
                .Where(f => ImageExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .Select(f => (Path: f, Name: Path.GetFileNameWithoutExtension(f).ToLowerInvariant()))
                .Where(f => FolderImageNames.Contains(f.Name) || f.Name.StartsWith("albumart"))
                .OrderBy(f => Array.IndexOf(FolderImageNames, f.Name) is var i && i >= 0 ? i : 99)
                .Select(f => f.Path)
                .FirstOrDefault();
            return image is null ? null : File.ReadAllBytes(image);
        }
        catch
        {
            return null;
        }
    }

    public static BitmapImage? ToImage(byte[]? data, int decodeWidth)
    {
        if (data is not { Length: > 0 }) return null;
        try
        {
            var bmp = new BitmapImage();
            using var ms = new MemoryStream(data);
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
