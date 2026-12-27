using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Salvage;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel SALVAMENTO EN RUTA (las conecta el anfitrión).</summary>
    internal sealed class SalvageActions
    {
        public Action<SalvageSiteRow> Dispatch;

        public Action<SalvageSiteRow> Discard;

        public Action<SalvageTeamRow> Recall;

        public Action CyclePolicy;
    }

    /// <summary>
    /// Panel SALVAMENTO EN RUTA de la pestaña LOGÍSTICA (0.0.38): equipos de recuperación con su
    /// fase, trayecto o carga y REPLEGAR; política de salida automática; restos registrados con
    /// origen, contenido, saqueo, plazo, itinerario, riesgo y RECUPERAR o DAR DE BAJA; totales.
    /// </summary>
    internal sealed class SalvageView
    {
        private readonly SalvageModel _model;
        private readonly HintLine _hints;
        private readonly SalvageActions _actions;
        private readonly Label _status;
        private readonly Label _teamsLine;
        private readonly Button _policy;
        private readonly Label _policyHint;
        private readonly VisualElement _teamHost;
        private readonly VisualElement _siteHost;
        private readonly Label _empty;
        private readonly Label _summary;
        private readonly Label _origins;
        private readonly List<TeamBlock> _teams = new List<TeamBlock>();
        private readonly List<SiteBlock> _sites = new List<SiteBlock>();
        private int _structure = -1;

        public SalvageView(SalvageModel model, HintLine hints, SalvageActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new SalvageActions();
            VisualElement body;
            Root = Ui.Panel("SALVAMENTO EN RUTA", out body, "salvage");
            _status = Ui.Text(string.Empty, "salvage__status");
            hints.Attach(_status, () => "LAS EMBOSCADAS, LOS CORTES DESPEJADOS Y LOS RECONOCIMIENTOS DE OBRA DEJAN RESTOS EN LAS RUTAS. SE SAQUEAN CON EL TIEMPO, MÁS DEPRISA CON ACTIVIDAD HOSTIL.");
            body.Add(_status);
            _teamsLine = Ui.Text(string.Empty, "salvage__line");
            hints.Attach(_teamsLine, () => "EQUIPO DE RECUPERACIÓN ADICIONAL, GRÚA DE RECUPERACIÓN PESADA Y EQUIPO DE DESACTIVACIÓN DE EXPLOSIVOS (LOGÍSTICA) AÑADEN EQUIPOS, CARGA Y LOCALIZACIÓN DE TRAMPAS.");
            body.Add(_teamsLine);
            VisualElement policy = Ui.Box("salvage__policy");
            _policy = Ui.Command(string.Empty, () => _actions.CyclePolicy?.Invoke(), "salvage__button", "salvage__button--wide");
            hints.Attach(_policy, () => "CAMBIA LA POLÍTICA: MANUAL → CARGA Y RESTOS MAYORES → TODO RESTO ACCESIBLE.");
            policy.Add(_policy);
            _policyHint = Ui.Text(string.Empty, "salvage__note");
            policy.Add(_policyHint);
            body.Add(policy);
            body.Add(Ui.Text("EQUIPOS DE RECUPERACIÓN", "salvage__heading"));
            _teamHost = Ui.Box("salvage__rows");
            body.Add(_teamHost);
            body.Add(Ui.Text("RESTOS REGISTRADOS", "salvage__heading"));
            _empty = Ui.Text("SIN RESTOS REGISTRADOS EN LA RED", "salvage__note");
            body.Add(_empty);
            _siteHost = Ui.Box("salvage__rows");
            body.Add(_siteHost);
            _summary = Ui.Text(string.Empty, "salvage__summary");
            body.Add(_summary);
            _origins = Ui.Text(string.Empty, "salvage__summary");
            body.Add(_origins);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_teamsLine, _model.TeamsText);
            if (_policy.text != _model.PolicyText) _policy.text = _model.PolicyText;
            Ui.SetText(_policyHint, _model.PolicyHint);
            Ui.SetText(_summary, _model.SummaryText);
            Ui.SetText(_origins, _model.OriginsText);
            Ui.Toggle(Root, "salvage--alert", _model.Alert);
            _empty.style.display = _model.Sites.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _teams.Count && i < _model.Teams.Count; i++) _teams[i].Bind(_model.Teams[i]);
            for (int i = 0; i < _sites.Count && i < _model.Sites.Count; i++) _sites[i].Bind(_model.Sites[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _teamHost.Clear();
            _teams.Clear();
            for (int i = 0; i < _model.Teams.Count; i++)
            {
                int index = i;
                var block = new TeamBlock(() => index < _model.Teams.Count ? _model.Teams[index] : null, _actions, _hints);
                _teams.Add(block);
                _teamHost.Add(block.Root);
            }

            _siteHost.Clear();
            _sites.Clear();
            for (int i = 0; i < _model.Sites.Count; i++)
            {
                int index = i;
                var block = new SiteBlock(() => index < _model.Sites.Count ? _model.Sites[index] : null, _actions, _hints);
                _sites.Add(block);
                _siteHost.Add(block.Root);
            }
        }

        private sealed class TeamBlock
        {
            private readonly Label _name;
            private readonly Label _phase;
            private readonly Label _detail;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly Button _recall;

            public TeamBlock(Func<SalvageTeamRow> current, SalvageActions actions, HintLine hints)
            {
                Root = Ui.Box("salvage__row");
                VisualElement head = Ui.Box("salvage__head");
                _name = Ui.Text(string.Empty, "salvage__name");
                head.Add(_name);
                _phase = Ui.Text(string.Empty, "salvage__phase");
                head.Add(_phase);
                _recall = Ui.Command("REPLEGAR", () =>
                {
                    SalvageTeamRow row = current();
                    if (row != null && row.CanRecall) actions.Recall?.Invoke(row);
                }, "salvage__button");
                hints.Attach(_recall, () => "EL EQUIPO DA MEDIA VUELTA Y REGRESA A BASE CENTRAL. CARGANDO, VUELVE SIN CARGA; LOS RESTOS QUEDAN LIBRES.");
                head.Add(_recall);
                Root.Add(head);
                _detail = Ui.Text(string.Empty, "salvage__spec");
                Root.Add(_detail);
                _bar = Ui.Box("salvage__bar");
                _fill = Ui.Box("salvage__fill");
                _bar.Add(_fill);
                Root.Add(_bar);
            }

            public VisualElement Root { get; }

            public void Bind(SalvageTeamRow row)
            {
                Ui.SetText(_name, row.Callsign);
                Ui.SetText(_phase, row.PhaseText);
                Ui.SetText(_detail, row.DetailText);
                Ui.SetWidthPercent(_fill, row.Progress);
                bool active = row.Phase != SalvageTeamPhase.Idle;
                _bar.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
                _recall.style.display = row.CanRecall ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(Root, "salvage__row--away", row.Phase == SalvageTeamPhase.Outbound || row.Phase == SalvageTeamPhase.Working || row.Phase == SalvageTeamPhase.Return);
                Ui.Toggle(Root, "salvage__row--held", row.Halted);
                Ui.Toggle(Root, "salvage__row--casualties", row.Phase == SalvageTeamPhase.Recovering);
            }
        }

        private sealed class SiteBlock
        {
            private readonly Label _title;
            private readonly Label _where;
            private readonly Label _contents;
            private readonly Label _state;
            private readonly Label _trip;
            private readonly Label _risk;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly Button _dispatch;
            private readonly Button _discard;

            public SiteBlock(Func<SalvageSiteRow> current, SalvageActions actions, HintLine hints)
            {
                Root = Ui.Box("salvage__row");
                VisualElement head = Ui.Box("salvage__head");
                _title = Ui.Text(string.Empty, "salvage__name");
                head.Add(_title);
                _dispatch = Ui.Command("RECUPERAR", () =>
                {
                    SalvageSiteRow row = current();
                    if (row != null && row.CanDispatch) actions.Dispatch?.Invoke(row);
                }, "salvage__button");
                _discard = Ui.Command("DAR DE BAJA", () =>
                {
                    SalvageSiteRow row = current();
                    if (row != null && row.CanDiscard) actions.Discard?.Invoke(row);
                }, "salvage__button");
                head.Add(_dispatch);
                head.Add(_discard);
                Root.Add(head);
                hints.Attach(_dispatch, () =>
                {
                    SalvageSiteRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanDispatch ? "SALE EL PRIMER EQUIPO DE RECUPERACIÓN EN BASE CENTRAL: " + row.TripText + "." : row.DispatchBlock + ".";
                });
                hints.Attach(_discard, () => "RETIRA LOS RESTOS DEL REGISTRO: LOS EQUIPOS NO SALDRÁN A POR ELLOS.");
                _where = Ui.Text(string.Empty, "salvage__spec");
                _contents = Ui.Text(string.Empty, "salvage__contents");
                _state = Ui.Text(string.Empty, "salvage__state");
                _trip = Ui.Text(string.Empty, "salvage__spec");
                _risk = Ui.Text(string.Empty, "salvage__record");
                Root.Add(_where);
                Root.Add(_contents);
                Root.Add(_state);
                _bar = Ui.Box("salvage__bar");
                _fill = Ui.Box("salvage__fill", "salvage__fill--decay");
                _bar.Add(_fill);
                Root.Add(_bar);
                Root.Add(_trip);
                Root.Add(_risk);
            }

            public VisualElement Root { get; }

            public void Bind(SalvageSiteRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_where, row.WhereText);
                Ui.SetText(_contents, row.ContentsText);
                Ui.SetText(_state, row.StateText);
                Ui.SetText(_trip, row.TripText);
                Ui.SetText(_risk, row.RiskText);
                Ui.SetWidthPercent(_fill, 1 - row.Elapsed);
                _dispatch.SetEnabled(row.CanDispatch);
                _discard.SetEnabled(row.CanDiscard);
                Ui.Toggle(Root, "salvage__row--cargo", row.Cargo);
                Ui.Toggle(Root, "salvage__row--assigned", row.Assigned);
                Ui.Toggle(Root, "salvage__row--risk", row.HighRisk);
            }
        }
    }
}
