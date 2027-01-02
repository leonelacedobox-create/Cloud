using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Presentation
{
    /// <summary>Equipo de carga del muelle tal como lo muestra el panel.</summary>
    public sealed class DockCrewRow
    {
        /// <summary>"EQUIPO 1".</summary>
        public string Name { get; internal set; }

        /// <summary>"PALETIZANDO CAJAS 9MM · 12 MIN" / "LIBRE".</summary>
        public string Text { get; internal set; }

        public double Fraction { get; internal set; }

        public bool Busy { get; internal set; }

        /// <summary>Palé terminado sin posición libre.</summary>
        public bool Holding { get; internal set; }
    }

    /// <summary>Regla de paletizado de una caja con sus existencias.</summary>
    public sealed class PalletRuleRow
    {
        public string BoxKey { get; internal set; }

        /// <summary>"CAJAS 9MM".</summary>
        public string Name { get; internal set; }

        /// <summary>"EN POLVORÍN 30 CAJAS · EN MUELLE 2 PALÉS (48 CAJAS, 672 KG)".</summary>
        public string StockText { get; internal set; }

        /// <summary>"RESERVA SUELTA 12 CAJAS" / "SIN RESERVA SUELTA".</summary>
        public string ReserveText { get; internal set; }

        public bool Enabled { get; internal set; }

        public double Reserve { get; internal set; }

        /// <summary>Cajas por palé (paso de la reserva).</summary>
        public double BoxesPerPallet { get; internal set; }

        /// <summary>Hay cajas para un palé completo sobre la reserva.</summary>
        public bool Ready { get; internal set; }
    }

    /// <summary>
    /// MUELLE DE EXPEDICIÓN (0.0.19) en la pestaña LOGÍSTICA: situación del muelle, equipos de
    /// carga con su ciclo, reglas de paletizado por caja (autorizar/retener, reserva suelta),
    /// palés vacíos con su objetivo y manifiesto de carga con los vehículos que harían falta.
    /// </summary>
    public sealed class DockModel
    {
        private readonly List<DockCrewRow> _crews = new List<DockCrewRow>();
        private readonly List<PalletRuleRow> _rules = new List<PalletRuleRow>();
        private readonly RefreshGate _gate = new RefreshGate();

        // Textos (0.0.96): se componen en cada ciclo en este búfer y solo crean la cadena si dicen otra cosa.
        private readonly TextComposer _t = new TextComposer(192);

        public bool Visible { get; private set; }

        public bool Active { get; private set; }

        /// <summary>"PALETIZANDO · 1/2 EQUIPOS OCUPADOS" / "SIN POSICIONES LIBRES"...</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>Situación de alerta (sin palés vacíos o muelle completo).</summary>
        public bool Alert { get; private set; }

        /// <summary>"PALÉS VACÍOS 4 / OBJETIVO 4 · 12 KG DE CHATARRA POR PALÉ".</summary>
        public string EmptyText { get; private set; } = string.Empty;

        public int EmptyTarget { get; private set; }

        /// <summary>"MUELLE 7.4 / 16 POSICIONES (46%)".</summary>
        public string PositionsText { get; private set; } = string.Empty;

        public double PositionsFill { get; private set; }

        /// <summary>"CARGA LISTA: 7 PALÉS · 2.3 T · 168 CAJAS".</summary>
        public string ManifestText { get; private set; } = string.Empty;

        /// <summary>"EXPEDICIÓN: CAMIÓN 6X6 ×1 (12 PALÉS POR VEHÍCULO) O CAMIONETA 4X4 ×4 (2 PALÉS POR VEHÍCULO)".</summary>
        public string VehiclesText { get; private set; } = string.Empty;

        /// <summary>"PALÉS MONTADOS 14 · 336 CAJAS FUERA DEL POLVORÍN · 6 VACÍOS ARMADOS".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        public IReadOnlyList<DockCrewRow> Crews => _crews;

        public IReadOnlyList<PalletRuleRow> Rules => _rules;

        /// <summary>Cambia cuando cambia el número de equipos o de reglas.</summary>
        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            DockState state;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy) || state.Rules.Count == 0)
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            Visible = DockSystem.IsUnlocked(game.Context);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.96): los equipos del muelle avanzan en cada ciclo; la expedición lee el parque,
            // que entra con la firma común de logística.
            _gate.Begin(game);
            _gate.Add(game.CurrentTick);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Stockpile stock = economy.Base;
            ItemCatalog catalog = economy.Catalog;
            Active = state.Active;
            DockManifest manifest = DockManifest.Of(stock, state);
            BindCrews(state, catalog);
            BindRules(state, stock, catalog);

            int busy = state.BusyCrews;
            Alert = state.Status == DockStatus.DockFull || state.Status == DockStatus.NoPallets;
            StatusText = _t.Begin().Add(StatusOf(state.Status)).Add(" · ").Add(busy).Add('/').Add(state.Crews.Count).Add(" EQUIPOS OCUPADOS").Text(StatusText);
            EmptyTarget = state.EmptyTarget;
            if (state.HasFrames)
            {
                RecipeDefinition frame = state.FrameRecipe;
                _t.Begin().Add("PALÉS VACÍOS ").Add(stock.Get(state.EmptyPallet), "0").Add(" / OBJETIVO ").Add(state.EmptyTarget).Add(" · ")
                    .Add(frame.Inputs.Count > 0 ? frame.Inputs[0].Amount : 0, "0").Add(' ');
                if (frame.Inputs.Count > 0) _t.AddUpperInvariant(catalog[frame.Inputs[0].Item].Unit).Add(" DE ").Add(catalog[frame.Inputs[0].Item].Name);
                EmptyText = _t.Add(" POR PALÉ").Text(EmptyText);
            }
            else
            {
                EmptyText = string.Empty;
            }

            PositionsFill = manifest.Capacity > 0 ? Math.Min(1, manifest.Positions / manifest.Capacity) : 0;
            PositionsText = _t.Begin().Add("MUELLE ").Add(manifest.Positions, "0.#").Add(" / ").Add(manifest.Capacity, "0").Add(" POSICIONES (")
                .Add(PositionsFill * 100, "0").Add(" %)").Text(PositionsText);
            if (manifest.Pallets == 0)
            {
                ManifestText = "CARGA LISTA: NINGÚN PALÉ EN MUELLE";
            }
            else
            {
                DockManifest.AddTonnes(_t.Begin().Add("CARGA LISTA: ").Add(manifest.Pallets).Add(" PALÉS · "), manifest.MassKg).Add(" T · ");
                ManifestText = _t.Add(manifest.Boxes, "0").Add(" CAJAS").Text(ManifestText);
            }

            VehiclesText = VehiclesFor(game, manifest, VehiclesText);
            Core.Stats.CampaignCounters counters = game.Context.Counters;
            SummaryText = _t.Begin().Add("PALÉS MONTADOS ").Add(counters.Get(Logistics.LogisticsCounters.Pallets), "0")
                .Add(" · ").Add(counters.Get(Logistics.LogisticsCounters.PalletizedBoxes), "0").Add(" CAJAS FUERA DEL POLVORÍN · ")
                .Add(counters.Get(Logistics.LogisticsCounters.Frames), "0").Add(" VACÍOS ARMADOS").Text(SummaryText);
        }

        /// <summary>Texto corto para el panel de producción: "MUELLE: 7 PALÉS (2.3 T) · 7.4/16 POS. · PALETIZANDO".</summary>
        public static string DashboardText(GameManager game) => AddDashboardText(new TextComposer(), game).ToString();

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            DockState state;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy) || !DockSystem.IsUnlocked(game.Context)) return into;
            DockManifest m = DockManifest.Of(economy.Base, state);
            into.Add("MUELLE: ").Add(m.Pallets).Add(" PALÉS (");
            return DockManifest.AddTonnes(into, m.MassKg).Add(" T) · ").Add(m.Positions, "0.#").Add('/').Add(m.Capacity, "0")
                .Add(" POS. · ").Add(StatusOf(state.Status));
        }

        public static bool DashboardAlert(GameManager game)
        {
            DockState state;
            return game != null && game.Context.Services.TryGet(out state) && (state.Status == DockStatus.DockFull || state.Status == DockStatus.NoPallets);
        }

        public static string StatusOf(DockStatus status)
        {
            switch (status)
            {
                case DockStatus.Suspended: return "PALETIZADO SUSPENDIDO";
                case DockStatus.Working: return "PALETIZANDO";
                case DockStatus.NoPallets: return "SIN PALÉS VACÍOS NI CHATARRA";
                case DockStatus.DockFull: return "SIN POSICIONES LIBRES";
                case DockStatus.Idle: return "EN ESPERA DE CARGA";
                default: return "SIN AUTORIZAR";
            }
        }

        public static SetDockActiveCommand ToggleActive(GameManager game)
        {
            DockState state;
            if (game == null || game.State != GameState.Running || !game.Context.Services.TryGet(out state)) return null;
            var cmd = new SetDockActiveCommand(!state.Active);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetPalletRuleCommand ToggleRule(GameManager game, PalletRuleRow row)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new SetPalletRuleCommand(row.BoxKey, !row.Enabled);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Reserva suelta un paso (medio palé) arriba o abajo.</summary>
        public static SetLooseReserveCommand StepReserve(GameManager game, PalletRuleRow row, int direction)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            double step = Math.Max(1, Math.Round(row.BoxesPerPallet / 2));
            var cmd = new SetLooseReserveCommand(row.BoxKey, Math.Max(0, Math.Round(row.Reserve / step + direction) * step));
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetEmptyPalletTargetCommand StepEmptyTarget(GameManager game, int direction)
        {
            DockState state;
            if (game == null || game.State != GameState.Running || !game.Context.Services.TryGet(out state)) return null;
            var cmd = new SetEmptyPalletTargetCommand(state.EmptyTarget + 2 * direction);
            game.Enqueue(cmd);
            return cmd;
        }

        private void BindCrews(DockState state, ItemCatalog catalog)
        {
            if (_crews.Count != state.Crews.Count) StructureRevision++;
            while (_crews.Count < state.Crews.Count) _crews.Add(new DockCrewRow());
            if (_crews.Count > state.Crews.Count) _crews.RemoveRange(state.Crews.Count, _crews.Count - state.Crews.Count);
            for (int i = 0; i < state.Crews.Count; i++)
            {
                DockCrew crew = state.Crews[i];
                DockCrewRow row = _crews[i];
                row.Name = _t.Begin().Add("EQUIPO ").Add(crew.Number).Text(row.Name);
                row.Busy = crew.Busy;
                row.Holding = crew.Holding;
                row.Fraction = crew.Fraction;
                if (!crew.Busy)
                {
                    row.Text = state.Active ? "LIBRE" : "LIBRE · PALETIZADO SUSPENDIDO";
                    continue;
                }

                PalletRule rule = state.RuleForPallet(crew.Recipe.Outputs[0].Item);
                _t.Begin();
                if (rule != null) _t.Add("PALETIZANDO ").Add(catalog[rule.Box].Name);
                else _t.Add("ARMANDO PALÉ VACÍO");
                double left = Math.Max(0, crew.Recipe.Seconds - crew.Progress);
                if (crew.Holding) _t.Add(" · TERMINADO, SIN POSICIÓN LIBRE");
                else _t.Add(" · ").Add(Math.Ceiling(left), "0").Add(" MIN");
                row.Text = _t.Text(row.Text);
            }
        }

        private void BindRules(DockState state, Stockpile stock, ItemCatalog catalog)
        {
            if (_rules.Count != state.Rules.Count) StructureRevision++;
            while (_rules.Count < state.Rules.Count) _rules.Add(new PalletRuleRow());
            if (_rules.Count > state.Rules.Count) _rules.RemoveRange(state.Rules.Count, _rules.Count - state.Rules.Count);
            for (int i = 0; i < state.Rules.Count; i++)
            {
                PalletRule rule = state.Rules[i];
                PalletRuleRow row = _rules[i];
                ItemDefinition box = catalog[rule.Box];
                row.BoxKey = box.Id;
                row.Name = box.Name;
                row.Enabled = rule.Enabled;
                row.Reserve = rule.LooseReserve;
                row.BoxesPerPallet = rule.BoxesPerPallet;
                row.Ready = rule.Enabled && DockSystem.Surplus(stock, rule) + 1e-9 >= rule.BoxesPerPallet;
                double pallets = Math.Floor(stock.Get(rule.Pallet) + 1e-9);
                row.StockText = _t.Begin().Add("EN POLVORÍN ").Add(Math.Floor(stock.Get(rule.Box) + 1e-9), "0").Add(" CAJAS · EN MUELLE ").Add(pallets, "0").Add(" PALÉS (")
                    .Add(pallets * rule.BoxesPerPallet, "0").Add(" CAJAS, ").Add(pallets * catalog[rule.Pallet].UnitMassKg, "0").Add(" KG)").Text(row.StockText);
                if (!rule.Enabled) row.ReserveText = "RETENIDAS EN POLVORÍN";
                else if (rule.LooseReserve > 0) row.ReserveText = _t.Begin().Add("RESERVA SUELTA ").Add(rule.LooseReserve, "0").Add(" CAJAS · PALÉ DE ").Add(rule.BoxesPerPallet, "0").Text(row.ReserveText);
                else row.ReserveText = _t.Begin().Add("SIN RESERVA SUELTA · PALÉ DE ").Add(rule.BoxesPerPallet, "0").Text(row.ReserveText);
            }
        }

        private string VehiclesFor(GameManager game, DockManifest manifest, string current)
        {
            GameCatalog catalog;
            if (!game.Context.Services.TryGet(out catalog) || manifest.Pallets == 0) return string.Empty;
            VehicleDefinition medium = null, light = null;
            foreach (VehicleDefinition v in catalog.Vehicles)
            {
                if (v.Airborne || v.CargoSlots <= 0) continue;
                if (medium == null && v.Role == VehicleRole.Medium) medium = v;
                if (light == null && v.Role == VehicleRole.Light) light = v;
            }

            if (medium == null && light == null) return string.Empty;
            _t.Begin().Add("EXPEDICIÓN: ");
            if (medium != null) _t.Add(medium.Name).Add(" ×").Add(manifest.LoadsFor(medium)).Add(" (").Add(manifest.PalletsPerVehicle(medium)).Add(" PALÉS POR VEHÍCULO)");
            if (light != null)
            {
                if (medium != null) _t.Add(" O ");
                _t.Add(light.Name).Add(" ×").Add(manifest.LoadsFor(light)).Add(" (").Add(manifest.PalletsPerVehicle(light)).Add(" PALÉS POR VEHÍCULO)");
            }

            FleetState fleet;
            if (game.Context.Services.TryGet(out fleet) && fleet.Issued && FleetSystem.IsUnlocked(game.Context))
            {
                int mediumReady = 0, lightReady = 0;
                for (int i = 0; i < fleet.Units.Count; i++)
                {
                    FleetUnit u = fleet.Units[i];
                    if (!u.Ready) continue;
                    if (u.Definition == medium) mediumReady++;
                    if (u.Definition == light) lightReady++;
                }

                _t.Add(" · LISTOS EN PARQUE: ");
                if (medium != null) _t.Add(mediumReady).Add(' ').Add(medium.Code);
                if (medium != null && light != null) _t.Add(", ");
                if (light != null) _t.Add(lightReady).Add(' ').Add(light.Code);
            }

            return _t.Text(current);
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
