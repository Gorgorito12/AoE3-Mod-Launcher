using System;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The bitmaps a rank badge is made of, worked out once per rank and size and then shared by every
/// badge that needs them (<c>docs/design/design_insignias_imagenes</c>).
///
/// <para><b>Why bitmaps and not effects.</b> The design lights the piece by brightening it, by a glow
/// that follows its exact outline and by blurred copies of its shape. All three depend on the
/// picture's alpha, so as WPF effects each would be an intermediate surface re-made on every frame a
/// light moves. Here they are computed once, frozen, and a light is only an <see cref="Image"/>
/// whose opacity changes. It also makes the brightening exact: WPF has no brightness filter, but
/// cross-fading to a copy that was already brightened is the same thing.</para>
///
/// <para>Everything is made at <see cref="PixelsPerDip"/> times the size it is drawn at, so it stays
/// sharp on a scaled screen and when it lands between two pixels.</para>
/// </summary>
internal static class RankBadgeImages
{
    /// <summary>A bitmap and where it goes, from the top left of the badge's box.</summary>
    internal sealed record Layer(BitmapSource Source, RankArtBox Box);

    private const double PixelsPerDip = 2;

    private enum Kind { Art, Flash, Aura, Heat, Back, Locked, Halo, Vivid }

    private static readonly ConcurrentDictionary<(Kind, RankAge, double), Layer> Cache = new();

    /// <summary>The rank's picture.</summary>
    internal static Layer Art(RankAge age, double width) => Get(Kind.Art, age, width, MakeArt);

    /// <summary>The picture brightened, over its lit outline: what the piece looks like at the peak
    /// of the hit. Imperial and Sovereign only.</summary>
    internal static Layer Flash(RankAge age, double width) => Get(Kind.Flash, age, width, MakeFlash);

    /// <summary>A blurred copy of the outline in the rank's light colour.</summary>
    internal static Layer Aura(RankAge age, double width) => Get(Kind.Aura, age, width, MakeAura);

    /// <summary>
    /// A soft glow in the rank's light colour, STILL, behind the badge of a table row: it lifts the
    /// shield off a row tinted in its own colour (an Imperial's purple on a purple row was lost).
    /// Every age has one, the first ones included, which have no aura.
    /// </summary>
    internal static Layer Halo(RankAge age, double width) => Get(Kind.Halo, age, width, MakeHalo);

    /// <summary>
    /// The picture a little brighter and with more contrast, for the same rows: the shields are
    /// dark, and so are the rows tinted in their colour. The podium uses it too; every other badge
    /// keeps the picture as it was drawn.
    /// </summary>
    internal static Layer Vivid(RankAge age, double width) => Get(Kind.Vivid, age, width, MakeVivid);

    /// <summary>The ember glow behind Imperial and Sovereign: the outline filled from the bottom up
    /// with the rank's fire, blurred and a little lower than the piece.</summary>
    internal static Layer Heat(RankAge age, double width) => Get(Kind.Heat, age, width, MakeHeat);

    /// <summary>The darkened copy that stands behind a team badge; <paramref name="width"/> is the
    /// BACK shield's own width.</summary>
    internal static Layer Back(RankAge age, double width) => Get(Kind.Back, age, width, MakeBack);

    /// <summary>The piece in the grey of a medal nobody has won yet.</summary>
    internal static Layer Locked(RankAge age, double width) => Get(Kind.Locked, age, width, MakeLocked);

    private static Layer Get(Kind kind, RankAge age, double width, Func<RankAge, double, Layer> make)
        => Cache.GetOrAdd((kind, age, Math.Round(width, 2)), _ => make(age, width));

    private static RankArtBox BoxOf(RankAge age, double width)
        => RankBadgeArt.Place(age, width, Math.Round(width * RankBadge.AspectHeight, 1));

    private static Layer MakeArt(RankAge age, double width)
    {
        var box = BoxOf(age, width);
        var art = RankBadgeArt.Of(age);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri("pack://application:,,,/Aoe3ModLauncher;component/Assets/Badges/" + art.File);
        // Never more pixels than the file has.
        bitmap.DecodePixelWidth = Math.Min(art.Width, (int)Math.Ceiling(box.Width * PixelsPerDip));
        bitmap.EndInit();
        bitmap.Freeze();
        return new Layer(bitmap, box);
    }

    // ── What the lights are made of ────────────────────────────────────────

