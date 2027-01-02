using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.SaveSystem;

namespace Retaguardia.Presentation
{
    /// <summary>Renglón a la vista del parte de ausencia.</summary>
    public readonly struct AbsenceLine
    {
        public AbsenceLine(string label, string value, bool adverse, bool changed)
        {
            Label = label;
            Value = value;
            Adverse = adverse;
            Changed = changed;
        }

        public string Label { get; }

        public string Value { get; }

        public bool Adverse { get; }

        public bool Changed { get; }
    }

    /// <summary>Sección a la vista del parte de ausencia.</summary>
    public sealed class AbsenceBlock
    {
        internal AbsenceBlock(string title)
        {
            Title = title;
        }

        public string Title { get; }

        public List<AbsenceLine> Lines { get; } = new List<AbsenceLine>();

        /// <summary>La sección tiene algún cambio adverso.</summary>
        public bool Adverse { get; internal set; }
    }

    /// <summary>Parte de radio recibido durante la ausencia.</summary>
    public readonly struct AbsenceNote
    {
        public AbsenceNote(string stamp, string origin, string text, Precedence precedence)
        {
            Stamp = stamp;
            Origin = origin;
            Text = text;
            Precedence = precedence;
        }

        public string Stamp { get; }

        public string Origin { get; }

        public string Text { get; }

        public Precedence Precedence { get; }
    }

    /// <summary>
    /// PARTE DE AUSENCIA (0.0.92): lo que la consola muestra al volver. Mientras la recuperación avanza, el porcentaje y la
    /// hora de campaña alcanzada; al cerrarla, la cabecera (tiempo fuera de línea, computado y no computado, régimen y alto),
    /// las secciones de absence.json con sus renglones y los partes INMEDIATO y FLASH recibidos, hasta que el mando lo
    /// asume. El mismo parte queda en la pestaña ARCHIVO. Los textos se componen una vez por parte; el avance, por punto
    /// porcentual.
    /// </summary>
    public sealed class AbsenceModel
    {
        private readonly List<KeyValuePair<string, string>> _header = new List<KeyValuePair<string, string>>();
        private readonly List<AbsenceBlock> _blocks = new List<AbsenceBlock>();
        private readonly List<AbsenceNote> _notes = new List<AbsenceNote>();
        private OfflineReport _bound;
        private OfflineReport _acknowledged;
        private int _shownPercent = -1;
        private bool _computing;

        public int Revision { get; private set; }

        /// <summary>La recuperación sigue en curso: la consola no acepta órdenes.</summary>
        public bool Computing => _computing;

        /// <summary>Fracción computada (0 a 1) mientras se recupera la ausencia.</summary>
        public double Progress { get; private set; }

        public string ProgressText { get; private set; } = string.Empty;

        /// <summary>Hay un parte de la sesión que dar (computado, o explicado si no se computó).</summary>
        public bool HasReport => _bound != null && _bound.Reported;

        /// <summary>El panel está a la vista: recuperación en curso, o parte sin asumir por el mando.</summary>
        public bool Open => _computing || (HasReport && !ReferenceEquals(_bound, _acknowledged));

        public string Title { get; private set; } = "PARTE DE AUSENCIA";

        /// <summary>Línea de estado bajo el título: el cómputo, el alto o la razón de no computar.</summary>
        public string Status { get; private set; } = string.Empty;

        /// <summary>El cómputo se detuvo por la regla de alto: la campaña espera en pausa.</summary>
        public bool Halted => _bound != null && _bound.Halted;

        public IReadOnlyList<KeyValuePair<string, string>> Header => _header;

        public IReadOnlyList<AbsenceBlock> Blocks => _blocks;

        public IReadOnlyList<AbsenceNote> Notes => _notes;

        public string NotesTitle { get; private set; } = string.Empty;

        /// <summary>Texto del parte para la pestaña ARCHIVO.</summary>
        public string Summary => _bound != null ? _bound.Summary : string.Empty;

