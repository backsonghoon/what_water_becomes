using UnityEngine;

namespace WhatWaterBecomes
{
    public sealed class LakeAudio : System.IDisposable
    {
        const int Rate = 24000;
        const float Tau = 2f * Mathf.PI;
        readonly AudioSource lake, movement;
        readonly AudioClip shore, rise, settle;
        double lastShift = -1;
        bool disposed;

        public bool Muted
        {
            get => disposed || !lake || lake.mute;
            set
            {
                if (disposed || Muted == value) return;
                ApplyMute(value);
#if UNITY_EDITOR || UNITY_STANDALONE
                if (!PCGameKit.AudioSettingsStore.SaveMuted(value))
                    Debug.LogWarning("Could not save the mute setting. It will apply for this session only.");
#endif
            }
        }

        void ApplyMute(bool muted)
        {
            if (lake) lake.mute = muted;
            if (movement) movement.mute = muted;
        }

        public LakeAudio(GameObject host)
        {
            shore = Render("Air and water", 0);
            rise = Render("Rising water", 1);
            settle = Render("Gathering water", -1);
            lake = Source(host, .041f);
            movement = Source(host, .29f);
#if UNITY_EDITOR || UNITY_STANDALONE
            ApplyMute(PCGameKit.AudioSettingsStore.LoadMuted());
#endif
            lake.loop = true;
            lake.clip = shore;
            lake.Play();
        }

        static AudioSource Source(GameObject host, float volume)
        {
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.volume = volume;
            return source;
        }

        public void Shift(bool toWeapon)
        {
            if (Muted || !movement) return;
            double now = AudioSettings.dspTime;
            float gap = (float)(now - lastShift);
            if (gap >= 0 && gap < .14f) return;
            // Let earlier tails ring out softly on quick reversals.
            movement.PlayOneShot(toWeapon ? rise : settle, Mathf.Clamp(gap * 1.4f, .3f, 1f));
            lastShift = now;
        }

        static AudioClip Render(string name, int direction)
        {
            bool loop = direction == 0;
            int channels = loop ? 2 : 1;
            int frames = loop ? Rate * 12 : Rate * 4 / 5;
            int overlap = loop ? Rate / 2 : 0;
            float[] data = new float[(frames + overlap) * channels];
            var random = new System.Random(2468 + direction);
            float Next() => (float)random.NextDouble();

            for (int c = 0; c < channels; c++)
            {
                float foam = 0, wash = 0, wind = 0, low = 0;
                int nextBubble = 0;
                for (int i = 0; i < frames + overlap; ++i)
                {
                    int index = i * channels + c;
                    float t = (float)i / frames;
                    float lift, swell;
                    if (loop)
                    {
                        lift = .25f;
                        swell = .5f + .32f * Mathf.Sin(Tau * 5 * t + c * .42f) + .18f * Mathf.Sin(Tau * 8 * t);
                        swell *= swell;
                    }
                    else
                    {
                        // The wave spreads at mid-transition. A tighter wash
                        // follows when the rim rushes back into the profile.
                        float spread = Bell(t,.435f,.435f);
                        float fold = Bell(t,.77f,.229f);
                        swell = .89f*spread + .81f*fold;
                        lift = .19f + .36f*spread + .1f*direction + .45f*fold;
                    }

                    // Successive low-pass stages provide separate bands for air, wash and foam.
                    foam += (.33f + .28f * lift) * (Next() * 2 - 1 - foam);
                    wash += (.07f + .14f * lift) * (foam - wash);
                    wind += .036f * (wash - wind);
                    low += .012f * (wind - low);
                    float air = (wind - low) * (loop ? .8f + .5f * swell : .83f);
                    float water = (wash - wind) * .43f + (foam - wash) * (.025f + .07f * lift);
                    data[index] += loop ? air + swell * water : swell * (air + 1.38f * water);

                    if (i < nextBubble) continue;
                    float density = loop ? 3 + 42 * swell : 90 + 410 * swell;
                    nextBubble = i + 1 + (int)((.1f + Next() * 1.8f) * Rate / density);
                    float size = Next();
                    if (loop)
                    {
                        float hz = (310 + 1400 * size * size) * (.65f + lift);
                        float gain = (.03f + .16f * Next()) * swell * (1 - .6f * size);
                        Bubble(data, index, channels, hz, gain);
                    }
                    else
                    {
                        // Dense, overlapping air pockets in the flow and a few fine bubbles in the tail.
                        float hz = (250 + 2150 * size * size) * (.76f + .46f * lift) + 870 * t * t;
                        float gain = (.033f + .093f * Next()) * swell * (1 - .4f * size);
                        StreamNoise(data, i, hz, gain, random);
                    }
                }
            }

            // Join the extra half second back into the head with an equal-power crossfade.
            for (int i = 0; i < overlap; i++)
            {
                float a = i * (.25f * Tau / overlap);
                for (int c = 0; c < channels; c++)
                {
                    int j = i * channels + c;
                    data[j] = data[j] * Mathf.Sin(a) + data[frames * channels + j] * Mathf.Cos(a);
                }
            }

            if (!loop)
            {
                int fade = Rate / 200;
                for (int i = 0; i < fade; i++)
                {
                    float f = (float)i / fade;
                    data[i] *= f;
                    data[frames - 1 - i] *= f;
                }
            }
            System.Array.Resize(ref data, frames * channels);
            float peak = .001f;
            foreach (float sample in data) peak = Mathf.Max(peak, Mathf.Abs(sample));
            for (int i = 0; i < data.Length; i++) data[i] *= .92f / peak;
            var clip = AudioClip.Create(name, frames, channels, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // Short, dispersive resonances with a soft attack and faster decay for smaller bubbles.
        static void Bubble(float[] data, int index, int stride, float hz, float gain)
        {
            float phase = 0, attack = 1;
            float decay = Mathf.Exp(-(90 + .09f * hz) / Rate);
            for (int i = index; i < data.Length && gain > .00005f; i += stride)
            {
                data[i] += Mathf.Sin(phase) * gain * (1 - attack);
                phase += Tau * hz / Rate;
                hz *= 1.00035f;
                gain *= decay;
                attack *= .965f;
            }
        }

        static float Bell(float t, float center, float width)
        {
            float x = (t - center) / width;
            float y = Mathf.Max(0, 1 - x * x);
            return y * y;
        }

        // A short burst of turbulence excites each damped air pocket.
        static void StreamNoise(float[] data, int index, float hz, float gain, System.Random random)
        {
            float damping = Mathf.Exp(-(135 + .15f * hz) / Rate);
            float c = Mathf.Cos(Tau * hz / Rate) * damping;
            float s = Mathf.Sin(Tau * hz / Rate) * damping;
            float x = 0, y = 0, pressure = gain;
            for (int i = index; i < data.Length && i < index + Rate / 32; ++i)
            {
                float drive = ((float)random.NextDouble() - .5f) * pressure;
                float next = c * x - s * y + drive;
                y = s * x + c * y;
                x = next;
                data[i] += y;
                pressure *= .975f;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (lake) { lake.Stop(); Object.Destroy(lake); }
            if (movement) { movement.Stop(); Object.Destroy(movement); }
            Object.Destroy(shore);
            Object.Destroy(rise);
            Object.Destroy(settle);
        }
    }
}
