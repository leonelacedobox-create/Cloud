using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.FireSupport
{
    /// <summary>Presión de la amenaza sobre un sector (0.0.49).</summary>
    public enum PressureLevel : byte
    {
        Normal = 0,

        /// <summary>Pico de actividad anunciado, pico o horda sobre un vecino, o vecino caído.</summary>
        Elevated = 1,

        /// <summary>Pico de actividad en curso u horda anunciada sobre el sector.</summary>
        Emergency = 2,
    }

    /// <summary>Sección de morteros de un sector: las piezas en posición con su munición (0.0.49).</summary>
    public sealed class FireUnit
    {
        internal FireUnit(FrontSector sector)
        {
            Sector = sector;
        }

        public FrontSector Sector { get; }

        internal readonly List<Squad> Squads = new List<Squad>();

        /// <summary>Piezas en posición con dotación.</summary>
        public int Tubes => Squads.Count;

        /// <summary>Dotación presente de las piezas (suma de la fracción de cada una).</summary>
        public double Crew { get; internal set; }

        /// <summary>Veteranía media de las piezas.</summary>
        public double Skill { get; internal set; } = 1;

        /// <summary>Granadas a mano.</summary>
        public int Rounds { get; internal set; }

        /// <summary>Dotación de granadas de las piezas.</summary>
        public int Load { get; internal set; }

        /// <summary>Misión que tira (null si está libre).</summary>
        public FireMission Mission { get; internal set; }

        public bool Free => Mission == null;
    }

    /// <summary>Misión de fuego en curso (0.0.49).</summary>
    public sealed class FireMission
    {
        public int Number { get; internal set; }

        public FireMissionDefinition Definition { get; internal set; }

        public FrontSector Target { get; internal set; }

        public FrontSector Source { get; internal set; }

        /// <summary>Minuto absoluto de campaña de la orden.</summary>
        public long StartAt { get; internal set; }

        public long EndAt { get; internal set; }

        /// <summary>Ordenada por el plan de fuegos: no gasta la reserva de las piezas.</summary>
        public bool Auto { get; internal set; }

        public int Fired { get; internal set; }

        public int Killed { get; internal set; }

        /// <summary>Grupos batidos (barrera y protección final).</summary>
        public int Groups { get; internal set; }

        /// <summary>Contactos evitados, estimados por la probabilidad de cada minuto (hostigamiento).</summary>
        public double Avoided { get; internal set; }

        /// <summary>Cobertura del último minuto (0–1, con la eficacia sobre un vecino).</summary>
        public double Cover { get; internal set; }

        /// <summary>Sin granadas por encima de lo que puede gastar (aviso dado).</summary>
        public bool Short { get; internal set; }

        internal double Debt { get; set; }

        public bool Flank => Source != Target;

        public FireMissionKind Kind => Definition.Kind;
    }

    /// <summary>Asiento del historial de misiones de fuego.</summary>
    public sealed class FireMissionRecord
    {
        public int Number { get; internal set; }

        public string When { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public string Target { get; internal set; } = string.Empty;

        public string Source { get; internal set; } = string.Empty;

        public bool Auto { get; internal set; }

        public int Fired { get; internal set; }

        public int Killed { get; internal set; }

        public double Avoided { get; internal set; }

        /// <summary>Motivo del fin: "CUMPLIDA", "SUSPENDIDA POR EL MANDO", "HORDA RECHAZADA"…</summary>
        public string Reason { get; internal set; } = string.Empty;
    }

    /// <summary>Presión y apoyo de fuegos de un sector (0.0.49).</summary>
    public sealed class SectorFires
    {
        internal SectorFires(FrontSector front)
        {
            Front = front;
            Unit = new FireUnit(front);
        }

        public FrontSector Front { get; }

        /// <summary>Sección de morteros del sector.</summary>
        public FireUnit Unit { get; }

        public PressureLevel Level { get; internal set; }

        /// <summary>"PICO DE ACTIVIDAD EN CURSO", "HORDA ANUNCIADA"…; vacío en presión normal.</summary>
        public string Reason { get; internal set; } = string.Empty;

        internal int ReasonCode { get; set; }

        internal long ReasonArg { get; set; }

        /// <summary>Infectados por hora que se esperan sobre los accesos.</summary>
        public double Pressure { get; internal set; }

        /// <summary>Lo mismo con el efecto del hostigamiento en curso.</summary>
        public double Mitigated { get; internal set; }

        /// <summary>Parte de los contactos de la hora que se debe a la horda.</summary>
        public double Horde { get; internal set; }

        /// <summary>Probabilidad de contacto por minuto antes del hostigamiento.</summary>
        public double Chance { get; internal set; }

        /// <summary>Parte de los contactos que evita el hostigamiento este minuto.</summary>
        public double Suppression { get; internal set; }

        /// <summary>Parte de cada grupo que el hostigamiento bate antes de llegar.</summary>
        public double Attrition { get; internal set; }

        public int Rounds { get; internal set; }

        public int Shelled { get; internal set; }

        public int Missions { get; internal set; }

        public double Avoided { get; internal set; }

        /// <summary>Último recuento de contactos a corta distancia (para el plan de fuegos).</summary>
        internal int CloseSeen { get; set; }
    }

    /// <summary>
    /// Apoyo de fuegos de las secciones de morteros (0.0.49, servicio, guardado <c>cmb.fires</c>). Mide la
    /// presión de la amenaza sobre cada sector, lleva las misiones de fuego (hostigamiento sobre las
    /// aproximaciones, barrera sobre la horda y protección final delante de las posiciones), las tira con
    /// granadas de la dotación de las piezas (repuestas del depósito del puesto) y aplica su efecto en los
    /// contactos: menos contactos y grupos más cortos, grupos de la horda batidos antes de llegar y menos
    /// desgaste a corta distancia. El plan de fuegos automático ordena la misión de cada emergencia sin
    /// gastar la reserva de las piezas.
    /// </summary>
    public sealed class FireSupportState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "CENTRAL DE FUEGOS";

        /// <summary>Eficacia del fuego sobre un sector vecino (más alcance, peor observación).</summary>
        public const double FlankEfficiency = 0.7;

        /// <summary>Horas en que se reparte lo que queda de la horda para medir la presión.</summary>
        public const double HordeHorizonHours = 3;

        /// <summary>Tamaño medio de un grupo corriente antes de la amenaza del sector, la noche y la clase.</summary>
        public const double MeanGroup = 7.5;

        /// <summary>Granadas que necesita una masa compacta frente a un grupo disperso: rinden más por granada.</summary>
        public const double CompactShell = 1.6;

        /// <summary>Eficacia de la granada contra el tejido endurecido de los acorazados.</summary>
        public const double ArmorShell = 0.4;

        /// <summary>Misiones a la vez como máximo.</summary>
        public const int MaxMissions = 12;

        /// <summary>Asientos del historial.</summary>
        public const int MaxHistory = 12;

        /// <summary>Granadas de cada salva del hostigamiento.</summary>
        public const int HarassSalvo = 2;

        private readonly List<SectorFires> _sectors = new List<SectorFires>();
        private readonly List<FireMission> _missions = new List<FireMission>();
        private readonly List<FireMissionRecord> _history = new List<FireMissionRecord>();

        public FireSupportState(GameCatalog catalog, PerimeterState perimeter, GarrisonState garrison, AmmunitionState ammo, ThreatState threat, EnduranceState endurance)
        {
            Catalog = catalog;
            Perimeter = perimeter;
            Garrison = garrison;
            Ammo = ammo;
            Threat = threat;
            Endurance = endurance;
            for (int i = 0; i < perimeter.Sectors.Count; i++) _sectors.Add(new SectorFires(perimeter.Sectors[i]));
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        public GarrisonState Garrison { get; }

        public AmmunitionState Ammo { get; }

        public ThreatState Threat { get; }

        /// <summary>Tiempo restante de combate (para el depósito de granadas de cada sección).</summary>
        public EnduranceState Endurance { get; }

        public bool Configured => Catalog.FireMissions.Count == 3 && _sectors.Count > 0;

        public bool Active { get; internal set; }

        /// <summary>Minutos en servicio.</summary>
        public long Minute { get; internal set; }

        /// <summary>Minuto absoluto de campaña.</summary>
        public long Now { get; internal set; }

        /// <summary>Plan de fuegos automático: cada emergencia recibe su misión sin gastar la reserva.</summary>
        public bool Automatic { get; internal set; }

        public IReadOnlyList<SectorFires> Sectors => _sectors;

        public IReadOnlyList<FireMission> Missions => _missions;

        public IReadOnlyList<FireMissionRecord> History => _history;

        public int NextNumber { get; internal set; } = 1;

        public int TotalMissions { get; internal set; }

        public int TotalAuto { get; internal set; }

        public int TotalRounds { get; internal set; }

        public int TotalShelled { get; internal set; }

        public double TotalAvoided { get; internal set; }

        public int Revision { get; private set; }

        public void Touch() => Revision++;

        public SectorFires Of(FrontSector s) => s != null && s.Index >= 0 && s.Index < _sectors.Count ? _sectors[s.Index] : null;

        public SectorFires Find(string sectorId)
        {
            FrontSector s = Perimeter.Find(sectorId);
            return s != null ? Of(s) : null;
        }

        public FireMission MissionNumber(int number)
        {
            for (int i = 0; i < _missions.Count; i++) if (_missions[i].Number == number) return _missions[i];
            return null;
        }

        /// <summary>Misiones que baten el sector.</summary>
        public void MissionsOn(FrontSector target, List<FireMission> into)
        {
            into.Clear();
            for (int i = 0; i < _missions.Count; i++) if (_missions[i].Target == target) into.Add(_missions[i]);
        }

        public FireMission MissionOn(FrontSector target, FireMissionKind kind)
        {
            for (int i = 0; i < _missions.Count; i++) if (_missions[i].Target == target && _missions[i].Kind == kind) return _missions[i];
            return null;
        }

        // ---------------------------------------------------------------- Secciones y alcance

        /// <summary>La sección de <paramref name="source"/> alcanza <paramref name="target"/>: el propio sector o un vecino, ninguno caído.</summary>
        public static bool InRange(FrontSector source, FrontSector target)
            => source != null && target != null && !source.Fallen && !target.Fallen && (source == target || source.Left == target || source.Right == target);

        public static double Efficiency(FrontSector source, FrontSector target) => source == target ? 1 : FlankEfficiency;

        /// <summary>Rendimiento de una granada contra la clase: masas compactas ×1.6, corredores por su evasión, acorazados por su blindaje.</summary>
        public static double KindFactor(InfectedDefinition kind)
        {
            if (kind == null) return 1;
            return (kind.Compact ? CompactShell : 1) * kind.Evasion * (1 - kind.Armor + kind.Armor * ArmorShell);
        }

        /// <summary>Recompone las secciones de morteros con las piezas en posición.</summary>
        internal void Sync()
        {
            for (int i = 0; i < _sectors.Count; i++)
            {
                FireUnit u = _sectors[i].Unit;
                u.Squads.Clear();
                double crew = 0, skill = 0;
                int rounds = 0, load = 0;
                FrontSector s = u.Sector;
                for (int k = 0; k < s.SquadList.Count; k++)
                {
                    Squad q = s.SquadList[k];
                    if (!q.Definition.Indirect || q.Status != SquadStatus.Posted || q.Manning <= 0 || q.InOperation) continue;
                    u.Squads.Add(q);
                    crew += Math.Min(1, q.Manning);
                    skill += q.VeteranFactor * q.FatigueFire * q.MoraleFire;
                    rounds += q.Rounds;
                    load += q.Definition.AmmoLoad;
                }

                // La pieza que más granadas tiene tira primero.
                u.Squads.Sort((a, b) => a.Rounds != b.Rounds ? b.Rounds.CompareTo(a.Rounds) : a.Id.CompareTo(b.Id));
                u.Crew = crew;
                u.Skill = u.Squads.Count > 0 ? skill / u.Squads.Count : 1;
                u.Rounds = rounds;
                u.Load = load;
            }
        }

        /// <summary>Granadas que la misión puede gastar todavía: todas si la ordenó el mando, por encima de la reserva si la ordenó el plan.</summary>
        public int Available(FireMission m)
        {
            FireUnit u = Of(m.Source).Unit;
            return Math.Max(0, u.Rounds - Keep(m) * u.Tubes);
        }

        private static int Keep(FireMission m) => m.Auto ? m.Definition.Reserve : 0;

        /// <summary>Piezas que usa la misión (no más de las que pide para la cobertura completa).</summary>
        public int TubesOf(FireMission m) => Math.Min(Of(m.Source).Unit.Tubes, m.Definition.Tubes);

        /// <summary>Cobertura que da la sección si puede tirar: dotación sobre las piezas pedidas, por la eficacia sobre un vecino.</summary>
        public double CoverOf(FireMission m)
        {
            FireUnit u = Of(m.Source).Unit;
            if (u.Tubes == 0) return 0;
            int used = TubesOf(m);
            double crew = u.Crew * used / u.Tubes;
            return Math.Min(1, crew / m.Definition.Tubes) * Efficiency(m.Source, m.Target);
        }

        /// <summary>
        /// Tira hasta <paramref name="grenades"/> granadas con las piezas de la misión, de salva en salva y
        /// empezando por la que más tiene, sin bajar de la reserva si la ordenó el plan. Devuelve las tiradas.
        /// </summary>
        internal int Fire(FireMission m, int grenades, StringBuilder alerts, out bool changed)
        {
            changed = false;
            FireUnit u = Of(m.Source).Unit;
            int keep = Keep(m), used = TubesOf(m), fired = 0;
            bool any = true;
            while (fired < grenades && any)
            {
                any = false;
                for (int i = 0; i < used && fired < grenades; i++)
                {
                    Squad q = u.Squads[i];
                    int burst = Math.Max(1, q.Definition.Burst);
                    if (q.Rounds - burst < keep) continue;
                    int shot = Ammo.Shoot(q, 1);
                    if (shot <= 0) continue;
                    fired += shot;
                    any = true;
                }
            }

            if (fired <= 0) return 0;
            int rounds = 0;
            for (int i = 0; i < u.Squads.Count; i++)
            {
                changed |= Ammo.Settle(u.Squads[i], alerts);
                changed |= u.Squads[i].AmmoStale;
                rounds += u.Squads[i].Rounds;
            }

            u.Rounds = rounds;
            m.Fired += fired;
            TotalRounds += fired;
            SectorFires t = Of(m.Target);
            t.Rounds += fired;
            return fired;
        }

        /// <summary>Infectados batidos por <paramref name="fired"/> granadas de la misión sobre un grupo de la clase.</summary>
        public int KillsOf(FireMission m, int fired, InfectedDefinition kind, int size)
        {
            if (fired <= 0 || size <= 0) return 0;
            double k = fired * m.Definition.Kill * KindFactor(kind) * Efficiency(m.Source, m.Target) * Of(m.Source).Unit.Skill;
            return Math.Max(0, Math.Min(size, (int)Math.Floor(k + 0.5)));
        }

        internal void Credit(FireMission m, InfectedDefinition kind, int killed, bool horde)
        {
            if (killed <= 0) return;
            m.Killed += killed;
            m.Groups++;
            TotalShelled += killed;
            Of(m.Target).Shelled += killed;
            Threat?.Shelled(kind, killed, horde);
        }

        // ---------------------------------------------------------------- Efecto en los contactos

        /// <summary>Factor de la probabilidad de contacto del sector por el hostigamiento (1 sin él).</summary>
        public double ContactFactor(FrontSector s)
        {
            SectorFires f = Of(s);
            return f != null && Active ? 1 - f.Suppression : 1;
        }

        /// <summary>
        /// Grupo corriente que llega al sector con hostigamiento: la parte batida no llega (al menos uno sí)
        /// y cuenta como abatida. Devuelve el tamaño del grupo que alcanza el acceso.
        /// </summary>
        internal int Attrit(FrontSector s, InfectedDefinition kind, int size)
        {
            SectorFires f = Of(s);
            if (f == null || !Active || f.Attrition <= 1e-9 || size <= 1) return size;
            int kept = Math.Max(1, (int)Math.Round(size * (1 - f.Attrition)));
            int killed = size - kept;
            if (killed <= 0) return size;
            FireMission best = null;
            for (int i = 0; i < _missions.Count; i++)
            {
                FireMission m = _missions[i];
                if (m.Target == s && m.Kind == FireMissionKind.Harass && m.Cover > 0 && (best == null || m.Cover > best.Cover)) best = m;
            }

            if (best == null) return size;
            Credit(best, kind, killed, false);
            Touch();
            return kept;
        }

        /// <summary>
        /// Protección final ante un grupo a corta distancia: cada misión sobre el sector tira su salva por
        /// pieza; los batidos no llegan (al menos uno sí). <paramref name="wear"/> es el factor del desgaste
        /// de las posiciones. Devuelve el tamaño del grupo que alcanza el acceso.
        /// </summary>
        internal int FinalFire(FrontSector s, InfectedDefinition kind, int size, bool horde, StringBuilder alerts, out double wear, out bool changed)
        {
            wear = 1;
            changed = false;
            if (!Active || size <= 1) return size;
            for (int i = 0; i < _missions.Count && size > 1; i++)
            {
                FireMission m = _missions[i];
                if (m.Target != s || m.Kind != FireMissionKind.FinalProtective) continue;
                double cover = CoverOf(m);
                bool ch;
                int fired = Fire(m, m.Definition.Salvo * TubesOf(m), alerts, out ch);
                changed |= ch;
                if (fired <= 0) continue;
                m.Cover = cover;
                int killed = Math.Min(size - 1, KillsOf(m, fired, kind, size));
                Credit(m, kind, killed, horde);
                size -= killed;
                wear *= 1 - m.Definition.WearCut * cover;
            }

            Touch();
            return size;
        }

        // ---------------------------------------------------------------- Presión

        /// <summary>Tamaño medio de la clase en la composición de la fase.</summary>
        public double MeanKindSize()
        {
            ThreatStageDefinition stage = Threat != null ? Threat.Stage : null;
            if (stage == null || stage.Mix.Count == 0) return 1;
            double total = 0, size = 0;
            for (int i = 0; i < stage.Mix.Count; i++)
            {
                total += stage.Mix[i].Weight;
                size += stage.Mix[i].Weight * stage.Mix[i].Infected.Size;
            }

            return total > 0 ? size / total : 1;
        }

        /// <summary>Mide la presión de cada sector con la fase del día y la amenaza; fija su nivel.</summary>
        internal void Measure(DayPhase phase, double threat)
        {
            double kind = MeanKindSize();
            Horde h = Threat != null ? Threat.Horde : null;
            ActivityPeak p = Threat != null ? Threat.Peak : null;
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorFires f = _sectors[i];
                FrontSector s = f.Front;
                double chance = PerimeterSystem.ContactChance(s, phase, threat) * (Threat != null ? Threat.SectorFactor(s) : 1);
                double group = Math.Max(1, MeanGroup * s.Sector.ThreatLevel * (phase == DayPhase.Night ? 1.5 : 1) * kind);
                f.Chance = chance;
                double horde = h != null && h.Warned && h.Sector == s && !s.Fallen ? h.Remaining / HordeHorizonHours : 0;
                f.Horde = horde;
                f.Pressure = chance * 60 * group + horde;
                f.Mitigated = chance * (1 - f.Suppression) * 60 * group * (1 - f.Attrition) + horde;
                // El motivo se compone solo cuando cambia (sin asignaciones por ciclo).
                PressureLevel level = PressureLevel.Normal;
                int code = 0;
                long arg = 0;
                if (s.Fallen) code = 1;
                else if (h != null && h.Warned && h.Sector == s)
                {
                    level = PressureLevel.Emergency;
                    code = h.Started ? 2 : 3;
                    arg = h.Started ? h.Wave * 100 + h.Waves : h.StartAt;
                }
                else if (p != null && p.Started && p.Sector == s)
                {
                    level = PressureLevel.Emergency;
                    code = 4;
                    arg = p.EndAt;
                }
                else if (p != null && p.Sector == s)
                {
                    level = PressureLevel.Elevated;
                    code = 5;
                    arg = p.StartAt;
                }
                else if (h != null && h.Warned && (h.Sector == s.Left || h.Sector == s.Right))
                {
                    level = PressureLevel.Elevated;
                    code = 6;
                    arg = h.Sector.Index;
                }
                else if (p != null && p.Started && (p.Sector == s.Left || p.Sector == s.Right))
                {
                    level = PressureLevel.Elevated;
                    code = 7;
                    arg = p.Sector.Index;
                }
                else if (s.Pressure > 1 + 1e-9)
                {
                    level = PressureLevel.Elevated;
                    code = 8;
                    arg = (long)Math.Round(s.Pressure * 10);
                }

                f.Level = level;
                if (code != f.ReasonCode || arg != f.ReasonArg)
                {
                    f.ReasonCode = code;
                    f.ReasonArg = arg;
                    f.Reason = ReasonText(code, h, p, s);
                }
            }
        }

        private static string ReasonText(int code, Horde h, ActivityPeak p, FrontSector s)
        {
            switch (code)
            {
                case 1: return "SECTOR CAÍDO";
                case 2: return "HORDA EN CURSO, OLEADA " + h.Wave + " DE " + h.Waves;
                case 3: return "HORDA ANUNCIADA: PRIMER CONTACTO A LAS " + ThreatState.Clock(h.StartAt);
                case 4: return "PICO DE ACTIVIDAD EN CURSO HASTA LAS " + ThreatState.Clock(p.EndAt);
                case 5: return "PICO DE ACTIVIDAD ANUNCIADO PARA LAS " + ThreatState.Clock(p.StartAt);
                case 6: return "HORDA SOBRE EL SECTOR VECINO " + h.Sector.Callsign;
                case 7: return "PICO DE ACTIVIDAD EN EL SECTOR VECINO " + p.Sector.Callsign;
                case 8: return "VECINO CAÍDO: CONTACTOS ×" + s.Pressure.ToString("0.0", CultureInfo.InvariantCulture);
                default: return string.Empty;
            }
        }

        // ---------------------------------------------------------------- Misiones

        internal FireMission Open(FireMissionDefinition def, FrontSector target, FrontSector source, long now, long end, bool auto)
        {
            var m = new FireMission
            {
                Number = NextNumber++, Definition = def, Target = target, Source = source, StartAt = now, EndAt = end, Auto = auto,
            };
            // El hostigamiento rompe el fuego con una salva al abrirse; después sigue a su ritmo.
            if (def.Kind == FireMissionKind.Harass) m.Debt = HarassSalvo;
            _missions.Add(m);
            Of(source).Unit.Mission = m;
            Of(target).Missions++;
            TotalMissions++;
            if (auto) TotalAuto++;
            m.Cover = CoverOf(m);
            Touch();
            return m;
        }

        /// <summary>Cierra la misión y la asienta en el historial con su motivo. Devuelve el parte.</summary>
        internal string Close(FireMission m, string reason)
        {
            _missions.Remove(m);
            FireUnit u = Of(m.Source).Unit;
            if (u.Mission == m) u.Mission = null;
            TotalAvoided += m.Avoided;
            var r = new FireMissionRecord
            {
                Number = m.Number, When = ThreatState.When(m.StartAt), Name = m.Definition.Short, Target = m.Target.Callsign, Source = m.Source.Callsign, Auto = m.Auto,
                Fired = m.Fired, Killed = m.Killed, Avoided = m.Avoided, Reason = reason,
            };
            _history.Insert(0, r);
            while (_history.Count > MaxHistory) _history.RemoveAt(_history.Count - 1);
            Touch();
            return Summary(m, reason);
        }

        public static string Summary(FireMission m, string reason)
        {
            var sb = new StringBuilder(160);
            sb.Append("MISIÓN DE FUEGO ").Append(m.Number).Append(" (").Append(m.Definition.Short).Append(" SOBRE ").Append(m.Target.Callsign).Append(") TERMINADA: ").Append(reason)
                .Append(". ").Append(m.Fired).Append(m.Fired == 1 ? " GRANADA, " : " GRANADAS, ").Append(m.Killed).Append(m.Killed == 1 ? " INFECTADO BATIDO" : " INFECTADOS BATIDOS");
            if (m.Kind == FireMissionKind.Harass) sb.Append(", ").Append(m.Avoided.ToString("0.0", CultureInfo.InvariantCulture)).Append(" CONTACTOS EVITADOS (ESTIMACIÓN)");
            return sb.ToString();
        }

        /// <summary>"SECCIÓN DE MORTEROS DE CE: 1 PIEZA, 14 GRANADAS".</summary>
        public static string UnitText(FireUnit u)
            => "SECCIÓN DE MORTEROS DE " + u.Sector.Callsign + ": " + u.Tubes + (u.Tubes == 1 ? " PIEZA, " : " PIEZAS, ") + u.Rounds + (u.Rounds == 1 ? " GRANADA" : " GRANADAS");

        public static string Label(PressureLevel level)
        {
            switch (level)
            {
                case PressureLevel.Emergency: return "EMERGENCIA";
                case PressureLevel.Elevated: return "ELEVADA";
                default: return "NORMAL";
            }
        }

        /// <summary>Granadas en el depósito del puesto del sector (infinito si repone el Alto Mando; NaN sin dato).</summary>
        public double DepotOf(FrontSector s)
        {
            if (Endurance == null) return double.NaN;
            SectorEndurance e = Endurance.Of(s);
            if (e == null) return double.NaN;
            for (int i = 0; i < e.Lines.Length; i++)
            {
                if (e.Lines[i].Definition.WeaponClass == WeaponClass.Mortar) return e.Lines[i].Depot;
            }

            return double.NaN;
        }

        /// <summary>Cláusula del parte de situación: misiones en curso, granadas y batidos.</summary>
        public string SitrepClause()
        {
            if (!Active || (TotalMissions == 0 && _missions.Count == 0)) return string.Empty;
            var sb = new StringBuilder(160);
            sb.Append("APOYO DE FUEGOS ").Append(Automatic ? "CON PLAN AUTOMÁTICO" : "A ORDEN DEL MANDO").Append(": ");
            if (_missions.Count == 0) sb.Append("SIN MISIONES EN CURSO");
            else
            {
                for (int i = 0; i < _missions.Count; i++)
                {
                    FireMission m = _missions[i];
                    if (i > 0) sb.Append(", ");
                    sb.Append(m.Definition.Short).Append(" SOBRE ").Append(m.Target.Callsign).Append(" DESDE ").Append(m.Source.Callsign);
                }
            }

            sb.Append(". DESDE EL ENLACE ").Append(TotalMissions).Append(TotalMissions == 1 ? " MISIÓN, " : " MISIONES, ").Append(TotalRounds).Append(" GRANADAS, ")
                .Append(TotalShelled).Append(" INFECTADOS BATIDOS");
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.fires";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("active", Active).Set("minute", Minute).Set("now", Now).Set("auto", Automatic).Set("next", NextNumber);
            if (TotalMissions > 0)
            {
                root.Set("missions", TotalMissions).Set("autoMissions", TotalAuto).Set("rounds", TotalRounds).Set("shelled", TotalShelled)
                    .Set("avoided", TotalAvoided);
            }

            var sectors = new JsonArray();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorFires f = _sectors[i];
                if (f.Missions == 0 && f.CloseSeen == 0) continue;
                sectors.Add(new JsonObject().Set("s", f.Front.Sector.Id).Set("m", f.Missions).Set("r", f.Rounds).Set("k", f.Shelled)
                    .Set("a", f.Avoided).Set("c", f.CloseSeen));
            }

            root.Set("sectors", sectors);
            var list = new JsonArray();
            for (int i = 0; i < _missions.Count; i++)
            {
                FireMission m = _missions[i];
                list.Add(new JsonObject().Set("n", m.Number).Set("d", m.Definition.Id).Set("t", m.Target.Sector.Id).Set("s", m.Source.Sector.Id).Set("a", m.StartAt)
                    .Set("e", m.EndAt).Set("auto", m.Auto).Set("f", m.Fired).Set("k", m.Killed).Set("g", m.Groups).Set("v", m.Avoided)
                    .Set("c", m.Cover).Set("x", m.Short).Set("b", m.Debt));
            }

            root.Set("list", list);
            var history = new JsonArray();
            for (int i = 0; i < _history.Count; i++)
            {
                FireMissionRecord r = _history[i];
                history.Add(new JsonObject().Set("n", r.Number).Set("w", r.When).Set("m", r.Name).Set("t", r.Target).Set("s", r.Source).Set("auto", r.Auto).Set("f", r.Fired)
                    .Set("k", r.Killed).Set("v", r.Avoided).Set("r", r.Reason));
            }

            root.Set("history", history);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Active = state.GetBool("active", false);
            Minute = Math.Max(0, state.GetLong("minute", 0));
            Now = Math.Max(0, state.GetLong("now", 0));
            Automatic = state.GetBool("auto", false);
            NextNumber = Math.Max(1, state.GetInt("next", 1));
            TotalMissions = Math.Max(0, state.GetInt("missions", 0));
            TotalAuto = Math.Max(0, state.GetInt("autoMissions", 0));
            TotalRounds = Math.Max(0, state.GetInt("rounds", 0));
            TotalShelled = Math.Max(0, state.GetInt("shelled", 0));
            TotalAvoided = Math.Max(0, state.GetDouble("avoided", 0));
            _missions.Clear();
            _history.Clear();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorFires f = _sectors[i];
                f.Missions = f.Rounds = f.Shelled = f.CloseSeen = 0;
                f.Avoided = f.Suppression = f.Attrition = 0;
                f.Unit.Mission = null;
            }

            JsonArray sectors = state.GetArray("sectors", true);
            for (int i = 0; i < sectors.Count; i++)
            {
                JsonObject o = sectors[i].AsObject();
                SectorFires f = Find(o.GetString("s", string.Empty));
                if (f == null)
                {
                    context?.Warn("SECTOR DESCARTADO DEL APOYO DE FUEGOS: " + o.GetString("s", string.Empty));
                    continue;
                }

                f.Missions = Math.Max(0, o.GetInt("m", 0));
                f.Rounds = Math.Max(0, o.GetInt("r", 0));
                f.Shelled = Math.Max(0, o.GetInt("k", 0));
                f.Avoided = Math.Max(0, o.GetDouble("a", 0));
                f.CloseSeen = Math.Max(0, o.GetInt("c", 0));
            }

            JsonArray list = state.GetArray("list", true);
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = list[i].AsObject();
                FireMissionDefinition def;
                FrontSector target = Perimeter.Find(o.GetString("t", string.Empty)), source = Perimeter.Find(o.GetString("s", string.Empty));
                if (!Catalog.FireMissions.TryGet(o.GetString("d", string.Empty), out def) || target == null || source == null || Of(source).Unit.Mission != null)
                {
                    context?.Warn("MISIÓN DE FUEGO DESCARTADA AL CARGAR: " + o.GetInt("n", 0));
                    continue;
                }

                var m = new FireMission
                {
                    Number = o.GetInt("n", 0), Definition = def, Target = target, Source = source, StartAt = o.GetLong("a", 0), EndAt = o.GetLong("e", 0),
                    Auto = o.GetBool("auto", false), Fired = Math.Max(0, o.GetInt("f", 0)), Killed = Math.Max(0, o.GetInt("k", 0)), Groups = Math.Max(0, o.GetInt("g", 0)),
                    Avoided = Math.Max(0, o.GetDouble("v", 0)), Cover = Math.Max(0, o.GetDouble("c", 0)), Short = o.GetBool("x", false), Debt = Math.Max(0, o.GetDouble("b", 0)),
                };
                _missions.Add(m);
                Of(source).Unit.Mission = m;
            }

            JsonArray history = state.GetArray("history", true);
            for (int i = 0; i < history.Count && _history.Count < MaxHistory; i++)
            {
                JsonObject o = history[i].AsObject();
                _history.Add(new FireMissionRecord
                {
                    Number = o.GetInt("n", 0), When = o.GetString("w", string.Empty), Name = o.GetString("m", string.Empty), Target = o.GetString("t", string.Empty),
                    Source = o.GetString("s", string.Empty), Auto = o.GetBool("auto", false), Fired = o.GetInt("f", 0), Killed = o.GetInt("k", 0),
                    Avoided = o.GetDouble("v", 0), Reason = o.GetString("r", string.Empty),
                });
            }

            Touch();
        }

        /// <summary>Tras cargar: secciones con las piezas ya restauradas y el efecto del hostigamiento en curso.</summary>
        internal void Resume()
        {
            Sync();
            Spread();
        }

        /// <summary>Reparte la cobertura de las misiones de hostigamiento en el efecto de su sector.</summary>
        internal void Spread()
        {
            for (int i = 0; i < _sectors.Count; i++) _sectors[i].Suppression = _sectors[i].Attrition = 0;
            for (int i = 0; i < _missions.Count; i++)
            {
                FireMission m = _missions[i];
                if (m.Kind != FireMissionKind.Harass || m.Cover <= 0) continue;
                SectorFires t = Of(m.Target);
                t.Suppression = 1 - (1 - t.Suppression) * (1 - m.Definition.Suppression * m.Cover);
                t.Attrition = 1 - (1 - t.Attrition) * (1 - m.Definition.Attrition * m.Cover);
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Minute).Add(Now).Add(Automatic).Add(NextNumber).Add(TotalMissions).Add(TotalAuto).Add(TotalRounds).Add(TotalShelled)
                .Add(Math.Round(TotalAvoided * 1000)).Add(_missions.Count);
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorFires f = _sectors[i];
                hasher.Add(f.Missions).Add(f.Rounds).Add(f.Shelled).Add(Math.Round(f.Avoided * 1000)).Add(f.CloseSeen);
            }

            for (int i = 0; i < _missions.Count; i++)
            {
                FireMission m = _missions[i];
                hasher.Add(m.Number).Add(m.Definition.Id).Add(m.Target.Index).Add(m.Source.Index).Add(m.StartAt).Add(m.EndAt).Add(m.Auto).Add(m.Fired).Add(m.Killed)
                    .Add(m.Groups).Add(Math.Round(m.Avoided * 1000)).Add(Math.Round(m.Cover * 1000)).Add(m.Short).Add(Math.Round(m.Debt * 1000));
            }

            hasher.Add(_history.Count);
            for (int i = 0; i < _history.Count; i++) hasher.Add(_history[i].Number).Add(_history[i].Reason).Add(_history[i].Fired).Add(_history[i].Killed);
        }
    }
}