    private static Layer MakeFlash(RankAge age, double width)
    {
        var art = Pixels.Of(Art(age, width).Source);
        var box = BoxOf(age, width);
        var perDip = art.Width / box.Width;
        var gain = RankBadgeTiming.For(age).Flash;

        // The outline lights up gold on Imperial, white with a wider red one on Sovereign.
        var near = Math.Max(1.2, width * 0.035) * perDip;
        var far = Math.Max(2, width * 0.075) * perDip;
        var pad = (int)Math.Ceiling(3 * (age == RankAge.Sovereign ? far : near));
        var shape = art.Alpha(pad);
        var result = new Pixels(art.Width + 2 * pad, art.Height + 2 * pad);
        if (age == RankAge.Sovereign)
        {
            result.Over(Blur(shape, result.Width, result.Height, far), Color.FromRgb(255, 96, 110), 0.9);
            result.Over(Blur(shape, result.Width, result.Height, near), Colors.White, 0.95);
        }
        else
        {
            result.Over(Blur(shape, result.Width, result.Height, near), Color.FromRgb(255, 214, 110), 0.9);
        }
        // CSS brightness(gain) contrast(1.05).
        result.Over(art.Map(c => (c * gain - 0.5) * 1.05 + 0.5), pad, pad);
        return new Layer(result.ToBitmap(), Padded(box, pad / perDip));
    }

    private static Layer MakeAura(RankAge age, double width)
    {
        var art = Pixels.Of(Art(age, width).Source);
        var box = BoxOf(age, width);
        var perDip = art.Width / box.Width;
        var sigma = RankBadgeTiming.For(age).AuraBlur * width * perDip;
        var pad = (int)Math.Ceiling(3 * sigma);
        var result = new Pixels(art.Width + 2 * pad, art.Height + 2 * pad);
        result.Over(Blur(art.Alpha(pad), result.Width, result.Height, sigma), AuraColor(age), 1);
        return new Layer(result.ToBitmap(), Padded(box, pad / perDip));
    }

    private static Layer MakeHalo(RankAge age, double width)
    {
        var art = Pixels.Of(Art(age, width).Source);
        var box = BoxOf(age, width);
        var perDip = art.Width / box.Width;
        var sigma = RankBadgeTiming.HaloOf(age).Blur * width * perDip;
        var pad = (int)Math.Ceiling(3 * sigma);
        var result = new Pixels(art.Width + 2 * pad, art.Height + 2 * pad);
        result.Over(Blur(art.Alpha(pad), result.Width, result.Height, sigma), HaloColor(age), 1);
        return new Layer(result.ToBitmap(), Padded(box, pad / perDip));
    }

    private static Layer MakeVivid(RankAge age, double width)
    {
        var art = Pixels.Of(Art(age, width).Source);
        var result = new Pixels(art.Width, art.Height);
        // CSS brightness(1.12) contrast(1.18).
        result.Over(art.Map(c => (c * 1.12 - 0.5) * 1.18 + 0.5), 0, 0);
        return new Layer(result.ToBitmap(), BoxOf(age, width));
    }

    /// <summary>The halo's colour: the aura's, and for the ages without one their own light.</summary>
    private static Color HaloColor(RankAge age) => age switch
    {
        RankAge.Colonial => Rgb(0xF0A75A),
        RankAge.Nomad or RankAge.Discovery => Rgb(0xA9B8CC),
        _ => AuraColor(age),
    };

