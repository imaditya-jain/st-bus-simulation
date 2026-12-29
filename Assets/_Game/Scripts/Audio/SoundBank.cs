using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sound lookup. Get("bell") first loads Resources/Audio/bell: the real recordings cut by tools/make_sounds.py from
/// public-domain / CC0 / CC-BY field recordings (tools/sounds.json, CREDITS.md):
///   eng_merc_idle | low | mid | high   the player's bus engine, a Mercedes-Benz six-cylinder (engine_bank.json: each loop's rpm)
///   eng_merc_start, eng_merc_stop       starter and shut-down
///   horn_loop, bell, door_open, door_close, tick, tock, air_apply, air_release, air_purge, spring_on, spring_off
///   tyre_loop (coach on the highway), cabin_rattle (an Indian bus's body)
///   traffic_car | truck | auto | bike | tractor | bus   traffic engines; horn_car, horn_truck, horn_auto
/// Only what has no recording is generated here: gear_thunk, turbo_loop, ev_whine_loop, reverse_beep, wind_loop, rain_loop,
/// thunder, announce_chime, ambience_stand / crowd_babble, and the old engine_&lt;profile&gt;_&lt;layer&gt; stand-ins.
/// </summary>
public static class SoundBank
{
    const int Rate = 44100;
    static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { cache.Clear(); }

    public static AudioClip Get(string name)
    {
        if (cache.TryGetValue(name, out var c) && c != null) return c;
        c = Resources.Load<AudioClip>("Audio/" + name);
        if (c == null) c = Generate(name);
        cache[name] = c;
        return c;
    }

    static AudioClip Generate(string name)
    {
        switch (name)
        {
            case "engine_loop": return Engine();
            case "horn_loop": return Horn();
            case "bell": return Bell();
            case "door_open": return Door(true);
            case "door_close": return Door(false);
            case "gear_thunk": return Thunk();
            case "tick": return Tick(2300f);
            case "tock": return Tick(1700f);
            case "ambience_stand": return Babble();
            case "wind_loop": return LoopNoise(4f, 0.012f, 11);
            case "rain_loop": return LoopNoise(3f, 0.55f, 23);
            case "thunder": return Thunder();
            case "announce_chime": return Chime();
            case "horn_car": return Beep("horn_car", new[] { 420f, 530f }, 0.35f);
            case "horn_truck": return Beep("horn_truck", new[] { 250f, 315f, 500f }, 0.85f);
            case "horn_auto": return Beep("horn_auto", new[] { 880f, 1100f }, 0.18f);
            case "turbo_loop": return Turbo();
            case "ev_whine_loop": return EvWhine();
            case "air_apply": return Air("air_apply", 0.4f, 0.012f, 7f, 0.55f, 0.45f, 31);
            case "air_release": return Air("air_release", 1.0f, 0.004f, 4.2f, 0.85f, 0.95f, 32);
            case "air_purge": return Air("air_purge", 1.8f, 0.02f, 2.2f, 1.0f, 0.75f, 33);
            case "spring_on": return Spring(true);
            case "spring_off": return Spring(false);
            case "reverse_beep": return ReverseBeep();
            case "tyre_loop": return LoopNoise(3f, 0.05f, 41);
            case "crowd_babble": return Babble();
            default:
                if (name.StartsWith("engine_")) return EngineLayer(name);
                Debug.LogWarning("SoundBank: unknown sound " + name); return Tick(1000f);
        }
    }

