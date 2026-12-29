using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Step 2 of the sound pipeline (tools/fetch_sounds.py -> SoundDecode -> tools/make_sounds.py): Unity's own audio importer
/// decodes every recording in Staging/Sounds/src (mp3, ogg, wav) into a 16-bit mono WAV in Staging/Sounds/wav, and writes
/// two spectrograms of it to Staging/Sounds/ana for choosing what to cut:
///   &lt;key&gt;.lo.f32  0-500 Hz at 1.35 Hz resolution every 0.1 s: the engine orders (a six-cylinder fires at rpm / 20 Hz)
///   &lt;key&gt;.hi.f32  0-11 kHz every 0.05 s: horns, hiss, voices, turbo whistle
///   &lt;key&gt;.json    sizes of both, plus the level every 0.1 s
/// (32-bit floats, decibels, frame after frame). tools/make_sounds.py analyse draws them as pictures in Logs/sounds.
/// Run: Unity -batchmode -nographics -quit -projectPath . -executeMethod SoundDecode.Run -logFile Logs/sound_decode.log
/// </summary>
public static class SoundDecode
{
    const string Src = "Staging/Sounds/src", Wav = "Staging/Sounds/wav", Ana = "Staging/Sounds/ana";
    const string Tmp = "Assets/_Game/Audio/_Decode";

