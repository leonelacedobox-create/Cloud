using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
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

        private readonly List<string> _dividends = new List<string>();

        public void Refresh(GameManager game)
        {
            PrestigeState s;
            Available = game != null && game.Context.Services.TryGet(out s) && s.Configured;
            if (!Available)
            {
                Clear();
                return;
            }

            s = game.Context.Services.Get<PrestigeState>();
            long now = game.CurrentTime.TotalSeconds / 60;
            ScenarioState scenario;
            if (game.Context.Services.TryGet(out scenario) && scenario.Configured && scenario.Current != null)
            {
                ScenarioDefinition upcoming = scenario.Catalog.Find(NextScenarioId) ?? scenario.Current;
                NextScenarioChanged = upcoming != scenario.Current;
                NextScenarioText = "CAMPAÑA " + (s.Campaign + 1) + ": ESCENARIO " + upcoming.Name + " (" + upcoming.Abbreviation + ", GRADO " + upcoming.Grade + ")"
                    + (NextScenarioChanged ? ", CAMBIADO POR EL MANDO" : ", EL DE LA CAMPAÑA EN CURSO");
            }
            else
            {
                NextScenarioChanged = false;
                NextScenarioText = string.Empty;
            }

            int earned = s.Earned;
            double valuation = s.Valuation;
            CampaignText = "CAMPAÑA " + s.Campaign + " · " + s.Days + " JORNADA" + (s.Days == 1 ? string.Empty : "S") + " CERRADA" + (s.Days == 1 ? string.Empty : "S")
                + " · " + (s.Regroups == 0 ? "SIN REPLIEGUES ANTERIORES" : s.Regroups + (s.Regroups == 1 ? " REPLIEGUE ANTERIOR" : " REPLIEGUES ANTERIORES"));
            ValuationText = "VALORACIÓN: " + earned + " EXPEDIENTE" + (earned == 1 ? string.Empty : "S") + " DE DOCTRINA (" + Signed(valuation) + ")"
                + (s.ValuationFactor > 1 + 1e-9 ? " · CRITERIO DEL ALTO MANDO +" + ((s.ValuationFactor - 1) * 100).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " % SOBRE LOS MÉRITOS" : string.Empty);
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
                PeakText = "PUNTO CULMINANTE REBASADO " + PrestigeState.Clock(s.CulminatedAt) + ": MÁXIMO DE " + s.PeakEarned + " EXPEDIENTES A LAS "
                    + PrestigeState.Clock(s.PeakAt) + " · CADA DEMÉRITO RESTA DE LA VALORACIÓN. EL ALTO MANDO RECOMIENDA EL REPLIEGUE";
            }
            else
            {
                PeakText = "MÁXIMO DE LA CAMPAÑA: " + s.PeakEarned + " EXPEDIENTE" + (s.PeakEarned == 1 ? string.Empty : "S") + " A LAS "
                    + PrestigeState.Clock(s.PeakAt) + (s.PeakEarned > earned ? " · VALORACIÓN EN RETROCESO" : " · VALORACIÓN EN ASCENSO");
            }

            Authorized = s.Authorized;
            string detail;
            RegroupResult gate = s.CanRequest(out detail);
            GateText = Authorized
                ? "REPLIEGUE AUTORIZADO POR EL ALTO MANDO"
                : "REPLIEGUE NO AUTORIZADO: " + (gate == RegroupResult.TooEarly || gate == RegroupResult.LowValuation ? detail : "MÍNIMOS SIN CUMPLIR")
                  + ". EXIGE " + s.Regroup.MinDays + " JORNADAS Y " + s.Regroup.MinDossiers + " EXPEDIENTE" + (s.Regroup.MinDossiers == 1 ? string.Empty : "S");

            _merits.Clear();
            IReadOnlyList<MeritScore> scores = s.Scores;
            for (int i = 0; i < scores.Count; i++)
            {
                MeritScore m = scores[i];
                _merits.Add(new MeritRow
                {
                    Id = m.Id,
                    Name = m.Name,
                    ValueText = m.Definition.Label + " " + Count(m.Value),
                    ScoreText = Signed(m.Score) + (m.Capped ? " (TOPE)" : string.Empty),
                    Fill = (float)Math.Min(1, Math.Abs(m.Score) / Math.Max(1e-9, m.Definition.Cap)),
                    Demerit = m.Demerit,
                    Capped = m.Capped,
                    Zero = Math.Abs(m.Score) < 0.005,
                });
            }

            double held = s.Held;
            int counted = s.Counted;
            ArchiveText = "EN ARCHIVO: " + Count(held) + " EXPEDIENTES DE DOCTRINA (" + counted + "/" + s.Regroup.BonusCap + " EN VIGOR)";
            BonusText = counted > 0 ? "EN VIGOR: " + Measures(s.BonusFor(counted)) : "SIN BONIFICACIÓN EN VIGOR. POR EXPEDIENTE: " + s.Regroup.Measures;
            double dividend = s.Dividend(game.Context.Services.All, _dividends);
            int next = (int)Math.Min(Math.Floor(held + earned + dividend + 1e-9), s.Regroup.BonusCap);
            Combat.Cadre.CadreState cadre;
            string carried = string.Empty;
            if (game.Context.Services.TryGet(out cadre) && cadre.Configured)
            {
                int front = cadre.Front != null ? cadre.SelectedCount(Data.Definitions.CadreKind.Front) : 0;
                int rear = cadre.Rear != null ? cadre.SelectedCount(Data.Definitions.CadreKind.Rear) : 0;
                carried = ". PASAN CON EL CUADRO DE VETERANOS: " + front + (front == 1 ? " VETERANO DEL FRENTE Y " : " VETERANOS DEL FRENTE Y ") + rear
                    + (rear == 1 ? " MAESTRO DE RETAGUARDIA" : " MAESTROS DE RETAGUARDIA");
            }

            NextText = "TRAS EL REPLIEGUE: " + Count(held + earned + dividend) + " EXPEDIENTES EN ARCHIVO"
                + (_dividends.Count > 0 ? " (" + earned + " DE LA VALORACIÓN, " + string.Join(", ", _dividends) + ")" : string.Empty) + (next > 0 ? ". EN VIGOR: " + Measures(s.BonusFor(next)) : string.Empty)
                + carried + ". SE PIERDE TODO LO DEMÁS: ALMACENES, LÍNEAS, RED, SECTORES, " + (carried.Length > 0 ? "EL RESTO DEL PERSONAL" : "PERSONAL") + " E INVESTIGACIÓN";

            Requested = s.Requested && s.RequestValid(now);
            CanRequest = gate == RegroupResult.Ok;
            CanWithdraw = s.Requested;
            string confirm;
            CanConfirm = s.CanConfirm(now, out confirm) == RegroupResult.Ok;
            if (Requested)
            {
                long left = Math.Max(0, s.Deadline - now);
                RequestText = "SOLICITUD CURSADA A LAS " + PrestigeState.Clock(s.RequestedAt) + ". CONFIRME ANTES DE " + PrestigeState.Clock(s.Deadline)
                    + " (QUEDAN " + Minutes(left) + ")" + (CanConfirm ? string.Empty : ". " + confirm);
            }
            else
            {
                RequestText = CanRequest ? "SIN SOLICITUD EN CURSO. LA SOLICITUD ABRE UN PLAZO DE " + Minutes(s.Regroup.Window) + " PARA CONFIRMAR" : "SIN SOLICITUD EN CURSO";
            }

            ServiceText = s.Regroups == 0
                ? "HOJA DE SERVICIOS EN BLANCO: PRIMERA CAMPAÑA"
                : s.Regroups + (s.Regroups == 1 ? " REPLIEGUE · " : " REPLIEGUES · ") + s.TotalEarned + " EXPEDIENTES GANADOS · MEJOR CAMPAÑA " + s.Best + " · "
                  + s.TotalDays + " JORNADAS EN CAMPAÑAS CERRADAS";
            _records.Clear();
            for (int i = 0; i < s.Records.Count; i++)
            {
                PrestigeRecord r = s.Records[i];
                _records.Add(new ServiceRecordRow
                {
                    Title = "CAMPAÑA " + r.Campaign,
                    Text = ScenarioLabel(s, r) + r.Days + " JORNADAS · " + r.Earned + " EXPEDIENTES · " + Principal(s, r),
                    Best = r.Earned == s.Best && s.Best > 0,
                });
            }

            _journal.Clear();
            for (int i = 0; i < s.Journal.Count && i < 6; i++) _journal.Add(PrestigeState.Clock(s.Journal[i].Key) + " · " + s.Journal[i].Value);
        }

        /// <summary>"DESGASTE SEVERO · " para las campañas cerradas con escenario (0.0.95); vacío en las anteriores.</summary>
        private static string ScenarioLabel(PrestigeState s, PrestigeRecord r)
        {
            if (string.IsNullOrEmpty(r.Scenario) || s.Catalog == null) return string.Empty;
            ScenarioDefinition d = s.Catalog.Scenarios.Find(r.Scenario);
            return d != null ? d.Name + " · " : string.Empty;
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

        private static string Principal(PrestigeState s, PrestigeRecord r)
        {
            string best = null;
            double score = 0;
            for (int i = 0; i < r.Merits.Count; i++)
            {
                if (r.Merits[i].Value <= score) continue;
                score = r.Merits[i].Value;
                best = r.Merits[i].Key;
            }

            if (best == null) return "SIN MÉRITO PRINCIPAL";
            for (int i = 0; i < s.Catalog.Merits.Count; i++)
            {
                if (s.Catalog.Merits[i].Id == best) return "MÉRITO PRINCIPAL: " + s.Catalog.Merits[i].Name;
            }

            return "MÉRITO PRINCIPAL: " + best.ToUpperInvariant();
        }

        private static string Measures(List<StatModifier> bonus)
        {
            var text = new StringBuilder();
            for (int i = 0; i < bonus.Count; i++) text.Append(i == 0 ? string.Empty : " · ").Append(PrestigeCommands.Describe(bonus[i]));
            return text.ToString();
        }

        private static string Signed(double v) => (v > 0.005 ? "+" : v < -0.005 ? "−" : string.Empty) + Math.Abs(v).ToString("0.#", CultureInfo.InvariantCulture);

        private static string Count(double v) => Math.Floor(v + 1e-9).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');

        private static string Minutes(long m) => m >= 60 ? (m / 60) + " H " + (m % 60).ToString("00", CultureInfo.InvariantCulture) + " MIN" : m + " MIN";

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
