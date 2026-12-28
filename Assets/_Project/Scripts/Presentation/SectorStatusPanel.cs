using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recovery;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Factor del índice de integridad del sector seleccionado.</summary>
    public sealed class IntegrityFactorRow
    {
        /// <summary>"SOLIDEZ DEL FRENTE · PESO 35 %".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"16 % · REFERENCIA 40 % · APORTA 14 DE 35 PUNTOS".</summary>
        public string ValueText { get; internal set; } = string.Empty;

        /// <summary>Valor del factor (0–1).</summary>
        public double Value { get; internal set; }

        /// <summary>El factor que más resta al índice.</summary>
        public bool Limiting { get; internal set; }

        /// <summary>Factor por debajo de la mitad.</summary>
        public bool Low { get; internal set; }
    }

    /// <summary>
    /// Panel "ESTADO DEL SECTOR" de la pestaña FRENTE (0.0.46): estado (verde, ámbar, rojo, caído), índice
    /// de integridad con sus umbrales, los cinco factores con el que más resta, control del interior con su
    /// recuperación y lo que costaría una infiltración, historial de las últimas 24 h, consecuencias de una
    /// caída y, si cayó, su balance.
    /// </summary>
    public sealed class SectorStatusPanel
    {
        private readonly List<IntegrityFactorRow> _factors = new List<IntegrityFactorRow>();
        private readonly int[] _hours = new int[SectorIntegrityState.Window];

        public bool Visible { get; private set; }

        /// <summary>Estado del sector seleccionado.</summary>
        public SectorStatus Status { get; private set; }

        /// <summary>"ÁMBAR".</summary>
        public string StatusLabel { get; private set; } = string.Empty;

        /// <summary>"ÁMBAR DESDE HACE 3 H 20 MIN · INTEGRIDAD 62 % · LIMITA: MUNICIÓN A MANO 31 %".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>Índice de integridad (0–1).</summary>
        public double Index { get; private set; }

        /// <summary>Suelos de los estados VERDE y ÁMBAR, para las marcas de la barra.</summary>
        public double GreenFloor { get; private set; }

        public double AmberFloor { get; private set; }

        /// <summary>"VERDE DESDE 70 % (VUELVE AL 75 %) · ÁMBAR DESDE 45 % (VUELVE AL 50 %) · ROJO POR DEBAJO".</summary>
        public string ThresholdText { get; private set; } = string.Empty;

        /// <summary>Control del interior (0–1).</summary>
        public double Control { get; private set; }

        /// <summary>"CONTROL DEL INTERIOR 64 % · RECUPERA 3 PUNTOS/H TRAS 1 H SIN INFILTRACIONES".</summary>
        public string ControlText { get; private set; } = string.Empty;

        /// <summary>"CADA INFECTADO INFILTRADO: 1.5 PUNTOS, MÁXIMO 25 POR INFILTRACIÓN · PUEDE CAER CON 3 INFILTRACIONES MÁS".</summary>
        public string BreachText { get; private set; } = string.Empty;

        /// <summary>"INFILTRACIONES 4 (62 INFECTADOS) · ÚLTIMA HACE 2 H · 88 PUNTOS DE CONTROL PERDIDOS".</summary>
        public string HistoryText { get; private set; } = string.Empty;

        /// <summary>"ÚLTIMAS 24 H: 18 H VERDE · 6 H ÁMBAR".</summary>
        public string HoursText { get; private set; } = string.Empty;

        /// <summary>Peor estado por hora, de la más antigua (índice 0) a la hora en curso; −1 sin dato.</summary>
        public IReadOnlyList<int> Hours => _hours;

        /// <summary>"SI CAE: REPLIEGUE BAJO PRESIÓN (15 % DE BAJAS) …" o el balance de la caída.</summary>
        public string FallText { get; private set; } = string.Empty;

        /// <summary>"4 VERDE · 1 ÁMBAR · 1 ROJO · 0 CAÍDOS · DESDE EL ENLACE: 12 CAMBIOS DE ESTADO, 0 SECTORES CAÍDOS".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>El sector seleccionado está en rojo o caído.</summary>
        public bool Alert { get; private set; }

        public bool Fallen { get; private set; }

        public IReadOnlyList<IntegrityFactorRow> Factors => _factors;

        internal string Shape() => Visible ? "S" + _factors.Count + (Fallen ? "F" : string.Empty) : "-";

        internal void Refresh(GameManager game, FrontSector front)
        {
            SectorIntegrityState state;
            SectorIntegrity s;
            if (game == null || front == null || !game.Context.Services.TryGet(out state) || !state.Active || (s = state.Of(front)) == null)
            {
                Visible = false;
                _factors.Clear();
                return;
            }

            Visible = true;
            Status = s.Status;
            Fallen = s.Fallen;
            Alert = s.Status >= SectorStatus.Red;
            StatusLabel = state.Label(s.Status);
            Index = s.Index;
            Control = s.Control / SectorIntegrityState.FullControl;
            SectorStatusDefinition green = state.Definition(SectorStatus.Green), amber = state.Definition(SectorStatus.Amber), red = state.Definition(SectorStatus.Red);
            SectorStatusDefinition fallen = state.Definition(SectorStatus.Fallen), current = state.Definition(s.Status);
            GreenFloor = green.Floor;
            AmberFloor = amber.Floor;
            ThresholdText = green.Name + " DESDE " + SectorIntegrityState.Percent(green.Floor) + " (VUELVE AL " + SectorIntegrityState.Percent(green.Floor + green.Margin) + ") · "
                + amber.Name + " DESDE " + SectorIntegrityState.Percent(amber.Floor) + " (VUELVE AL " + SectorIntegrityState.Percent(amber.Floor + amber.Margin) + ") · " + red.Name + " POR DEBAJO";

            IntegrityFactorDefinition limiting = null;
            var defs = state.Catalog.IntegrityFactors;
            while (_factors.Count < defs.Count) _factors.Add(new IntegrityFactorRow());
            while (_factors.Count > defs.Count) _factors.RemoveAt(_factors.Count - 1);
            for (int i = 0; i < defs.Count; i++)
            {
                IntegrityFactorDefinition d = defs[i];
                IntegrityFactorRow row = _factors[i];
                double v = s.Fallen ? 0 : s.FactorOf(d.Factor);
                row.Value = v;
                row.Limiting = !s.Fallen && s.Limiting == d.Factor && v < 1 - 1e-9;
                row.Low = v < 0.5;
                if (row.Limiting) limiting = d;
                row.Title = d.Name + " · PESO " + SectorIntegrityState.Percent(d.Weight);
                row.ValueText = s.Fallen
                    ? "SIN MEDIDA: SECTOR CAÍDO"
                    : Measured(d, s) + " · REFERENCIA " + Reference(d) + " · APORTA " + Points(d.Weight * v) + " DE " + Points(d.Weight) + " PUNTOS";
            }

            long since = Math.Max(0, state.Minute - s.Since);
            if (s.Fallen)
            {
                StatusText = StatusLabel + " DESDE HACE " + Ago(since) + ". SIN GUARNICIÓN, SIN POSICIONES Y SIN PUESTO: LA PRESIÓN DEL SECTOR CARGA SOBRE SUS VECINOS";
                RecoveryState recovery;
                SectorInfestation inf;
                if (game.Context.Services.TryGet(out recovery) && recovery.Configured && (inf = recovery.Of(front)) != null && inf.Active)
                {
                    StatusText += ". " + RecoveryState.Count(inf.Infected) + " INFECTADOS OCUPAN EL INTERIOR";
                }
            }
            else
            {
                StatusText = StatusLabel + (s.Changes > 0 ? " DESDE HACE " + Ago(since) : " DESDE EL ENLACE") + " · INTEGRIDAD " + SectorIntegrityState.IndexPercent(s.Index)
                    + (limiting != null ? " · LIMITA: " + SectorIntegritySystem.FactorText(limiting, s) : string.Empty)
                    + (s.Recoveries > 0 ? " · RECUPERADO " + (s.Recoveries == 1 ? "UNA VEZ" : s.Recoveries + " VECES") : string.Empty);
            }

            if (s.Fallen)
            {
                ControlText = "CONTROL DEL INTERIOR PERDIDO";
                BreachText = "SIN CONTACTOS PROPIOS: LAS OLEADAS QUE LLEGAN CARGAN SOBRE EL VECINO MÁS DÉBIL";
            }
            else
            {
                bool quiet = s.LastBreach < 0 || state.Minute - s.LastBreach >= SectorIntegrityState.QuietMinutes;
                string recovery = s.Front.Manned == 0
                    ? "SIN NADIE EN POSICIÓN: PIERDE " + Num(fallen.AbandonPerHour) + " PUNTOS/H"
                    : s.Control >= SectorIntegrityState.FullControl - 1e-9
                        ? "COMPLETO"
                        : quiet
                            ? "RECUPERA " + Num(current.ControlPerHour) + " PUNTOS/H"
                            : "RECUPERA " + Num(current.ControlPerHour) + " PUNTOS/H TRAS " + (SectorIntegrityState.QuietMinutes / 60) + " H SIN INFILTRACIONES (FALTAN "
                              + Ago(SectorIntegrityState.QuietMinutes - (state.Minute - s.LastBreach)) + ")";
                ControlText = "CONTROL DEL INTERIOR " + SectorIntegrityState.Points(s.Control) + " · " + recovery;
                BreachText = "CADA INFECTADO INFILTRADO: " + Num(current.BreachLoss) + " PUNTOS, MÁXIMO " + Num(current.BreachCap) + " POR INFILTRACIÓN"
                    + (s.RiskText.Length > 0 ? " · " + s.RiskText : string.Empty);
            }

            HistoryText = s.Breaches == 0
                ? "SIN INFILTRACIONES DESDE EL ENLACE"
                : "INFILTRACIONES " + s.Breaches + " (" + s.BreachedInfected + " INFECTADOS) · ÚLTIMA HACE " + Ago(state.Minute - s.LastBreach) + " · "
                  + Num(s.ControlLost) + " PUNTOS DE CONTROL PERDIDOS";

            var counts = new int[4];
            int known = 0;
            for (int i = 0; i < _hours.Length; i++)
            {
                int v = state.HourStatus(s, _hours.Length - 1 - i);
                _hours[i] = v;
                if (v < 0) continue;
                counts[v]++;
                known++;
            }

            var hb = new StringBuilder("ÚLTIMAS 24 H:");
            if (known == 0) hb.Append(" SIN DATOS");
            for (int k = 0; k < counts.Length; k++)
            {
                if (counts[k] == 0) continue;
                hb.Append(hb.Length > 13 ? " · " : " ").Append(counts[k]).Append(" H ").Append(state.Label((SectorStatus)k));
            }

            HoursText = hb.ToString();
            FallText = s.Fallen
                ? s.FallText
                : "SI CAE: REPLIEGUE BAJO PRESIÓN (" + SectorIntegrityState.Percent(fallen.RoutLoss) + " DE BAJAS), ARMAS DE DOTACIÓN ABANDONADAS, POSICIONES ARRASADAS Y DEPÓSITO DEL PUESTO PERDIDO."
                  + " CONTACTOS ×" + Num2(1 + fallen.Pressure) + " EN CADA VECINO Y ACCESOS DE FLANCO ×" + Num2(fallen.Flank) + ". CAE CON EL CONTROL DEL INTERIOR A CERO";
            TotalsText = state.CountsText() + " · DESDE EL ENLACE: " + state.TotalChanges + (state.TotalChanges == 1 ? " CAMBIO DE ESTADO, " : " CAMBIOS DE ESTADO, ")
                + state.TotalBreaches + (state.TotalBreaches == 1 ? " INFILTRACIÓN, " : " INFILTRACIONES, ") + state.TotalFalls + (state.TotalFalls == 1 ? " SECTOR CAÍDO" : " SECTORES CAÍDOS")
                + (state.TotalFalls > 0 ? " (" + state.TotalRoutLosses + " BAJAS EN LOS REPLIEGUES, " + Num(state.TotalDepotLost) + " UNIDADES PERDIDAS CON LOS DEPÓSITOS)" : string.Empty)
                + (state.TotalRecoveries > 0 ? ", " + state.TotalRecoveries + (state.TotalRecoveries == 1 ? " RECUPERADO" : " RECUPERADOS") : string.Empty);
        }

        /// <summary>Lo medido sin el nombre del factor: "16 %", "28 DE 31 HOMBRES", "A CARGO DEL ALTO MANDO".</summary>
        private static string Measured(IntegrityFactorDefinition d, SectorIntegrity s)
        {
            string text = SectorIntegritySystem.FactorText(d, s);
            return text.StartsWith(d.Name, StringComparison.Ordinal) ? text.Substring(d.Name.Length).TrimStart(':', ' ') : text;
        }

        private static string Reference(IntegrityFactorDefinition d)
        {
            switch (d.Factor)
            {
                case IntegrityFactor.Supply: return Num2(d.Reference) + " DÍAS";
                case IntegrityFactor.Manning: return SectorIntegrityState.Percent(d.Reference) + " DE LA PLANTILLA";
                default: return SectorIntegrityState.Percent(d.Reference);
            }
        }

        private static string Points(double share) => Math.Round(share * 100).ToString("0", CultureInfo.InvariantCulture);

        private static string Num(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

        private static string Num2(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        internal static string Ago(long minutes)
        {
            minutes = Math.Max(0, minutes);
            if (minutes < 60) return minutes + " MIN";
            long h = minutes / 60, m = minutes % 60;
            if (h >= 48) return (h / 24) + " DÍAS " + (h % 24) + " H";
            return m == 0 ? h + " H" : h + " H " + m + " MIN";
        }
    }
}
