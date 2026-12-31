using System;
using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes de la banda de alertas (las conecta el anfitrión).</summary>
    internal sealed class AlertActions
    {
        public Action<int> Acknowledge;

        public Action AcknowledgeAll;

        public Action ToggleMute;

        /// <summary>Abre el sector de una alerta en la pestaña FRENTE.</summary>
        public Action<string> OpenSector;
    }

    /// <summary>
    /// Banda de alertas críticas (0.0.53), bajo la barra superior: prosigno de la alerta más grave sin
    /// acuse, su texto, ACUSAR, ACUSAR TODO, sonido y la cola desplegable con todas las alertas abiertas.
    /// Fondo rojo seco que late despacio, en fase con el destaque de los sectores rojos (0.0.82: pulso de 2 s en lugar
    /// del parpadeo de medio segundo), mientras haya alertas O o Z sin acuse; sin alertas pendientes queda una línea
    /// apagada con los contadores.
    /// </summary>
    internal sealed class AlertBannerView
    {
        private readonly AlertBoardModel _model;
        private readonly AlertActions _actions;
        private readonly Label _prosign;
        private readonly Label _text;
        private readonly Label _header;
        private readonly Button _ack;
        private readonly Button _ackAll;
        private readonly Button _mute;
        private readonly Button _queueButton;
        private readonly VisualElement _queue;
        private readonly Label _stats;
        private readonly List<RowBlock> _rows = new List<RowBlock>();
        private int _seenRevision = -1;
        private bool _expanded;
        private readonly VisualElement _pulse;

        public AlertBannerView(AlertBoardModel model, HintLine hints, AlertActions actions)
        {
            _model = model;
            _actions = actions;
            Root = Ui.Box("alert-banner");
            _pulse = EmergencyCue.Overlay("alert-banner__pulse");
            Root.Add(_pulse);
            VisualElement line = Ui.Box("alert-banner__line");
            _prosign = Ui.Text(string.Empty, "alert-banner__prosign");
            line.Add(_prosign);
            _text = Ui.Text(string.Empty, "alert-banner__text");
            line.Add(_text);
            _header = Ui.Text(string.Empty, "alert-banner__header");
            line.Add(_header);
            _ack = Ui.Command("ACUSAR", () => { if (_model.BannerNumber > 0) _actions.Acknowledge?.Invoke(_model.BannerNumber); }, "alert-banner__button");
            hints.Attach(_ack, () => "ACUSE DE RECIBO DE LA ALERTA DE LA BANDA: DETIENE SU ELEVACIÓN Y SU REPETICIÓN. NO LA CIERRA.");
            line.Add(_ack);
            _ackAll = Ui.Command("ACUSAR TODO", () => _actions.AcknowledgeAll?.Invoke(), "alert-banner__button");
            hints.Attach(_ackAll, () => "ACUSE DE RECIBO DE TODAS LAS ALERTAS ABIERTAS SIN ACUSE.");
            line.Add(_ackAll);
            _queueButton = Ui.Command("COLA", () => { _expanded = !_expanded; _seenRevision = -1; Refresh(); }, "alert-banner__button");
            hints.Attach(_queueButton, () => "COLA DE ALERTAS ABIERTAS: SIN ACUSE PRIMERO, POR PRECEDENCIA Y ANTIGÜEDAD.");
            line.Add(_queueButton);
            _mute = Ui.Command(string.Empty, () => _actions.ToggleMute?.Invoke(), "alert-banner__button");
            hints.Attach(_mute, () => "SEÑALES SONORAS DE ALERTA. SILENCIADAS, LAS ALERTAS SIGUEN ENTRANDO EN LA BANDA Y EN LA RADIO.");
            line.Add(_mute);
            Root.Add(line);
            _queue = Ui.Box("alert-banner__queue");
            _stats = Ui.Text(string.Empty, "alert-banner__stats");
            _queue.Add(_stats);
            Root.Add(_queue);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            SetButton(_mute, _model.MuteText);
            Ui.Toggle(_mute, "cc-button--selected", _model.Muted);
            if (!_model.Visible || _seenRevision == _model.Revision) return;
            _seenRevision = _model.Revision;
            bool pending = _model.BannerVisible;
            Ui.Toggle(Root, "alert-banner--quiet", !pending);
            SetPrecedenceClass(Root, pending ? _model.BannerPrecedence : Precedence.Routine);
            Ui.SetText(_prosign, pending ? FrontProsign(_model.BannerPrecedence) : "—");
            Ui.SetText(_text, pending ? _model.BannerText : "SIN ALERTAS PENDIENTES DE ACUSE");
            Ui.SetText(_header, _model.HeaderText);
            _ack.SetEnabled(pending);
            _ackAll.SetEnabled(_model.Pending > 0);
            SetButton(_ackAll, _model.Pending > 1 ? "ACUSAR TODO (" + _model.Pending + ")" : "ACUSAR TODO");
            SetButton(_queueButton, (_expanded ? "▾ COLA (" : "▸ COLA (") + _model.Open + ")");
            _queue.style.display = _expanded ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_expanded) return;
            Ui.SetText(_stats, _model.StatsText);
            IReadOnlyList<AlertRow> rows = _model.Rows;
            while (_rows.Count < rows.Count)
            {
                var block = new RowBlock(_actions);
                _rows.Add(block);
                _queue.Add(block.Root);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                if (i < rows.Count)
                {
                    _rows[i].Root.style.display = DisplayStyle.Flex;
                    _rows[i].Bind(rows[i]);
                }
                else
                {
                    _rows[i].Root.style.display = DisplayStyle.None;
                }
            }
        }

        /// <summary>Pulso de la banda en el cuadro (0.0.82): común con los sectores rojos; fija con PARPADEO DE ALERTAS apagado.</summary>
        public void Animate(EmergencyFeedback e)
        {
            bool blinking = _model.Visible && _model.Blinking;
            EmergencyCue.Apply(_pulse, blinking && e != null ? e.Pulse : 0f);
            Ui.Toggle(Root, "alert-banner--steady", _model.Visible && _model.BannerFlash && _model.Steady);
        }

        private static void SetButton(Button b, string text)
        {
            if (b.text != text) b.text = text;
        }

        private static string FrontProsign(Precedence p) => p.ToProsign().ToString();

        private static void SetPrecedenceClass(VisualElement e, Precedence p)
        {
            Ui.Toggle(e, "alert--p", p == Precedence.Priority);
            Ui.Toggle(e, "alert--o", p == Precedence.Immediate);
            Ui.Toggle(e, "alert--z", p == Precedence.Flash);
        }

        private sealed class RowBlock
        {
            private readonly Label _prosign;
            private readonly Button _title;
            private readonly Label _text;
            private readonly Button _ack;
            private AlertRow _row;

            public RowBlock(AlertActions actions)
            {
                Root = Ui.Box("alert-row");
                _prosign = Ui.Text(string.Empty, "alert-row__prosign");
                Root.Add(_prosign);
                _title = Ui.Command(string.Empty, () => { if (_row != null) actions.OpenSector?.Invoke(_row.SectorId); }, "alert-row__title");
                Root.Add(_title);
                _text = Ui.Text(string.Empty, "alert-row__text");
                Root.Add(_text);
                _ack = Ui.Command("ACUSAR", () => { if (_row != null) actions.Acknowledge?.Invoke(_row.Number); }, "alert-banner__button");
                Root.Add(_ack);
            }

            public VisualElement Root { get; }

            public void Bind(AlertRow r)
            {
                _row = r;
                Ui.SetText(_prosign, r.Prosign + " " + r.Number);
                SetPrecedenceClass(_prosign, r.Precedence);
                SetButton(_title, r.Title);
                Ui.SetText(_text, r.Detail + " · " + r.AgeText + (r.NextText.Length > 0 ? " · " + r.NextText : string.Empty));
                Ui.Toggle(Root, "alert-row--acknowledged", r.Acknowledged);
                _ack.style.display = r.Acknowledged ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }
    }
}
