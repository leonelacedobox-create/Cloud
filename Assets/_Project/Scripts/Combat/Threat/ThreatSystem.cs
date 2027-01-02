using System;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Threat
{
    /// <summary>
    /// Sección de Inteligencia del perímetro (0.0.44, fase Frontline, orden 5: antes del mando del
    /// perímetro, que resuelve en el mismo minuto los grupos de cada oleada). Con el enlace: fase de la
    /// amenaza por día; programa, anuncia y cierra los picos de actividad; a las 1800 decide si esa
    /// noche hay horda y sobre qué sector, la anuncia con preaviso y lanza sus oleadas; aplica y
    /// retira el plan de alerta. Sin asignaciones en el ciclo salvo los partes.
    /// </summary>
    public sealed class ThreatSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.threat";

        private ThreatState _state;
        private PerimeterState _perimeter;

        public override string Id => SystemId;

        public override string DisplayName => "SECCIÓN DE INTELIGENCIA";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 5;

        protected override string Callsign => ThreatState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<ThreatState>();
            _perimeter = _state.Perimeter;
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_perimeter.Active || _perimeter.Sectors.Count == 0) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            _state.Now = now;
            if (!_state.Active) Activate(now);
            UpdateStage(now);
            double threat = _state.ThreatFactor;
            DeterministicRandom rng = Context.GetRandomStream(ThreatState.RandomStream);
            Peaks(now, threat, rng);
            Hordes(now, tick.CampaignTime, threat, rng);
        }

        // ---------------------------------------------------------------- Fases

        private void Activate(long now)
        {
            _state.Active = true;
            _state.LinkDay = (int)(now / 1440);
            ThreatStageDefinition stage = _perimeter.Catalog.StageForDay(_state.StageDay);
            _state.Stage = stage;
            if (stage != null && stage.HordeEvery > 0) _state.NextHordeDay = _state.Day + 1;
            Tell(now, Precedence.Routine, "SECCIÓN DE INTELIGENCIA EN SERVICIO CON EL ENLACE DEL PERÍMETRO. " + StageText(stage), false);
        }

        private void UpdateStage(long now)
        {
            ThreatStageDefinition stage = _perimeter.Catalog.StageForDay(_state.StageDay);
            if (stage == null || stage == _state.Stage) return;
            _state.Stage = stage;
            _state.TotalStageChanges++;
            if (stage.HordeEvery > 0)
            {
                int next = _state.Day + 1;
                _state.NextHordeDay = _state.NextHordeDay < 0 ? next : Math.Min(_state.NextHordeDay, _state.Day + stage.HordeEvery);
            }

            _state.Perimeter.Touch();
            Tell(now, Precedence.Priority, "LA AMENAZA SOBRE EL PERÍMETRO PASA A " + StageText(stage), false);
        }

        /// <summary>"FASE 2 DE 5: GRUPOS EN APROXIMACIÓN. CONTACTOS ×1.10. COMPOSICIÓN: ... HORDAS NOCTURNAS CADA 4 NOCHES."</summary>
        public static string StageText(ThreatStageDefinition stage)
        {
            if (stage == null) return "SIN VALORACIÓN DE LA AMENAZA.";
            var sb = new StringBuilder();
            sb.Append("FASE ").Append(stage.Index + 1).Append(": ").Append(stage.Name).Append(". CONTACTOS ×")
                .Append(stage.Contacts.ToString("0.00", CultureInfo.InvariantCulture)).Append(". COMPOSICIÓN: ").Append(ThreatState.MixText(stage));
            if (stage.HordeEvery > 0)
            {
                sb.Append(". HORDAS NOCTURNAS CADA ").Append(stage.HordeEvery).Append(stage.HordeEvery == 1 ? " NOCHE" : " NOCHES").Append(", EN ")
                    .Append(stage.HordeWaves).Append(stage.HordeWaves == 1 ? " OLEADA" : " OLEADAS");
            }
            else sb.Append(". SIN HORDAS");

            return sb.Append('.').ToString();
        }

        // ---------------------------------------------------------------- Picos de actividad

        private void Peaks(long now, double threat, DeterministicRandom rng)
        {
            ThreatStageDefinition stage = _state.Stage;
            ActivityPeak peak = _state.Peak;
            if (peak == null)
            {
                if (stage == null || stage.PeakEvery <= 0) return;
                if (_state.NextPeakAt < 0)
                {
                    _state.NextPeakAt = now + (long)Math.Round(stage.PeakEvery * 1440 * rng.Range(0.5, 1.5));
                    return;
                }

                long warnAt = _state.NextPeakAt - (long)Math.Round(_state.PeakWarning * 60);
                if (now < warnAt) return;
                if (threat <= 0)
                {
                    _state.NextPeakAt = -1;
                    return;
                }

                FrontSector s = PickSector(rng, false);
                if (s == null)
                {
                    _state.NextPeakAt = -1;
                    return;
                }

                long start = Math.Max(_state.NextPeakAt, now + 1);
                peak = new ActivityPeak
                {
                    Sector = s,
                    WarnAt = now,
                    StartAt = start,
                    EndAt = start + (long)Math.Round(stage.PeakHours * 60),
                    Factor = stage.PeakFactor,
                };
                _state.Peak = peak;
                _state.NextPeakAt = -1;
                Tell(now, Precedence.Priority, "ACTIVIDAD CRECIENTE FRENTE AL SECTOR " + s.Callsign + " (" + s.Sector.Name + "). PICO DE ACTIVIDAD PREVISTO A LAS "
                    + ThreatState.Clock(peak.StartAt) + " DURANTE " + Hours(peak.EndAt - peak.StartAt) + ": CONTACTOS ×" + peak.Factor.ToString("0.0", CultureInfo.InvariantCulture)
                    + " EN EL SECTOR Y ×" + (1 + (peak.Factor - 1) * ThreatState.PeakSpill).ToString("0.0", CultureInfo.InvariantCulture) + " EN SUS VECINOS.", true);
                Raise(now, s, "ANTE EL PICO DE ACTIVIDAD PREVISTO");
                return;
            }

            if (!peak.Started)
            {
                if (now < peak.StartAt) return;
                peak.Started = true;
                _state.TotalPeaks++;
                Context.Counters.Increment(CombatCounters.Peaks);
                _perimeter.Touch();
                Report(LogChannel.Combat, Precedence.Routine, peak.Sector.Callsign + ": COMIENZA EL PICO DE ACTIVIDAD. CONTACTOS ×"
                    + peak.Factor.ToString("0.0", CultureInfo.InvariantCulture) + " HASTA LAS " + ThreatState.Clock(peak.EndAt) + ".");
                return;
            }

            if (now < peak.EndAt) return;
            _state.Peak = null;
            _perimeter.Touch();
            string text = peak.Sector.Callsign + ": CESA EL PICO DE ACTIVIDAD: " + peak.Contacts + (peak.Contacts == 1 ? " CONTACTO" : " CONTACTOS") + " Y "
                + peak.Infected + " INFECTADOS ABATIDOS EN " + Hours(peak.EndAt - peak.StartAt) + ".";
            Tell(now, Precedence.Routine, text, false);
            Restore(now, peak.Sector);
        }

        // ---------------------------------------------------------------- Hordas

        private void Hordes(long now, CampaignTime time, double threat, DeterministicRandom rng)
        {
            ThreatStageDefinition stage = _state.Stage;
            Horde h = _state.Horde;
            if (h == null)
            {
                if (stage == null || stage.HordeEvery <= 0 || _state.NextHordeDay < 0 || _state.Day < _state.NextHordeDay) return;
                if (time.Hour != ThreatState.HordeHour || time.Minute != 0 || time.Second != 0) return;
                _state.NextHordeDay = _state.Day + stage.HordeEvery;
                if (threat <= 0) return;
                FrontSector s = PickSector(rng, true);
                if (s == null) return;
                int total = Math.Max(ThreatState.GroupMin, (int)Math.Round(stage.HordeSize * s.Sector.ThreatLevel * threat));
                long start = now - now % 1440 + ThreatState.HordeEarliest + rng.NextInt(ThreatState.HordeWindowMinutes + 1);
                h = new Horde
                {
                    Sector = s,
                    Night = (int)(now / 1440),
                    StartAt = start,
                    WarnAt = Math.Max(now, start - (long)Math.Round(_state.HordeWarningOn(s) * 60)),
                    Total = total,
                    Remaining = total,
                    Waves = stage.HordeWaves,
                    NextWaveAt = start,
                    ByKind = _state.NewKindCounts(),
                };
                _state.Horde = h;
                _perimeter.Touch();
            }

            if (!h.Warned && now >= h.WarnAt)
            {
                h.Warned = true;
                _perimeter.Touch();
                Tell(now, Precedence.Immediate, "HORDA EN APROXIMACIÓN AL SECTOR " + h.Sector.Callsign + " (" + h.Sector.Sector.Name + "). ESTIMACIÓN: "
                    + Estimate(h.Total) + " INFECTADOS EN " + h.Waves + (h.Waves == 1 ? " OLEADA" : " OLEADAS") + Composition(stage) + ". PRIMER CONTACTO PREVISTO A LAS "
                    + ThreatState.Clock(h.StartAt) + ".", true);
                Raise(now, h.Sector, "ANTE LA HORDA EN APROXIMACIÓN");
            }

            if (h.Wave < h.Waves && now >= h.NextWaveAt)
            {
                Launch(h, now, rng);
                return;
            }

            if (h.Wave >= h.Waves && now >= h.NextWaveAt && _state.Pending.Count == 0) Close(h, now);
        }

        private void Launch(Horde h, long now, DeterministicRandom rng)
        {
            h.Wave++;
            int size = h.Wave >= h.Waves ? h.Remaining : Math.Min(h.Remaining, (int)Math.Round(h.Total * ThreatState.HordeShare(h.Wave, h.Waves)));
            h.Remaining -= size;
            int left = size, groups = 0;
            while (left > 0)
            {
                InfectedDefinition kind = _state.Pick(rng, true);
                int g = (int)Math.Round(rng.Range(ThreatState.GroupMin, ThreatState.GroupMax) * Math.Sqrt(kind.Size));
                g = Math.Max(2, Math.Min(left, g));
                if (left - g < 3) g = left;
                _state.Enqueue(new Assault { Sector = h.Sector.Index, Infected = kind.Index, Size = g, Wave = h.Wave });
                left -= g;
                groups++;
            }

            h.NextWaveAt = h.Wave >= h.Waves ? now + 1 : now + rng.NextInt(ThreatState.WaveGapMin, ThreatState.WaveGapMax + 1);
            _state.TotalWaves++;
            Context.Counters.Increment(CombatCounters.Waves);
            _perimeter.Touch();
            Report(LogChannel.Combat, Precedence.Priority, h.Sector.Callsign + ": HORDA, OLEADA " + h.Wave + " DE " + h.Waves + ": " + size + " INFECTADOS EN " + groups
                + (groups == 1 ? " GRUPO" : " GRUPOS") + " SOBRE LOS ACCESOS DEL SECTOR" + (h.Wave < h.Waves ? ". SIGUIENTE OLEADA ESTIMADA A LAS " + ThreatState.Clock(h.NextWaveAt) : ". ÚLTIMA OLEADA") + ".");
        }

        private void Close(Horde h, long now)
        {
            _state.Horde = null;
            _state.TotalHordes++;
            Context.Counters.Increment(CombatCounters.Hordes);
            var sb = new StringBuilder();
            sb.Append(h.Sector.Callsign).Append(": HORDA RECHAZADA TRAS ").Append(h.Waves).Append(h.Waves == 1 ? " OLEADA: " : " OLEADAS: ").Append(h.Killed).Append(" INFECTADOS ABATIDOS");
            bool first = true;
            for (int i = 0; i < _perimeter.Catalog.Infected.Count; i++)
            {
                int n = h.KilledOf(i);
                if (n == 0) continue;
                InfectedDefinition k = _perimeter.Catalog.Infected[i];
                sb.Append(first ? " (" : ", ").Append(n).Append(k.Compact ? " EN " : " ").Append(k.Name);
                first = false;
            }

            if (!first) sb.Append(')');
            if (h.Shelled > 0) sb.Append(", ").Append(h.Shelled).Append(" DE ELLOS POR EL FUEGO INDIRECTO EN LA APROXIMACIÓN");
            int wounded = h.Casualties - h.Dead;
            sb.Append(". BAJAS PROPIAS: ").Append(h.Casualties == 0 ? "NINGUNA" : h.Dead + (h.Dead == 1 ? " MUERTO, " : " MUERTOS, ") + wounded + (wounded == 1 ? " HERIDO" : " HERIDOS"));
            sb.Append(". ").Append(h.Breaches == 0 ? "SIN INFILTRACIONES" : h.Breaches + (h.Breaches == 1 ? " INFILTRACIÓN" : " INFILTRACIONES"));
            sb.Append(". SOLIDEZ DEL SECTOR ").Append(PerimeterState.Percent(h.Sector.Solidity)).Append('.');
            string text = sb.ToString();
            _state.Archive(new HordeRecord
            {
                When = ThreatState.When(h.StartAt), Sector = h.Sector.Callsign, Total = h.Killed, Waves = h.Waves, Casualties = h.Casualties, Dead = h.Dead,
                Breaches = h.Breaches, Shelled = h.Shelled, Text = text,
            });
            _perimeter.Touch();
            Tell(now, h.Dead > 0 || h.Breaches > 0 ? Precedence.Priority : Precedence.Routine, text, false);
            Restore(now, h.Sector);
        }

        /// <summary>Estimación de la Sección de Inteligencia: el total redondeado a la decena.</summary>
        public static string Estimate(int total) => total < 20 ? total.ToString(CultureInfo.InvariantCulture) : "UNOS " + ((int)Math.Round(total / 10.0) * 10).ToString(CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Estimate"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddEstimate(TextComposer into, int total)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return total < 20 ? into.Add((double)total, "0") : into.Add("UNOS ").Add((double)((int)Math.Round(total / 10.0) * 10), "0");
        }

        private static string Composition(ThreatStageDefinition stage)
        {
            if (stage == null) return string.Empty;
            bool mass = false, armored = false, runners = false;
            for (int i = 0; i < stage.Mix.Count; i++)
            {
                InfectedKind k = stage.Mix[i].Infected.Kind;
                mass |= k == InfectedKind.Mass;
                armored |= k == InfectedKind.Armored;
                runners |= k == InfectedKind.Runner;
            }

            var parts = new System.Collections.Generic.List<string>(3);
            if (runners) parts.Add("CORREDORES");
            if (mass) parts.Add("MASAS");
            if (armored) parts.Add("ACORAZADOS");
            if (parts.Count == 0) return string.Empty;
            var sb = new StringBuilder(", CON ").Append(parts[0]);
            for (int i = 1; i < parts.Count; i++) sb.Append(i == parts.Count - 1 ? " Y " : ", ").Append(parts[i]);
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Selección de sector

        /// <summary>Sector del pico (por su amenaza) o de la horda (por su amenaza y su debilidad); null si todos han caído.</summary>
        private FrontSector PickSector(DeterministicRandom rng, bool horde)
        {
            double total = 0;
            for (int i = 0; i < _perimeter.Sectors.Count; i++) total += SectorWeight(_perimeter.Sectors[i], horde);
            if (total <= 0) return null;
            double pick = rng.NextDouble() * total;
            for (int i = 0; i < _perimeter.Sectors.Count; i++)
            {
                pick -= SectorWeight(_perimeter.Sectors[i], horde);
                if (pick <= 0) return _perimeter.Sectors[i];
            }

            for (int i = _perimeter.Sectors.Count - 1; i >= 0; i--) if (!_perimeter.Sectors[i].Fallen) return _perimeter.Sectors[i];
            return null;
        }

        /// <summary>Peso del sector en el sorteo; un sector caído (0.0.46) no atrae picos ni hordas propios, sí la presión sobre sus vecinos.</summary>
        public static double SectorWeight(FrontSector s, bool horde)
        {
            if (s.Fallen) return 0;
            double w = s.Sector.ThreatLevel * s.Pressure * s.Attraction;
            if (!horde) return w;
            return w * Math.Max(0.25, 1.4 - s.Solidity) * (s.FlankExposed ? 1.2 : 1);
        }

        // ---------------------------------------------------------------- Plan de alerta

        private void Raise(long now, FrontSector s, string reason)
        {
            SectorPosture before = s.Posture;
            SectorPosture? raised = _state.Raise(s);
            if (raised == null) return;
            Report(LogChannel.Combat, Precedence.Priority, "PLAN DE ALERTA: " + s.Callsign + " PASA A " + PerimeterState.Label(raised.Value) + " (ANTES " + PerimeterState.Label(before)
                + ") " + reason + ".");
        }

        private void Restore(long now, FrontSector s)
        {
            SectorPosture before = s.Posture;
            SectorPosture? restored = _state.Restore(s);
            if (restored == null) return;
            Report(LogChannel.Combat, Precedence.Routine, "PLAN DE ALERTA: " + s.Callsign + " VUELVE A " + PerimeterState.Label(restored.Value) + " (ANTES " + PerimeterState.Label(before)
                + ") AL CESAR LA AMENAZA.");
        }

        // ---------------------------------------------------------------- Partes

        private void Tell(long now, Precedence precedence, string text, bool warning)
        {
            _state.Report(now, text, warning);
            Report(LogChannel.Combat, precedence, text);
        }

        private static string Hours(long minutes)
        {
            double h = minutes / 60.0;
            return (Math.Abs(h - Math.Round(h)) < 1e-9 ? Math.Round(h).ToString("0", CultureInfo.InvariantCulture) : h.ToString("0.0", CultureInfo.InvariantCulture)) + " H";
        }
    }
}
