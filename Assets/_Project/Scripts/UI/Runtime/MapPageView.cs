using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes de la pestaña MAPA (las conecta el anfitrión).</summary>
    internal sealed class MapActions
    {
        public Action Pallets;

        public Action Fuel;

        public Action Land;

        public Action Drop;

        public Action ToggleRoute;

        public Action Prioritize;

        /// <summary>Ordena o prioriza la obra de vías pendiente de la ruta (0.0.37).</summary>
        public Action Work;

        /// <summary>Recupera los restos seleccionados o repliega el equipo seleccionado (0.0.38).</summary>
        public Action Salvage;

        /// <summary>Pide un refresco inmediato del modelo tras un cambio de selección o de capa.</summary>
        public Action Changed;

        /// <summary>FICHA TÉCNICA del convoy seleccionado (0.0.85).</summary>
        public Action<string> Inspect;
    }

    /// <summary>
    /// Pestaña MAPA (0.0.36): plano de operaciones a escala con la red de rutas, convoyes situados
    /// sobre su tramo, vuelos sobre su recta, halos de actividad hostil, incidencias de las últimas
    /// 24 h y anillos de autonomía de los puestos; capas conmutables, selección por clic (nodo,
    /// ruta, convoy, vuelo o incidencia) con ficha de detalle y órdenes desde el plano; lista de
    /// incidencias recientes y leyenda.
    /// </summary>
    internal sealed class MapPageView
    {
        private const float NodeWidth = 92f;
        private const float NodeHeight = 16f;
        private const float UnitWidth = 30f;
        private const float UnitHeight = 14f;
        private const float IncidentSize = 14f;

        private readonly LogisticsMapModel _model;
        private readonly HintLine _hints;
        private readonly MapActions _actions;
        private readonly Label _status;
        private readonly Label _clock;
        private readonly VisualElement _frame;
        private readonly MapCanvas _canvas;
        private readonly VisualElement _markers;
        private readonly Button[] _layers = new Button[6];
        private readonly Label _scale;
        private readonly VisualElement _scaleBar;
        private readonly Label _selTitle;
        private readonly VisualElement _selLines;
        private readonly VisualElement _sectorActions;
        private readonly VisualElement _routeActions;
        private readonly Button _pallets;
        private readonly Button _fuel;
        private readonly Button _land;
        private readonly Button _drop;
        private readonly Button _close;
        private readonly Button _prioritize;
        private readonly VisualElement _workActions;
        private readonly Button _work;
        private readonly VisualElement _salvageActions;
        private readonly VisualElement _inspectActions;
        private readonly Button _salvage;
        private readonly Label _incidentsText;
        private readonly VisualElement _incidentRows;
        private readonly List<Label> _lineLabels = new List<Label>();
        private readonly List<Label> _nodeMarks = new List<Label>();
        private readonly List<VisualElement> _nodePulses = new List<VisualElement>();
        private readonly List<Label> _convoyMarks = new List<Label>();
        private readonly List<Label> _sortieMarks = new List<Label>();
        private readonly List<Label> _incidentMarks = new List<Label>();
        private readonly List<Label> _salvageMarks = new List<Label>();
        private readonly List<Label> _teamMarks = new List<Label>();
        private readonly List<Label> _relayMarks = new List<Label>();
        private readonly List<IncidentRow> _rows = new List<IncidentRow>();
        private readonly Button[] _shades = new Button[3];
        private readonly Label _weather;
        private readonly VisualElement _weatherPanel;
        private readonly Label _wxNow;
        private readonly Label _wxEffects;
        private readonly Label _wxForecast;
        private readonly Label _wxLoad;
        private readonly List<Label> _wxHistory = new List<Label>();
        private readonly MapMotion _motion = new MapMotion();
        private int _structure = -1;
        private int _painted = -1;

        /// <summary>Claves de <see cref="MapMotion"/>: convoyes por número, vuelos y equipos desplazados, tonos de ruta y del tiempo.</summary>
        internal const int SortieKey = 1000000;

        internal const int TeamKey = 2000000;

        internal const int EdgeKey = 3000000;

        internal const int WeatherKey = 4000000;

        public MapPageView(LogisticsMapModel model, HintLine hints, MapActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new MapActions();
            Root = Ui.Box("map");

            VisualElement left = Ui.Box("map__left");
            _status = Ui.Text(string.Empty, "map__status");
            _clock = Ui.Text(string.Empty, "map__clock");
            left.Add(_status);
            left.Add(_clock);
            VisualElement layers = Ui.Box("map__layers");
            for (int i = 0; i < _layers.Length; i++)
            {
                var layer = (MapLayer)i;
                _layers[i] = Ui.Command(LogisticsMapModel.LayerLabel(layer), () =>
                {
                    _model.Toggle(layer);
                    _actions.Changed?.Invoke();
                }, "map__layer");
                layers.Add(_layers[i]);
            }

            hints.Attach(layers, () => "CAPAS DEL PLANO: CONVOYES, PUENTE AÉREO, AMENAZA E INCIDENCIAS, SOSTENIMIENTO, SALVAMENTO Y RADIO. LA RED DE RUTAS Y LOS NODOS SE MUESTRAN SIEMPRE.");
            left.Add(layers);
            VisualElement shades = Ui.Box("map__layers", "map__shades");
            shades.Add(Ui.Text("COLOR DE RUTA", "map__shades-label"));
            for (int i = 0; i < _shades.Length; i++)
            {
                var shade = (MapRouteShade)i;
                _shades[i] = Ui.Command(LogisticsMapModel.ShadeLabel(shade), () =>
                {
                    _model.SetRouteShade(shade);
                    _actions.Changed?.Invoke();
                }, "map__layer", "map__shade");
                shades.Add(_shades[i]);
            }

            hints.Attach(shades, () => "COLOR DE LAS RUTAS: RIESGO POR TRÁNSITO, SATURACIÓN (CONVOYES FRENTE A LA CAPACIDAD DEL FIRME) O EXPOSICIÓN AL TIEMPO EN CURSO.");
            left.Add(shades);
            _weather = Ui.Text(string.Empty, "map__weather");
            hints.Attach(_weather, () => _model.HasWeather ? _model.WeatherEffectsText + ". " + _model.ForecastText + "." : string.Empty);
            left.Add(_weather);
            _frame = Ui.Box("map__frame");
            _canvas = new MapCanvas(model, _motion);
            _frame.Add(_canvas);
            _markers = Ui.Box("map__markers");
            _markers.pickingMode = PickingMode.Ignore;
            _markers.style.position = Position.Absolute;
            _markers.style.left = 0;
            _markers.style.top = 0;
            _markers.style.right = 0;
            _markers.style.bottom = 0;
            _frame.Add(_markers);
            _frame.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                _canvas.MarkDirtyRepaint();
                Place();
            });
            _frame.RegisterCallback<PointerDownEvent>(OnFramePointer);
            left.Add(_frame);
            VisualElement scale = Ui.Box("map__scale");
            _scaleBar = Ui.Box("map__scale-bar");
            _scale = Ui.Text(string.Empty, "map__scale-text");
            scale.Add(_scaleBar);
            scale.Add(_scale);
            left.Add(scale);
            Root.Add(left);

            ScrollView right = Ui.Scroll("map__right");
            VisualElement selBody;
            VisualElement sel = Ui.Panel("FICHA", out selBody, "map__panel");
            _selTitle = Ui.Text(string.Empty, "map__sel-title");
            selBody.Add(_selTitle);
            _selLines = Ui.Box("map__sel-lines");
            selBody.Add(_selLines);
            _sectorActions = Ui.Box("map__actions");
            _pallets = Ui.Command("CONVOY DE PALÉS", () => _actions.Pallets?.Invoke(), "map__button");
            _fuel = Ui.Command("CONVOY DE COMBUSTIBLE", () => _actions.Fuel?.Invoke(), "map__button");
            _land = Ui.Command("ATERRIZAJE", () => _actions.Land?.Invoke(), "map__button");
            _drop = Ui.Command("LANZAMIENTO", () => _actions.Drop?.Invoke(), "map__button");
            hints.Attach(_pallets, () => _model.CanPallets ? "DESPACHA UN CONVOY RÁPIDO DE PALÉS AL PUESTO CON LA CARGA DEL CENTRO DE CONVOYES." : _model.PalletBlock + ".");
            hints.Attach(_fuel, () => _model.CanFuel ? "DESPACHA UNA CISTERNA AL PUESTO SIN BAJAR LA RESERVA DE BASE CENTRAL." : _model.FuelBlock + ".");
            hints.Attach(_land, () => _model.CanLand ? "VUELO CON ATERRIZAJE EN LA ZONA DE TOMA DEL PUESTO." : _model.LandBlock + ".");
            hints.Attach(_drop, () => _model.CanDrop ? "VUELO CON LANZAMIENTO SOBRE EL PUESTO, SIN ATERRIZAR." : _model.DropBlock + ".");
            _sectorActions.Add(_pallets);
            _sectorActions.Add(_fuel);
            _sectorActions.Add(_land);
            _sectorActions.Add(_drop);
            selBody.Add(_sectorActions);
            _routeActions = Ui.Box("map__actions");
            _close = Ui.Command(string.Empty, () => _actions.ToggleRoute?.Invoke(), "map__button");
            _prioritize = Ui.Command("PRIORIZAR DESPEJE", () => _actions.Prioritize?.Invoke(), "map__button");
            hints.Attach(_close, () => "UNA RUTA CERRADA POR EL MANDO NO SE USA EN NINGÚN ITINERARIO HASTA REABRIRLA.");
            hints.Attach(_prioritize, () => _model.CanPrioritize ? "LOS ZAPADORES DESPEJAN ESTA RUTA ANTES QUE LAS DEMÁS." : _model.PrioritizeBlock + ".");
            _routeActions.Add(_close);
            _routeActions.Add(_prioritize);
            selBody.Add(_routeActions);
            _workActions = Ui.Box("map__actions");
            _work = Ui.Command(string.Empty, () => _actions.Work?.Invoke(), "map__button", "map__button--wide");
            hints.Attach(_work, () => _model.WorkBlock + ".");
            _workActions.Add(_work);
            selBody.Add(_workActions);
            _salvageActions = Ui.Box("map__actions");
            _salvage = Ui.Command(string.Empty, () => _actions.Salvage?.Invoke(), "map__button", "map__button--wide");
            hints.Attach(_salvage, () => _model.SalvageBlock + ".");
            _salvageActions.Add(_salvage);
            selBody.Add(_salvageActions);
            _inspectActions = Ui.Box("map__actions");
            Button inspect = Ui.Command("FICHA TÉCNICA", () =>
            {
                if (_model.SelectionKind == MapSelectionKind.Convoy) _actions.Inspect?.Invoke(_model.SelectionId);
            }, "map__button", "map__button--wide");
            hints.Attach(inspect, () => "FICHA TÉCNICA DEL CONVOY: MARCHA, VEHÍCULOS, CARGA E INCIDENCIAS CON SUS UMBRALES, Y LOS ÚLTIMOS PARTES QUE LO NOMBRAN.");
            _inspectActions.Add(inspect);
            selBody.Add(_inspectActions);
            right.Add(sel);

            VisualElement wxBody;
            _weatherPanel = Ui.Panel("PARTE METEOROLÓGICO Y TRÁFICO", out wxBody, "map__panel");
            _wxNow = Ui.Text(string.Empty, "map__wx-now");
            _wxEffects = Ui.Text(string.Empty, "map__note");
            _wxForecast = Ui.Text(string.Empty, "map__wx-forecast");
            _wxLoad = Ui.Text(string.Empty, "map__note");
            wxBody.Add(_wxNow);
            wxBody.Add(_wxEffects);
            wxBody.Add(_wxForecast);
            wxBody.Add(_wxLoad);
            for (int i = 0; i < LogisticsMapModel.HistoryRows; i++)
            {
                Label l = Ui.Text(string.Empty, "map__wx-history");
                _wxHistory.Add(l);
                wxBody.Add(l);
            }

            right.Add(_weatherPanel);

            VisualElement incBody;
            VisualElement incidents = Ui.Panel("INCIDENCIAS EN EL PLANO", out incBody, "map__panel");
            _incidentsText = Ui.Text(string.Empty, "map__note");
            incBody.Add(_incidentsText);
            _incidentRows = Ui.Box("map__rows");
            incBody.Add(_incidentRows);
            right.Add(incidents);

            VisualElement legendBody;
            VisualElement legend = Ui.Panel("LEYENDA", out legendBody, "map__panel");
            foreach (string line in LogisticsMapModel.Legend) legendBody.Add(Ui.Text(line, "map__legend"));
            right.Add(legend);
            Root.Add(right);

            // Transiciones del plano (0.0.81): un paso por cuadro mientras quede algo moviéndose; en reposo no repinta.
            Root.schedule.Execute(Animate).Every(16);
        }

        /// <summary>Ajuste TRANSICIONES SUAVES (set.display.motion).</summary>
        public void SetMotion(bool on)
        {
            _motion.SetEnabled(on);
            _canvas.MarkDirtyRepaint();
        }

        /// <summary>Destaque de los puestos de sectores rojos en el cuadro (0.0.82), en fase con el frente.</summary>
        public void Pulse(EmergencyFeedback e)
        {
            IReadOnlyList<MapNodeMark> nodes = _model.Nodes;
            for (int i = 0; i < _nodePulses.Count; i++)
                EmergencyCue.Apply(_nodePulses[i], e != null && i < nodes.Count ? e.LevelOf(nodes[i].SectorId) : 0f);
        }

        private void Animate(TimerState timer)
        {
            if (!_motion.Active || Root.panel == null || Root.resolvedStyle.display == DisplayStyle.None) return;
            _motion.Step(Math.Max(0.001, timer.deltaTime / 1000.0));
            _canvas.MarkDirtyRepaint();
            Place();
        }

        /// <summary>Lleva a <see cref="MapMotion"/> las posiciones y tonos de la última lectura del modelo.</summary>
        private void Track()
        {
            _motion.BeginPass();
            IReadOnlyList<MapConvoyMark> convoys = _model.Convoys;
            for (int i = 0; i < convoys.Count; i++) _motion.Target(convoys[i].Number, convoys[i].X, convoys[i].Y);
            IReadOnlyList<MapSortieMark> sorties = _model.Sorties;
            for (int i = 0; i < sorties.Count; i++) _motion.Target(SortieKey + sorties[i].Number, sorties[i].X, sorties[i].Y);
            IReadOnlyList<MapTeamMark> teams = _model.Teams;
            for (int i = 0; i < teams.Count; i++) _motion.Target(TeamKey + teams[i].Index, teams[i].X, teams[i].Y);
            _motion.EndPass();
            IReadOnlyList<MapEdgeMark> edges = _model.Edges;
            for (int i = 0; i < edges.Count; i++) _motion.Shade(EdgeKey + i, Math.Min(2, edges[i].Shade));
            _motion.Shade(WeatherKey, _model.HasWeather ? _model.WeatherIntensity : 0);
        }

        /// <summary>Posición mostrada de una marca móvil (la de la lectura si no hay transición).</summary>
        private Vector2 Shown(int key, double x, double y, out float alpha)
        {
            double sx, sy, a;
            if (_motion.TryGet(key, out sx, out sy, out a))
            {
                alpha = (float)a;
                return _canvas.ToScreen(sx, sy);
            }

            alpha = 1f;
            return _canvas.ToScreen(x, y);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Ui.SetText(_status, _model.Visible ? _model.StatusText : "SIN CENTRO DE CONTROL DE RUTAS");
            Ui.SetText(_clock, _model.ClockText);
            Ui.Toggle(Root, "map--alert", _model.Alert);
            Ui.Toggle(_frame, "map__frame--night", _model.Night);
            for (int i = 0; i < _layers.Length; i++) Ui.Toggle(_layers[i], "map__layer--on", _model.IsOn((MapLayer)i));
            for (int i = 0; i < _shades.Length; i++) Ui.Toggle(_shades[i], "map__layer--on", _model.RouteShade == (MapRouteShade)i);
            Ui.SetText(_scale, _model.ScaleText);
            BindWeather();
            if (_structure != _model.StructureRevision) Rebuild();
            Track();
            if (_painted != _model.PaintRevision || _motion.Active)
            {
                _painted = _model.PaintRevision;
                _canvas.MarkDirtyRepaint();
            }

            Place();
            BindSelection();
            Ui.SetText(_incidentsText, _model.IncidentsText);
            for (int i = 0; i < _rows.Count && i < _model.IncidentRows.Count; i++) _rows[i].Bind(_model.IncidentRows[i]);
        }

        private void BindWeather()
        {
            _weather.style.display = _model.HasWeather ? DisplayStyle.Flex : DisplayStyle.None;
            _weatherPanel.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_weather, _model.HasWeather ? "TIEMPO: " + _model.WeatherName + " · " + _model.ForecastText : string.Empty);
            Ui.Toggle(_weather, "map__weather--moderate", _model.WeatherSeverity == 1);
            Ui.Toggle(_weather, "map__weather--severe", _model.WeatherSeverity >= 2);
            Ui.Toggle(_weather, "map__weather--warning", _model.WeatherWarning);
            Ui.SetText(_wxNow, _model.HasWeather ? _model.WeatherText : "SIN SECCIÓN METEOROLÓGICA");
            Ui.SetText(_wxEffects, _model.WeatherEffectsText);
            Ui.SetText(_wxForecast, _model.ForecastText);
            Ui.Toggle(_wxForecast, "map__wx-forecast--warning", _model.WeatherWarning);
            Ui.SetText(_wxLoad, "TRÁFICO: " + _model.LoadText);
            Ui.Toggle(_wxLoad, "map__note--alert", _model.SaturatedRoutes > 0);
            for (int i = 0; i < _wxHistory.Count; i++)
            {
                bool shown = i < _model.WeatherHistory.Count;
                _wxHistory[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown) Ui.SetText(_wxHistory[i], (i == 0 ? "ANTES: " : string.Empty) + _model.WeatherHistory[i]);
            }
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _markers.Clear();
            Pool(_nodeMarks, _model.Nodes.Count, "map__node", (i) =>
                _model.Select(MapSelectionKind.Node, i < _model.Nodes.Count ? _model.Nodes[i].Id : null),
                i => i < _model.Nodes.Count ? _model.Nodes[i].Hint : string.Empty);
            // 0.0.82: filo de destaque del puesto de un sector en rojo, dentro de su marca.
            _nodePulses.Clear();
            for (int i = 0; i < _nodeMarks.Count; i++)
            {
                VisualElement pulse = EmergencyCue.Overlay("map__node-pulse");
                _nodeMarks[i].Add(pulse);
                _nodePulses.Add(pulse);
            }
            Pool(_incidentMarks, _model.Incidents.Count, "map__incident", (i) =>
                _model.Select(MapSelectionKind.Incident, i < _model.Incidents.Count ? LogisticsMapModel.Id(_model.Incidents[i].Number) : null),
                i => i < _model.Incidents.Count ? _model.Incidents[i].Title + ": " + _model.Incidents[i].Text : string.Empty);
            Pool(_sortieMarks, _model.Sorties.Count, "map__sortie", (i) =>
                _model.Select(MapSelectionKind.Sortie, i < _model.Sorties.Count ? LogisticsMapModel.Id(_model.Sorties[i].Number) : null),
                i => i < _model.Sorties.Count ? _model.Sorties[i].Hint : string.Empty);
            Pool(_salvageMarks, _model.Salvage.Count, "map__salvage", (i) =>
                _model.Select(MapSelectionKind.Site, i < _model.Salvage.Count ? LogisticsMapModel.Id(_model.Salvage[i].Number) : null),
                i => i < _model.Salvage.Count ? _model.Salvage[i].Hint : string.Empty);
            Pool(_teamMarks, _model.Teams.Count, "map__team", (i) =>
                _model.Select(MapSelectionKind.Team, i < _model.Teams.Count ? LogisticsMapModel.Id(_model.Teams[i].Index) : null),
                i => i < _model.Teams.Count ? _model.Teams[i].Hint : string.Empty);
            int relays = 0;
            for (int i = 0; i < _model.Radio.Count; i++) if (_model.Radio[i].Relay) relays++;
            Pool(_relayMarks, relays, "map__relay", i => _model.ClearSelection(), i => RelayHint(i));
            Pool(_convoyMarks, _model.Convoys.Count, "map__convoy", (i) =>
                _model.Select(MapSelectionKind.Convoy, i < _model.Convoys.Count ? LogisticsMapModel.Id(_model.Convoys[i].Number) : null),
                i => i < _model.Convoys.Count ? _model.Convoys[i].Hint : string.Empty);

            _incidentRows.Clear();
            _rows.Clear();
            for (int i = 0; i < _model.IncidentRows.Count; i++)
            {
                int index = i;
                var row = new IncidentRow(() =>
                {
                    if (index >= _model.IncidentRows.Count) return;
                    _model.Select(MapSelectionKind.Incident, LogisticsMapModel.Id(_model.IncidentRows[index].Number));
                    _actions.Changed?.Invoke();
                });
                _rows.Add(row);
                _incidentRows.Add(row.Root);
            }
        }

        private string RelayHint(int index)
        {
            int r = 0;
            for (int i = 0; i < _model.Radio.Count; i++)
            {
                if (!_model.Radio[i].Relay) continue;
                if (r++ == index) return _model.Radio[i].Hint;
            }

            return string.Empty;
        }

        private void Pool(List<Label> pool, int count, string cls, Action<int> select, Func<int, string> hint)
        {
            pool.Clear();
            for (int i = 0; i < count; i++)
            {
                int index = i;
                Label mark = Ui.Text(string.Empty, "map__mark", cls);
                mark.style.position = Position.Absolute;
                mark.RegisterCallback<PointerDownEvent>(evt =>
                {
                    select(index);
                    _actions.Changed?.Invoke();
                    evt.StopPropagation();
                });
                _hints.Attach(mark, () => hint(index));
                pool.Add(mark);
                _markers.Add(mark);
            }
        }

        private void Place()
        {
            Rect area = _canvas.MapRect();
            if (area.width <= 1) return;
            _scaleBar.style.width = Mathf.Max(4f, area.width * (float)_model.ScaleFraction);
            IReadOnlyList<MapNodeMark> nodes = _model.Nodes;
            for (int i = 0; i < _nodeMarks.Count && i < nodes.Count; i++)
            {
                MapNodeMark n = nodes[i];
                Label l = _nodeMarks[i];
                Vector2 p = _canvas.ToScreen(n.X, n.Y);
                Set(l, p.x - NodeWidth / 2, p.y - NodeHeight / 2, NodeWidth, NodeHeight);
                Ui.SetText(l, n.Label);
                Ui.Toggle(l, "map__node--base", n.Kind == Data.Definitions.RouteNodeKind.Base);
                Ui.Toggle(l, "map__node--depot", n.Kind == Data.Definitions.RouteNodeKind.Depot);
                Ui.Toggle(l, "map__node--low", n.Band == MapBand.Low);
                Ui.Toggle(l, "map__node--critical", n.Band == MapBand.Critical || n.Isolated);
                Ui.Toggle(l, "map__mark--selected", n.Selected);
            }

            IReadOnlyList<MapConvoyMark> convoys = _model.Convoys;
            for (int i = 0; i < _convoyMarks.Count && i < convoys.Count; i++)
            {
                MapConvoyMark c = convoys[i];
                Label l = _convoyMarks[i];
                float alpha;
                Vector2 p = Shown(c.Number, c.X, c.Y, out alpha);
                Set(l, p.x + 7, p.y - UnitHeight - 2, UnitWidth, UnitHeight);
                l.style.opacity = alpha;
                Ui.SetText(l, c.Label);
                Ui.Toggle(l, "map__convoy--return", c.Returning);
                Ui.Toggle(l, "map__convoy--halted", c.Halted);
                Ui.Toggle(l, "map__convoy--contact", c.Contact);
                Ui.Toggle(l, "map__convoy--lost", c.Lost);
                Ui.Toggle(l, "map__convoy--nonews", c.NoNews);
                Ui.Toggle(l, "map__mark--selected", c.Selected);
            }

            int r = 0;
            IReadOnlyList<MapRadioMark> radio = _model.Radio;
            for (int i = 0; i < radio.Count && r < _relayMarks.Count; i++)
            {
                MapRadioMark m = radio[i];
                if (!m.Relay) continue;
                Label l = _relayMarks[r++];
                Vector2 p = _canvas.ToScreen(m.X, m.Y);
                Set(l, p.x - UnitWidth / 2, p.y - UnitHeight / 2, UnitWidth, UnitHeight);
                Ui.SetText(l, m.Label);
                Ui.Toggle(l, "map__relay--on", m.Operational);
                Ui.Toggle(l, "map__relay--down", m.Down);
                Ui.Toggle(l, "map__relay--work", m.Working);
            }

            IReadOnlyList<MapSortieMark> sorties = _model.Sorties;
            for (int i = 0; i < _sortieMarks.Count && i < sorties.Count; i++)
            {
                MapSortieMark s = sorties[i];
                Label l = _sortieMarks[i];
                float alpha;
                Vector2 p = Shown(SortieKey + s.Number, s.X, s.Y, out alpha);
                Set(l, p.x + 7, p.y + 2, UnitWidth, UnitHeight);
                l.style.opacity = alpha;
                Ui.SetText(l, s.Label);
                Ui.Toggle(l, "map__sortie--hit", s.Hit);
                Ui.Toggle(l, "map__mark--selected", s.Selected);
            }

            IReadOnlyList<MapSalvageMark> salvage = _model.Salvage;
            for (int i = 0; i < _salvageMarks.Count && i < salvage.Count; i++)
            {
                MapSalvageMark m = salvage[i];
                Label l = _salvageMarks[i];
                Vector2 p = _canvas.ToScreen(m.X, m.Y);
                Set(l, p.x - UnitWidth / 2, p.y + 4, UnitWidth, UnitHeight);
                Ui.SetText(l, m.Label);
                l.style.opacity = 1f - 0.5f * (float)m.Elapsed;
                Ui.Toggle(l, "map__salvage--cargo", m.Cargo);
                Ui.Toggle(l, "map__salvage--assigned", m.Assigned);
                Ui.Toggle(l, "map__mark--selected", m.Selected);
            }

            IReadOnlyList<MapTeamMark> teams = _model.Teams;
            for (int i = 0; i < _teamMarks.Count && i < teams.Count; i++)
            {
                MapTeamMark m = teams[i];
                Label l = _teamMarks[i];
                float alpha;
                Vector2 p = Shown(TeamKey + m.Index, m.X, m.Y, out alpha);
                Set(l, p.x - UnitWidth - 7, p.y - UnitHeight - 2, UnitWidth, UnitHeight);
                l.style.opacity = alpha;
                Ui.SetText(l, m.Label);
                Ui.Toggle(l, "map__team--return", m.Phase == Logistics.Salvage.SalvageTeamPhase.Return);
                Ui.Toggle(l, "map__team--working", m.Phase == Logistics.Salvage.SalvageTeamPhase.Working);
                Ui.Toggle(l, "map__team--halted", m.Halted);
                Ui.Toggle(l, "map__team--lost", m.Lost);
                Ui.Toggle(l, "map__mark--selected", m.Selected);
            }

            IReadOnlyList<MapIncidentMark> incidents = _model.Incidents;
            for (int i = 0; i < _incidentMarks.Count && i < incidents.Count; i++)
            {
                MapIncidentMark m = incidents[i];
                Label l = _incidentMarks[i];
                Vector2 p = _canvas.ToScreen(m.X, m.Y);
                Set(l, p.x - IncidentSize / 2, p.y - IncidentSize / 2, IncidentSize, IncidentSize);
                Ui.SetText(l, "×");
                l.style.opacity = 1f - 0.7f * (float)m.Age;
                Ui.Toggle(l, "map__incident--priority", m.Precedence >= Core.Logging.Precedence.Priority);
                Ui.Toggle(l, "map__incident--flash", m.Precedence >= Core.Logging.Precedence.Immediate);
                Ui.Toggle(l, "map__mark--selected", m.Selected);
            }
        }

        private static void Set(VisualElement e, float x, float y, float w, float h)
        {
            e.style.left = x;
            e.style.top = y;
            e.style.width = w;
            e.style.height = h;
        }

        private void OnFramePointer(PointerDownEvent evt)
        {
            Vector2 local = _frame.WorldToLocal(evt.position);
            string edge = _canvas.EdgeAt(local, 7f);
            if (edge != null) _model.Select(MapSelectionKind.Edge, edge);
            else _model.ClearSelection();
            _actions.Changed?.Invoke();
        }

        private void BindSelection()
        {
            Ui.SetText(_selTitle, _model.SelectionTitle);
            IReadOnlyList<string> lines = _model.SelectionLines;
            while (_lineLabels.Count < lines.Count)
            {
                Label l = Ui.Text(string.Empty, "map__sel-line");
                _lineLabels.Add(l);
                _selLines.Add(l);
            }

            for (int i = 0; i < _lineLabels.Count; i++)
            {
                bool shown = i < lines.Count;
                _lineLabels[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown) Ui.SetText(_lineLabels[i], lines[i]);
            }

            _sectorActions.style.display = _model.HasSectorActions ? DisplayStyle.Flex : DisplayStyle.None;
            _pallets.SetEnabled(_model.CanPallets);
            _fuel.SetEnabled(_model.CanFuel);
            _land.SetEnabled(_model.CanLand);
            _drop.SetEnabled(_model.CanDrop);
            _routeActions.style.display = _model.HasRouteActions ? DisplayStyle.Flex : DisplayStyle.None;
            _close.text = _model.CloseText;
            _prioritize.SetEnabled(_model.CanPrioritize);
            _workActions.style.display = _model.HasWorkAction ? DisplayStyle.Flex : DisplayStyle.None;
            _work.text = _model.WorkActionText;
            _work.SetEnabled(_model.CanWork);
            _salvageActions.style.display = _model.HasSalvageAction ? DisplayStyle.Flex : DisplayStyle.None;
            _salvage.text = _model.SalvageActionText;
            _salvage.SetEnabled(_model.CanSalvage);
            _inspectActions.style.display = _model.SelectionKind == MapSelectionKind.Convoy && _actions.Inspect != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private sealed class IncidentRow
        {
            private readonly Label _title;
            private readonly Label _text;

            public IncidentRow(Action select)
            {
                Root = Ui.Box("map__row");
                _title = Ui.Text(string.Empty, "map__row-title");
                _text = Ui.Text(string.Empty, "map__row-text");
                Root.Add(_title);
                Root.Add(_text);
                Root.RegisterCallback<PointerDownEvent>(evt =>
                {
                    select();
                    evt.StopPropagation();
                });
            }

            public VisualElement Root { get; }

            public void Bind(MapIncidentMark m)
            {
                Ui.SetText(_title, m.Title);
                Ui.SetText(_text, m.Text);
                Ui.Toggle(Root, "map__row--priority", m.Precedence >= Core.Logging.Precedence.Priority);
                Ui.Toggle(Root, "map__row--flash", m.Precedence >= Core.Logging.Precedence.Immediate);
                Ui.Toggle(Root, "map__row--selected", m.Selected);
            }
        }
    }

    /// <summary>
    /// Lienzo del plano de operaciones: malla propia de cuadriláteros y triángulos (sin
    /// texturas). Dibuja la sombra nocturna, los halos de actividad hostil, las rutas por banda de
    /// riesgo (gruesa en itinerario, discontinua dañada o cerrada, aspa roja bloqueada), las rectas
    /// de vuelo, los anillos de autonomía y los símbolos de convoyes y vuelos. Se repinta solo con
    /// la revisión de dibujo del modelo o un cambio de tamaño.
    /// </summary>
    internal sealed class MapCanvas : VisualElement
    {
        private const float Padding = 22f;
        private const float Dash = 7f;
        private const float Gap = 5f;
        private const int MaxVertices = 60000;

        private static readonly Color32 Green = new Color32(0x8F, 0xB3, 0x5A, 0xFF);
        private static readonly Color32 Amber = new Color32(0xE0, 0xA6, 0x3A, 0xFF);
        private static readonly Color32 Red = new Color32(0xD0, 0x45, 0x3A, 0xFF);
        private static readonly Color32 Grey = new Color32(0x56, 0x65, 0x4A, 0xFF);
        private static readonly Color32 Pale = new Color32(0xD8, 0xDC, 0xC8, 0xFF);
        private static readonly Color32 Sky = new Color32(0x8C, 0xB4, 0xC8, 0xFF);
        private static readonly Color32 Dim = new Color32(0x2A, 0x33, 0x22, 0xFF);
        private static readonly Color32 NightTint = new Color32(0x05, 0x0A, 0x18, 0x60);

        private static readonly Color32 Overcast = new Color32(0x30, 0x36, 0x34, 0x40);
        private static readonly Color32 FogTint = new Color32(0xB8, 0xC0, 0xB8, 0x48);
        private static readonly Color32 StormTint = new Color32(0x10, 0x14, 0x1C, 0x58);
        private static readonly Color32 Rain = new Color32(0x9A, 0xB4, 0xC4, 0x50);
        private static readonly Color32 Frost = new Color32(0xC8, 0xDC, 0xE8, 0x60);

        private readonly LogisticsMapModel _model;
        private readonly MapMotion _motion;
        private readonly List<Vector2> _points = new List<Vector2>();
        private readonly List<Color32> _tints = new List<Color32>();
        private readonly List<ushort> _indices = new List<ushort>();

        public MapCanvas(LogisticsMapModel model, MapMotion motion)
        {
            _model = model;
            _motion = motion ?? new MapMotion();
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            generateVisualContent += Generate;
        }

        /// <summary>Rectángulo del plano dentro del lienzo, a escala (conserva la proporción del modelo).</summary>
        public Rect MapRect()
        {
            Rect r = contentRect;
            float w = Mathf.Max(1f, r.width - 2 * Padding);
            float h = Mathf.Max(1f, r.height - 2 * Padding);
            float aspect = (float)Math.Max(0.05, _model.Aspect);
            if (w / h > aspect) w = h * aspect;
            else h = w / aspect;
            return new Rect(r.x + (r.width - w) / 2, r.y + (r.height - h) / 2, w, h);
        }

        public Vector2 ToScreen(double nx, double ny)
        {
            Rect m = MapRect();
            return new Vector2(m.x + (float)nx * m.width, m.y + (float)ny * m.height);
        }

        /// <summary>Ruta más próxima a <paramref name="local"/> dentro de <paramref name="tolerance"/> px (null si ninguna).</summary>
        public string EdgeAt(Vector2 local, float tolerance)
        {
            string best = null;
            float min = tolerance;
            IReadOnlyList<MapEdgeMark> edges = _model.Edges;
            for (int i = 0; i < edges.Count; i++)
            {
                Vector2 a = ToScreen(edges[i].X1, edges[i].Y1), b = ToScreen(edges[i].X2, edges[i].Y2);
                float d = DistanceToSegment(local, a, b);
                if (d >= min) continue;
                min = d;
                best = edges[i].Id;
            }

            return best;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len = ab.sqrMagnitude;
            if (len < 1e-6f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len);
            return Vector2.Distance(p, a + ab * t);
        }

        private void Generate(MeshGenerationContext context)
        {
            if (!_model.Visible) return;
            Rect rect = contentRect;
            if (rect.width <= 1 || rect.height <= 1) return;
            _points.Clear();
            _tints.Clear();
            _indices.Clear();
            if (_model.Night) Quad(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin), new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMin, rect.yMax), NightTint);
            WeatherLayer(rect);
            IReadOnlyList<MapEdgeMark> edges = _model.Edges;
            if (_model.IsOn(MapLayer.Threat))
            {
                for (int i = 0; i < edges.Count; i++)
                {
                    MapEdgeMark e = edges[i];
                    if (e.Activity < 0.05) continue;
                    Vector2 mid = (ToScreen(e.X1, e.Y1) + ToScreen(e.X2, e.Y2)) * 0.5f;
                    Fan(mid, 10f + 30f * (float)e.Activity, 18, WithAlpha(Red, (byte)(25 + 70 * e.Activity)));
                }
            }

            for (int i = 0; i < edges.Count; i++)
            {
                MapEdgeMark e = edges[i];
                Vector2 a = ToScreen(e.X1, e.Y1), b = ToScreen(e.X2, e.Y2);
                if (e.Unopened)
                {
                    // Vía secundaria sin abrir (0.0.37): punteado corto y tenue.
                    if (e.Selected) Segment(a, b, 3f, WithAlpha(Pale, 120));
                    Dotted(a, b, 0.8f, Grey);
                    if (e.Works) WorksMark((a + b) * 0.5f, e.WorksFraction);
                    continue;
                }

                float half = (e.OnRoute ? 2.2f : 1.2f) + Mathf.Min(3, e.Traffic) * 0.6f;
                if (e.Selected) Segment(a, b, half + 2.5f, Pale);
                Color32 color = e.Blocked ? Red : e.Closed ? Grey : Ramp(_motion.Shade(MapPageView.EdgeKey + i, Math.Min(2, e.Shade)));
                if (e.Blocked || e.Closed || e.Degraded) Dashed(a, b, half, color);
                else Segment(a, b, half, color);
                if (e.Blocked)
                {
                    Vector2 mid = (a + b) * 0.5f;
                    Segment(mid + new Vector2(-6, -6), mid + new Vector2(6, 6), 1.6f, Red);
                    Segment(mid + new Vector2(-6, 6), mid + new Vector2(6, -6), 1.6f, Red);
                }

                if (e.Works) WorksMark((a + b) * 0.5f + new Vector2(0, e.Blocked ? 12 : 0), e.WorksFraction);
            }

            if (_model.IsOn(MapLayer.Air))
            {
                IReadOnlyList<MapSortieMark> sorties = _model.Sorties;
                for (int i = 0; i < sorties.Count; i++)
                {
                    MapSortieMark s = sorties[i];
                    Dashed(ToScreen(s.X1, s.Y1), ToScreen(s.X2, s.Y2), s.Selected ? 1.4f : 0.8f, WithAlpha(Sky, 170));
                    float alpha;
                    Vector2 p = Moving(MapPageView.SortieKey + s.Number, s.X, s.Y, out alpha);
                    Color32 c = Fade(s.Hit ? Red : Sky, alpha);
                    Tri(p + new Vector2(0, -6), p + new Vector2(6, 0), p + new Vector2(0, 6), c);
                    Tri(p + new Vector2(0, -6), p + new Vector2(0, 6), p + new Vector2(-6, 0), c);
                }
            }

            if (_model.IsOn(MapLayer.Sustainment))
            {
                IReadOnlyList<MapNodeMark> nodes = _model.Nodes;
                for (int i = 0; i < nodes.Count; i++)
                {
                    MapNodeMark n = nodes[i];
                    if (!n.HasRing) continue;
                    Vector2 c = ToScreen(n.X, n.Y);
                    Arc(c, 15f, 3f, 0f, 1f, 32, Dim);
                    Color32 band = n.Band == MapBand.Critical ? Red : n.Band == MapBand.Low ? Amber : Green;
                    if (n.Ring > 0.005) Arc(c, 15f, 3f, 0f, (float)n.Ring, Mathf.Max(3, Mathf.CeilToInt(32 * (float)n.Ring)), band);
                }
            }

            if (_model.IsOn(MapLayer.Radio))
            {
                IReadOnlyList<MapRadioMark> radio = _model.Radio;
                Rect area = MapRect();
                for (int i = 0; i < radio.Count; i++)
                {
                    MapRadioMark m = radio[i];
                    Vector2 c = ToScreen(m.X, m.Y);
                    float radius = (float)m.R * area.width;
                    if (radius < 2f) continue;
                    if (m.Operational) Arc(c, radius, 1.2f, 0f, 1f, 72, WithAlpha(Sky, m.Relay ? (byte)140 : (byte)90));
                    else DashedRing(c, radius, m.Down ? WithAlpha(Red, 150) : WithAlpha(Grey, 170));
                }
            }

            if (_model.IsOn(MapLayer.Convoys))
            {
                IReadOnlyList<MapConvoyMark> convoys = _model.Convoys;
                for (int i = 0; i < convoys.Count; i++)
                {
                    MapConvoyMark c = convoys[i];
                    float alpha;
                    Vector2 p = Moving(c.Number, c.X, c.Y, out alpha);
                    Color32 color = Fade(c.Contact ? Red : c.Halted ? Grey : c.Returning ? Amber : Green, alpha);
                    if (c.Selected) Fan(p, 9f, 12, WithAlpha(Pale, 110));
                    if (c.Lost)
                    {
                        // Sin enlace (0.0.39): cuadro hueco en la última posición conocida.
                        Color32 frame = c.NoNews ? Red : Grey;
                        Segment(p + new Vector2(-5, -5), p + new Vector2(5, -5), 0.8f, frame);
                        Segment(p + new Vector2(5, -5), p + new Vector2(5, 5), 0.8f, frame);
                        Segment(p + new Vector2(5, 5), p + new Vector2(-5, 5), 0.8f, frame);
                        Segment(p + new Vector2(-5, 5), p + new Vector2(-5, -5), 0.8f, frame);
                        continue;
                    }

                    var dir = new Vector2((float)c.Dx, (float)c.Dy);
                    if (dir.sqrMagnitude < 0.25f || c.Halted)
                    {
                        Quad(p + new Vector2(-4, -4), p + new Vector2(4, -4), p + new Vector2(4, 4), p + new Vector2(-4, 4), color);
                        continue;
                    }

                    Vector2 n = new Vector2(-dir.y, dir.x);
                    Tri(p + dir * 7f, p - dir * 4f + n * 4.5f, p - dir * 4f - n * 4.5f, color);
                }

                // Convoyes que acaban de salir del plano (llegada o pérdida): se apagan en su última posición.
                IReadOnlyList<MapGhost> ghosts = _motion.Ghosts;
                for (int i = 0; i < ghosts.Count; i++)
                {
                    if (ghosts[i].Key >= MapPageView.SortieKey) continue;
                    Vector2 p = ToScreen(ghosts[i].X, ghosts[i].Y);
                    Color32 color = Fade(Pale, (float)ghosts[i].Alpha * 0.7f);
                    Quad(p + new Vector2(-3, -3), p + new Vector2(3, -3), p + new Vector2(3, 3), p + new Vector2(-3, 3), color);
                }
            }

            Flush(context);
        }

        private static Color32 WithAlpha(Color32 c, byte a) => new Color32(c.r, c.g, c.b, a);

        private static Color32 Fade(Color32 c, float alpha) => new Color32(c.r, c.g, c.b, (byte)Mathf.Clamp(c.a * alpha, 0, 255));

        /// <summary>Color de ruta por nivel continuo: 0 verde, 1 ámbar, 2 rojo (el tono transita entre ellos).</summary>
        private static Color32 Ramp(double level)
        {
            float t = Mathf.Clamp((float)level, 0f, 2f);
            return t <= 1f ? Color32.Lerp(Green, Amber, t) : Color32.Lerp(Amber, Red, t - 1f);
        }

        private Vector2 Moving(int key, double x, double y, out float alpha)
        {
            double sx, sy, a;
            if (_motion.TryGet(key, out sx, out sy, out a))
            {
                alpha = (float)a;
                return ToScreen(sx, sy);
            }

            alpha = 1f;
            return ToScreen(x, y);
        }

        /// <summary>
        /// Trama del tiempo sobre el plano (0.0.81): velo gris con cielo cubierto, velo claro con niebla, oscuro con temporal,
        /// trazos de lluvia, marco de escarcha con helada y rachas con viento. Fija: no exige repintar en reposo.
        /// </summary>
        private void WeatherLayer(Rect rect)
        {
            if (!_model.HasWeather) return;
            float k = Mathf.Clamp01((float)_motion.Shade(MapPageView.WeatherKey, _model.WeatherIntensity));
            if (k < 0.02f) return;
            Vector2 a = new Vector2(rect.xMin, rect.yMin), b = new Vector2(rect.xMax, rect.yMin), c = new Vector2(rect.xMax, rect.yMax), d = new Vector2(rect.xMin, rect.yMax);
            switch (_model.WeatherVisual)
            {
                case WeatherVisual.Overcast:
                    Quad(a, b, c, d, Fade(Overcast, k));
                    break;
                case WeatherVisual.Rain:
                    Quad(a, b, c, d, Fade(Overcast, k));
                    Strokes(rect, 70, new Vector2(-5f, 14f), 0.6f, Fade(Rain, k));
                    break;
                case WeatherVisual.Storm:
                    Quad(a, b, c, d, Fade(StormTint, k));
                    Strokes(rect, 130, new Vector2(-9f, 16f), 0.7f, Fade(Rain, k));
                    break;
                case WeatherVisual.Fog:
                    Quad(a, b, c, d, Fade(FogTint, k));
                    for (int i = 0; i < 5; i++)
                    {
                        float y = rect.yMin + rect.height * (0.15f + 0.18f * i);
                        Quad(new Vector2(rect.xMin, y), new Vector2(rect.xMax, y), new Vector2(rect.xMax, y + 10f), new Vector2(rect.xMin, y + 10f), Fade(FogTint, k * 0.6f));
                    }

                    break;
                case WeatherVisual.Frost:
                    float t = 5f;
                    Quad(a, b, b + new Vector2(0, t), a + new Vector2(0, t), Fade(Frost, k));
                    Quad(d - new Vector2(0, t), c - new Vector2(0, t), c, d, Fade(Frost, k));
                    Quad(a + new Vector2(0, t), a + new Vector2(t, t), d + new Vector2(t, -t), d - new Vector2(0, t), Fade(Frost, k));
                    Quad(b + new Vector2(-t, t), b + new Vector2(0, t), c - new Vector2(0, t), c - new Vector2(t, t), Fade(Frost, k));
                    break;
                case WeatherVisual.Wind:
                    Strokes(rect, 40, new Vector2(22f, -2f), 0.5f, Fade(Pale, k * 0.35f));
                    break;
            }
        }

        /// <summary>Trazos repartidos de forma fija (secuencia de Weyl) sobre el plano.</summary>
        private void Strokes(Rect rect, int count, Vector2 stroke, float half, Color32 color)
        {
            for (int i = 0; i < count; i++)
            {
                float u = (i * 0.618034f) % 1f, v = (i * 0.754877f + 0.31f) % 1f;
                var p = new Vector2(rect.xMin + u * rect.width, rect.yMin + v * rect.height);
                Segment(p, p + stroke, half, color);
            }
        }

        private void Segment(Vector2 a, Vector2 b, float half, Color32 color)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized * half;
            Quad(a + n, a - n, b - n, b + n, color);
        }

        private void Dashed(Vector2 a, Vector2 b, float half, Color32 color)
        {
            float length = Vector2.Distance(a, b);
            if (length < 1e-3f) return;
            Vector2 dir = (b - a) / length;
            for (float s = 0; s < length; s += Dash + Gap) Segment(a + dir * s, a + dir * Mathf.Min(length, s + Dash), half, color);
        }

        private void Arc(Vector2 c, float radius, float thickness, float from, float sweep, int segments, Color32 color)
        {
            float r0 = radius - thickness / 2, r1 = radius + thickness / 2;
            for (int k = 0; k < segments; k++)
            {
                float t0 = (from + sweep * k / segments) * Mathf.PI * 2 - Mathf.PI / 2;
                float t1 = (from + sweep * (k + 1) / segments) * Mathf.PI * 2 - Mathf.PI / 2;
                var u0 = new Vector2(Mathf.Cos(t0), Mathf.Sin(t0));
                var u1 = new Vector2(Mathf.Cos(t1), Mathf.Sin(t1));
                Quad(c + u0 * r0, c + u0 * r1, c + u1 * r1, c + u1 * r0, color);
            }
        }

        /// <summary>Anillo discontinuo (repetidor sin instalar o caído; 0.0.39).</summary>
        private void DashedRing(Vector2 c, float radius, Color32 color)
        {
            const int Dashes = 36;
            for (int k = 0; k < Dashes; k++) Arc(c, radius, 1f, (float)k / Dashes, 0.5f / Dashes, 2, color);
        }

        private void Dotted(Vector2 a, Vector2 b, float half, Color32 color)
        {
            float length = Vector2.Distance(a, b);
            if (length < 1e-3f) return;
            Vector2 dir = (b - a) / length;
            for (float s = 0; s < length; s += 9f) Segment(a + dir * s, a + dir * Mathf.Min(length, s + 3f), half, color);
        }

        /// <summary>Rombo ámbar de obra de vías (0.0.37) con su avance como barra bajo el rombo.</summary>
        private void WorksMark(Vector2 p, double fraction)
        {
            Tri(p + new Vector2(0, -6), p + new Vector2(6, 0), p + new Vector2(0, 6), Amber);
            Tri(p + new Vector2(0, -6), p + new Vector2(0, 6), p + new Vector2(-6, 0), Amber);
            Quad(p + new Vector2(-8, 9), p + new Vector2(8, 9), p + new Vector2(8, 11), p + new Vector2(-8, 11), Dim);
            float w = 16f * Mathf.Clamp01((float)fraction);
            if (w > 0.1f) Quad(p + new Vector2(-8, 9), p + new Vector2(-8 + w, 9), p + new Vector2(-8 + w, 11), p + new Vector2(-8, 11), Amber);
        }

        private void Fan(Vector2 c, float radius, int segments, Color32 color)
        {
            for (int k = 0; k < segments; k++)
            {
                float t0 = Mathf.PI * 2 * k / segments, t1 = Mathf.PI * 2 * (k + 1) / segments;
                Tri(c, c + new Vector2(Mathf.Cos(t0), Mathf.Sin(t0)) * radius, c + new Vector2(Mathf.Cos(t1), Mathf.Sin(t1)) * radius, color);
            }
        }

        private void Tri(Vector2 a, Vector2 b, Vector2 c, Color32 color)
        {
            if (_points.Count + 3 > MaxVertices) return;
            var v = (ushort)_points.Count;
            _points.Add(a);
            _points.Add(b);
            _points.Add(c);
            _tints.Add(color);
            _tints.Add(color);
            _tints.Add(color);
            _indices.Add(v);
            _indices.Add((ushort)(v + 1));
            _indices.Add((ushort)(v + 2));
        }

        private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            if (_points.Count + 4 > MaxVertices) return;
            var v = (ushort)_points.Count;
            _points.Add(a);
            _points.Add(b);
            _points.Add(c);
            _points.Add(d);
            for (int k = 0; k < 4; k++) _tints.Add(color);
            _indices.Add(v);
            _indices.Add((ushort)(v + 1));
            _indices.Add((ushort)(v + 2));
            _indices.Add(v);
            _indices.Add((ushort)(v + 2));
            _indices.Add((ushort)(v + 3));
        }

        private void Flush(MeshGenerationContext context)
        {
            if (_points.Count == 0) return;
            MeshWriteData mesh = context.Allocate(_points.Count, _indices.Count);
            for (int i = 0; i < _points.Count; i++)
            {
                mesh.SetNextVertex(new Vertex { position = new Vector3(_points[i].x, _points[i].y, Vertex.nearZ), tint = _tints[i] });
            }

            for (int i = 0; i < _indices.Count; i++) mesh.SetNextIndex(_indices[i]);
        }
    }
}
