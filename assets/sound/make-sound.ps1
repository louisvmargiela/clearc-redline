# Builds the engine sounds from math: a turbo four cylinder that spools, hits VTEC, bangs off the limiter and blows off.
# It is not a recording of any car, so nobody else owns it. Nothing is downloaded.
param([string]$Out = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;

public static class EngineSound
{
    const int Rate = 44100;

    // A band filter. Exhaust pipes ring at a few set tones, and this makes them.
    class Band
    {
        double b0, a1, a2, x1, x2, y1, y2;
        public Band(double hz, double q)
        {
            double w = 2 * Math.PI * hz / Rate, al = Math.Sin(w) / (2 * q), a0 = 1 + al;
            b0 = al / a0; a1 = -2 * Math.Cos(w) / a0; a2 = (1 - al) / a0;
        }
        public double Go(double x)
        {
            double y = b0 * x - b0 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            return y;
        }
    }

    static double Smooth(double a, double b, double x)
    {
        x = Math.Max(0, Math.Min(1, (x - a) / (b - a)));
        return x * x * (3 - 2 * x);
    }

    // Low is where the revs start. Limit is when it hits the limiter, Lift is when the foot comes off.
    static double Pull = 0.12, Limit = 1.45, Lift = 2.10, End = 3.15, Low = 2600;
    const double Top = 9000, Cam = 5800, Bounce = 0.078;

    public static void OnlyLimiter() { Pull = 0.03; Limit = 0.40; Lift = 1.50; End = 2.45; Low = 5200; }

    public static double Rpm(double t)
    {
        if (t < Pull) return Low;
        if (t < Limit)
        {
            // Lazy at first, then the boost comes in and it runs away.
            double k = (t - Pull) / (Limit - Pull);
            return Low + (Top - Low) * (0.55 * k + 0.45 * k * k * k);
        }
        if (t < Lift)
        {
            double k = ((t - Limit) % Bounce) / Bounce;
            return k < 0.4 ? Top - 700 * k / 0.4 : Top - 700 + 700 * (k - 0.4) / 0.6;
        }
        return 2400 + 6300 * Math.Exp(-(t - Lift) / 0.38);
    }

    static bool Cut(double t) { return t >= Limit && t < Lift && ((t - Limit) % Bounce) / Bounce < 0.4; }

    static double Gas(double t)
    {
        if (t < Pull) return 0.35 + 0.65 * t / Pull;
        if (t < Lift) return Cut(t) ? 0.12 : 1;
        return 0.20;
    }

    public static float[] Make()
    {
        int n = (int)(End * Rate);
        double[] y = new double[n];
        Random r = new Random(20);
        double[] cyl = { 1.0, 0.80, 1.12, 0.88 };
        Band p0 = new Band(105, 0.9), p1 = new Band(210, 1.1), p2 = new Band(470, 1.7), p3 = new Band(960, 2.0), p4 = new Band(1950, 2.0), p5 = new Band(3300, 1.7);
        Band air = new Band(2700, 0.8), crack = new Band(1100, 0.6), boom = new Band(85, 1.0), hiss = new Band(5200, 0.7), rush = new Band(2600, 0.6);
        double cycle = 0, gas = 0.3, low = 0, hit = 1, popNow = 0, dc = 0, spool = Low > 4000 ? 0.7 : 0.12, turn = 0, wob = 0;
        int last = -1;
        bool was = false;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate, rpm = Rpm(t);
            bool cut = Cut(t);
            gas += (Gas(t) - gas) * 0.007;
            // The big cam lobe comes in hard, over a small rev range. That is the VTEC hit.
            double cam = Smooth(Cam - 60, Cam + 90, rpm) * Smooth(0.2, 0.6, gas);
            // The turbo is late, holds on through the limiter, and drops when the foot comes off.
            double want = t < Lift ? Smooth(2500, 6600, rpm) : 0;
            spool += (want - spool) * (want > spool ? 6.5 : 4.5) / Rate;

            cycle += rpm / 120 / Rate;
            double at = cycle * 4, f = at - Math.Floor(at);
            int bang = (int)(Math.Floor(at) % 4);
            if (bang != last)
            {
                last = bang;
                hit = cyl[bang] * (1 + (r.NextDouble() - 0.5) * 0.16);
                if (t > Lift + 0.16 && t < Lift + 0.72 && r.NextDouble() < 0.16) popNow = 0.8 + 0.7 * r.NextDouble();
            }
            // Every limiter cut throws one loud bang out of the exhaust.
            if (cut && !was) popNow = 1.25 + 0.35 * r.NextDouble();
            was = cut;

            double pulse = hit * (f < 0.04 ? f / 0.04 : Math.Exp(-(f - 0.04) * (6.0 + 3.5 * cam)));
            double noise = r.NextDouble() * 2 - 1;
            double x = pulse * (0.30 + 0.70 * gas) * (1 + 0.35 * spool);
            dc += (x - dc) * 0.002;
            x -= dc;
            double s = 0.85 * p0.Go(x) + 1.05 * p1.Go(x) + 1.30 * p2.Go(x) + (0.80 + 1.5 * cam) * p3.Go(x) + (0.30 + 2.0 * cam) * p4.Go(x) + (0.08 + 1.2 * cam) * p5.Go(x) + 0.25 * x;
            s += air.Go(noise * (0.3 + pulse)) * (0.06 + 0.24 * cam) * gas;
            double drive = 2.4 + 3.4 * cam + 1.2 * spool;
            s = Math.Tanh(drive * s + 0.12) - Math.Tanh(0.12);
            s *= (0.34 + 0.48 * cam + 0.18 * gas) * (0.40 + 0.60 * gas);
            popNow *= 0.9978;
            s += (crack.Go(noise) * 1.5 + boom.Go(noise) * 3.0) * popNow * 0.75;
            low += (s - low) * 0.62;

            // Turbo whistle: climbs with the boost. A second tone and some air keep it from sounding like a beep.
            wob += 2 * Math.PI * 31 / Rate;
            turn += 2 * Math.PI * (1900 + 6100 * spool + 45 * Math.Sin(wob)) / Rate;
            double whistle = (Math.Sin(turn) + 0.35 * Math.Sin(turn * 1.503)) * 0.17 * spool * spool;
            whistle += rush.Go(noise) * 0.16 * spool * spool * (t < Lift ? 1 : 0.3);

            // Blow-off: a hard "pshh" that breaks up into flutter.
            double off = t - Lift, dump = 0;
            if (off > 0)
            {
                double beat = 0.5 + 0.5 * Math.Cos(2 * Math.PI * (21 * off - 6 * off * off));
                double env = Smooth(0, 0.012, off) * Math.Exp(-off / 0.21);
                dump = (hiss.Go(noise) * 1.5 + rush.Go(noise) * 1.3) * env * (off < 0.10 ? 1 : 0.18 + 0.82 * beat * beat);
            }
            y[i] = (low + whistle + dump) * Smooth(0, 0.04, t) * (1 - Smooth(End - 0.6, End, t));
        }
        // Three short echoes, so it sounds like it is in a garage and not inside your head.
        int d1 = (int)(0.019 * Rate), d2 = (int)(0.037 * Rate), d3 = (int)(0.071 * Rate);
        double top = 0;
        double[] z = new double[n]; double flat = 0;
        for (int i = 0; i < n; i++)
        {
            flat += (y[i] - flat) * 0.004; // takes out the part that only pushes the speaker one way
            z[i] = Math.Tanh(1.15 * (y[i] - flat + (i >= d1 ? 0.20 * y[i - d1] : 0) + (i >= d2 ? 0.14 * y[i - d2] : 0) + (i >= d3 ? 0.08 * y[i - d3] : 0)));
            top = Math.Max(top, Math.Abs(z[i]));
        }
        float[] o = new float[n];
        for (int i = 0; i < n; i++) o[i] = (float)(z[i] / top * 0.24);
        return o;
    }

    public static void Save(string file)
    {
        float[] s = Make();
        using (BinaryWriter w = new BinaryWriter(File.Create(file)))
        {
            w.Write(new char[] { 'R', 'I', 'F', 'F' }); w.Write(36 + s.Length * 2); w.Write(new char[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new char[] { 'd', 'a', 't', 'a' }); w.Write(s.Length * 2);
            foreach (float v in s) w.Write((short)(v * 32767));
        }
    }
}
'@
$file = Join-Path $Out 'redline.wav'
[EngineSound]::Save($file)
[EngineSound]::OnlyLimiter()
[EngineSound]::Save((Join-Path $Out 'limiter.wav'))
"Saved limiter.wav and $file ($([math]::Round((Get-Item $file).Length / 1KB)) KB)"
