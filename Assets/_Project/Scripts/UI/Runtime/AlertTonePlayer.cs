using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine;

namespace Retaguardia.UI
{
    /// <summary>
    /// Reproductor de las señales de alerta (0.0.53): crea una vez los tres clips con
    /// <see cref="AlertToneSynth"/> y los suena por una fuente 2D del anfitrión. Mientras haya alertas Z
    /// sin acuse y el sonido esté activo, repite la señal triple cada <see cref="AlertBoardModel.FlashReminderSeconds"/>
    /// segundos reales.
    /// </summary>
    internal sealed class AlertTonePlayer
    {
        private readonly AudioSource _source;
        private readonly AudioClip[] _clips = new AudioClip[3];
        private float _nextReminder;

        public AlertTonePlayer(AudioSource source)
        {
            _source = source;
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;
            _source.volume = 0.8f;
            for (int i = 0; i < _clips.Length; i++)
            {
                var tone = (AlertTone)i;
                float[] data = AlertToneSynth.Render(tone);
                AudioClip clip = AudioClip.Create("alerta_" + tone, data.Length, 1, AlertToneSynth.DefaultSampleRate, false);
                clip.SetData(data, 0);
                _clips[i] = clip;
            }
        }

        public void Play(AlertTone tone)
        {
            int i = (int)tone;
            if (i < 0 || i >= _clips.Length) return;
            _source.PlayOneShot(_clips[i]);
            _nextReminder = Time.unscaledTime + AlertBoardModel.FlashReminderSeconds;
        }

        /// <summary>Cada cuadro: toma la señal nueva del tablero y sostiene el recordatorio de las Z sin acuse.</summary>
        public void Update(AlertBoardModel board)
        {
            AlertCue cue;
            if (board.TryTakeCue(out cue))
            {
                Play(cue.Tone);
                return;
            }

            if (board.FlashPending && !board.Muted && Time.unscaledTime >= _nextReminder) Play(AlertTone.Triple);
        }
    }
}
