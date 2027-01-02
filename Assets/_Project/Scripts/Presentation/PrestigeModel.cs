using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Scenario;

namespace Retaguardia.Presentation
{
    /// <summary>Fila de mérito en la valoración del Alto Mando.</summary>
    public sealed class MeritRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"CARTUCHOS FABRICADOS 42 500".</summary>
        public string ValueText { get; internal set; } = string.Empty;

        /// <summary>"+2.9" o "−4" con "(TOPE)".</summary>
        public string ScoreText { get; internal set; } = string.Empty;

        /// <summary>Aportación sobre su tope (0..1).</summary>
        public float Fill { get; internal set; }

        public bool Demerit { get; internal set; }

        public bool Capped { get; internal set; }

        public bool Zero { get; internal set; }
    }

    /// <summary>Línea de la hoja de servicios.</summary>
    public sealed class ServiceRecordRow
    {
        public string Title { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        public bool Best { get; internal set; }
    }

    /// <summary>
    /// Panel REPLIEGUE ESTRATÉGICO de la pestaña ARCHIVO (0.0.60): valoración del Alto Mando con sus méritos y
    /// deméritos, condiciones de autorización, expedientes de doctrina en archivo y su bonificación, estado de la
    /// solicitud (dos pasos: solicitar y confirmar dentro del plazo) y hoja de servicios de las campañas
    /// cerradas.
    /// </summary>
    public sealed class PrestigeModel
    {
        private readonly List<MeritRow> _merits = new List<MeritRow>();
        private readonly List<ServiceRecordRow> _records = new List<ServiceRecordRow>();
        private readonly List<string> _journal = new List<string>();
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(256);

        public bool Available { get; private set; }

        public string CampaignText { get; private set; } = string.Empty;

        public string ValuationText { get; private set; } = string.Empty;

        /// <summary>Valoración sobre el mínimo del Alto Mando (0..1).</summary>
        public float Fill { get; private set; }

        public string GateText { get; private set; } = string.Empty;

        /// <summary>Máximo de la campaña y punto culminante (0.0.88): vacío hasta la primera medición horaria.</summary>
        public string PeakText { get; private set; } = string.Empty;

        /// <summary>La campaña ha rebasado su punto culminante con el repliegue autorizado: el Alto Mando lo recomienda.</summary>
        public bool Culminated { get; private set; }

        public bool Authorized { get; private set; }

        public IReadOnlyList<MeritRow> Merits => _merits;

        public string ArchiveText { get; private set; } = string.Empty;

        public string BonusText { get; private set; } = string.Empty;

        /// <summary>Lo que quedará en vigor en la campaña siguiente si se confirma ahora.</summary>
        public string NextText { get; private set; } = string.Empty;

        public bool Requested { get; private set; }

        public string RequestText { get; private set; } = string.Empty;

        public bool CanRequest { get; private set; }

        public bool CanConfirm { get; private set; }

        public bool CanWithdraw { get; private set; }

        public string ServiceText { get; private set; } = string.Empty;

        public IReadOnlyList<ServiceRecordRow> Records => _records;

        public IReadOnlyList<string> Journal => _journal;

        /// <summary>Resultado de la última confirmación no ejecutada (lo fija la capa de UI).</summary>
        public string Feedback { get; set; } = string.Empty;

        /// <summary>Escenario de la campaña siguiente (0.0.95): lo fija la capa de UI; vacío conserva el de la campaña en curso.</summary>
        public string NextScenarioId { get; set; } = string.Empty;

        /// <summary>"CAMPAÑA 2: ESCENARIO CRISIS TOTAL (CRT, GRADO 3), CAMBIADO POR EL MANDO"; vacío sin escenarios.</summary>
        public string NextScenarioText { get; private set; } = string.Empty;

        /// <summary>La campaña siguiente se abrirá con otro escenario que la campaña en curso.</summary>
        public bool NextScenarioChanged { get; private set; }

        public void Refresh(GameManager game)
        {
            PrestigeState s;
            Available = game != null && game.Context.Services.TryGet(out s) && s.Configured;
            if (!Available)
            {
                Clear();
                _gate.Reset();
                return;
            }

            s = game.Context.Services.Get<PrestigeState>();
            if (Unchanged(game, s)) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            TextComposer t = _text;
            long now = game.CurrentTime.TotalSeconds / 60;
            ScenarioState scenario;
            if (game.Context.Services.TryGet(out scenario) && scenario.Configured && scenario.Current != null)
            {
                ScenarioDefinition upcoming = scenario.Catalog.Find(NextScenarioId) ?? scenario.Current;
                NextScenarioChanged = upcoming != scenario.Current;
                NextScenarioText = t.Begin().Add("CAMPAÑA ").Add(s.Campaign + 1).Add(": ESCENARIO ").Add(upcoming.Name).Add(" (").Add(upcoming.Abbreviation)
                    .Add(", GRADO ").Add(upcoming.Grade).Add(')').Add(NextScenarioChanged ? ", CAMBIADO POR EL MANDO" : ", EL DE LA CAMPAÑA EN CURSO").Text(NextScenarioText);
            }
            else
            {
                NextScenarioChanged = false;
                NextScenarioText = string.Empty;
            }

            int earned = s.Earned;
            double valuation = s.Valuation;
            int days = s.Days;
            t.Begin().Add("CAMPAÑA ").Add(s.Campaign).Add(" · ").Add(days).Add(days == 1 ? " JORNADA CERRADA · " : " JORNADAS CERRADAS · ");
            if (s.Regroups == 0) t.Add("SIN REPLIEGUES ANTERIORES");
            else t.Add(s.Regroups).Add(s.Regroups == 1 ? " REPLIEGUE ANTERIOR" : " REPLIEGUES ANTERIORES");
            CampaignText = t.Text(CampaignText);
            t.Begin().Add("VALORACIÓN: ").Add(earned).Add(earned == 1 ? " EXPEDIENTE DE DOCTRINA (" : " EXPEDIENTES DE DOCTRINA (");
            AddSigned(t, valuation).Add(')');
            double factor = s.ValuationFactor;
            if (factor > 1 + 1e-9) t.Add(" · CRITERIO DEL ALTO MANDO +").Add((factor - 1) * 100, "0.#").Add(" % SOBRE LOS MÉRITOS");
            ValuationText = t.Text(ValuationText);
            // La barra mide la valoración contra la referencia más alta: el máximo de esta campaña, la mejor campaña cerrada o, en la
            // primera, cuatro veces el mínimo del Alto Mando.
            Fill = (float)Math.Max(0, Math.Min(1, valuation / Math.Max(Math.Max(1, s.Regroup.MinDossiers * 4.0), Math.Max(s.Peak, s.Best))));
            Culminated = s.Culminated && s.Authorized;
            if (s.PeakAt < 0)
            {
                PeakText = string.Empty;
            }
            else if (Culminated)
            {
                PrestigeState.AddClock(t.Begin().Add("PUNTO CULMINANTE REBASADO "), s.CulminatedAt).Add(": MÁXIMO DE ").Add(s.PeakEarned).Add(" EXPEDIENTES A LAS ");
                PeakText = PrestigeState.AddClock(t, s.PeakAt).Add(" · CADA DEMÉRITO RESTA DE LA VALORACIÓN. EL ALTO MANDO RECOMIENDA EL REPLIEGUE").Text(PeakText);
            }
            else
            {
                int peak = s.PeakEarned;
                t.Begin().Add("MÁXIMO DE LA CAMPAÑA: ").Add(peak).Add(peak == 1 ? " EXPEDIENTE A LAS " : " EXPEDIENTES A LAS ");
                PeakText = PrestigeState.AddClock(t, s.PeakAt).Add(peak > earned ? " · VALORACIÓN EN RETROCESO" : " · VALORACIÓN EN ASCENSO").Text(PeakText);
            }

            Authorized = s.Authorized;
            RegroupResult gate = s.CanRequest((TextComposer)null);
            if (Authorized)
            {
                GateText = "REPLIEGUE AUTORIZADO POR EL ALTO MANDO";
            }
            else
            {
                t.Begin().Add("REPLIEGUE NO AUTORIZADO: ");
                if (gate == RegroupResult.TooEarly || gate == RegroupResult.LowValuation) s.CanRequest(t);
                else t.Add("MÍNIMOS SIN CUMPLIR");
                t.Add(". EXIGE ").Add(s.Regroup.MinDays).Add(" JORNADAS Y ").Add(s.Regroup.MinDossiers).Add(s.Regroup.MinDossiers == 1 ? " EXPEDIENTE" : " EXPEDIENTES");
                GateText = t.Text(GateText);
            }

            IReadOnlyList<MeritScore> scores = s.Scores;
            while (_merits.Count < scores.Count) _merits.Add(new MeritRow());
            Trim(_merits, scores.Count);
            for (int i = 0; i < scores.Count; i++)
            {
                MeritScore m = scores[i];
                MeritRow r = _merits[i];
                r.Id = m.Id;
                r.Name = m.Name;
                r.ValueText = AddCount(t.Begin().Add(m.Definition.Label).Add(' '), m.Value).Text(r.ValueText);
                AddSigned(t.Begin(), m.Score);
                if (m.Capped) t.Add(" (TOPE)");
                r.ScoreText = t.Text(r.ScoreText);
                r.Fill = (float)Math.Min(1, Math.Abs(m.Score) / Math.Max(1e-9, m.Definition.Cap));
                r.Demerit = m.Demerit;
                r.Capped = m.Capped;
                r.Zero = Math.Abs(m.Score) < 0.005;
            }

            double held = s.Held;
            int counted = s.Counted;
            ArchiveText = AddCount(t.Begin().Add("EN ARCHIVO: "), held).Add(" EXPEDIENTES DE DOCTRINA (").Add(counted).Add('/').Add(s.Regroup.BonusCap).Add(" EN VIGOR)").Text(ArchiveText);
            BonusText = counted > 0
                ? s.AddBonusText(t.Begin().Add("EN VIGOR: "), counted).Text(BonusText)
                : t.Begin().Add("SIN BONIFICACIÓN EN VIGOR. POR EXPEDIENTE: ").Add(s.Regroup.Measures).Text(BonusText);
            IReadOnlyList<object> services = game.Context.Services.All;
            double dividend = s.Dividend(services);
            int next = (int)Math.Min(Math.Floor(held + earned + dividend + 1e-9), s.Regroup.BonusCap);
            AddCount(t.Begin().Add("TRAS EL REPLIEGUE: "), held + earned + dividend).Add(" EXPEDIENTES EN ARCHIVO");
            int mark = t.Length;
            t.Add(" (").Add(earned).Add(" DE LA VALORACIÓN, ");
            if (s.AddDividendLabels(t, services) > 0) t.Add(')');
            else t.Truncate(mark);
            if (next > 0) s.AddBonusText(t.Add(". EN VIGOR: "), next);
            Combat.Cadre.CadreState cadre;
            bool carried = false;
            if (game.Context.Services.TryGet(out cadre) && cadre.Configured)
            {
                int front = cadre.Front != null ? cadre.SelectedCount(Data.Definitions.CadreKind.Front) : 0;
                int rear = cadre.Rear != null ? cadre.SelectedCount(Data.Definitions.CadreKind.Rear) : 0;
                t.Add(". PASAN CON EL CUADRO DE VETERANOS: ").Add(front).Add(front == 1 ? " VETERANO DEL FRENTE Y " : " VETERANOS DEL FRENTE Y ").Add(rear)
                    .Add(rear == 1 ? " MAESTRO DE RETAGUARDIA" : " MAESTROS DE RETAGUARDIA");
                carried = true;
            }

            NextText = t.Add(". SE PIERDE TODO LO DEMÁS: ALMACENES, LÍNEAS, RED, SECTORES, ").Add(carried ? "EL RESTO DEL PERSONAL" : "PERSONAL").Add(" E INVESTIGACIÓN").Text(NextText);

            Requested = s.Requested && s.RequestValid(now);
            CanRequest = gate == RegroupResult.Ok;
            CanWithdraw = s.Requested;
            CanConfirm = s.CanConfirm(now, (TextComposer)null) == RegroupResult.Ok;
            if (Requested)
            {
                long left = Math.Max(0, s.Deadline - now);
                PrestigeState.AddClock(t.Begin().Add("SOLICITUD CURSADA A LAS "), s.RequestedAt).Add(". CONFIRME ANTES DE ");
                AddMinutes(PrestigeState.AddClock(t, s.Deadline).Add(" (QUEDAN "), left).Add(')');
                if (!CanConfirm) s.CanConfirm(now, t.Add(". "));
                RequestText = t.Text(RequestText);
            }
            else
            {
                RequestText = CanRequest
                    ? AddMinutes(t.Begin().Add("SIN SOLICITUD EN CURSO. LA SOLICITUD ABRE UN PLAZO DE "), s.Regroup.Window).Add(" PARA CONFIRMAR").Text(RequestText)
                    : "SIN SOLICITUD EN CURSO";
            }

            ServiceText = s.Regroups == 0
                ? "HOJA DE SERVICIOS EN BLANCO: PRIMERA CAMPAÑA"
                : t.Begin().Add(s.Regroups).Add(s.Regroups == 1 ? " REPLIEGUE · " : " REPLIEGUES · ").Add(s.TotalEarned).Add(" EXPEDIENTES GANADOS · MEJOR CAMPAÑA ").Add(s.Best)
                    .Add(" · ").Add(s.TotalDays).Add(" JORNADAS EN CAMPAÑAS CERRADAS").Text(ServiceText);
            while (_records.Count < s.Records.Count) _records.Add(new ServiceRecordRow());
            Trim(_records, s.Records.Count);
            for (int i = 0; i < s.Records.Count; i++)
            {
                PrestigeRecord r = s.Records[i];
                ServiceRecordRow row = _records[i];
                row.Title = t.Begin().Add("CAMPAÑA ").Add(r.Campaign).Text(row.Title);
                row.Text = AddPrincipal(AddScenarioLabel(t.Begin(), s, r).Add(r.Days).Add(" JORNADAS · ").Add(r.Earned).Add(" EXPEDIENTES · "), s, r).Text(row.Text);
                row.Best = r.Earned == s.Best && s.Best > 0;
            }

            int journal = 0;
            for (int i = 0; i < s.Journal.Count && i < 6; i++)
            {
                PrestigeState.AddClock(t.Begin(), s.Journal[i].Key).Add(" · ").Add(s.Journal[i].Value);
                if (journal < _journal.Count) _journal[journal] = t.Text(_journal[journal]);
                else _journal.Add(t.ToString());
                journal++;
            }

            Trim(_journal, journal);
        }

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.96): la cadena que dice lo mismo ya no cambia.</summary>
        public int Compositions { get; private set; }

        private static void Trim<T>(List<T> list, int n)
        {
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
        }

        /// <summary>
        /// Puerta de refresco (0.0.96). El estado del repliegue no lleva revisión: entran los contadores de los
        /// méritos y las jornadas, los expedientes en archivo, el cuadro, los datos de la solicitud y la hoja, el máximo
        /// de la campaña con su punto culminante, y los ingresos pendientes de otros servicios.
        /// </summary>
        private bool Unchanged(GameManager game, PrestigeState s)
        {
            _gate.Begin(game);
            _gate.Watch(game.Context.Counters);
            _gate.Add(s.Held);
            Combat.Cadre.CadreState cadre;
            _gate.Add(game.Context.Services.TryGet(out cadre) ? cadre.Revision : -1);
            _gate.Add(s.Started);
            _gate.Add(s.Campaign);
            _gate.Add(s.Regroups);
            _gate.Add(s.RequestedAt);
            _gate.Add(s.Deadline);
            _gate.Add(s.Records.Count);
            _gate.Add(s.Journal.Count);
            _gate.Add(s.Journal.Count > 0 ? s.Journal[0].Key : -1);
            _gate.Add(s.Journal.Count > 0 ? s.Journal[0].Value : null);
            // 0.0.88 de la base: el máximo de la campaña, su punto culminante y lo que otros servicios ingresarán al repliegue.
            _gate.Add(s.Peak);
            _gate.Add(s.PeakAt);
            _gate.Add(s.CulminatedAt);
            _gate.Add(s.Dividend(game.Context.Services.All));
            // 0.0.95 de la base: el escenario de la campaña en curso y el que elige el mando para la siguiente.
            ScenarioState scenario;
            _gate.Add(game.Context.Services.TryGet(out scenario) ? scenario.Revision : -1);
            _gate.Add(NextScenarioId);
            return !_gate.End();
        }

        /// <summary>"DESGASTE SEVERO · " para las campañas cerradas con escenario (0.0.95); nada en las anteriores.</summary>
        private static TextComposer AddScenarioLabel(TextComposer t, PrestigeState s, PrestigeRecord r)
        {
            if (string.IsNullOrEmpty(r.Scenario) || s.Catalog == null) return t;
            ScenarioDefinition d = s.Catalog.Scenarios.Find(r.Scenario);
            return d != null ? t.Add(d.Name).Add(" · ") : t;
        }

        private void Clear()
        {
            CampaignText = "REPLIEGUE ESTRATÉGICO NO DISPONIBLE";
            ValuationText = string.Empty;
            GateText = string.Empty;
            PeakText = string.Empty;
            Culminated = false;
            ArchiveText = string.Empty;
            BonusText = string.Empty;
            NextText = string.Empty;
            RequestText = string.Empty;
            ServiceText = string.Empty;
            Fill = 0;
            Authorized = Requested = CanRequest = CanConfirm = CanWithdraw = false;
            _merits.Clear();
            _records.Clear();
            _journal.Clear();
        }

        private static TextComposer AddPrincipal(TextComposer into, PrestigeState s, PrestigeRecord r)
        {
            string best = null;
            double score = 0;
            for (int i = 0; i < r.Merits.Count; i++)
            {
                if (r.Merits[i].Value <= score) continue;
                score = r.Merits[i].Value;
                best = r.Merits[i].Key;
            }

            if (best == null) return into.Add("SIN MÉRITO PRINCIPAL");
            for (int i = 0; i < s.Catalog.Merits.Count; i++)
            {
                if (s.Catalog.Merits[i].Id == best) return into.Add("MÉRITO PRINCIPAL: ").Add(s.Catalog.Merits[i].Name);
            }

            return into.Add("MÉRITO PRINCIPAL: ").AddUpperInvariant(best);
        }

        /// <summary>"+2.9", "−4" o "0": con signo por encima de media centésima.</summary>
        private static TextComposer AddSigned(TextComposer into, double v)
        {
            if (v > 0.005) into.Add('+');
            else if (v < -0.005) into.Add('−');
            return into.Add(Math.Abs(v), "0.#");
        }

        /// <summary>Cifra entera con los miles separados por un espacio: "42 500".</summary>
        private static TextComposer AddCount(TextComposer into, double v)
        {
            int start = into.Length;
            return into.Add(Math.Floor(v + 1e-9), "#,0").Replace(start, ',', ' ');
        }

        /// <summary>"45 MIN" o "1 H 05 MIN".</summary>
        private static TextComposer AddMinutes(TextComposer into, long m) => m >= 60 ? into.Add(m / 60).Add(" H ").Add(m % 60, "00").Add(" MIN") : into.Add(m).Add(" MIN");

        /// <summary>Cursa la solicitud de repliegue (primer paso).</summary>
        public static RequestRegroupCommand Request(GameManager game)
        {
            if (game == null) return null;
            var c = new RequestRegroupCommand();
            game.Enqueue(c);
            return c;
        }

        /// <summary>Retira la solicitud en curso.</summary>
        public static WithdrawRegroupCommand Withdraw(GameManager game)
        {
            if (game == null) return null;
            var c = new WithdrawRegroupCommand();
            game.Enqueue(c);
            return c;
        }
    }
}