    private static Layer MakeHeat(RankAge age, double width)
    {
        var art = Pixels.Of(Art(age, width).Source);
        var box = BoxOf(age, width);
        var perDip = art.Width / box.Width;
        var sigma = 0.15 * width * perDip;
        var pad = (int)Math.Ceiling(3 * sigma);
        int w = art.Width + 2 * pad, h = art.Height + 2 * pad;

        // From the bottom of the piece up, and gone at its top.
        (double At, Color Color, double Alpha)[] fire = age == RankAge.Sovereign
            ? new[] { (0.0, Rgb(0xFF2E46), 1.0), (0.45, Rgb(0xFF5A6A), 1.0), (0.80, Rgb(0xFFC2C8), 1.0), (1.0, Rgb(0xFFC2C8), 0.0) }
            : new[] { (0.0, Rgb(0x9A3CF0), 1.0), (0.40, Rgb(0xC77BFF), 1.0), (0.80, Rgb(0xFFD36A), 1.0), (1.0, Rgb(0xFFD36A), 0.0) };
        var shape = art.Alpha(pad);
        // Premultiplied channels, blurred one by one: colour and shape blur together.
        var channels = new[] { new float[w * h], new float[w * h], new float[w * h], new float[w * h] };
        for (var y = pad; y < pad + art.Height; y++)
        {
            var up = 1 - (y - pad + 0.5) / art.Height;
            var i = 0;
            while (i < fire.Length - 2 && up > fire[i + 1].At) i++;
            var t = Math.Clamp((up - fire[i].At) / (fire[i + 1].At - fire[i].At), 0, 1);
            double Mix(double a, double b) => a + (b - a) * t;
            var alpha = Mix(fire[i].Alpha, fire[i + 1].Alpha);
            var (r, g, b) = (Mix(fire[i].Color.R, fire[i + 1].Color.R), Mix(fire[i].Color.G, fire[i + 1].Color.G),
                Mix(fire[i].Color.B, fire[i + 1].Color.B));
            for (var x = pad; x < pad + art.Width; x++)
            {
                var a = shape[y * w + x] * alpha;
                channels[0][y * w + x] = (float)(b / 255 * a);
                channels[1][y * w + x] = (float)(g / 255 * a);
                channels[2][y * w + x] = (float)(r / 255 * a);
                channels[3][y * w + x] = (float)a;
            }
        }
        var result = new Pixels(w, h);
        for (var c = 0; c < 4; c++) result.SetChannel(c, Blur(channels[c], w, h, sigma));
        var padded = Padded(box, pad / perDip);
        return new Layer(result.ToBitmap(), padded with { Y = padded.Y + box.Height * 0.03 });
    }

    private static Layer MakeBack(RankAge age, double width)
    {
        var art = Pixels.Of(Art(age, width).Source);
        var result = new Pixels(art.Width, art.Height);
        // CSS brightness(.55) saturate(.8), at 90 %.
        result.Over(art.MapColor((r, g, b) => Saturate(r * 0.55, g * 0.55, b * 0.55, 0.8)), 0, 0);
        result.Fade(0.9);
        return new Layer(result.ToBitmap(), BoxOf(age, width));
    }

    private static Layer MakeLocked(RankAge age, double width)
    {
        var art = Pixels.Of(Art(age, width).Source);
        var result = new Pixels(art.Width, art.Height);
        // Nearly grey, dimmer, and a little of the way to the page's blue.
        result.Over(art.MapColor((r, g, b) =>
        {
            var (x, y, z) = Saturate(r * 0.8, g * 0.8, b * 0.8, 0.12);
            return (x * 0.7 + 0.05, y * 0.7 + 0.07, z * 0.7 + 0.1);
        }), 0, 0);
        result.Fade(0.95);
        return new Layer(result.ToBitmap(), BoxOf(age, width));
    }

    /// <summary>The aura's colour, half as saturated again as the rank's own light.</summary>
    private static Color AuraColor(RankAge age)
    {
        var c = Rgb(age switch
        {
            RankAge.Sovereign => 0xFF4862,
            RankAge.Imperial => 0xC58BFF,
            RankAge.Industrial => 0xFFB52E,
            _ => 0x72EDFD,
        });
        var (r, g, b) = Saturate(c.R / 255.0, c.G / 255.0, c.B / 255.0, 1.5);
        static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return Color.FromRgb(Byte(r), Byte(g), Byte(b));
    }

    /// <summary>The CSS <c>saturate()</c> matrix.</summary>
    private static (double R, double G, double B) Saturate(double r, double g, double b, double s)
    {
        var grey = 0.213 * r + 0.715 * g + 0.072 * b;
        return (grey + (r - grey) * s, grey + (g - grey) * s, grey + (b - grey) * s);
    }

