using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de audio.json (0.0.72) con settings.json.</summary>
    internal static class AudioValidator
    {
        /// <summary>Duración máxima de una señal suelta y de un bucle, en segundos.</summary>
        public const double MaxCueSeconds = 3;

        public const double MaxLoopSeconds = 12;

        public static void Validate(CatalogReader r, List<AudioDefinition> list, List<SettingDefinition> settings)
        {
            var byId = new Dictionary<string, AudioDefinition>(StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++) byId[list[i].Id] = list[i];
            var settingsById = new Dictionary<string, SettingDefinition>(StringComparer.Ordinal);
            for (int i = 0; i < settings.Count; i++) settingsById[settings[i].Id] = settings[i];
            var tones = new Dictionary<AlertTone, string>();
            var busSettings = new HashSet<string>(StringComparer.Ordinal);
            var busOrders = new HashSet<int>();
            int buses = 0, triggers = 0, ambients = 0;
            for (int i = 0; i < list.Count; i++)
            {
                AudioDefinition d = list[i];
                string at = "audio.json [" + d.Id + "]: ";
                if (d.Description.Length == 0) r.Error(at + "falta la descripción.");
                switch (d.Kind)
                {
                    case AudioKind.Bus:
                        buses++;
                        if (!settingsById.TryGetValue(d.Setting, out SettingDefinition s)) r.Error(at + "ajuste de volumen desconocido '" + d.Setting + "'.");
                        else if (s.Kind != SettingKind.Range || s.Section != SettingSection.Audio || s.Min != 0 || s.Max != 100)
                            r.Error(at + "el volumen de un canal ha de ser un ajuste de AUDIO de 0 a 100.");
                        if (!busSettings.Add(d.Setting)) r.Error(at + "ajuste de volumen repetido '" + d.Setting + "'.");
                        if (!busOrders.Add(d.Order)) r.Error(at + "orden de canal repetido: el orden es el rango de atenuación.");
                        if (d.Voices < 1) r.Error(at + "un canal necesita al menos una voz.");
                        if (d.Duck <= 0 || d.Duck > 1) r.Error(at + "la atenuación ha de estar entre 0 (excluido) y 1.");
                        if (d.DuckRelease <= 0) r.Error(at + "la recuperación de la atenuación ha de ser positiva.");
                        break;
                    case AudioKind.Cue:
                        ValidateCue(r, at, d, byId);
                        if (d.HasAlertTone)
                        {
                            if (tones.TryGetValue(d.AlertTone, out string other)) r.Error(at + "el tono " + d.AlertTone + " ya es de " + other + ".");
                            else tones[d.AlertTone] = d.Id;
                            if (d.Loop) r.Error(at + "una señal de alerta no va en bucle.");
                        }

                        break;
                    case AudioKind.Trigger:
                        triggers++;
                        if (!byId.TryGetValue(d.Cue, out AudioDefinition cue) || cue.Kind != AudioKind.Cue) r.Error(at + "señal desconocida '" + d.Cue + "'.");
                        else if (cue.Loop) r.Error(at + "un disparador no puede hacer sonar un lecho en bucle.");
                        else if (cue.HasAlertTone) r.Error(at + "las señales de alerta las da el tablero de alertas, no la radio.");
                        if (d.Channels == Retaguardia.Core.Logging.LogChannelMask.None) r.Error(at + "el disparador no escucha ningún canal.");
                        if (d.MinPrecedence > d.MaxPrecedence) r.Error(at + "la precedencia mínima supera a la máxima.");
                        if (d.Cooldown <= 0) r.Error(at + "la espera entre disparos ha de ser positiva.");
                        break;
                    default:
                        ambients++;
                        if (!byId.TryGetValue(d.Cue, out AudioDefinition bed) || bed.Kind != AudioKind.Cue) r.Error(at + "señal desconocida '" + d.Cue + "'.");
                        else if (!bed.Loop) r.Error(at + "un lecho de ambiente necesita una señal en bucle.");
                        if (d.Base < 0 || d.Span < 0 || d.Base + d.Span > 1 + 1e-9) r.Error(at + "base e intervalo de intensidad entre 0 y 1, y su suma no mayor que 1.");
                        if (d.Base + d.Span <= 0) r.Error(at + "un lecho con intensidad nula no suena nunca.");
                        if (d.Source == AudioSourceKind.Channel)
                        {
                            if (d.WindowMinutes < 1) r.Error(at + "la ventana de tráfico ha de ser de al menos 1 minuto.");
                            if (d.FullAt < 1) r.Error(at + "el tráfico pleno ha de ser de al menos 1 parte.");
                            if (d.Span <= 0) r.Error(at + "un lecho que sigue al tráfico necesita intervalo de intensidad.");
                        }

                        break;
                }
            }

            if (buses == 0) r.Error("audio.json: no hay canales.");
            if (triggers == 0) r.Error("audio.json: no hay disparadores.");
            if (ambients == 0) r.Error("audio.json: no hay lechos de ambiente.");
            foreach (AlertTone tone in (AlertTone[])Enum.GetValues(typeof(AlertTone)))
            {
                if (!tones.ContainsKey(tone)) r.Error("audio.json: falta la señal del tono de alerta " + tone + ".");
            }

            for (int i = 0; i < list.Count; i++)
            {
                AudioDefinition d = list[i];
                if (d.Kind == AudioKind.Cue && d.HasAlertTone && byId.TryGetValue(d.Bus, out AudioDefinition bus) && bus.Kind == AudioKind.Bus)
                {
                    foreach (AudioDefinition b in list)
                    {
                        if (b.Kind == AudioKind.Bus && b.Order < bus.Order)
                        {
                            r.Error("audio.json [" + d.Id + "]: las señales de alerta van en el canal de más rango.");
                            break;
                        }
                    }
                }
            }
        }

        private static void ValidateCue(CatalogReader r, string at, AudioDefinition d, Dictionary<string, AudioDefinition> byId)
        {
            if (!byId.TryGetValue(d.Bus, out AudioDefinition bus) || bus.Kind != AudioKind.Bus) r.Error(at + "canal desconocido '" + d.Bus + "'.");
            if (d.Gain <= 0 || d.Gain > 1) r.Error(at + "la ganancia de pico ha de estar entre 0 (excluido) y 1.");
            if (d.Segments.Count == 0) r.Error(at + "una señal necesita al menos un tramo.");
            double cursor = 0, end = 0;
            for (int k = 0; k < d.Segments.Count; k++)
            {
                AudioSegment s = d.Segments[k];
                string seg = at + "tramo " + (k + 1) + ": ";
                if (s.Seconds <= 0) r.Error(seg + "duración no positiva.");
                if (s.Gain <= 0 || s.Gain > 1) r.Error(seg + "ganancia entre 0 (excluido) y 1.");
                if (s.Attack < 0 || s.Release < 0 || s.Attack + s.Release > s.Seconds + 1e-9) r.Error(seg + "ataque y caída no caben en el tramo.");
                if (s.Repeat < 1) r.Error(seg + "al menos una repetición.");
                if (s.Gap < 0) r.Error(seg + "silencio negativo.");
                if (s.Wave != AudioWave.Noise && (s.Frequency < 20 || s.Frequency > 8000 || s.FrequencyEnd < 20 || s.FrequencyEnd > 8000))
                    r.Error(seg + "frecuencia fuera de 20–8000 Hz.");
                if (s.Overtone < 0 || s.Overtone > 1) r.Error(seg + "armónico entre 0 y 1.");
                double start = s.At >= 0 ? s.At : cursor;
                cursor = start + s.Span;
                if (cursor > end) end = cursor;
            }

            if (d.Loop)
            {
                if (d.LoopSeconds <= 0 || d.LoopSeconds > MaxLoopSeconds) r.Error(at + "el bucle ha de durar entre 0 y " + MaxLoopSeconds + " s.");
                else if (end > d.LoopSeconds + 1e-9) r.Error(at + "los tramos no caben en el bucle.");
            }
            else if (end > MaxCueSeconds) r.Error(at + "una señal suelta no puede pasar de " + MaxCueSeconds + " s.");
        }
    }
}