        /// <summary>El mando asume el parte: el panel se retira y la consola vuelve a aceptar órdenes.</summary>
        public void Acknowledge()
        {
            if (_computing || _bound == null) return;
            _acknowledged = _bound;
            Revision++;
        }

        /// <summary>Vuelve a poner a la vista el parte de la sesión (botón de la pestaña ARCHIVO).</summary>
        public void Reopen()
        {
            if (_computing || !HasReport) return;
            _acknowledged = null;
            Revision++;
        }

        /// <summary>Refresco por cuadro con la recuperación en curso (o null) y el parte de la carga (o null).</summary>
        public void Refresh(OfflineCatchUp catchUp, OfflineReport report)
        {
            bool computing = catchUp != null && !catchUp.Closed;
            if (computing)
            {
                int percent = (int)Math.Floor(catchUp.Progress * 100);
                if (!_computing || percent != _shownPercent)
                {
                    _computing = true;
                    _shownPercent = percent;
                    Progress = catchUp.Progress;
                    Title = "CÓMPUTO DE AUSENCIA EN CURSO";
                    ProgressText = percent.ToString(CultureInfo.InvariantCulture) + " % · CAMPAÑA EN " + catchUp.CurrentTime
                        + " · " + NumberFormatter.FormatDuration(catchUp.DoneSeconds) + " DE " + NumberFormatter.FormatDuration(catchUp.TotalSeconds)
                        + " · " + catchUp.Report.RegimeName;
                    Status = "LA CAMPAÑA SE SIMULA A CADENCIA X1 CON EL MISMO MOTOR. NO SE ADMITEN ÓRDENES HASTA CERRAR EL CÓMPUTO.";
                    Revision++;
                }

                return;
            }

            if (_computing)
            {
                _computing = false;
                _shownPercent = -1;
                Progress = 1;
                Revision++;
            }

            if (ReferenceEquals(report, _bound)) return;
            _bound = report;
            Compose(report);
            Revision++;
        }

