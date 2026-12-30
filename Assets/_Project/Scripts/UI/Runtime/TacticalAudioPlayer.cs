using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine;

namespace Retaguardia.UI
{
    /// <summary>
    /// Reproductor de la red de audio táctica (0.0.72; sustituye al de las señales de alerta de 0.0.53). Una fuente 2D por
    /// canal para las señales sueltas y una en bucle por lecho de ambiente. Cada clip se sintetiza una sola vez con
    /// <see cref="AudioSynth"/> al sonar por primera vez. Cada cuadro copia del <see cref="AudioDirector"/> lo que suena,
    /// la ganancia de cada canal (volumen del ajuste por su atenuación) y la de cada lecho; no decide nada.
    /// </summary>
    internal sealed class TacticalAudioPlayer
    {
        private readonly AudioDirector _director;
        private readonly AudioSource[] _buses;
        private readonly AudioSource[] _beds;
        private readonly AudioClip[] _clips;

        public TacticalAudioPlayer(GameObject host, AudioDirector director)
        {
            _director = director;
            AudioCatalog catalog = director.Catalog;
            _clips = new AudioClip[catalog.Cues.Count];
            _buses = new AudioSource[catalog.Buses.Count];
            for (int b = 0; b < _buses.Length; b++) _buses[b] = Source(host, false);
            _beds = new AudioSource[catalog.Ambients.Count];
            for (int a = 0; a < _beds.Length; a++)
            {
                AudioSource source = Source(host, true);
                source.clip = Clip(catalog.Ambients[a].CueIndex);
                source.volume = 0f;
                _beds[a] = source;
            }
        }

        public AudioDirector Director => _director;

        /// <summary>Cada cuadro, tras <see cref="AudioDirector.Update"/>.</summary>
        public void Apply()
        {
            for (int b = 0; b < _buses.Length; b++) _buses[b].volume = _director.BusGain(b);
            for (int i = 0; i < _director.Plays.Count; i++)
            {
                AudioPlay play = _director.Plays[i];
                AudioClip clip = Clip(play.Cue);
                if (clip != null && play.Bus >= 0 && play.Bus < _buses.Length) _buses[play.Bus].PlayOneShot(clip);
            }

            for (int a = 0; a < _beds.Length; a++)
            {
                AudioSource bed = _beds[a];
                float gain = _director.AmbientGain(a);
                bed.volume = gain;
                if (gain > 0.001f)
                {
                    if (!bed.isPlaying && bed.clip != null) bed.Play();
                }
                else if (bed.isPlaying)
                {
                    bed.Pause();
                }
            }
        }

        private AudioClip Clip(int cue)
        {
            if (cue < 0 || cue >= _clips.Length) return null;
            if (_clips[cue] != null) return _clips[cue];
            AudioDefinition d = _director.Catalog.Cues[cue];
            float[] data = AudioSynth.Render(d, AudioSynth.DefaultSampleRate);
            AudioClip clip = AudioClip.Create(d.Id, data.Length, 1, AudioSynth.DefaultSampleRate, false);
            clip.SetData(data, 0);
            _clips[cue] = clip;
            return clip;
        }

        private static AudioSource Source(GameObject host, bool loop)
        {
            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.volume = 1f;
            return source;
        }
    }
}
