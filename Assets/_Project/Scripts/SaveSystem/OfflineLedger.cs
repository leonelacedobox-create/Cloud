using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.SaveSystem
{
    /// <summary>Renglón del parte de ausencia: un indicador leído al salir, al volver y, si lo pide el catálogo, su mínimo.</summary>
    public sealed class AbsenceRow
    {
        internal AbsenceRow(AbsenceDefinition definition, string label, string gauge)
        {
            Definition = definition;
            Label = label;
            Gauge = gauge;
        }

        public AbsenceDefinition Definition { get; }

        /// <summary>Texto del renglón: el nombre, con el sector o el calibre si el renglón se abrió.</summary>
        public string Label { get; }

        /// <summary>Clave del indicador leído.</summary>
        public string Gauge { get; }

        public double Before { get; internal set; } = double.NaN;

        public double After { get; internal set; } = double.NaN;

        /// <summary>Lectura más baja de la ausencia (renglones de mínimo).</summary>
        public double Low { get; internal set; } = double.NaN;

        /// <summary>Hora de campaña de la lectura más baja.</summary>
        public CampaignTime LowAt { get; internal set; }

        public double Delta => After - Before;

        /// <summary>Hubo lectura al salir o al volver (un sector sin enlace lee NaN y no entra en el parte).</summary>
        public bool Readable => !double.IsNaN(Before) || !double.IsNaN(After);

        public bool Changed => Readable && !(Same(Before, After) && (Definition.Mode != AbsenceMode.Low || Same(Low, Before)));

        /// <summary>El cambio es adverso: sube un acumulado o un nivel marcados como adversos, o baja un nivel que no lo es.</summary>
        public bool Adverse
        {
            get
            {
                if (!Readable || !Changed) return false;
                if (Definition.Mode == AbsenceMode.Delta) return Definition.Adverse && Delta > 1e-9;
                double d = After - Before;
                if (double.IsNaN(d)) return false;
                return Definition.Adverse ? d > 1e-9 : d < -1e-9;
            }
        }

        /// <summary>Valor del renglón: «+52 800 CART.» o «86 % → 50 % (MÍN. 42 % A LAS D+3 14:00)».</summary>
        public string Text
        {
            get
            {
                string unit = Definition.Unit.Length > 0 ? (Definition.Unit == "%" ? " %" : " " + Definition.Unit) : string.Empty;
                if (Definition.Mode == AbsenceMode.Delta)
                {
                    double d = double.IsNaN(Before) ? After : double.IsNaN(After) ? 0 : Delta;
                    return Signed(d * Definition.Scale, Definition.Decimals) + unit;
                }

                string text = Number(Scaled(Before), Definition.Decimals) + unit + " → " + Number(Scaled(After), Definition.Decimals) + unit;
                if (Definition.Mode == AbsenceMode.Low && !double.IsNaN(Low) && Scaled(Low) < Math.Min(Scaled(Before), Scaled(After)) - Math.Pow(10, -Definition.Decimals) / 2)
                {
                    text += " (MÍN. " + Number(Scaled(Low), Definition.Decimals) + unit + " A LAS " + LowAt + ")";
                }

                return text;
            }
        }

        /// <summary>Forma corta del parte de radio: «FAB. +52,800», «INTEG. 86→50 %».</summary>
        public string Brief
        {
            get
            {
                string unit = Definition.Unit == "%" ? " %" : string.Empty;
                if (Definition.Mode == AbsenceMode.Delta)
                {
                    double d = double.IsNaN(Before) ? After : double.IsNaN(After) ? 0 : Delta;
                    return Definition.Abbreviation + " " + Signed(d * Definition.Scale, Definition.Decimals);
                }

                return Definition.Abbreviation + " " + Number(Scaled(Before), Definition.Decimals) + "→" + Number(Scaled(After), Definition.Decimals) + unit;
            }
        }

        internal double Scaled(double v) => v * Definition.Scale;

        internal static bool Same(double a, double b) => (double.IsNaN(a) && double.IsNaN(b)) || Math.Abs(a - b) <= 1e-9;

        internal static string Number(double v, int decimals)
        {
            if (double.IsNaN(v)) return "---";
            if (double.IsInfinity(v)) return "SIN CONSUMO";
            double r = Math.Round(v, decimals);
            string text = decimals == 0 ? r.ToString("#,0", CultureInfo.InvariantCulture) : r.ToString("#,0." + new string('0', decimals), CultureInfo.InvariantCulture);
            return text.Replace(',', ' ');
        }

        internal static string Signed(double v, int decimals)
        {
            if (double.IsNaN(v)) return "---";
            string n = Number(Math.Abs(v), decimals);
            if (Math.Round(v, decimals) == 0) return n;
            return (v > 0 ? "+" : "-") + n;
        }
    }

    /// <summary>Sección del parte de ausencia con sus renglones legibles, en el orden del catálogo.</summary>
    public sealed class AbsenceSection
    {
        private readonly List<AbsenceRow> _rows = new List<AbsenceRow>();

        internal AbsenceSection(AbsenceDefinition definition)
        {
            Definition = definition;
        }

        public AbsenceDefinition Definition { get; }

        public string Name => Definition.Name;

        /// <summary>Todos los renglones legibles de la sección.</summary>
        public IReadOnlyList<AbsenceRow> Rows => _rows;

        internal List<AbsenceRow> List => _rows;

        /// <summary>Renglones que se muestran: los legibles, salvo los que el catálogo omite sin cambio.</summary>
        public IEnumerable<AbsenceRow> Shown
        {
            get
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    AbsenceRow r = _rows[i];
                    if (r.Readable && (r.Changed || !r.Definition.HideUnchanged)) yield return r;
                }
            }
        }
    }

    /// <summary>Parte INMEDIATO o FLASH emitido durante la ausencia.</summary>
    public readonly struct AbsenceDispatch
    {
        public AbsenceDispatch(CampaignTime time, Precedence precedence, LogChannel channel, string origin, string message)
        {
            Time = time;
            Precedence = precedence;
            Channel = channel;
            Origin = origin ?? string.Empty;
            Message = message ?? string.Empty;
        }

        public CampaignTime Time { get; }

        public Precedence Precedence { get; }

        public LogChannel Channel { get; }

        public string Origin { get; }

        public string Message { get; }
    }

    /// <summary>
    /// Libro de la ausencia (0.0.92): lee los indicadores de absence.json al salir y al volver, sigue los mínimos minuto a
    /// minuto, cuenta los partes por precedencia y recoge los partes INMEDIATO y FLASH que llegan durante la recuperación.
    /// No toca la simulación: solo lee.
    /// </summary>
    internal sealed class OfflineLedger : ILogSink
    {
        /// <summary>Partes INMEDIATO y FLASH que conserva el libro (los primeros; el resto solo se cuenta).</summary>
        public const int MaxDispatches = OfflineProgress.MaxDispatches;

        private readonly GameManager _game;
        private readonly List<AbsenceSection> _sections = new List<AbsenceSection>();
        private readonly List<AbsenceRow> _lows = new List<AbsenceRow>();
        private readonly List<AbsenceRow> _all = new List<AbsenceRow>();
        private readonly List<AbsenceDispatch> _dispatches = new List<AbsenceDispatch>();
        private readonly long[] _postedBefore = new long[LogLabels.PrecedenceCount];
        private readonly long[] _posted = new long[LogLabels.PrecedenceCount];
        private bool _attached;

        public OfflineLedger(GameManager game)
        {
            _game = game;
            GameCatalog catalog;
            if (!game.Context.Services.TryGet(out catalog) || catalog.Absence == null) return;
            AbsenceCatalog absence = catalog.Absence;
            foreach (AbsenceDefinition sectionDef in absence.Sections)
            {
                var section = new AbsenceSection(sectionDef);
                foreach (AbsenceDefinition line in absence.LinesOf(sectionDef))
                {
                    switch (line.Expand)
                    {
                        case AbsenceExpand.Sectors:
                            foreach (SectorDefinition s in catalog.Sectors) Add(section, new AbsenceRow(line, line.Name + " " + s.Name, line.Gauge + s.Id));
                            break;
                        case AbsenceExpand.Calibers:
                            foreach (CaliberDefinition c in catalog.Calibers) Add(section, new AbsenceRow(line, line.Name + " " + c.ShortName, line.Gauge + c.Id));
                            break;
                        default:
                            Add(section, new AbsenceRow(line, line.Name, line.Gauge));
                            break;
                    }
                }

                _sections.Add(section);
            }
        }

        public IReadOnlyList<AbsenceSection> Sections => _sections;

        public IReadOnlyList<AbsenceDispatch> Dispatches => _dispatches;

        /// <summary>Partes INMEDIATO y FLASH de la ausencia que no caben en el libro.</summary>
        public long DispatchesDropped { get; private set; }

        /// <summary>Partes emitidos durante la ausencia, por precedencia.</summary>
        public long PostedWith(Precedence p) => _posted[(int)p];

        private void Add(AbsenceSection section, AbsenceRow row)
        {
            section.List.Add(row);
            _all.Add(row);
            if (row.Definition.Mode == AbsenceMode.Low) _lows.Add(row);
        }

        public void Begin()
        {
            CampaignTime now = _game.CurrentTime;
            for (int i = 0; i < _all.Count; i++)
            {
                AbsenceRow r = _all[i];
                r.Before = _game.Context.Gauges.Read(r.Gauge);
                r.Low = r.Before;
                r.LowAt = now;
            }

            for (int p = 0; p < _postedBefore.Length; p++) _postedBefore[p] = _game.Log.PostedWith((Precedence)p);
            _game.Log.AddSink(this);
            _attached = true;
        }

        /// <summary>Lectura de los mínimos: la llama la recuperación al cerrar cada minuto de campaña.</summary>
        public void Sample()
        {
            if (_lows.Count == 0) return;
            CampaignTime now = _game.CurrentTime;
            for (int i = 0; i < _lows.Count; i++)
            {
                AbsenceRow r = _lows[i];
                double v = _game.Context.Gauges.Read(r.Gauge);
                if (double.IsNaN(v)) continue;
                if (double.IsNaN(r.Low) || v < r.Low - 1e-12)
                {
                    r.Low = v;
                    r.LowAt = now;
                }
            }
        }

        public void End()
        {
            if (_attached)
            {
                _game.Log.RemoveSink(this);
                _attached = false;
            }

            for (int i = 0; i < _all.Count; i++) _all[i].After = _game.Context.Gauges.Read(_all[i].Gauge);
            Sample();
            for (int p = 0; p < _posted.Length; p++) _posted[p] = _game.Log.PostedWith((Precedence)p) - _postedBefore[p];
            for (int s = 0; s < _sections.Count; s++) _sections[s].List.RemoveAll(r => !r.Readable);
        }

        public void Write(in LogEntry entry)
        {
            if (entry.Precedence < Precedence.Immediate) return;
            if (_dispatches.Count >= MaxDispatches)
            {
                DispatchesDropped++;
                return;
            }

            _dispatches.Add(new AbsenceDispatch(entry.Time, entry.Precedence, entry.Channel, entry.Origin, entry.Message));
        }

        /// <summary>Renglones del parte de radio, en el orden del catálogo.</summary>
        public IEnumerable<AbsenceRow> SummaryRows()
        {
            for (int s = 0; s < _sections.Count; s++)
            {
                IReadOnlyList<AbsenceRow> rows = _sections[s].Rows;
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Definition.Summary) yield return rows[i];
            }
        }
    }
}
