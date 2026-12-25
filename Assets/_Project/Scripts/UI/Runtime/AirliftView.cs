using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Air;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel PUENTE AÉREO (las conecta el anfitrión).</summary>
    internal sealed class AirliftActions
    {
        public Action<AirTargetRow, AirMode> Launch;

        public Action CyclePolicy;
    }

    /// <summary>
    /// Panel PUENTE AÉREO Y LANZAMIENTO DE SUMINISTROS de la pestaña LOGÍSTICA (0.0.34): helicópteros
    /// con situación, depósito y chasis; equipos de lanzamiento y política automática; por puesto
    /// avanzado, zona de toma, distancia y tiempo de vuelo, situación por tierra, fuego antiaéreo y
    /// precisión del momento, autonomía y carga del próximo vuelo con ATERRIZAJE / LANZAMIENTO o
    /// su motivo de bloqueo; vuelos en curso con fase, avance, carga e incidencias.
    /// </summary>
    internal sealed class AirliftView
    {
        private readonly AirliftModel _model;
        private readonly HintLine _hints;
        private readonly AirliftActions _actions;
        private readonly Label _status;
        private readonly Label _empty;
        private readonly VisualElement _aircraftHost;
        private readonly Label _rigs;
        private readonly Button _policy;
        private readonly VisualElement _targetHost;
        private readonly VisualElement _sortieHost;
        private readonly Label _summary;
        private readonly List<AircraftBlock> _aircraft = new List<AircraftBlock>();
        private readonly List<TargetBlock> _targets = new List<TargetBlock>();
        private readonly List<SortieBlock> _sorties = new List<SortieBlock>();
        private int _structure = -1;

        public AirliftView(AirliftModel model, HintLine hints, AirliftActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new AirliftActions();
            VisualElement body;
            Root = Ui.Panel("PUENTE AÉREO Y LANZAMIENTO DE SUMINISTROS", out body, "air");
            _status = Ui.Text(string.Empty, "air__status");
            hints.Attach(_status, () => "EL HELICÓPTERO VUELA EN LÍNEA RECTA DE BASE CENTRAL AL PUESTO SIN DEPENDER DE LA RED VIARIA: LLEGA A LOS PUESTOS AISLADOS "
                + "Y TARDA MINUTOS, PERO LLEVA 6 POSICIONES Y 2.5 T Y GASTA MUCHO GASÓLEO.");
            body.Add(_status);
            _empty = Ui.Text(string.Empty, "air__block");
            body.Add(_empty);
            _aircraftHost = Ui.Box("air__aircraft");
            body.Add(_aircraftHost);
            VisualElement controls = Ui.Box("air__row");
            _rigs = Ui.Text(string.Empty, "air__line");
            hints.Attach(_rigs, () => "CADA POSICIÓN DE CARGA LANZADA EN PARACAÍDAS GASTA UN EQUIPO DE LANZAMIENTO. EL ALTO MANDO REPONE UNO CADA 3 H HASTA 24.");
            _policy = Ui.Command(string.Empty, () => _actions.CyclePolicy?.Invoke(), "air__button", "air__button--wide");
            hints.Attach(_policy, () => "PUENTE AUTOMÁTICO: SOLO POR ORDEN; PUESTOS AISLADOS POR TIERRA CON MENOS DE 1.5 DÍAS DE AUTONOMÍA; O ADEMÁS PUESTOS CON MENOS DE 1 DÍA "
                + "SIN CONVOY EN CAMINO. ATERRIZA SI HAY ZONA DE TOMA Y LANZA SI NO.");
            controls.Add(_rigs);
            controls.Add(_policy);
            body.Add(controls);
            body.Add(Ui.Text("PUESTOS AVANZADOS", "air__heading"));
            _targetHost = Ui.Box("air__targets");
            body.Add(_targetHost);
            body.Add(Ui.Text("VUELOS EN CURSO", "air__heading"));
            _sortieHost = Ui.Box("air__sorties");
            body.Add(_sortieHost);
            _summary = Ui.Text(string.Empty, "air__summary");
            body.Add(_summary);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_empty, _model.EmptyText);
            _empty.style.display = _model.EmptyText.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.SetText(_rigs, _model.RigsText);
            _policy.text = _model.PolicyText;
            Ui.Toggle(_policy, "air__button--on", _model.Policy != AirPolicy.Off);
            Ui.SetText(_summary, _model.SummaryText);
            Ui.Toggle(Root, "air--alert", _model.Alert);
            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _aircraft.Count && i < _model.Aircraft.Count; i++) _aircraft[i].Bind(_model.Aircraft[i]);
            for (int i = 0; i < _targets.Count && i < _model.Targets.Count; i++) _targets[i].Bind(_model.Targets[i]);
            for (int i = 0; i < _sorties.Count && i < _model.Sorties.Count; i++) _sorties[i].Bind(_model.Sorties[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _aircraftHost.Clear();
            _aircraft.Clear();
            for (int i = 0; i < _model.Aircraft.Count; i++)
            {
                var block = new AircraftBlock();
                _aircraft.Add(block);
                _aircraftHost.Add(block.Root);
            }

            _targetHost.Clear();
            _targets.Clear();
            for (int i = 0; i < _model.Targets.Count; i++)
            {
                int index = i;
                var block = new TargetBlock(() => index < _model.Targets.Count ? _model.Targets[index] : null, _actions, _hints);
                _targets.Add(block);
                _targetHost.Add(block.Root);
            }

            _sortieHost.Clear();
            _sorties.Clear();
            for (int i = 0; i < _model.Sorties.Count; i++)
            {
                var block = new SortieBlock();
                _sorties.Add(block);
                _sortieHost.Add(block.Root);
            }

            if (_model.Sorties.Count == 0) _sortieHost.Add(Ui.Text("SIN VUELOS EN CURSO", "air__record"));
        }

        private sealed class AircraftBlock
        {
            private readonly Label _callsign;
            private readonly Label _state;
            private readonly VisualElement _fuel;
            private readonly VisualElement _condition;
            private readonly Label _detail;

            public AircraftBlock()
            {
                Root = Ui.Box("air__unit");
                VisualElement head = Ui.Box("air__row");
                _callsign = Ui.Text(string.Empty, "air__name");
                _state = Ui.Text(string.Empty, "air__state");
                head.Add(_callsign);
                head.Add(_state);
                Root.Add(head);
                VisualElement fuelBar = Ui.Box("air__bar");
                _fuel = Ui.Box("air__fill");
                fuelBar.Add(_fuel);
                Root.Add(fuelBar);
                VisualElement conditionBar = Ui.Box("air__bar");
                _condition = Ui.Box("air__fill", "air__fill--chassis");
                conditionBar.Add(_condition);
                Root.Add(conditionBar);
                _detail = Ui.Text(string.Empty, "air__record");
                Root.Add(_detail);
            }

            public VisualElement Root { get; }

            public void Bind(AircraftRow row)
            {
                Ui.SetText(_callsign, row.Callsign);
                Ui.SetText(_state, row.StateText);
                Ui.SetWidthPercent(_fuel, row.Fuel);
                Ui.SetWidthPercent(_condition, row.Condition);
                Ui.SetText(_detail, row.DetailText);
                Ui.Toggle(Root, "air__unit--ready", row.Ready);
                Ui.Toggle(Root, "air__unit--flying", row.Flying);
                Ui.Toggle(Root, "air__unit--damaged", row.Damaged);
            }
        }

        private sealed class TargetBlock
        {
            private readonly Func<AirTargetRow> _current;
            private readonly Label _name;
            private readonly Label _autonomy;
            private readonly Label _route;
            private readonly Label _ground;
            private readonly Label _threat;
            private readonly Label _load;
            private readonly Label _flights;
            private readonly Button _land;
            private readonly Button _drop;

            public TargetBlock(Func<AirTargetRow> current, AirliftActions actions, HintLine hints)
            {
                _current = current;
                Root = Ui.Box("air__target");
                VisualElement head = Ui.Box("air__row");
                _name = Ui.Text(string.Empty, "air__name");
                _autonomy = Ui.Text(string.Empty, "air__autonomy");
                head.Add(_name);
                head.Add(_autonomy);
                Root.Add(head);
                _route = Ui.Text(string.Empty, "air__spec");
                _ground = Ui.Text(string.Empty, "air__spec");
                _threat = Ui.Text(string.Empty, "air__spec");
                _load = Ui.Text(string.Empty, "air__record");
                _flights = Ui.Text(string.Empty, "air__record");
                Root.Add(_route);
                Root.Add(_ground);
                Root.Add(_threat);
                Root.Add(_load);
                Root.Add(_flights);
                VisualElement buttons = Ui.Box("air__row");
                _land = Ui.Command("ATERRIZAJE", () => Fire(actions, AirMode.Land), "air__button");
                _drop = Ui.Command("LANZAMIENTO", () => Fire(actions, AirMode.Drop), "air__button");
                buttons.Add(_land);
                buttons.Add(_drop);
                Root.Add(buttons);
                hints.Attach(_land, () =>
                {
                    AirTargetRow row = _current();
                    if (row == null) return string.Empty;
                    return row.CanLand
                        ? "ATERRIZA EN LA ZONA DE TOMA Y DESCARGA LO QUE NECESITA EL PUESTO PARA 3 DÍAS; VUELVEN LOS PALÉS VACÍOS. BAJO FUEGO ABORTA Y REGRESA CON LA CARGA."
                        : "ATERRIZAJE NO DISPONIBLE: " + row.LandBlock + ".";
                });
                hints.Attach(_drop, () =>
                {
                    AirTargetRow row = _current();
                    if (row == null) return string.Empty;
                    return row.CanDrop
                        ? "LANZA EN PARACAÍDAS SIN ATERRIZAR: LA MITAD DE EXPOSICIÓN AL FUEGO, UN EQUIPO POR POSICIÓN Y PARTE DE LA CARGA SE DISPERSA (EL DOBLE DE NOCHE)."
                        : "LANZAMIENTO NO DISPONIBLE: " + row.DropBlock + ".";
                });
            }

            public VisualElement Root { get; }

            private void Fire(AirliftActions actions, AirMode mode)
            {
                AirTargetRow row = _current();
                if (row == null || actions.Launch == null) return;
                if (mode == AirMode.Land ? !row.CanLand : !row.CanDrop) return;
                actions.Launch(row, mode);
            }

            public void Bind(AirTargetRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_autonomy, row.AutonomyText);
                Ui.SetText(_route, row.RouteText);
                Ui.SetText(_ground, row.GroundText);
                Ui.SetText(_threat, row.ThreatText);
                Ui.SetText(_load, row.LoadText);
                Ui.SetText(_flights, row.FlightsText);
                _land.SetEnabled(row.CanLand);
                _drop.SetEnabled(row.CanDrop);
                _land.style.display = row.HasLanding ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(Root, "air__target--isolated", row.Isolated);
                Ui.Toggle(Root, "air__target--low", row.Low || row.AutoHeld);
            }
        }

        private sealed class SortieBlock
        {
            private readonly Label _title;
            private readonly Label _phase;
            private readonly VisualElement _fill;
            private readonly Label _cargo;
            private readonly Label _risk;

            public SortieBlock()
            {
                Root = Ui.Box("air__sortie");
                _title = Ui.Text(string.Empty, "air__title");
                _phase = Ui.Text(string.Empty, "air__spec");
                Root.Add(_title);
                Root.Add(_phase);
                VisualElement bar = Ui.Box("air__bar");
                _fill = Ui.Box("air__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _cargo = Ui.Text(string.Empty, "air__record");
                _risk = Ui.Text(string.Empty, "air__record");
                Root.Add(_cargo);
                Root.Add(_risk);
            }

            public VisualElement Root { get; }

            public void Bind(SortieRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_phase, row.PhaseText);
                Ui.SetWidthPercent(_fill, row.Progress);
                Ui.SetText(_cargo, row.CargoText);
                Ui.SetText(_risk, row.RiskText);
                Ui.Toggle(Root, "air__sortie--hit", row.Hit);
            }
        }
    }
}