    static AudioClip Make(string name, float[] data, bool loop = false)
    {
        var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // ---------------------------------------------------------------- tonal

    /// <summary>
    /// Diesel idle at about 800 rpm, six cylinders: 40 firing pulses a second. Each pulse is a low thump plus a short
    /// burst of clatter, with slightly different strength so it sounds mechanical, not like a buzzer. A low-pass filter
    /// takes the harsh top off. Exactly 2 seconds = 80 pulses, so it loops without a click. Pitch follows rpm in play.
    /// </summary>
    static AudioClip Engine()
    {
        var rnd = new System.Random(8);
        int n = Rate * 2;
        var d = new float[n];
        const int pulses = 80;
        for (int k = 0; k < pulses; k++)
        {
            int start = k * n / pulses;
            float amp = 0.75f + 0.25f * (float)rnd.NextDouble();
            float clatter = 0.18f + 0.12f * (float)rnd.NextDouble();
            for (int i = 0; i < Rate / 25 && start + i < n; i++)
            {
                float t = i / (float)Rate;
                float thump = Mathf.Sin(2f * Mathf.PI * 58f * t) * Mathf.Exp(-t * 55f);
                float body = Mathf.Sin(2f * Mathf.PI * 118f * t) * Mathf.Exp(-t * 90f) * 0.45f;
                float tick = ((float)rnd.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 380f) * clatter;
                d[start + i] += (thump + body + tick) * amp;
            }
        }
        // a low rumble underneath (20 Hz = 40 whole cycles per loop), then a one-pole low-pass (about 1.2 kHz)
        for (int i = 0; i < n; i++) d[i] += Mathf.Sin(2f * Mathf.PI * 20f * i / Rate) * 0.12f;
        float y = 0f;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++)
            {
                y += 0.16f * (d[i] - y);
                if (pass == 1) d[i] = y;                 // the second pass starts with the filter settled: no click at the seam
            }
        float peak = 0.001f;
        foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
        for (int i = 0; i < n; i++) d[i] = d[i] / peak * 0.8f;
        return Make("engine_loop", d);
    }

