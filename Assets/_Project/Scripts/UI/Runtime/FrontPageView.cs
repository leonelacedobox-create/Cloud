using System;
using System.Collections.Generic;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes de la pestaña FRENTE (las conecta el anfitrión).</summary>
    internal sealed class FrontActions
    {
        public Action<PerimeterSectorRow> Select;

        public Action<PerimeterSectorRow, SectorPosture> SetPosture;

        public Action<PerimeterSectorRow> ToggleAuto;

        public Action<PerimeterPositionRow> Order;

        public Action<PerimeterPositionRow> Cancel;
    }

    /// <summary>
    /// Pestaña FRENTE (0.0.41): a la izquierda, las tarjetas de los seis sectores del perímetro con su
    /// solidez e integridad; a la derecha, el detalle del sector seleccionado: flancos, amenaza,
    /// abastecimiento, contactos y obras; POSTURA de la guarnición y MANTENIMIENTO; accesos con
    /// fuego, obstáculo y vigilancia; posiciones con su integridad y CONSTRUIR / REPARAR / ANULAR;
    /// parte de situación, contactos recientes y totales.
    /// </summary>
    internal sealed class FrontPageView
    {
        private static readonly SectorPosture[] Postures = { SectorPosture.Normal, SectorPosture.Reinforced, SectorPosture.Maximum };

        private readonly PerimeterModel _model;
        private readonly HintLine _hints;
        private readonly FrontActions _actions;
        private readonly Label _status;
        private readonly Label _inactive;
        private readonly VisualElement _body;
        private readonly VisualElement _sectorHost;
        private readonly Label _title;
        private readonly Label _spec;
        private readonly Label _solidity;
        private readonly VisualElement _solidityFill;
        private readonly Label _flank;
        private readonly Label _threat;
        private readonly Label _supply;
        private readonly Label _contacts;
        private readonly Label _jobs;
        private readonly Button[] _posture = new Button[3];
        private readonly Label _postureEffects;
        private readonly Button _auto;
        private readonly Label _autoText;
        private readonly VisualElement _approachHost;
        private readonly VisualElement _positionHost;
        private readonly Label _sitrep;
        private readonly VisualElement _contactHost;
        private readonly Label _noContacts;
        private readonly Label _summary;
        private readonly List<SectorCard> _cards = new List<SectorCard>();
        private readonly List<ApproachBlock> _approaches = new List<ApproachBlock>();
        private readonly List<PositionBlock> _positions = new List<PositionBlock>();
        private readonly List<Label> _contactLines = new List<Label>();
        private int _structure = -1;

        public FrontPageView(PerimeterModel model, HintLine hints, FrontActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new FrontActions();
            Root = Ui.Box("front");
            _status = Ui.Text(string.Empty, "front__status");
            hints.Attach(_status, () => "SOLIDEZ: FUEGO PROTEGIDO (60 %) Y OBSTÁCULOS (40 %) DE CADA ACCESO, PONDERADOS POR SU EXPOSICIÓN. UN SECTOR POR DEBAJO DEL "
                + PerimeterState.Percent(PerimeterState.WeakSolidity) + " EXPONE LOS FLANCOS DE SUS VECINOS.");
            Root.Add(_status);
            _inactive = Ui.Text("SIN ENLACE CON LAS GUARNICIONES DEL PERÍMETRO", "front__note");
            Root.Add(_inactive);

            _body = Ui.Box("front__body");
            Root.Add(_body);
            ScrollView left = Ui.Scroll("front__sectors");
            _sectorHost = left.contentContainer;
            _body.Add(left);

            ScrollView right = Ui.Scroll("front__detail");
            _body.Add(right);
            VisualElement sector;
            VisualElement panel = Ui.Panel("SECTOR", out sector, "front__panel");
            right.Add(panel);
            _title = Ui.Text(string.Empty, "front__title");
            sector.Add(_title);
            _spec = Ui.Text(string.Empty, "front__line");
            sector.Add(_spec);
            _solidity = Ui.Text(string.Empty, "front__solidity");
            hints.Attach(_solidity, () => "INTEGRIDAD: PUNTOS QUE CONSERVAN LAS POSICIONES CONSTRUIDAS. UNA POSICIÓN DAÑADA APORTA EN PROPORCIÓN; INUTILIZADA NO APORTA NADA.");
            sector.Add(_solidity);
            VisualElement bar = Ui.Box("front__bar");
            _solidityFill = Ui.Box("front__fill");
            bar.Add(_solidityFill);
            sector.Add(bar);
            _flank = Ui.Text(string.Empty, "front__flank");
            sector.Add(_flank);
            _threat = Ui.Text(string.Empty, "front__line");
            hints.Attach(_threat, () => "LOS CONTACTOS SON MÁS FRECUENTES Y NUMEROSOS DE NOCHE (×1.8), AL ALBA Y AL ANOCHECER (×1.3) Y CON UN FLANCO EXPUESTO (×1.15).");
            sector.Add(_threat);
            _supply = Ui.Text(string.Empty, "front__line");
            hints.Attach(_supply, () => "AUTONOMÍA DEL PUESTO DEL SECTOR CON SU CONSUMO ACTUAL. LA POSTURA DE LA GUARNICIÓN MULTIPLICA EL CONSUMO.");
            sector.Add(_supply);
            _contacts = Ui.Text(string.Empty, "front__line");
            sector.Add(_contacts);
            _jobs = Ui.Text(string.Empty, "front__line");
            sector.Add(_jobs);

            sector.Add(Ui.Text("POSTURA DE LA GUARNICIÓN", "front__heading"));
            VisualElement postures = Ui.Box("front__postures");
            for (int i = 0; i < Postures.Length; i++)
            {
                SectorPosture posture = Postures[i];
                Button b = Ui.Command(PerimeterState.Label(posture), () =>
                {
                    PerimeterSectorRow row = _model.Selected;
                    if (row != null && row.Posture != posture) _actions.SetPosture?.Invoke(row, posture);
                }, "front__button", "front__posture");
                hints.Attach(b, () => PerimeterState.Label(posture) + ": " + SetSectorPostureCommand.Effects(posture) + ".");
                _posture[i] = b;
                postures.Add(b);
            }

            sector.Add(postures);
            _postureEffects = Ui.Text(string.Empty, "front__note");
            sector.Add(_postureEffects);
            VisualElement auto = Ui.Box("front__postures");
            _auto = Ui.Command(string.Empty, () =>
            {
                PerimeterSectorRow row = _model.Selected;
                if (row != null) _actions.ToggleAuto?.Invoke(row);
            }, "front__button", "front__button--wide");
            hints.Attach(_auto, () => "CON EL MANTENIMIENTO AUTOMÁTICO LOS ZAPADORES ABREN UNA REPARACIÓN EN CUANTO UNA POSICIÓN BAJA DEL "
                + PerimeterState.Percent(PerimeterState.AutoRepairBelow) + ", PRIMERO LAS INUTILIZADAS. SUSPENDIDO, SOLO REPARAN POR ORDEN.");
            auto.Add(_auto);
            _autoText = Ui.Text(string.Empty, "front__note");
            auto.Add(_autoText);
            sector.Add(auto);

            sector.Add(Ui.Text("ACCESOS", "front__heading"));
            _approachHost = Ui.Box("front__rows");
            sector.Add(_approachHost);
            sector.Add(Ui.Text("POSICIONES DE FORTIFICACIÓN", "front__heading"));
            _positionHost = Ui.Box("front__rows");
            sector.Add(_positionHost);

            VisualElement report;
            VisualElement reportPanel = Ui.Panel("PARTE DE SITUACIÓN DEL PERÍMETRO", out report, "front__panel");
            right.Add(reportPanel);
            _sitrep = Ui.Text(string.Empty, "front__sitrep");
            report.Add(_sitrep);
            report.Add(Ui.Text("CONTACTOS RECIENTES", "front__heading"));
            _noContacts = Ui.Text("SIN CONTACTOS DESDE EL ENLACE", "front__note");
            report.Add(_noContacts);
            _contactHost = Ui.Box("front__contacts");
            report.Add(_contactHost);
            _summary = Ui.Text(string.Empty, "front__summary");
            report.Add(_summary);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            _inactive.style.display = _model.Visible ? DisplayStyle.None : DisplayStyle.Flex;
            _body.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            _status.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.Toggle(_status, "front__status--alert", _model.Alert);
            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _cards.Count && i < _model.Sectors.Count; i++) _cards[i].Bind(_model.Sectors[i]);

            PerimeterSectorRow s = _model.Selected;
            if (s != null)
            {
                Ui.SetText(_title, s.Title);
                Ui.SetText(_spec, s.SpecText);
                Ui.SetText(_solidity, s.SolidityText);
                Ui.SetWidthPercent(_solidityFill, s.Solidity);
                Ui.Toggle(_solidityFill, "front__fill--weak", s.Weak);
                Ui.SetText(_flank, s.FlankText);
                Ui.Toggle(_flank, "front__flank--exposed", s.Weak || s.FlankExposed);
                Ui.SetText(_threat, s.ThreatText);
                Ui.SetText(_supply, s.SupplyText);
                Ui.Toggle(_supply, "front__line--critical", s.SupplyCritical);
                Ui.SetText(_contacts, s.ContactsText);
                Ui.SetText(_jobs, s.JobsText);
                for (int i = 0; i < _posture.Length; i++)
                {
                    bool on = s.Posture == Postures[i];
                    Ui.Toggle(_posture[i], "front__posture--on", on);
                    _posture[i].SetEnabled(!on);
                }

                Ui.SetText(_postureEffects, s.PostureEffects);
                string auto = s.AutoRepair ? "SUSPENDER MANTENIMIENTO" : "REANUDAR MANTENIMIENTO";
                if (_auto.text != auto) _auto.text = auto;
                Ui.SetText(_autoText, s.AutoText);
            }

            for (int i = 0; i < _approaches.Count && i < _model.Approaches.Count; i++) _approaches[i].Bind(_model.Approaches[i]);
            for (int i = 0; i < _positions.Count && i < _model.Positions.Count; i++) _positions[i].Bind(_model.Positions[i]);
            Ui.SetText(_sitrep, _model.SitrepText);
            _noContacts.style.display = _model.Contacts.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _contactLines.Count && i < _model.Contacts.Count; i++)
            {
                Ui.SetText(_contactLines[i], _model.Contacts[i]);
                Ui.Toggle(_contactLines[i], "front__msg--close", _model.ContactClose[i]);
            }

            Ui.SetText(_summary, _model.SummaryText);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _sectorHost.Clear();
            _cards.Clear();
            for (int i = 0; i < _model.Sectors.Count; i++)
            {
                int index = i;
                var card = new SectorCard(() => index < _model.Sectors.Count ? _model.Sectors[index] : null, _actions);
                _cards.Add(card);
                _sectorHost.Add(card.Root);
            }

            _approachHost.Clear();
            _approaches.Clear();
            for (int i = 0; i < _model.Approaches.Count; i++)
            {
                var block = new ApproachBlock();
                _approaches.Add(block);
                _approachHost.Add(block.Root);
            }

            _positionHost.Clear();
            _positions.Clear();
            for (int i = 0; i < _model.Positions.Count; i++)
            {
                int index = i;
                var block = new PositionBlock(() => index < _model.Positions.Count ? _model.Positions[index] : null, _actions, _hints);
                _positions.Add(block);
                _positionHost.Add(block.Root);
            }

            _contactHost.Clear();
            _contactLines.Clear();
            for (int i = 0; i < _model.Contacts.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__msg");
                _contactLines.Add(line);
                _contactHost.Add(line);
            }
        }

        private sealed class SectorCard
        {
            private readonly Label _title;
            private readonly Label _solidity;
            private readonly VisualElement _fill;
            private readonly Label _state;

            public SectorCard(Func<PerimeterSectorRow> current, FrontActions actions)
            {
                Root = Ui.Box("front__card");
                _title = Ui.Text(string.Empty, "front__card-title");
                _solidity = Ui.Text(string.Empty, "front__card-line");
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill");
                bar.Add(_fill);
                _state = Ui.Text(string.Empty, "front__card-line");
                Root.Add(_title);
                Root.Add(_solidity);
                Root.Add(bar);
                Root.Add(_state);
                Root.RegisterCallback<ClickEvent>(e =>
                {
                    PerimeterSectorRow row = current();
                    if (row != null) actions.Select?.Invoke(row);
                });
            }

            public VisualElement Root { get; }

            public void Bind(PerimeterSectorRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_solidity, row.SolidityText);
                Ui.SetWidthPercent(_fill, row.Solidity);
                Ui.Toggle(_fill, "front__fill--weak", row.Weak);
                Ui.SetText(_state, row.PostureText + (row.Disabled > 0 ? " · " + row.Disabled + (row.Disabled == 1 ? " INUTILIZADA" : " INUTILIZADAS") : string.Empty) + " · " + row.JobsText);
                Ui.Toggle(Root, "front__card--selected", row.Selected);
                Ui.Toggle(Root, "front__card--weak", row.Weak);
                Ui.Toggle(Root, "front__card--flank", !row.Weak && row.FlankExposed);
            }
        }

        private sealed class ApproachBlock
        {
            private readonly Label _title;
            private readonly Label _spec;
            private readonly Label _values;
            private readonly Label _strength;
            private readonly VisualElement _fill;

            public ApproachBlock()
            {
                Root = Ui.Box("front__row");
                _title = Ui.Text(string.Empty, "front__name");
                _spec = Ui.Text(string.Empty, "front__spec");
                _values = Ui.Text(string.Empty, "front__spec");
                _strength = Ui.Text(string.Empty, "front__state");
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill");
                bar.Add(_fill);
                Root.Add(_title);
                Root.Add(_spec);
                Root.Add(_values);
                Root.Add(_strength);
                Root.Add(bar);
            }

            public VisualElement Root { get; }

            public void Bind(PerimeterApproachRow row)
            {
                Ui.SetText(_title, row.Title + (row.Weakest ? " · ACCESO MÁS DÉBIL" : string.Empty));
                Ui.SetText(_spec, row.SpecText);
                Ui.SetText(_values, row.ValuesText);
                Ui.SetText(_strength, row.StrengthText);
                Ui.SetWidthPercent(_fill, row.Strength);
                Ui.Toggle(Root, "front__row--weak", row.Weakest || row.FlankExposed);
                Ui.Toggle(Root, "front__row--breach", row.Breached);
            }
        }

        private sealed class PositionBlock
        {
            private readonly Label _name;
            private readonly Label _spec;
            private readonly Label _state;
            private readonly Label _job;
            private readonly Label _cost;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly VisualElement _jobBar;
            private readonly VisualElement _jobFill;
            private readonly Button _order;
            private readonly Button _cancel;

            public PositionBlock(Func<PerimeterPositionRow> current, FrontActions actions, HintLine hints)
            {
                Root = Ui.Box("front__row");
                VisualElement head = Ui.Box("front__head");
                _name = Ui.Text(string.Empty, "front__name");
                head.Add(_name);
                _order = Ui.Command("REPARAR", () =>
                {
                    PerimeterPositionRow row = current();
                    if (row != null && row.CanOrder) actions.Order?.Invoke(row);
                }, "front__button");
                hints.Attach(_order, () =>
                {
                    PerimeterPositionRow row = current();
                    if (row == null) return string.Empty;
                    if (!row.CanOrder) return row.OrderBlock + ".";
                    if (!row.Built) return "ENTREGA EL MATERIAL DE BASE CENTRAL. SALE CON UN DESTACAMENTO DE ZAPADORES Y LA OBRA EMPIEZA AL LLEGAR AL SECTOR. " + row.CostText + ".";
                    return "PONE LA REPARACIÓN AL FRENTE DE LAS OBRAS DEL SECTOR. SOLO MANO DE OBRA: SIN COSTE DE MATERIAL.";
                });
                head.Add(_order);
                _cancel = Ui.Command("ANULAR", () =>
                {
                    PerimeterPositionRow row = current();
                    if (row != null && row.CanCancel) actions.Cancel?.Invoke(row);
                }, "front__button");
                hints.Attach(_cancel, () =>
                {
                    PerimeterPositionRow row = current();
                    if (row == null) return string.Empty;
                    if (!row.Built) return row.JobFraction > 0 ? "ANULA LA CONSTRUCCIÓN: EL MATERIAL EMPLEADO SE PIERDE." : "ANULA LA CONSTRUCCIÓN: EL MATERIAL VUELVE A BASE CENTRAL.";
                    return "ANULA LA REPARACIÓN. SI ERA AUTOMÁTICA, SE SUSPENDE EL MANTENIMIENTO DEL SECTOR.";
                });
                head.Add(_cancel);
                Root.Add(head);
                _spec = Ui.Text(string.Empty, "front__spec");
                _state = Ui.Text(string.Empty, "front__state");
                _bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill");
                _bar.Add(_fill);
                _job = Ui.Text(string.Empty, "front__job");
                _jobBar = Ui.Box("front__bar", "front__bar--job");
                _jobFill = Ui.Box("front__fill", "front__fill--job");
                _jobBar.Add(_jobFill);
                _cost = Ui.Text(string.Empty, "front__note");
                Root.Add(_spec);
                Root.Add(_state);
                Root.Add(_bar);
                Root.Add(_job);
                Root.Add(_jobBar);
                Root.Add(_cost);
            }

            public VisualElement Root { get; }

            public void Bind(PerimeterPositionRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_spec, row.SpecText);
                Ui.SetText(_state, row.StateText);
                Ui.SetWidthPercent(_fill, row.Condition);
                _bar.style.display = row.Built ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_job, row.JobText);
                _job.style.display = row.HasJob ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetWidthPercent(_jobFill, row.JobFraction);
                _jobBar.style.display = row.HasJob && !row.Built ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_cost, row.CostText);
                _cost.style.display = row.Built ? DisplayStyle.None : DisplayStyle.Flex;
                if (_order.text != row.OrderLabel) _order.text = row.OrderLabel;
                bool showOrder = !(row.Built && row.Condition >= 1 - 1e-9 && !row.HasJob) && !(!row.Built && row.HasJob);
                _order.style.display = showOrder ? DisplayStyle.Flex : DisplayStyle.None;
                _order.SetEnabled(row.CanOrder);
                _cancel.style.display = row.HasJob ? DisplayStyle.Flex : DisplayStyle.None;
                _cancel.SetEnabled(row.CanCancel);
                Ui.Toggle(Root, "front__row--unbuilt", !row.Built);
                Ui.Toggle(Root, "front__row--weak", row.Built && !row.Disabled && row.Condition < 0.5);
                Ui.Toggle(Root, "front__row--breach", row.Disabled);
                Ui.Toggle(Root, "front__row--work", row.Working || row.InTransit);
            }
        }
    }
}
