using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de repliegue estratégico que se entregan al anfitrión.</summary>
    internal sealed class PrestigeActions
    {
        public Action Request;
        public Action Confirm;
        public Action Withdraw;

        /// <summary>Abre la elección del escenario de la campaña siguiente (0.0.95).</summary>
        public Action ChooseScenario;
    }

    /// <summary>
    /// Paneles del repliegue estratégico en la pestaña ARCHIVO (0.0.60): valoración del Alto Mando con una línea
    /// por mérito y su barra sobre el tope, condiciones de autorización, expedientes de doctrina en archivo y su
    /// bonificación, lo que se conserva y lo que se pierde, y la orden en dos pasos (SOLICITAR y, dentro del
    /// plazo, CONFIRMAR o RETIRAR). La hoja de servicios y el diario del Alto Mando van en la otra columna.
    /// Solo lee <see cref="PrestigeModel"/>.
    /// </summary>
    internal sealed class PrestigePanelView
    {
        private readonly PrestigeModel _model;
        private readonly HintLine _hints;
        private readonly Label _campaign;
        private readonly Label _valuation;
        private readonly VisualElement _fill;
        private readonly Label _gate;
        private readonly Label _peak;
        private readonly VisualElement _meritHost;
        private readonly List<MeritLine> _merits = new List<MeritLine>();
        private readonly Label _archive;
        private readonly Label _bonus;
        private readonly Label _next;
        private readonly Label _request;
        private readonly Label _feedback;
        private readonly Button _requestButton;
        private readonly Button _confirm;
        private readonly Button _withdraw;
        private readonly Label _service;
        private readonly Label _nextScenario;
        private readonly Button _chooseScenario;
        private readonly VisualElement _recordHost;
        private readonly List<Label> _records = new List<Label>();
        private readonly Label _noRecords;
        private readonly VisualElement _journalHost;
        private readonly List<Label> _journal = new List<Label>();

        public PrestigePanelView(PrestigeModel model, HintLine hints, PrestigeActions actions, VisualElement main, VisualElement side)
        {
            _model = model;
            _hints = hints;
            VisualElement body;
            main.Add(Ui.Panel("REPLIEGUE ESTRATÉGICO", out body, "front__panel", "prestige__panel"));
            _campaign = Ui.Text(string.Empty, "front__title");
            hints.Attach(_campaign, () => "EL REPLIEGUE CIERRA LA CAMPAÑA Y ABRE OTRA DESDE LA LÍNEA DE PARTIDA. EL ALTO MANDO VALORA LA CAMPAÑA CERRADA Y ARCHIVA SU EXPERIENCIA COMO EXPEDIENTES DE DOCTRINA, QUE SE CONSERVAN EN CADA REPLIEGUE.");
            body.Add(_campaign);
            _valuation = Ui.Text(string.Empty, "front__heading");
            body.Add(_valuation);
            VisualElement bar = Ui.Box("front__bar");
            _fill = Ui.Box("front__fill", "prestige__fill");
            bar.Add(_fill);
            body.Add(bar);
            _gate = Ui.Text(string.Empty, "front__line");
            body.Add(_gate);
            _peak = Ui.Text(string.Empty, "front__line");
            hints.Attach(_peak, () => "EL ALTO MANDO MIDE LA VALORACIÓN CADA HORA. LOS MÉRITOS NO RETROCEDEN; LOS SECTORES PERDIDOS, LAS BAJAS Y LOS CONTRATOS INCUMPLIDOS RESTAN. CUANDO LA VALORACIÓN CAE UN EXPEDIENTE BAJO SU MÁXIMO CON EL REPLIEGUE AUTORIZADO, LA CAMPAÑA HA REBASADO SU PUNTO CULMINANTE.");
            body.Add(_peak);

            main.Add(Ui.Panel("VALORACIÓN DEL ALTO MANDO", out body, "front__panel"));
            body.Add(Ui.Text("CADA MÉRITO SUMA EXPEDIENTES HASTA SU TOPE; LOS DEMÉRITOS RESTAN. LA VALORACIÓN SE REDONDEA A LA BAJA AL ORDENAR EL REPLIEGUE.", "front__note"));
            _meritHost = Ui.Box("front__rows");
            body.Add(_meritHost);

            main.Add(Ui.Panel("ARCHIVO DE DOCTRINA", out body, "front__panel"));
            _archive = Ui.Text(string.Empty, "front__title");
            hints.Attach(_archive, () => "CADA EXPEDIENTE EN ARCHIVO ACELERA LAS LÍNEAS, EL TALLER MANUAL Y EL ESTUDIO HASTA EL TOPE. EN VERSIONES SIGUIENTES SE PODRÁN INVERTIR EN EL ÁRBOL DE DOCTRINA.");
            body.Add(_archive);
            _bonus = Ui.Text(string.Empty, "front__line");
            body.Add(_bonus);
            _next = Ui.Text(string.Empty, "front__note");
            body.Add(_next);

            main.Add(Ui.Panel("ORDEN DE REPLIEGUE", out body, "front__panel", "prestige__panel"));
            _request = Ui.Text(string.Empty, "front__line");
            body.Add(_request);
            VisualElement scenario = Ui.Box("front__postures");
            _nextScenario = Ui.Text(string.Empty, "front__line", "cc-wrap");
            hints.Attach(_nextScenario, () => "ESCENARIO CON QUE SE ABRIRÁ LA CAMPAÑA SIGUIENTE. POR DEFECTO, EL DE LA CAMPAÑA EN CURSO; SE CAMBIA ANTES DE CONFIRMAR EL REPLIEGUE.");
            scenario.Add(_nextScenario);
            _chooseScenario = Ui.Command("ESCENARIO SIGUIENTE", () => actions.ChooseScenario?.Invoke(), "front__button");
            hints.Attach(_chooseScenario, () => "ABRE LA ORDEN DE OPERACIONES DE CADA ESCENARIO Y FIJA EL DE LA CAMPAÑA SIGUIENTE. EL LEGADO DEL REPLIEGUE NO CAMBIA.");
            scenario.Add(_chooseScenario);
            body.Add(scenario);
            VisualElement buttons = Ui.Box("front__postures");
            _requestButton = Ui.Command("SOLICITAR REPLIEGUE", () => actions.Request?.Invoke(), "front__button", "front__button--warning");
            hints.Attach(_requestButton, () => "PRIMER PASO: CURSA LA SOLICITUD AL ALTO MANDO Y ABRE UN PLAZO DE CONFIRMACIÓN. LA CAMPAÑA SIGUE MIENTRAS TANTO.");
            buttons.Add(_requestButton);
            _confirm = Ui.Command("CONFIRMAR REPLIEGUE", () => actions.Confirm?.Invoke(), "front__button", "front__button--danger");
            hints.Attach(_confirm, () => "SEGUNDO PASO, IRREVERSIBLE: CIERRA LA CAMPAÑA, ABRE LA SIGUIENTE Y SOLO CONSERVA LOS EXPEDIENTES DE DOCTRINA Y LA HOJA DE SERVICIOS.");
            buttons.Add(_confirm);
            _withdraw = Ui.Command("RETIRAR SOLICITUD", () => actions.Withdraw?.Invoke(), "front__button");
            hints.Attach(_withdraw, () => "RETIRA LA SOLICITUD EN CURSO. LA CAMPAÑA CONTINÚA SIN CAMBIOS.");
            buttons.Add(_withdraw);
            body.Add(buttons);
            _feedback = Ui.Text(string.Empty, "front__note", "front__sts--amber");
            body.Add(_feedback);

            side.Add(Ui.Panel("HOJA DE SERVICIOS", out body, "front__panel"));
            _service = Ui.Text(string.Empty, "front__heading");
            body.Add(_service);
            _noRecords = Ui.Text("NINGUNA CAMPAÑA CERRADA CON REPLIEGUE.", "front__note");
            body.Add(_noRecords);
            _recordHost = Ui.Box("front__contacts");
            body.Add(_recordHost);

            side.Add(Ui.Panel("DIARIO DEL ALTO MANDO", out body, "front__panel"));
            _journalHost = Ui.Box("front__contacts");
            body.Add(_journalHost);
        }

        public void Refresh()
        {
            PrestigeModel m = _model;
            Ui.SetText(_campaign, m.CampaignText);
            Ui.SetText(_valuation, m.ValuationText);
            Ui.SetWidthPercent(_fill, m.Fill);
            Ui.SetText(_gate, m.GateText);
            Ui.Toggle(_gate, "front__sts--green", m.Authorized);
            Ui.Toggle(_gate, "front__sts--amber", m.Available && !m.Authorized);
            Ui.SetText(_peak, m.PeakText);
            _peak.style.display = m.PeakText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_peak, "front__sts--red", m.Culminated);

            while (_merits.Count < m.Merits.Count)
            {
                int index = _merits.Count;
                var line = new MeritLine(() => index < _model.Merits.Count ? _model.Merits[index] : null);
                _merits.Add(line);
                _meritHost.Add(line.Root);
            }

            for (int i = 0; i < _merits.Count; i++) _merits[i].Bind();
            Ui.SetText(_archive, m.ArchiveText);
            Ui.SetText(_bonus, m.BonusText);
            Ui.SetText(_next, m.NextText);
            Ui.SetText(_request, m.RequestText);
            Ui.Toggle(_request, "front__sts--amber", m.Requested);
            _requestButton.SetEnabled(m.CanRequest);
            _requestButton.style.display = m.Requested ? DisplayStyle.None : DisplayStyle.Flex;
            _confirm.SetEnabled(m.CanConfirm);
            _confirm.style.display = m.Requested ? DisplayStyle.Flex : DisplayStyle.None;
            _withdraw.style.display = m.CanWithdraw ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_nextScenario, m.NextScenarioText);
            Ui.Toggle(_nextScenario, "front__sts--amber", m.NextScenarioChanged);
            _nextScenario.parent.style.display = m.NextScenarioText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_feedback, m.Feedback);
            _feedback.style.display = string.IsNullOrEmpty(m.Feedback) ? DisplayStyle.None : DisplayStyle.Flex;

            Ui.SetText(_service, m.ServiceText);
            _noRecords.style.display = m.Records.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Lines(_recordHost, _records, m.Records.Count);
            for (int i = 0; i < _records.Count; i++)
            {
                ServiceRecordRow r = m.Records[i];
                Ui.SetText(_records[i], r.Title + "  " + r.Text + (r.Best ? "  · MEJOR CAMPAÑA" : string.Empty));
                Ui.Toggle(_records[i], "front__sts--green", r.Best);
            }

            Lines(_journalHost, _journal, m.Journal.Count);
            for (int i = 0; i < _journal.Count; i++) Ui.SetText(_journal[i], m.Journal[i]);
        }

        private static void Lines(VisualElement host, List<Label> lines, int count)
        {
            while (lines.Count < count)
            {
                Label line = Ui.Text(string.Empty, "front__contact");
                lines.Add(line);
                host.Add(line);
            }

            while (lines.Count > count)
            {
                host.Remove(lines[lines.Count - 1]);
                lines.RemoveAt(lines.Count - 1);
            }
        }

        private sealed class MeritLine
        {
            private readonly Func<MeritRow> _current;
            private readonly Label _title;
            private readonly Label _score;
            private readonly VisualElement _fill;
            private readonly Label _value;

            public MeritLine(Func<MeritRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "prestige__merit");
                VisualElement head = Ui.Box("prestige__merit-head");
                _title = Ui.Text(string.Empty, "front__title");
                head.Add(_title);
                _score = Ui.Text(string.Empty, "front__title", "prestige__score");
                head.Add(_score);
                Root.Add(head);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "prestige__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _value = Ui.Text(string.Empty, "front__note");
                Root.Add(_value);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                MeritRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Name);
                Ui.SetText(_score, r.ScoreText);
                Ui.SetWidthPercent(_fill, r.Fill);
                Ui.SetText(_value, r.ValueText);
                Ui.Toggle(_score, "front__sts--red", r.Demerit && !r.Zero);
                Ui.Toggle(_score, "front__sts--green", !r.Demerit && r.Capped);
                Ui.Toggle(_fill, "prestige__fill--demerit", r.Demerit);
                Ui.Toggle(Root, "prestige__merit--zero", r.Zero);
            }
        }
    }
}