    private static Color Rgb(int hex) => Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);

    private static RankArtBox Padded(RankArtBox box, double pad)
        => new(box.X - pad, box.Y - pad, box.Width + 2 * pad, box.Height + 2 * pad);

    // ── Pixels ─────────────────────────────────────────────────────────────

    /// <summary>A gaussian blur, as three box blurs in each direction.</summary>
    private static float[] Blur(float[] source, int width, int height, double sigma)
    {
        // The box whose three passes give this deviation: 3 * ((2r+1)^2 - 1) / 12 = sigma^2.
        var radius = Math.Max(1, (int)Math.Round((Math.Sqrt(4 * sigma * sigma + 1) - 1) / 2));
        var from = (float[])source.Clone();
        var to = new float[source.Length];
        for (var pass = 0; pass < 3; pass++)
        {
            for (var y = 0; y < height; y++) Line(from, to, y * width, 1, width, radius);
            for (var x = 0; x < width; x++) Line(to, from, x, width, height, radius);
        }
        return from;

        static void Line(float[] a, float[] b, int start, int step, int count, int r)
        {
            double sum = 0;
            for (var i = 0; i <= Math.Min(r, count - 1); i++) sum += a[start + i * step];
            for (var i = 0; i < count; i++)
            {
                b[start + i * step] = (float)(sum / (2 * r + 1));
                if (i + r + 1 < count) sum += a[start + (i + r + 1) * step];
                if (i - r >= 0) sum -= a[start + (i - r) * step];
            }
        }
    }

    /// <summary>A premultiplied BGRA image as numbers from 0 to 1.</summary>
    private sealed class Pixels
    {
        private readonly float[] _data;

        internal int Width { get; }
        internal int Height { get; }

        internal Pixels(int width, int height)
        {
            (Width, Height) = (width, height);
            _data = new float[width * height * 4];
        }

        internal static Pixels Of(BitmapSource source)
        {
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
            var bytes = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(bytes, bgra.PixelWidth * 4, 0);
            var result = new Pixels(bgra.PixelWidth, bgra.PixelHeight);
            for (var i = 0; i < bytes.Length; i++) result._data[i] = bytes[i] / 255f;
            return result;
        }

        /// <summary>The alpha alone, with <paramref name="pad"/> empty pixels on every side.</summary>
        internal float[] Alpha(int pad)
        {
            var w = Width + 2 * pad;
            var result = new float[w * (Height + 2 * pad)];
            for (var y = 0; y < Height; y++)
                for (var x = 0; x < Width; x++)
                    result[(y + pad) * w + x + pad] = _data[(y * Width + x) * 4 + 3];
            return result;
        }

        internal void SetChannel(int channel, float[] values)
        {
            for (var i = 0; i < values.Length; i++) _data[i * 4 + channel] = values[i];
        }

        internal void Fade(double by)
        {
            for (var i = 0; i < _data.Length; i++) _data[i] *= (float)by;
        }

        /// <summary>Every colour channel through <paramref name="f"/>, un-premultiplied.</summary>
        internal Pixels Map(Func<double, double> f) => MapColor((r, g, b) => (f(r), f(g), f(b)));

        internal Pixels MapColor(Func<double, double, double, (double R, double G, double B)> f)
        {
            var result = new Pixels(Width, Height);
            for (var i = 0; i < _data.Length; i += 4)
            {
                double a = _data[i + 3];
                if (a <= 0) continue;
                var (r, g, b) = f(_data[i + 2] / a, _data[i + 1] / a, _data[i] / a);
                result._data[i] = (float)(Math.Clamp(b, 0, 1) * a);
                result._data[i + 1] = (float)(Math.Clamp(g, 0, 1) * a);
                result._data[i + 2] = (float)(Math.Clamp(r, 0, 1) * a);
                result._data[i + 3] = (float)a;
            }
            return result;
        }

        /// <summary>One colour, in the shape of <paramref name="alpha"/>, over what is here.</summary>
        internal void Over(float[] alpha, Color color, double opacity)
        {
            for (var i = 0; i < alpha.Length; i++)
            {
                var a = Math.Min(1, alpha[i]) * opacity;
                Blend(i * 4, color.B / 255.0 * a, color.G / 255.0 * a, color.R / 255.0 * a, a);
            }
        }

        /// <summary>Another image over what is here, at an offset.</summary>
        internal void Over(Pixels top, int left, int upper)
        {
            for (var y = 0; y < top.Height; y++)
                for (var x = 0; x < top.Width; x++)
                {
                    var s = (y * top.Width + x) * 4;
                    Blend(((y + upper) * Width + x + left) * 4, top._data[s], top._data[s + 1], top._data[s + 2], top._data[s + 3]);
                }
        }

        private void Blend(int at, double b, double g, double r, double a)
        {
            var keep = 1 - a;
            _data[at] = (float)(b + _data[at] * keep);
            _data[at + 1] = (float)(g + _data[at + 1] * keep);
            _data[at + 2] = (float)(r + _data[at + 2] * keep);
            _data[at + 3] = (float)(a + _data[at + 3] * keep);
        }

        internal BitmapSource ToBitmap()
        {
            var bytes = new byte[_data.Length];
            for (var i = 0; i < _data.Length; i += 4)
            {
                // A premultiplied channel may never exceed its alpha.
                var a = (byte)Math.Round(Math.Clamp(_data[i + 3], 0, 1) * 255);
                for (var c = 0; c < 3; c++) bytes[i + c] = (byte)Math.Min(a, Math.Round(Math.Clamp(_data[i + c], 0, 1) * 255));
                bytes[i + 3] = a;
            }
            var bitmap = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Pbgra32, null, bytes, Width * 4);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
