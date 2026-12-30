using System;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// Síntesis de las señales de audio.json (0.0.72), en C# puro y determinista: la misma señal da siempre las mismas
    /// muestras (el ruido sale de una semilla por identificador). Los tramos se suman en su instante con su envolvente,
    /// barrido y repeticiones; luego se aplica la banda (radio 300–3400 Hz o graves bajo 220 Hz) y se lleva el pico a la
    /// ganancia de la señal. Los lechos en bucle se escriben y se filtran en círculo, de modo que el final enlaza con
    /// el principio sin chasquido.
    /// </summary>
    public static class AudioSynth
    {
        public const int DefaultSampleRate = 22050;

        public const int MinSampleRate = 8000;

        /// <summary>Muestras de la señal a la frecuencia dada (mono, de −ganancia a +ganancia).</summary>
        public static float[] Render(AudioDefinition cue, int sampleRate = DefaultSampleRate)
        {
            if (cue == null) throw new ArgumentNullException(nameof(cue));
            if (sampleRate < MinSampleRate) sampleRate = MinSampleRate;
            int length = Math.Max(1, (int)Math.Round(cue.Duration * sampleRate));
            var buffer = new double[length];
            uint seed = Seed(cue.Id);
            double cursor = 0;
            for (int k = 0; k < cue.Segments.Count; k++)
            {
                AudioSegment s = cue.Segments[k];
                double start = s.At >= 0 ? s.At : cursor;
                cursor = start + s.Span;
                for (int r = 0; r < s.Repeat; r++)
                {
                    int at = (int)Math.Round((start + r * (s.Seconds + s.Gap)) * sampleRate);
                    seed = Segment(buffer, at, s, sampleRate, seed, cue.Loop);
                }
            }

            switch (cue.Band)
            {
                case AudioBand.Radio:
                    HighPass(buffer, 300, sampleRate, cue.Loop);
                    LowPass(buffer, 3400, sampleRate, cue.Loop);
                    break;
                case AudioBand.Low:
                    LowPass(buffer, 220, sampleRate, cue.Loop);
                    LowPass(buffer, 220, sampleRate, cue.Loop);
                    break;
            }

            double peak = 0;
            for (int i = 0; i < length; i++) peak = Math.Max(peak, Math.Abs(buffer[i]));
            double scale = peak > 0 ? cue.Gain / peak : 0;
            var data = new float[length];
            for (int i = 0; i < length; i++) data[i] = (float)(buffer[i] * scale);
            return data;
        }

        /// <summary>Raíz cuadrática media de unas muestras (para pruebas y medidas).</summary>
        public static double Rms(float[] data)
        {
            if (data == null || data.Length == 0) return 0;
            double sum = 0;
            for (int i = 0; i < data.Length; i++) sum += (double)data[i] * data[i];
            return Math.Sqrt(sum / data.Length);
        }

        /// <summary>Huella FNV-1a de las muestras (para comprobar el determinismo).</summary>
        public static ulong Hash(float[] data)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < data.Length; i++)
            {
                uint bits = (uint)BitConverter.SingleToInt32Bits(data[i]);
                for (int b = 0; b < 4; b++)
                {
                    h ^= (bits >> (8 * b)) & 0xFF;
                    h *= 1099511628211UL;
                }
            }

            return h;
        }

        private static uint Segment(double[] buffer, int at, AudioSegment s, int rate, uint seed, bool loop)
        {
            int n = Math.Max(1, (int)Math.Round(s.Seconds * rate));
            int attack = (int)Math.Round(s.Attack * rate);
            int release = (int)Math.Round(s.Release * rate);
            double f0 = Math.Max(1, s.Frequency), f1 = Math.Max(1, s.FrequencyEnd > 0 ? s.FrequencyEnd : s.Frequency);
            double ratio = f1 / f0;
            double phase = 0;
            int length = buffer.Length;
            for (int k = 0; k < n; k++)
            {
                int i = at + k;
                if (loop) i %= length;
                else if (i >= length) break;
                double env = 1;
                if (attack > 0) env = Math.Min(env, (k + 1.0) / attack);
                if (release > 0) env = Math.Min(env, (double)(n - k - 1) / release);
                if (env < 0) env = 0;
                double v;
                if (s.Wave == AudioWave.Noise)
                {
                    seed ^= seed << 13;
                    seed ^= seed >> 17;
                    seed ^= seed << 5;
                    v = seed / (double)uint.MaxValue * 2 - 1;
                }
                else
                {
                    double f = ratio == 1 ? f0 : f0 * Math.Pow(ratio, (double)k / n);
                    phase += 2 * Math.PI * f / rate;
                    v = Wave(s.Wave, phase, s.Overtone);
                }

                buffer[i] += s.Gain * env * v;
            }

            return seed;
        }

        private static double Wave(AudioWave wave, double phase, double overtone)
        {
            switch (wave)
            {
                case AudioWave.Square:
                    return Math.Sin(phase) >= 0 ? 1 : -1;
                case AudioWave.Triangle:
                    return 2 / Math.PI * Math.Asin(Math.Sin(phase));
                case AudioWave.Saw:
                {
                    double x = phase / (2 * Math.PI);
                    return 2 * (x - Math.Floor(x + 0.5));
                }

                default:
                    return (Math.Sin(phase) + overtone * Math.Sin(3 * phase)) / (1 + overtone);
            }
        }

        private static void LowPass(double[] x, double cutoff, int rate, bool circular)
        {
            double a = 1 - Math.Exp(-2 * Math.PI * cutoff / rate);
            double y = 0;
            if (circular)
            {
                for (int i = 0; i < x.Length; i++) y += a * (x[i] - y);
            }

            for (int i = 0; i < x.Length; i++)
            {
                y += a * (x[i] - y);
                x[i] = y;
            }
        }

        private static void HighPass(double[] x, double cutoff, int rate, bool circular)
        {
            double a = 1 - Math.Exp(-2 * Math.PI * cutoff / rate);
            double y = 0;
            if (circular)
            {
                for (int i = 0; i < x.Length; i++) y += a * (x[i] - y);
            }

            for (int i = 0; i < x.Length; i++)
            {
                y += a * (x[i] - y);
                x[i] -= y;
            }
        }

        private static uint Seed(string id)
        {
            uint h = 2166136261;
            for (int i = 0; i < id.Length; i++)
            {
                h ^= id[i];
                h *= 16777619;
            }

            return h == 0 ? 0x9E3779B9u : h;
        }
    }
}
