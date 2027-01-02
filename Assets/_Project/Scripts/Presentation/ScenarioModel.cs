using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Scenario;

namespace Retaguardia.Presentation
{
    /// <summary>Para qué se elige el escenario (0.0.95).</summary>
    public enum ScenarioChoice
    {
        /// <summary>Campaña recién abierta, antes de su primer ciclo.</summary>
        Opening = 0,

        /// <summary>Campaña siguiente al repliegue estratégico.</summary>
        Regroup = 1,

        /// <summary>Campaña nueva sin legado, por orden del mando.</summary>
        NewCampaign = 2,

        /// <summary>Consulta de la orden de operaciones, sin orden que dar.</summary>
        Review = 3,
    }

    /// <summary>Escenario en la lista de elección.</summary>
    public sealed class ScenarioRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"CRISIS TOTAL".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"CRT · GRADO 3".</summary>
        public string Code { get; internal set; } = string.Empty;

        public string Legend { get; internal set; } = string.Empty;

        /// <summary>"EXISTENCIAS 50 % · VALORACIÓN +45 %".</summary>
        public string Terms { get; internal set; } = string.Empty;

        public int Grade { get; internal set; }

        public bool Selected { get; internal set; }

        /// <summary>El de la campaña en curso.</summary>
        public bool Current { get; internal set; }