        private void Compose(OfflineReport r)
        {
            _header.Clear();
            _blocks.Clear();
            _notes.Clear();
            ProgressText = string.Empty;
            NotesTitle = string.Empty;
            if (r == null || !r.Reported)
            {
                Title = "PARTE DE AUSENCIA";
                Status = "SIN AUSENCIA COMPUTADA EN ESTA SESIÓN";
                return;
            }

            Title = "PARTE DE AUSENCIA";
            _header.Add(Pair("FUERA DE LÍNEA", NumberFormatter.FormatDuration(r.ElapsedRealSeconds)));
            _header.Add(Pair("RÉGIMEN", r.RegimeName));
            if (r.ArchivedPaused)
            {
                Status = "CAMPAÑA ARCHIVADA EN PAUSA POR EL MANDO: SIN CÓMPUTO DE AUSENCIA.";
                _header.Add(Pair("CAMPAÑA", r.FromTime + " (SIN AVANCE)"));
                return;
            }

            if (r.Disabled)
            {
                Status = "RÉGIMEN SIN CÓMPUTO: LA CAMPAÑA ESPERA AL MANDO DONDE SE ARCHIVÓ.";
                _header.Add(Pair("CAMPAÑA", r.FromTime + " (SIN AVANCE)"));
                return;
            }

            _header.Add(Pair("CAMPAÑA", r.FromTime + " → " + r.ToTime));
            _header.Add(Pair("COMPUTADO", NumberFormatter.FormatDuration(r.SimulatedSeconds) + " · " + CampaignSpan(r.SimulatedSeconds) + " DE CAMPAÑA · "
                + r.Ticks.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ') + " CICLOS"));
            if (r.NotComputedSeconds >= 1) _header.Add(Pair("NO COMPUTADO", NumberFormatter.FormatDuration(r.NotComputedSeconds) + (r.Capped ? " (LÍMITE DE AUSENCIA)" : string.Empty)));
            if (r.Halted)
            {
                _header.Add(Pair("ALTO", r.HaltText + " A LAS " + r.HaltedAt));
                Status = "CÓMPUTO DETENIDO: " + r.HaltText + " A LAS " + r.HaltedAt + ". LA CAMPAÑA QUEDA EN PAUSA A LA ESPERA DEL MANDO.";
            }
            else if (r.Interrupted)
            {
                Status = "RECUPERACIÓN INTERRUMPIDA POR FALLA DEL NÚCLEO. REVISE EL DIARIO DEL SISTEMA.";
            }
            else
            {
                Status = r.Capped ? "AUSENCIA COMPUTADA HASTA EL LÍMITE." : "AUSENCIA COMPUTADA POR COMPLETO.";
            }

            _header.Add(Pair("PARTES EN RED", r.FlashPosts.ToString(CultureInfo.InvariantCulture) + " FLASH · "
                + r.ImmediatePosts.ToString(CultureInfo.InvariantCulture) + " INMEDIATO · "
                + r.PriorityPosts.ToString(CultureInfo.InvariantCulture) + " PRIORITARIO · "
                + r.RoutinePosts.ToString(CultureInfo.InvariantCulture) + " RUTINA"));

            for (int s = 0; s < r.Sections.Count; s++)
            {
                AbsenceSection section = r.Sections[s];
                var block = new AbsenceBlock(section.Name);
                foreach (AbsenceRow row in section.Shown)
                {
                    bool adverse = row.Adverse;
                    block.Lines.Add(new AbsenceLine(row.Label, row.Text, adverse, row.Changed));
                    if (adverse) block.Adverse = true;
                }

                if (block.Lines.Count == 0) block.Lines.Add(new AbsenceLine("SIN NOVEDAD", string.Empty, false, false));
                _blocks.Add(block);
            }

            if (r.Changes.Count > 0)
            {
                var stock = new AbsenceBlock("EXISTENCIAS EN BASE");
                for (int i = 0; i < r.Changes.Count; i++)
                {
                    double d = r.Changes[i].Value;
                    stock.Lines.Add(new AbsenceLine(r.Changes[i].Key, (d >= 0 ? "+" : "-") + Math.Abs(d).ToString("#,0.##", CultureInfo.InvariantCulture).Replace(',', ' '), false, true));
                }

                _blocks.Add(stock);
            }

            for (int i = r.Dispatches.Count - 1; i >= 0; i--)
            {
                AbsenceDispatch d = r.Dispatches[i];
                _notes.Add(new AbsenceNote(d.Time.ToString() + " · " + d.Precedence.ToLabel(), d.Origin, d.Message, d.Precedence));
            }

            NotesTitle = _notes.Count == 0
                ? "SIN PARTES INMEDIATOS NI FLASH DURANTE LA AUSENCIA"
                : "PARTES INMEDIATOS Y FLASH DURANTE LA AUSENCIA (" + _notes.Count.ToString(CultureInfo.InvariantCulture)
                  + (r.DispatchesDropped > 0 ? ", " + r.DispatchesDropped.ToString(CultureInfo.InvariantCulture) + " MÁS EN EL HISTORIAL DE RADIO" : string.Empty) + ")";
        }

        /// <summary>Tramo de campaña de unos segundos de simulación (un segundo es un minuto de campaña): «60 D 00 H», «5 H 30 MIN».</summary>
        public static string CampaignSpan(double simulatedSeconds)
        {
            long minutes = (long)Math.Floor(Math.Max(0, simulatedSeconds));
            long days = minutes / 1440, hours = minutes % 1440 / 60, rest = minutes % 60;
            if (days > 0) return days.ToString(CultureInfo.InvariantCulture) + " D " + hours.ToString("00", CultureInfo.InvariantCulture) + " H";
            return hours.ToString(CultureInfo.InvariantCulture) + " H " + rest.ToString("00", CultureInfo.InvariantCulture) + " MIN";
        }

        private static KeyValuePair<string, string> Pair(string k, string v) => new KeyValuePair<string, string>(k, v);
    }
}