    public static void Run()
    {
        Directory.CreateDirectory(Wav);
        Directory.CreateDirectory(Ana);
        if (!Directory.Exists(Src)) { Debug.LogError("SOUND: no " + Src + " (run tools/fetch_sounds.py first)"); return; }
        Directory.CreateDirectory(Tmp);
        int done = 0, skipped = 0;
        var files = Directory.GetFiles(Src);
        Array.Sort(files, StringComparer.Ordinal);
        try
        {
            foreach (var f in files)
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".mp3" && ext != ".ogg" && ext != ".wav" && ext != ".aif" && ext != ".aiff") continue;
                string key = Path.GetFileNameWithoutExtension(f);
                string outWav = Path.Combine(Wav, key + ".wav");
                if (File.Exists(outWav) && File.GetLastWriteTimeUtc(outWav) >= File.GetLastWriteTimeUtc(f) && File.Exists(Path.Combine(Ana, key + ".json"))) { skipped++; continue; }
                if (Decode(f, key, outWav)) done++;
            }
        }
        finally
        {
            AssetDatabase.DeleteAsset(Tmp);
            AssetDatabase.Refresh();
        }
        Debug.Log($"SOUND: decoded {done}, up to date {skipped}");
    }

    static bool Decode(string file, string key, string outWav)
    {
        string asset = $"{Tmp}/{key}{Path.GetExtension(file).ToLowerInvariant()}";
        File.Copy(file, asset, true);
        AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
        var ai = AssetImporter.GetAtPath(asset) as AudioImporter;
        if (ai == null) { Debug.LogError("SOUND: cannot import " + file); return false; }
        ai.forceToMono = true;
        ai.loadInBackground = false;
        var st = ai.defaultSampleSettings;
        st.loadType = AudioClipLoadType.DecompressOnLoad;
        st.compressionFormat = AudioCompressionFormat.PCM;
        st.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
        st.preloadAudioData = true;
        ai.defaultSampleSettings = st;
        ai.SaveAndReimport();
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(asset);
        if (clip == null) { Debug.LogError("SOUND: no clip from " + file); return false; }
        clip.LoadAudioData();
        var data = new float[clip.samples * clip.channels];
        if (!clip.GetData(data, 0)) { Debug.LogError("SOUND: GetData failed for " + file); return false; }
        var mono = data;
        if (clip.channels > 1)
        {
            mono = new float[clip.samples];
            for (int i = 0; i < clip.samples; i++)
            {
                float s = 0f;
                for (int c = 0; c < clip.channels; c++) s += data[i * clip.channels + c];
                mono[i] = s / clip.channels;
            }
        }
        WriteWav(outWav, mono, clip.frequency);
        Analyse(key, mono, clip.frequency);
        Debug.Log($"SOUND: {key} {clip.frequency} Hz, {clip.channels} ch, {mono.Length / (float)clip.frequency:0.0} s");
        AssetDatabase.DeleteAsset(asset);
        return true;
    }

    public static void WriteWav(string path, float[] s, int rate)
    {
        using (var bw = new BinaryWriter(File.Create(path)))
        {
            int bytes = s.Length * 2;
            bw.Write(new[] { 'R', 'I', 'F', 'F' }); bw.Write(36 + bytes); bw.Write(new[] { 'W', 'A', 'V', 'E' });
            bw.Write(new[] { 'f', 'm', 't', ' ' }); bw.Write(16); bw.Write((short)1); bw.Write((short)1);
            bw.Write(rate); bw.Write(rate * 2); bw.Write((short)2); bw.Write((short)16);
            bw.Write(new[] { 'd', 'a', 't', 'a' }); bw.Write(bytes);
            foreach (var v in s) bw.Write((short)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 32767f));
        }
    }

    // ------------------------------------------------------------------ analysis

    static void Analyse(string key, float[] x, int rate)
    {
        // low band: decimate to about 2.7 kHz, 2048-point frames (1.35 Hz bins) every 0.1 s, keep 0-500 Hz
        int dLo = Mathf.Max(1, Mathf.RoundToInt(rate / 2756f));
        var lo = Decimate(x, dLo, rate);
        float rLo = rate / (float)dLo;
        var loSpec = Spectrogram(lo, 2048, Mathf.RoundToInt(rLo * 0.1f), Mathf.CeilToInt(500f / (rLo / 2048f)), out int loFrames, out int loBins);
        File.WriteAllBytes(Path.Combine(Ana, key + ".lo.f32"), ToBytes(loSpec));
        // high band: decimate to about 22 kHz, 1024-point frames every 0.05 s, the whole band
        int dHi = Mathf.Max(1, Mathf.RoundToInt(rate / 22050f));
        var hi = dHi > 1 ? Decimate(x, dHi, rate) : x;
        float rHi = rate / (float)dHi;
        var hiSpec = Spectrogram(hi, 1024, Mathf.RoundToInt(rHi * 0.05f), 512, out int hiFrames, out int hiBins);
        File.WriteAllBytes(Path.Combine(Ana, key + ".hi.f32"), ToBytes(hiSpec));
        // level every 0.1 s (dBFS)
        int step = Mathf.RoundToInt(rate * 0.1f);
        var rms = new System.Text.StringBuilder();
        for (int i = 0; i + step <= x.Length; i += step)
        {
            double e = 0; for (int k = 0; k < step; k++) e += x[i + k] * (double)x[i + k];
            if (rms.Length > 0) rms.Append(',');
            rms.Append((10.0 * Math.Log10(e / step + 1e-12)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        }
        string Fmt(float v) => v.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture);
        File.WriteAllText(Path.Combine(Ana, key + ".json"),
            "{" + $"\"rate\":{rate},\"seconds\":{Fmt(x.Length / (float)rate)}," +
            $"\"lo\":{{\"frames\":{loFrames},\"bins\":{loBins},\"hz_per_bin\":{Fmt(rLo / 2048f)},\"hop\":{Fmt(Mathf.RoundToInt(rLo * 0.1f) / rLo)},\"window\":{Fmt(2048f / rLo)}}}," +
            $"\"hi\":{{\"frames\":{hiFrames},\"bins\":{hiBins},\"hz_per_bin\":{Fmt(rHi / 1024f)},\"hop\":{Fmt(Mathf.RoundToInt(rHi * 0.05f) / rHi)},\"window\":{Fmt(1024f / rHi)}}}," +
            "\"rms\":[" + rms + "]}");
    }

    static byte[] ToBytes(float[] a) { var b = new byte[a.Length * 4]; Buffer.BlockCopy(a, 0, b, 0, b.Length); return b; }

    /// <summary>Windowed-sinc low-pass at 0.45 of the new rate, then every factor-th sample.</summary>
    static float[] Decimate(float[] x, int factor, int rate)
    {
        if (factor <= 1) return x;
        int taps = 16 * factor + 1, half = taps / 2;
        var h = new float[taps];
        float fc = 0.45f / factor, sum = 0f;
        for (int i = 0; i < taps; i++)
        {
            int n = i - half;
            float sinc = n == 0 ? 2f * fc : Mathf.Sin(2f * Mathf.PI * fc * n) / (Mathf.PI * n);
            float w = 0.42f - 0.5f * Mathf.Cos(2f * Mathf.PI * i / (taps - 1)) + 0.08f * Mathf.Cos(4f * Mathf.PI * i / (taps - 1));
            h[i] = sinc * w; sum += h[i];
        }
        for (int i = 0; i < taps; i++) h[i] /= sum;
        var y = new float[x.Length / factor];
        for (int j = 0; j < y.Length; j++)
        {
            int c = j * factor; double acc = 0;
            for (int i = 0; i < taps; i++) { int k = c + i - half; if (k >= 0 && k < x.Length) acc += x[k] * h[i]; }
            y[j] = (float)acc;
        }
        return y;
    }

    /// <summary>Hann-windowed magnitude spectra in dB (re full scale), keepBins lowest bins of each frame.</summary>
    static float[] Spectrogram(float[] x, int n, int hop, int keepBins, out int frames, out int bins)
    {
        bins = Mathf.Min(keepBins, n / 2);
        frames = x.Length < n ? 0 : 1 + (x.Length - n) / hop;
        var outp = new float[frames * bins];
        var re = new float[n]; var im = new float[n]; var win = new float[n];
        for (int i = 0; i < n; i++) win[i] = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * i / (n - 1));
        float norm = 2f / (n * 0.5f);
        for (int f = 0; f < frames; f++)
        {
            int o = f * hop;
            for (int i = 0; i < n; i++) { re[i] = x[o + i] * win[i]; im[i] = 0f; }
            Fft(re, im);
            for (int b = 0; b < bins; b++)
            {
                float m = Mathf.Sqrt(re[b] * re[b] + im[b] * im[b]) * norm;
                outp[f * bins + b] = 20f * Mathf.Log10(m + 1e-9f);
            }
        }
        return outp;
    }

    /// <summary>In-place iterative radix-2 FFT (n a power of two).</summary>
    static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2.0 * Math.PI / len;
            float wr = (float)Math.Cos(ang), wi = (float)Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1f, ci = 0f;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + len / 2;
                    float tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti; re[a] += tr; im[a] += ti;
                    float ncr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = ncr;
                }
            }
        }
    }
}