    /// <summary>Two-tone air horn (310 + 390 Hz, whole numbers so the 1 s loop is seamless), slight vibrato, soft saturation.</summary>
    static AudioClip Horn()
    {
        var d = new float[Rate];
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float vib = 1f + 0.004f * Mathf.Sin(2f * Mathf.PI * 6f * t);
            float s = Mathf.Sin(2f * Mathf.PI * 310f * t * vib) + 0.8f * Mathf.Sin(2f * Mathf.PI * 390f * t * vib)
                    + 0.25f * Mathf.Sin(2f * Mathf.PI * 620f * t) + 0.15f * Mathf.Sin(2f * Mathf.PI * 780f * t);
            d[i] = (float)System.Math.Tanh(s * 0.9f) * 0.55f;
        }
        return Make("horn_loop", d);
    }

    /// <summary>Conductor's bell: two sharp strikes, bell-like inharmonic partials.</summary>
    static AudioClip Bell()
    {
        var d = new float[Mathf.RoundToInt(Rate * 1.0f)];
        foreach (float start in new[] { 0f, 0.28f })
        {
            int s0 = Mathf.RoundToInt(start * Rate);
            for (int i = s0; i < d.Length; i++)
            {
                float t = (i - s0) / (float)Rate;
                float v = Mathf.Sin(2f * Mathf.PI * 1500f * t) * Mathf.Exp(-t * 7f)
                        + 0.5f * Mathf.Sin(2f * Mathf.PI * 1500f * 2.76f * t) * Mathf.Exp(-t * 11f)
                        + 0.25f * Mathf.Sin(2f * Mathf.PI * 1500f * 5.4f * t) * Mathf.Exp(-t * 16f);
                d[i] += v * 0.35f;
            }
        }
        return Make("bell", d);
    }

    /// <summary>Two-note station chime (ding-dong) played before announcements.</summary>
    static AudioClip Chime()
    {
        var d = new float[Mathf.RoundToInt(Rate * 1.3f)];
        float[] freqs = { 659f, 523f };
        for (int n = 0; n < 2; n++)
        {
            int s0 = Mathf.RoundToInt(n * 0.5f * Rate);
            for (int i = s0; i < d.Length; i++)
            {
                float t = (i - s0) / (float)Rate;
                float v = (Mathf.Sin(2f * Mathf.PI * freqs[n] * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * freqs[n] * 2f * t)) * Mathf.Exp(-t * 4.5f);
                d[i] += v * 0.3f;
            }
        }
        return Make("announce_chime", d);
    }

    static AudioClip Thunk()
    {
        var d = new float[Mathf.RoundToInt(Rate * 0.25f)];
        float phase = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float f = Mathf.Lerp(80f, 40f, t / 0.25f);
            phase += 2f * Mathf.PI * f / Rate;
            d[i] = Mathf.Sin(phase) * Mathf.Exp(-t * 16f) * 0.8f;
        }
        return Make("gear_thunk", d);
    }

    static AudioClip Tick(float freq)
    {
        var rnd = new System.Random((int)freq);
        var d = new float[Mathf.RoundToInt(Rate * 0.05f)];
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float v = Mathf.Sin(2f * Mathf.PI * freq * t) * Mathf.Exp(-t * 140f)
                    + ((float)rnd.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 400f) * 0.4f;
            d[i] = v * 0.45f;
        }
        return Make("tick", d);
    }

    /// <summary>Pneumatic door: a hiss and a soft thunk (thunk at the end when opening, at the start when closing).</summary>
    static AudioClip Door(bool open)
    {
        var rnd = new System.Random(open ? 3 : 4);
        int n = Mathf.RoundToInt(Rate * 0.8f);
        var d = new float[n];
        float lp = 0f, hp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float noise = (float)rnd.NextDouble() * 2f - 1f;
            lp += 0.35f * (noise - lp);
            hp = lp - hp * 0.6f;                      // crude band-pass hiss
            float env = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 4.5f);
            d[i] = hp * env * 0.5f;
        }
        float thunkAt = open ? 0.55f : 0.02f;
        int s0 = Mathf.RoundToInt(thunkAt * Rate);
        for (int i = s0; i < n; i++)
        {
            float t = (i - s0) / (float)Rate;
            d[i] += Mathf.Sin(2f * Mathf.PI * 95f * t) * Mathf.Exp(-t * 22f) * 0.7f;
        }
        return Make(open ? "door_open" : "door_close", d);
    }


    /// <summary>Short horn blast: a few steady tones with a quick attack and release.</summary>
    static AudioClip Beep(string name, float[] freqs, float seconds)
    {
        var d = new float[Mathf.RoundToInt(Rate * seconds)];
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate, s = 0f;
            foreach (var f in freqs) s += Mathf.Sin(2f * Mathf.PI * f * t);
            float env = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((seconds - t) / 0.06f);
            d[i] = Mathf.Clamp(s / freqs.Length * 0.9f, -0.9f, 0.9f) * env * 0.6f;
        }
        return Make(name, d);
    }

    // ---------------------------------------------------------------- engines (rpm layers) and air system

    /// <summary>Layer rpm (the pitch-1 rpm of each loop) used by BusAudio to cross-fade and pitch the layers.</summary>
    public static readonly float[] LayerRpm = { 650f, 1300f, 2100f };

    /// <summary>
    /// One rpm layer of a six-cylinder four-stroke diesel: per engine cycle (two turns) six firing pulses, each a low thump,
    /// a body resonance and an injector / valve clatter, with a fixed per-cylinder pattern (the uneven beat that makes a
    /// diesel sound like one) plus small random variation, and the firing-frequency harmonics of the exhaust. The loop holds
    /// whole engine cycles so it repeats without a click. Profiles: front (ordinary Lalpari / Hirkani, front engine, rattly),
    /// rear (Shivshahi / sleeper, rear engine, smoother), volvo (Shivneri, big 6-cylinder, deep and smooth).
    /// </summary>
    /// <summary>Each bus's engine: depth, clatter, pitch, how muffled, odd-harmonic bark, low rumble, turbo whistle.</summary>
    public struct EngineVoice { public float deep, rough, pitch, lp, odd, rumble, turbo; }

    public static EngineVoice Voice(string busId)
    {
        switch (busId)
        {
            case "hirkani": return new EngineVoice { deep = 0.62f, rough = 0.70f, pitch = 1.12f, lp = 0.125f, odd = 0.35f, rumble = 0.08f, turbo = 0.06f };     // Tata, front: higher and smoother
            case "shivshahi": return new EngineVoice { deep = 0.78f, rough = 0.45f, pitch = 0.95f, lp = 0.085f, odd = 0.25f, rumble = 0.12f, turbo = 0.09f };  // rear engine: muffled from the cab
            case "shayanyaan": return new EngineVoice { deep = 0.90f, rough = 0.40f, pitch = 0.86f, lp = 0.080f, odd = 0.20f, rumble = 0.17f, turbo = 0.10f }; // heavy sleeper: deep, slow
            case "shivneri": case "volvo": return new EngineVoice { deep = 1.00f, rough = 0.22f, pitch = 0.80f, lp = 0.070f, odd = 0.15f, rumble = 0.20f, turbo = 0.18f }; // Volvo-type 11 litre
            case "rear": return Voice("shivshahi");
            default: return new EngineVoice { deep = 0.55f, rough = 0.95f, pitch = 1.00f, lp = 0.110f, odd = 0.60f, rumble = 0.10f, turbo = 0.04f };        // Lalpari: Leyland front engine, open exhaust
        }
    }

    static AudioClip EngineLayer(string name)
    {
        var parts = name.Split('_');
        string profile = parts.Length > 1 ? parts[1] : "lalpari";
        int layer = parts.Length > 2 ? System.Array.IndexOf(new[] { "idle", "mid", "high" }, parts[2]) : 0;
        if (layer < 0) layer = 0;
        float rpm = LayerRpm[layer];
        var voice = Voice(profile);
        float deep = voice.deep, rough = voice.rough;
        var rnd = new System.Random(name.GetHashCode());
        const int cyl = 6;
        float cycle = 120f / rpm;                                    // seconds per engine cycle
        int cycles = Mathf.Max(4, Mathf.RoundToInt(1.6f / cycle));
        int n = Mathf.RoundToInt(cycles * cycle * Rate);
        int pulses = cycles * cyl;
        float fire = pulses / (n / (float)Rate);                     // exact firing frequency of the loop
        var d = new float[n];
        var cylAmp = new float[cyl]; var cylTone = new float[cyl];
        for (int c = 0; c < cyl; c++) { cylAmp[c] = 0.8f + 0.3f * (float)rnd.NextDouble(); cylTone[c] = 0.92f + 0.16f * (float)rnd.NextDouble(); }
        float thumpF = Mathf.Lerp(62f, 42f, deep) * (1f + layer * 0.35f) * voice.pitch, bodyF = Mathf.Lerp(150f, 105f, deep) * (1f + layer * 0.25f) * voice.pitch;
        int len = Mathf.Min(Rate / 18, Mathf.RoundToInt(Rate / fire * 2.2f));
        for (int k = 0; k < pulses; k++)
        {
            int c = k % cyl;
            int start = (int)((long)k * n / pulses);
            float amp = cylAmp[c] * (0.9f + 0.2f * (float)rnd.NextDouble());
            float clatter = rough * (0.10f + 0.12f * (float)rnd.NextDouble()) * (1f + layer * 0.4f);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate;
                float v = Mathf.Sin(2f * Mathf.PI * thumpF * cylTone[c] * t) * Mathf.Exp(-t * (48f + layer * 30f))
                        + 0.5f * Mathf.Sin(2f * Mathf.PI * bodyF * cylTone[c] * t) * Mathf.Exp(-t * (85f + layer * 40f))
                        + ((float)rnd.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 420f) * clatter;
                d[(start + i) % n] += v * amp;
            }
        }
        // exhaust note: harmonics of the firing frequency (whole cycles per loop)
        for (int h = 1; h <= 6; h++)
        {
            float a = 0.22f * deep / h * (h == 1 ? 1.2f : 1f) * (h % 2 == 1 ? 1f + voice.odd : 1f - voice.odd * 0.5f), ph = (float)rnd.NextDouble() * 6.28f;
            for (int i = 0; i < n; i++) d[i] += a * Mathf.Sin(2f * Mathf.PI * fire * h * i / Rate + ph);
        }
        // half-order rumble (once per crank turn) for the big engines
        for (int i = 0; i < n; i++) d[i] += voice.rumble * Mathf.Sin(2f * Mathf.PI * (fire / 3f) * i / Rate);
        float lpA = voice.lp * (1f + layer * 0.45f);
        float y = 0f;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++) { y += lpA * (d[i] - y); if (pass == 1) d[i] = y; }
        Normalise(d, 0.8f);
        return Make(name, d);
    }

    static void Normalise(float[] d, float to)
    {
        float peak = 0.0001f;
        foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
        for (int i = 0; i < d.Length; i++) d[i] = d[i] / peak * to;
    }

    /// <summary>Turbocharger whistle: a 1.6 kHz tone with a little rotor noise; BusAudio sets pitch and level by boost.</summary>
    static AudioClip Turbo()
    {
        var rnd = new System.Random(51);
        var d = new float[Rate];
        float y = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            y += 0.3f * (((float)rnd.NextDouble() * 2f - 1f) - y);
            d[i] = 0.5f * Mathf.Sin(2f * Mathf.PI * 1600f * t) + 0.2f * Mathf.Sin(2f * Mathf.PI * 3200f * t) + 0.25f * y;
        }
        Normalise(d, 0.5f);
        return Make("turbo_loop", d);
    }

    /// <summary>Electric bus: inverter whine (two tones) and a low motor hum; the pitch follows the road speed.</summary>
    static AudioClip EvWhine()
    {
        var d = new float[Rate];
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            d[i] = 0.45f * Mathf.Sin(2f * Mathf.PI * 700f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 1400f * t) + 0.18f * Mathf.Sin(2f * Mathf.PI * 2100f * t)
                 + 0.35f * Mathf.Sin(2f * Mathf.PI * 100f * t);
        }
        Normalise(d, 0.5f);
        return Make("ev_whine_loop", d);
    }

    /// <summary>
    /// Compressed air: a burst of band-limited noise. attack (s), decay rate, brightness (0 dull .. 1 sharp hiss), level.
    /// air_apply is the short hiss of the brake valve, air_release the loud "pssht" when the pedal is let go at a stop,
    /// air_purge the air dryer blowing off once the compressor's governor cuts out.
    /// </summary>
    static AudioClip Air(string name, float seconds, float attack, float decay, float bright, float level, int seed)
    {
        var rnd = new System.Random(seed);
        int n = Mathf.RoundToInt(seconds * Rate);
        var d = new float[n];
        float lp1 = 0f, lp2 = 0f;
        float a1 = Mathf.Lerp(0.35f, 0.9f, bright), a2 = Mathf.Lerp(0.02f, 0.06f, bright);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float x = (float)rnd.NextDouble() * 2f - 1f;
            lp1 += a1 * (x - lp1); lp2 += a2 * (x - lp2);
            float hiss = lp1 - lp2;                                   // band-pass: no rumble, softened top
            float env = Mathf.Clamp01(t / attack) * Mathf.Exp(-t * decay) * (1f + 0.15f * Mathf.Sin(t * 70f));
            d[i] = hiss * env;
        }
        Normalise(d, level);
        return Make(name, d);
    }

    /// <summary>Spring (parking) brake: a click and a hiss when it goes on (air let out), a hiss when it is released.</summary>
    static AudioClip Spring(bool on)
    {
        var a = Air(on ? "spring_on" : "spring_off", on ? 0.9f : 0.7f, 0.01f, on ? 3.5f : 5f, 0.7f, 0.6f, on ? 34 : 35);
        var d = new float[a.samples];
        a.GetData(d, 0);
        if (on)
            for (int i = 0; i < Rate / 8 && i < d.Length; i++) { float t = i / (float)Rate; d[i] += Mathf.Sin(2f * Mathf.PI * 140f * t) * Mathf.Exp(-t * 60f) * 0.6f; }
        return Make(on ? "spring_on" : "spring_off", d);
    }

    /// <summary>Reversing alarm: 0.35 s beep at 1.05 kHz in every second (loops).</summary>
    static AudioClip ReverseBeep()
    {
        var d = new float[Rate];
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float env = t < 0.35f ? Mathf.Clamp01(t / 0.01f) * Mathf.Clamp01((0.35f - t) / 0.02f) : 0f;
            d[i] = (Mathf.Sin(2f * Mathf.PI * 1050f * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * 2100f * t)) * env * 0.5f;
        }
        return Make("reverse_beep", d);
    }

    /// <summary>
    /// The murmur of a crowd at a bus stand: sixteen synthetic voices (a glottal pulse train through two formant resonators
    /// whose vowels change every syllable, words in bursts with pauses) at different distances, under a low-passed bed.
    /// 6 s, the end cross-faded into the start.
    /// </summary>
    static AudioClip Babble()
    {
        var rnd = new System.Random(61);
        int n = Rate * 6, fade = Rate / 2;
        var buf = new float[n + fade];
        float[] F1 = { 730f, 530f, 270f, 570f, 300f, 660f }, F2 = { 1090f, 1840f, 2290f, 840f, 870f, 1720f };
        for (int v = 0; v < 16; v++)
        {
            float f0 = (v % 3 == 0 ? 210f : 120f) * (0.85f + 0.3f * (float)rnd.NextDouble());
            float gain = 0.25f + 0.75f * (float)rnd.NextDouble();
            float phase = 0f, f1 = F1[0], f2 = F2[0];
            float y1 = 0f, y1b = 0f, y2 = 0f, y2b = 0f;
            int syl = 0, nextSyl = 0; float talk = 1f;
            for (int i = 0; i < buf.Length; i++)
            {
                if (i >= nextSyl)
                {
                    int vow = rnd.Next(F1.Length);
                    f1 = F1[vow] * (f0 > 180f ? 1.15f : 1f); f2 = F2[vow] * (f0 > 180f ? 1.15f : 1f);
                    nextSyl = i + Rate / 6 + rnd.Next(Rate / 10);
                    if (++syl % 5 == 0) talk = rnd.NextDouble() < 0.35 ? 0f : 1f;   // pauses between phrases
                }
                phase += f0 * (1f + 0.04f * Mathf.Sin(i * 0.0004f + v)) / Rate;
                float src = (phase % 1f) < 0.1f ? 1f : -0.11f;                      // glottal pulses
                // two resonators (two-pole band-pass)
                float r = 0.985f;
                float c1 = 2f * r * Mathf.Cos(2f * Mathf.PI * f1 / Rate), c2 = 2f * r * Mathf.Cos(2f * Mathf.PI * f2 / Rate);
                float o1 = src + c1 * y1 - r * r * y1b; y1b = y1; y1 = o1;
                float o2 = src + c2 * y2 - r * r * y2b; y2b = y2; y2 = o2;
                float env = talk * (0.6f + 0.4f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((nextSyl - i) / (Rate / 6f))));
                buf[i] += (o1 * 0.6f + o2 * 0.3f) * env * gain * 0.004f;
            }
        }
        // distance: soften the whole thing, add a low bed of noise
        float lp = 0f, bed = 0f;
        for (int i = 0; i < buf.Length; i++)
        {
            lp += 0.35f * (buf[i] - lp);
            bed += 0.02f * (((float)rnd.NextDouble() * 2f - 1f) - bed);
            buf[i] = lp + bed * 0.35f;
        }
        var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = buf[i];
        for (int i = 0; i < fade; i++) { float w = i / (float)fade * Mathf.PI * 0.5f; d[i] = buf[i] * Mathf.Sin(w) + buf[n + i] * Mathf.Cos(w); }
        Normalise(d, 0.7f);
        return Make("crowd_babble", d);
    }

    // ---------------------------------------------------------------- noise loops

    /// <summary>Seamless low-passed noise loop (end cross-faded into the start).</summary>
    static AudioClip LoopNoise(float seconds, float lowpass, int seed, Func<float, float> modulate = null)
    {
        var rnd = new System.Random(seed);
        int n = Mathf.RoundToInt(seconds * Rate), fade = Rate / 2;
        var buf = new float[n + fade];
        float y = 0f;
        for (int i = 0; i < buf.Length; i++)
        {
            y += lowpass * (((float)rnd.NextDouble() * 2f - 1f) - y);
            buf[i] = y;
        }
        var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = buf[i];
        for (int i = 0; i < fade; i++)
        {
            float w = i / (float)fade * Mathf.PI * 0.5f;
            d[i] = buf[i] * Mathf.Sin(w) + buf[n + i] * Mathf.Cos(w);
        }
        float peak = 0.0001f;
        foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
        for (int i = 0; i < n; i++)
        {
            float m = modulate != null ? modulate(i / (float)n) : 1f;
            d[i] = d[i] / peak * 0.6f * m;
        }
        return Make("noise", d);
    }

    /// <summary>A rumble that swells and dies away over about four seconds.</summary>
    static AudioClip Thunder()
    {
        var rnd = new System.Random(77);
        var d = new float[Mathf.RoundToInt(Rate * 4f)];
        float y = 0f, y2 = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            y += 0.02f * (((float)rnd.NextDouble() * 2f - 1f) - y);
            y2 += 0.08f * (y - y2);
            float env = Mathf.Clamp01(t / 0.15f) * Mathf.Exp(-t * 1.1f) * (0.7f + 0.3f * Mathf.Sin(t * 9f));
            d[i] = Mathf.Clamp(y2 * 14f * env, -0.9f, 0.9f);
        }
        return Make("thunder", d);
    }

    /// <summary>Crowd-like murmur: low-passed noise with slow irregular swells. Whole cycles per loop, so it loops cleanly.</summary>
    static AudioClip Murmur()
    {
        return LoopNoise(4f, 0.05f, 5, u => 0.65f + 0.2f * Mathf.Sin(2f * Mathf.PI * 2f * u) + 0.15f * Mathf.Sin(2f * Mathf.PI * 5f * u + 1f));
    }
}
