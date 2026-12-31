using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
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

            // Puerta de refresco (0.0.77): los equipos del muelle avanzan en cada ciclo; la expedición lee el parque,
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
            StatusText = StatusOf(state.Status) + " · " + busy + "/" + state.Crews.Count + " EQUIPOS OCUPADOS";
            EmptyTarget = state.EmptyTarget;
            if (state.HasFrames)
            {
                RecipeDefinition frame = state.FrameRecipe;
                EmptyText = "PALÉS VACÍOS " + F0(stock.Get(state.EmptyPallet)) + " / OBJETIVO " + state.EmptyTarget + " · "
                    + F0(frame.Inputs.Count > 0 ? frame.Inputs[0].Amount : 0) + " " + (frame.Inputs.Count > 0 ? catalog[frame.Inputs[0].Item].Unit.ToUpperInvariant() + " DE " + catalog[frame.Inputs[0].Item].Name : string.Empty) + " POR PALÉ";
            }
            else
            {
                EmptyText = string.Empty;
            }

            PositionsFill = manifest.Capacity > 0 ? Math.Min(1, manifest.Positions / manifest.Capacity) : 0;
            PositionsText = "MUELLE " + manifest.Positions.ToString("0.#", CultureInfo.InvariantCulture) + " / " + F0(manifest.Capacity) + " POSICIONES (" + F0(PositionsFill * 100) + "%)";
            ManifestText = manifest.Pallets == 0
                ? "CARGA LISTA: NINGÚN PALÉ EN MUELLE"
                : "CARGA LISTA: " + manifest.Pallets + " PALÉS · " + DockManifest.Tonnes(manifest.MassKg) + " T · " + F0(manifest.Boxes) + " CAJAS";
            VehiclesText = VehiclesFor(game, manifest);
            SummaryText = "PALÉS MONTADOS " + F0(game.Context.Counters.Get(Logistics.LogisticsCounters.Pallets))
                + " · " + F0(game.Context.Counters.Get(Logistics.LogisticsCounters.PalletizedBoxes)) + " CAJAS FUERA DEL POLVORÍN · "
                + F0(game.Context.Counters.Get(Logistics.LogisticsCounters.Frames)) + " VACÍOS ARMADOS";
        }

        /// <summary>Texto corto para el panel de producción: "MUELLE: 7 PALÉS (2.3 T) · 7.4/16 POS. · PALETIZANDO".</summary>
        public static string DashboardText(GameManager game)
        {
            DockState state;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy) || !DockSystem.IsUnlocked(game.Context)) return string.Empty;
            DockManifest m = DockManifest.Of(economy.Base, state);
            return "MUELLE: " + m.Pallets + " PALÉS (" + DockManifest.Tonnes(m.MassKg) + " T) · " + m.Positions.ToString("0.#", CultureInfo.InvariantCulture) + "/" + F0(m.Capacity)
                + " POS. · " + StatusOf(state.Status);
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
                row.Name = "EQUIPO " + crew.Number;
                row.Busy = crew.Busy;
                row.Holding = crew.Holding;
                row.Fraction = crew.Fraction;
                if (!crew.Busy)
                {
                    row.Text = state.Active ? "LIBRE" : "LIBRE · PALETIZADO SUSPENDIDO";
                    continue;
                }

                PalletRule rule = state.RuleForPallet(crew.Recipe.Outputs[0].Item);
                string what = rule != null ? "PALETIZANDO " + catalog[rule.Box].Name : "ARMANDO PALÉ VACÍO";
                double left = Math.Max(0, crew.Recipe.Seconds - crew.Progress);
                row.Text = crew.Holding ? what + " · TERMINADO, SIN POSICIÓN LIBRE" : what + " · " + F0(Math.Ceiling(left)) + " MIN";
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
                row.StockText = "EN POLVORÍN " + F0(Math.Floor(stock.Get(rule.Box) + 1e-9)) + " CAJAS · EN MUELLE " + F0(pallets) + " PALÉS ("
                    + F0(pallets * rule.BoxesPerPallet) + " CAJAS, " + F0(pallets * catalog[rule.Pallet].UnitMassKg) + " KG)";
                row.ReserveText = !rule.Enabled ? "RETENIDAS EN POLVORÍN"
                    : rule.LooseReserve > 0 ? "RESERVA SUELTA " + F0(rule.LooseReserve) + " CAJAS · PALÉ DE " + F0(rule.BoxesPerPallet)
                    : "SIN RESERVA SUELTA · PALÉ DE " + F0(rule.BoxesPerPallet);
            }
        }

        private static string VehiclesFor(GameManager game, DockManifest manifest)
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

            string text = string.Empty;
            if (medium != null) text = medium.Name + " ×" + manifest.LoadsFor(medium) + " (" + manifest.PalletsPerVehicle(medium) + " PALÉS POR VEHÍCULO)";
            if (light != null) text += (text.Length > 0 ? " O " : string.Empty) + light.Name + " ×" + manifest.LoadsFor(light) + " (" + manifest.PalletsPerVehicle(light) + " PALÉS POR VEHÍCULO)";
            if (text.Length == 0) return string.Empty;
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

                text += " · LISTOS EN PARQUE: " + (medium != null ? mediumReady + " " + medium.Code : string.Empty)
                    + (medium != null && light != null ? ", " : string.Empty) + (light != null ? lightReady + " " + light.Code : string.Empty);
            }

            return "EXPEDICIÓN: " + text;
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
