namespace ContractCheck;

/// Reads printed Persian dates (۱۴۰۳/۱۰/۰۱) from a page image. Tesseract confuses ۲/۳/۴ on scans,
/// so digits are segmented as connected components and classified by a small network trained on Persian fonts.
public static class DateReader
{
    public record Found(string Date, int X, int Y, float Confidence);
    record struct Comp(int Label, int X0, int Y0, int X1, int Y1, int Area)
    {
        public readonly int H => Y1 - Y0;
        public readonly int W => X1 - X0;
        public readonly float Cx => (X0 + X1) / 2f;
        public readonly float Cy => (Y0 + Y1) / 2f;
    }

    const int In = 400, Hid = 96, Out = 11;
    static readonly float[] Net = LoadNet();

    static float[] LoadNet()
    {
        using var s = typeof(DateReader).Assembly.GetManifestResourceStream("digits.bin")!;
        var b = new byte[s.Length];
        s.ReadExactly(b);
        var f = new float[b.Length / 4];
        Buffer.BlockCopy(b, 0, f, 0, b.Length);
        return f;
    }

    /// Local-mean threshold (61px window), tolerant of grey backgrounds and scanner shadows.
    public static bool[] Binarize(byte[] g, int w, int h, double level = 0.82)
    {
        const int r = 30;
        var sum = new long[(w + 1) * (h + 1)];
        for (int y = 0; y < h; y++)
        {
            long row = 0;
            for (int x = 0; x < w; x++)
            {
                row += g[y * w + x];
                sum[(y + 1) * (w + 1) + x + 1] = sum[y * (w + 1) + x + 1] + row;
            }
        }
        var ink = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            int y0 = Math.Max(0, y - r), y1 = Math.Min(h, y + r + 1);
            for (int x = 0; x < w; x++)
            {
                int x0 = Math.Max(0, x - r), x1 = Math.Min(w, x + r + 1);
                long s = sum[y1 * (w + 1) + x1] - sum[y0 * (w + 1) + x1] - sum[y1 * (w + 1) + x0] + sum[y0 * (w + 1) + x0];
                ink[y * w + x] = g[y * w + x] * (long)((y1 - y0) * (x1 - x0)) < s * level;
            }
        }
        return ink;
    }

    static List<Comp> Components(bool[] ink, int w, int h, int[] labels)
    {
        var res = new List<Comp>();
        var stack = new Stack<int>();
        for (int i = 0; i < ink.Length; i++)
        {
            if (!ink[i] || labels[i] != 0) continue;
            int label = res.Count + 1, x0 = w, y0 = h, x1 = 0, y1 = 0, area = 0;
            labels[i] = label;
            stack.Push(i);
            while (stack.Count > 0)
            {
                int p = stack.Pop(), x = p % w, y = p / w;
                area++;
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x + 1); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y + 1);
                for (int ny = Math.Max(0, y - 1); ny <= Math.Min(h - 1, y + 1); ny++)
                    for (int nx = Math.Max(0, x - 1); nx <= Math.Min(w - 1, x + 1); nx++)
                    {
                        int q = ny * w + nx;
                        if (ink[q] && labels[q] == 0) { labels[q] = label; stack.Push(q); }
                    }
            }
            res.Add(new(label, x0, y0, x1, y1, area));
        }
        return res;
    }

    /// Height in pixels of the tallest connected ink stroke.
    public static int LargestStroke(byte[] gray, int w, int h) =>
        Components(Binarize(gray, w, h), w, h, new int[w * h]).Select(c => c.H).DefaultIfEmpty().Max();

    /// Image is expected at about 300 DPI. Level: share of the local brightness below which a pixel is ink.
    public static List<Found> Read(byte[] gray, int w, int h, double level = 0.82)
    {
        var labels = new int[w * h];
        var comps = Components(Binarize(gray, w, h, level), w, h, labels)
            .Where(c => c.Area >= 14 && c.H <= 90 && c.W <= 90).OrderBy(c => c.Cx).ToList();
        var found = new List<Found>();
        var chain = new Comp[10];
        for (int i = 0; i < comps.Count; i++)
        {
            var first = comps[i];                       // a Persian year starts with ۱, a tall narrow stroke
            if (first.H < 18 || first.W > first.H) continue;
            chain[0] = first;
            int n = 1;
            for (int j = i + 1; j < comps.Count && n < 10; j++)
            {
                var c = comps[j];
                if (c.X0 - chain[n - 1].X1 > first.H) break;
                if (Math.Abs(c.Cy - first.Cy) > first.H * 0.6f) continue;
                chain[n++] = c;
            }
            if (n < 10 || chain[4].H < first.H * 0.9f || chain[7].H < first.H * 0.9f) continue;
            if (Classify(chain, labels, w) is var (date, conf) && date != null)
                found.Add(new(date, first.X0, (int)first.Cy, conf));
        }
        return found;
    }

    static (string? Date, float Conf) Classify(Comp[] chain, int[] labels, int w)
    {
        int y0 = chain.Min(c => c.Y0), y1 = chain.Max(c => c.Y1);
        var s = new char[10];
        float conf = 1;
        for (int k = 0; k < 10; k++)
        {
            var (cls, p) = Predict(Glyph(chain[k], y0, y1, labels, w));
            if (cls == 10 != (k is 4 or 7)) return (null, 0);
            s[k] = cls == 10 ? '/' : (char)('0' + cls);
            conf = Math.Min(conf, p);
        }
        return (PersianText.ParseDate(new string(s)), conf);
    }

    /// 20x20 area-averaged picture of one component, framed by the height of the whole date.
    static float[] Glyph(Comp c, int y0, int y1, int[] labels, int w)
    {
        int size = Math.Max(y1 - y0, c.W), ox = (size - c.W) / 2;
        var g = new float[In];
        float k = 20f / size;
        for (int y = c.Y0; y < c.Y1; y++)
            for (int x = c.X0; x < c.X1; x++)
            {
                if (labels[y * w + x] != c.Label) continue;
                float ax = (x - c.X0 + ox) * k, ay = (y - y0) * k, bx = ax + k, by = ay + k;
                for (int gy = (int)ay; gy < by && gy < 20; gy++)
                    for (int gx = (int)ax; gx < bx && gx < 20; gx++)
                        g[gy * 20 + gx] += (Math.Min(bx, gx + 1) - Math.Max(ax, gx)) * (Math.Min(by, gy + 1) - Math.Max(ay, gy));
            }
        return g;                                       // full cell sums to 1 because the areas are in output pixels
    }

    static (int Class, float P) Predict(float[] x)
    {
        int b1 = In * Hid, w2 = b1 + Hid, b2 = w2 + Hid * Out;
        Span<float> hid = stackalloc float[Hid], o = stackalloc float[Out];
        for (int j = 0; j < Hid; j++) hid[j] = Net[b1 + j];
        for (int i = 0; i < In; i++)
            if (x[i] != 0) for (int j = 0; j < Hid; j++) hid[j] += x[i] * Net[i * Hid + j];
        for (int j = 0; j < Out; j++) o[j] = Net[b2 + j];
        for (int i = 0; i < Hid; i++)
            if (hid[i] > 0) for (int j = 0; j < Out; j++) o[j] += hid[i] * Net[w2 + i * Out + j];
        int best = 0;
        float sum = 0;
        for (int j = 1; j < Out; j++) if (o[j] > o[best]) best = j;
        for (int j = 0; j < Out; j++) sum += MathF.Exp(o[j] - o[best]);
        return (best, 1 / sum);
    }
}