        public bool Default { get; internal set; }
    }

    /// <summary>Párrafo de la orden de operaciones.</summary>
    public sealed class OrderParagraph
    {
        private readonly List<string> _lines = new List<string>();

        /// <summary>"1. SITUACIÓN".</summary>
        public string Title { get; internal set; } = string.Empty;

        public IReadOnlyList<string> Lines => _lines;

        internal List<string> LineList => _lines;
    }

    /// <summary>
    /// Escenario de campaña (0.0.95): lista de escenarios por grado con el elegido marcado y su ORDEN DE OPERACIONES en los
    /// cinco párrafos de una orden militar (SITUACIÓN, MISIÓN, EJECUCIÓN, APOYO LOGÍSTICO, MANDO Y TRANSMISIONES), hecha de
    /// los textos del escenario y de sus ajustes sobre las reglas. La misma lectura sirve para abrir la campaña, para el
    /// repliegue y para una campaña nueva; el modo solo cambia la cabecera y la nota de mando.
    /// </summary>
    public sealed class ScenarioModel
    {
        private readonly List<ScenarioRow> _rows = new List<ScenarioRow>();
        private readonly List<OrderParagraph> _order = new List<OrderParagraph>();
        private int _revision = -1;
        private string _built;
        private ScenarioChoice _builtMode;
        private bool _builtArmed;

        public bool Available { get; private set; }

        public ScenarioChoice Mode { get; private set; }

        /// <summary>Escenario marcado en la lista (el de la campaña en curso hasta que el mando marque otro).</summary>
        public string SelectedId { get; private set; } = string.Empty;

        public ScenarioDefinition Selected { get; private set; }

        /// <summary>"ESCENARIO DE CAMPAÑA · CAMPAÑA 1 · ANTES DEL PRIMER CICLO".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>"EN CURSO: DESGASTE SEVERO (DSV, GRADO 2), FIJADO POR EL MANDO".</summary>
        public string CurrentText { get; private set; } = string.Empty;

        /// <summary>Lo que hace el botón de confirmación en este modo.</summary>
        public string ConfirmText { get; private set; } = string.Empty;

        public IReadOnlyList<ScenarioRow> Rows => _rows;

        public IReadOnlyList<OrderParagraph> Order => _order;

        /// <summary>Cambia con cada cambio visible (la vista solo rehace lo que cambió).</summary>
        public int Revision { get; private set; }

        /// <summary>La elección está a la vista sobre la consola.</summary>
        public bool Open { get; private set; }

        /// <summary>Campaña nueva: el primer paso está dado y el botón pide la confirmación.</summary>
        public bool Armed { get; private set; }

        /// <summary>Motivo de la última orden no ejecutada (lo fija la capa de UI).</summary>
        public string Feedback { get; private set; } = string.Empty;

        /// <summary>Abre la elección en un modo, con un escenario marcado (vacío: el de la campaña en curso).</summary>
        public void Show(ScenarioChoice mode, string selected)
        {
            Mode = mode;
            Open = true;
            Armed = false;
            Feedback = string.Empty;
            SelectedId = selected ?? string.Empty;
            _revision = -1;
            Revision++;
        }

        public void Hide()
        {
            if (!Open) return;
            Open = false;
            Armed = false;
            Feedback = string.Empty;
            Revision++;
        }

        public void Arm(bool armed)
        {
            if (Armed == armed) return;
            Armed = armed;
            Revision++;
        }

        public void SetFeedback(string text)
        {
            Feedback = text ?? string.Empty;
            Revision++;
        }

        /// <summary>Marca un escenario; uno que el catálogo no tiene se ignora. Desarma la confirmación en curso.</summary>
        public void Select(string id)
        {
            if (string.IsNullOrEmpty(id) || id == SelectedId) return;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Id != id) continue;
                SelectedId = id;
                Armed = false;
                _revision = -1;
                return;
            }
        }

        public void SetMode(ScenarioChoice mode)
        {
            if (mode == Mode) return;
            Mode = mode;
            _revision = -1;
        }

        public void Refresh(GameManager game)
        {
            ScenarioState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                if (Available)
                {
                    Available = false;
                    _rows.Clear();
                    _order.Clear();
                    Revision++;
                }

                return;
            }

            Available = true;
            ScenarioCatalog plan = s.Catalog;
            if (string.IsNullOrEmpty(SelectedId) || plan.Find(SelectedId) == null) SelectedId = s.Current != null ? s.Current.Id : plan.Default.Id;
            if (s.Revision == _revision && SelectedId == _built && Mode == _builtMode && Armed == _builtArmed) return;
            _revision = s.Revision;
            _built = SelectedId;
            _builtMode = Mode;
            _builtArmed = Armed;
            Selected = plan.Find(SelectedId);

            _rows.Clear();
            for (int i = 0; i < plan.Scenarios.Count; i++)
            {
                ScenarioDefinition d = plan.Scenarios[i];
                _rows.Add(new ScenarioRow
                {
                    Id = d.Id,
                    Name = d.Name,
                    Code = d.Abbreviation + " · GRADO " + d.Grade.ToString(CultureInfo.InvariantCulture),
                    Legend = d.Legend,
                    Terms = Terms(d),
                    Grade = d.Grade,
                    Selected = d.Id == SelectedId,
                    Current = s.Current == d && Mode != ScenarioChoice.Opening,
                    Default = d == plan.Default,
                });
            }

            PrestigeState p;
            int campaign = game.Context.Services.TryGet(out p) && p.Configured ? p.Campaign : 1;
            switch (Mode)
            {
                case ScenarioChoice.Regroup:
                    HeaderText = "ESCENARIO DE LA CAMPAÑA " + (campaign + 1).ToString(CultureInfo.InvariantCulture) + " · TRAS EL REPLIEGUE";
                    ConfirmText = "FIJAR PARA EL REPLIEGUE";
                    break;
                case ScenarioChoice.NewCampaign:
                    HeaderText = "ESCENARIO DE UNA CAMPAÑA NUEVA · SIN LEGADO";
                    ConfirmText = Armed ? "CONFIRMAR: CERRAR LA CAMPAÑA " + campaign.ToString(CultureInfo.InvariantCulture) + " Y ABRIR LA NUEVA" : "ABRIR CAMPAÑA NUEVA";
                    break;
                case ScenarioChoice.Review:
                    HeaderText = "ORDEN DE OPERACIONES · CAMPAÑA " + campaign.ToString(CultureInfo.InvariantCulture);
                    ConfirmText = string.Empty;
                    break;
                default:
                    HeaderText = "ESCENARIO DE CAMPAÑA · CAMPAÑA " + campaign.ToString(CultureInfo.InvariantCulture) + " · ANTES DEL PRIMER CICLO";
                    ConfirmText = "FIJAR ESCENARIO Y ABRIR LA CAMPAÑA";
                    break;
            }

            CurrentText = s.Current == null
                ? string.Empty
                : "EN CURSO: " + s.Current.Name + " (" + s.Current.Abbreviation + ", GRADO " + s.Current.Grade.ToString(CultureInfo.InvariantCulture) + "), "
                  + (!s.Confirmed ? "PENDIENTE DE ELECCIÓN" : s.Implicit ? "POR DEFECTO" : "FIJADO POR EL MANDO");
            BuildOrder(plan, Selected, campaign);
            Revision++;
        }

        private void BuildOrder(ScenarioCatalog plan, ScenarioDefinition d, int campaign)
        {
            _order.Clear();
            if (d == null) return;
            OrderParagraph p1 = Paragraph("1. SITUACIÓN");
            p1.LineList.Add(d.Situation);
            OrderParagraph p2 = Paragraph("2. MISIÓN");
            p2.LineList.Add(d.Mission);
            OrderParagraph p3 = Paragraph("3. EJECUCIÓN");
            Adjust(p3, plan.Adjustments(d, ScenarioParagraph.Execution), "AMENAZA SEGÚN EL CALENDARIO DE REFERENCIA; LA RESERVA DEL ALTO MANDO CUBRE SU PLAN DE APERTURA COMPLETO");
            OrderParagraph p4 = Paragraph("4. APOYO LOGÍSTICO");
            p4.LineList.Add("EXISTENCIAS INICIALES DE LA BASE CENTRAL: " + Math.Round(d.Stock * 100).ToString("0", CultureInfo.InvariantCulture) + " % DE LAS DE REFERENCIA");
            Adjust(p4, plan.Adjustments(d, ScenarioParagraph.Logistics), "CONSUMO, DESGASTE Y RIESGO EN RUTA DE REFERENCIA");
            OrderParagraph p5 = Paragraph("5. MANDO Y TRANSMISIONES");
            Adjust(p5, plan.Adjustments(d, ScenarioParagraph.Command), "VALORACIÓN DE LOS MÉRITOS DE REFERENCIA");
            p5.LineList.Add(Mode == ScenarioChoice.NewCampaign
                ? "LA CAMPAÑA EN CURSO SE CIERRA SIN REPLIEGUE Y QUEDA APARTADA EN LA RANURA PREVIA; LA NUEVA ABRE COMO CAMPAÑA 1, SIN DOCTRINA NI HOJA DE SERVICIOS"
                : Mode == ScenarioChoice.Regroup
                    ? "EL ESCENARIO RIGE DESDE EL PRIMER CICLO DE LA CAMPAÑA " + (campaign + 1).ToString(CultureInfo.InvariantCulture) + "; EL LEGADO DEL REPLIEGUE NO CAMBIA"
                    : "EL ESCENARIO QUEDA FIJADO PARA TODA LA CAMPAÑA; SE CAMBIA AL REPLEGARSE O CON UNA CAMPAÑA NUEVA");
        }

        private OrderParagraph Paragraph(string title)
        {
            var p = new OrderParagraph { Title = title };
            _order.Add(p);
            return p;
        }

        private static void Adjust(OrderParagraph p, List<string> lines, string none)
        {
            if (lines.Count == 0) p.LineList.Add(none);
            else p.LineList.AddRange(lines);
        }

        private static string Terms(ScenarioDefinition d)
        {
            string text = "EXISTENCIAS " + Math.Round(d.Stock * 100).ToString("0", CultureInfo.InvariantCulture) + " %";
            double reward = ScenarioCatalog.EffectOn(d, StatKeys.PrestigeValuation);
            return reward > 0 ? text + " · VALORACIÓN +" + Math.Round(reward * 100).ToString("0", CultureInfo.InvariantCulture) + " %" : text + " · SIN AJUSTES";
        }
    }
}
