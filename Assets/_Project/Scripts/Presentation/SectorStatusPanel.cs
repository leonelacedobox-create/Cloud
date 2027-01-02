using System;
using System.Collections.Generic;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recovery;
using Retaguardia.Core;
using Retaguardia.Core.Text;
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
        private readonly int[] _counts = new int[4];
        private readonly TextComposer _text = new TextComposer(256);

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

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        internal TextComposer AddShape(TextComposer into) => Visible ? into.Add('S').Add(_factors.Count).Add(Fallen ? "F" : string.Empty) : into.Add('-');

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
            // 0.0.96: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            SectorIntegrityState.AddPercent(t.Begin().Add(green.Name).Add(" DESDE "), green.Floor).Add(" (VUELVE AL ");
            SectorIntegrityState.AddPercent(t, green.Floor + green.Margin).Add(") · ").Add(amber.Name).Add(" DESDE ");
            SectorIntegrityState.AddPercent(t, amber.Floor).Add(" (VUELVE AL ");
            ThresholdText = SectorIntegrityState.AddPercent(t, amber.Floor + amber.Margin).Add(") · ").Add(red.Name).Add(" POR DEBAJO").Text(ThresholdText);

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
                row.Title = SectorIntegrityState.AddPercent(t.Begin().Add(d.Name).Add(" · PESO "), d.Weight).Text(row.Title);
                if (s.Fallen) row.ValueText = "SIN MEDIDA: SECTOR CAÍDO";
                else
                {
                    AddReference(SectorIntegritySystem.AddMeasured(t.Begin(), d, s).Add(" · REFERENCIA "), d).Add(" · APORTA ").Add(Math.Round(d.Weight * v * 100), "0").Add(" DE ")
                        .Add(Math.Round(d.Weight * 100), "0").Add(" PUNTOS");
                    row.ValueText = t.Text(row.ValueText);
                }
            }

            long since = Math.Max(0, state.Minute - s.Since);
            if (s.Fallen)
            {
                AddAgo(t.Begin().Add(StatusLabel).Add(" DESDE HACE "), since).Add(". SIN GUARNICIÓN, SIN POSICIONES Y SIN PUESTO: LA PRESIÓN DEL SECTOR CARGA SOBRE SUS VECINOS");
                RecoveryState recovery;
                SectorInfestation inf;
                if (game.Context.Services.TryGet(out recovery) && recovery.Configured && (inf = recovery.Of(front)) != null && inf.Active)
                {
                    RecoveryState.AddCount(t.Add(". "), inf.Infected).Add(" INFECTADOS OCUPAN EL INTERIOR");
                }

                StatusText = t.Text(StatusText);
            }
            else
            {
                t.Begin().Add(StatusLabel);
                if (s.Changes > 0) AddAgo(t.Add(" DESDE HACE "), since);
                else t.Add(" DESDE EL ENLACE");
                SectorIntegrityState.AddIndexPercent(t.Add(" · INTEGRIDAD "), s.Index);
                if (limiting != null) SectorIntegritySystem.AddFactorText(t.Add(" · LIMITA: "), limiting, s);
                if (s.Recoveries > 0)
                {
                    t.Add(" · RECUPERADO ");
                    if (s.Recoveries == 1) t.Add("UNA VEZ");
                    else t.Add(s.Recoveries).Add(" VECES");
                }

                StatusText = t.Text(StatusText);
            }

            if (s.Fallen)
            {
                ControlText = "CONTROL DEL INTERIOR PERDIDO";
                BreachText = "SIN CONTACTOS PROPIOS: LAS OLEADAS QUE LLEGAN CARGAN SOBRE EL VECINO MÁS DÉBIL";
            }
            else
            {
                bool quiet = s.LastBreach < 0 || state.Minute - s.LastBreach >= SectorIntegrityState.QuietMinutes;
                SectorIntegrityState.AddPoints(t.Begin().Add("CONTROL DEL INTERIOR "), s.Control).Add(" · ");
                if (s.Front.Manned == 0) t.Add("SIN NADIE EN POSICIÓN: PIERDE ").Add(Math.Round(fallen.AbandonPerHour), "0").Add(" PUNTOS/H");
                else if (s.Control >= SectorIntegrityState.FullControl - 1e-9) t.Add("COMPLETO");
                else
                {
                    t.Add("RECUPERA ").Add(Math.Round(current.ControlPerHour), "0").Add(" PUNTOS/H");
                    if (!quiet)
                    {
                        t.Add(" TRAS ").Add(SectorIntegrityState.QuietMinutes / 60).Add(" H SIN INFILTRACIONES (FALTAN ");
                        AddAgo(t, SectorIntegrityState.QuietMinutes - (state.Minute - s.LastBreach)).Add(')');
                    }
                }

                ControlText = t.Text(ControlText);
                t.Begin().Add("CADA INFECTADO INFILTRADO: ").Add(Math.Round(current.BreachLoss), "0").Add(" PUNTOS, MÁXIMO ").Add(Math.Round(current.BreachCap), "0").Add(" POR INFILTRACIÓN");
                if (s.RiskText.Length > 0) t.Add(" · ").Add(s.RiskText);
                BreachText = t.Text(BreachText);
            }

            if (s.Breaches == 0) HistoryText = "SIN INFILTRACIONES DESDE EL ENLACE";
            else
            {
                AddAgo(t.Begin().Add("INFILTRACIONES ").Add(s.Breaches).Add(" (").Add(s.BreachedInfected).Add(" INFECTADOS) · ÚLTIMA HACE "), state.Minute - s.LastBreach).Add(" · ")
                    .Add(Math.Round(s.ControlLost), "0").Add(" PUNTOS DE CONTROL PERDIDOS");
                HistoryText = t.Text(HistoryText);
            }

            int[] counts = _counts;
            Array.Clear(counts, 0, counts.Length);
            int known = 0;
            for (int i = 0; i < _hours.Length; i++)
            {
                int v = state.HourStatus(s, _hours.Length - 1 - i);
                _hours[i] = v;
                if (v < 0) continue;
                counts[v]++;
                known++;
            }

            t.Begin().Add("ÚLTIMAS 24 H:");
            if (known == 0) t.Add(" SIN DATOS");
            for (int k = 0; k < counts.Length; k++)
            {
                if (counts[k] == 0) continue;
                t.Add(t.Length > 13 ? " · " : " ").Add(counts[k]).Add(" H ").Add(state.Label((SectorStatus)k));
            }

            HoursText = t.Text(HoursText);
            if (s.Fallen) FallText = s.FallText;
            else
            {
                SectorIntegrityState.AddPercent(t.Begin().Add("SI CAE: REPLIEGUE BAJO PRESIÓN ("), fallen.RoutLoss)
                    .Add(" DE BAJAS), ARMAS DE DOTACIÓN ABANDONADAS, POSICIONES ARRASADAS Y DEPÓSITO DEL PUESTO PERDIDO.")
                    .Add(" CONTACTOS ×").Add(1 + fallen.Pressure, "0.##").Add(" EN CADA VECINO Y ACCESOS DE FLANCO ×").Add(fallen.Flank, "0.##").Add(". CAE CON EL CONTROL DEL INTERIOR A CERO");
                FallText = t.Text(FallText);
            }

            state.AddCountsText(t.Begin()).Add(" · DESDE EL ENLACE: ").Add(state.TotalChanges).Add(state.TotalChanges == 1 ? " CAMBIO DE ESTADO, " : " CAMBIOS DE ESTADO, ")
                .Add(state.TotalBreaches).Add(state.TotalBreaches == 1 ? " INFILTRACIÓN, " : " INFILTRACIONES, ").Add(state.TotalFalls).Add(state.TotalFalls == 1 ? " SECTOR CAÍDO" : " SECTORES CAÍDOS");
            if (state.TotalFalls > 0)
            {
                t.Add(" (").Add(state.TotalRoutLosses).Add(" BAJAS EN LOS REPLIEGUES, ").Add(Math.Round(state.TotalDepotLost), "0").Add(" UNIDADES PERDIDAS CON LOS DEPÓSITOS)");
            }

            if (state.TotalRecoveries > 0) t.Add(", ").Add(state.TotalRecoveries).Add(state.TotalRecoveries == 1 ? " RECUPERADO" : " RECUPERADOS");
            TotalsText = t.Text(TotalsText);
        }

        private static TextComposer AddReference(TextComposer into, IntegrityFactorDefinition d)
        {
            switch (d.Factor)
            {
                case IntegrityFactor.Supply: return into.Add(d.Reference, "0.##").Add(" DÍAS");
                case IntegrityFactor.Manning: return SectorIntegrityState.AddPercent(into, d.Reference).Add(" DE LA PLANTILLA");
                default: return SectorIntegrityState.AddPercent(into, d.Reference);
            }
        }

        internal static string Ago(long minutes)
        {
            minutes = Math.Max(0, minutes);
            if (minutes < 60) return minutes + " MIN";
            long h = minutes / 60, m = minutes % 60;
            if (h >= 48) return (h / 24) + " DÍAS " + (h % 24) + " H";
            return m == 0 ? h + " H" : h + " H " + m + " MIN";
        }

        /// <summary>El mismo texto que <see cref="Ago"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        internal static TextComposer AddAgo(TextComposer into, long minutes)
        {
            minutes = Math.Max(0, minutes);
            if (minutes < 60) return into.Add(minutes).Add(" MIN");
            long h = minutes / 60, m = minutes % 60;
            if (h >= 48) return into.Add(h / 24).Add(" DÍAS ").Add(h % 24).Add(" H");
            into.Add(h).Add(" H");
            return m == 0 ? into : into.Add(' ').Add(m).Add(" MIN");
        }
    }
}
