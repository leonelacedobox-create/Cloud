using System;
using System.Globalization;
using Retaguardia.Core.Events;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;

namespace Retaguardia.Logistics.Dock
{
    /// <summary>
    /// Equipos del muelle de expedición (0.0.19). Cada equipo libre toma, por este orden:
    /// <list type="number">
    /// <item>el paletizado de la caja con más masa sobre su reserva suelta (lo que más alivia el
    /// polvorín), si hay cajas para un palé completo, un palé vacío y posición libre;</item>
    /// <item>el armado de un palé vacío con chatarra, si los vacíos (y los que se arman) no llegan
    /// al objetivo.</item>
    /// </list>
    /// Las entradas se retiran al empezar; el palé se entrega al terminar. Sin posición libre el
    /// equipo retiene el palé terminado (no se pierde carga) hasta que haya hueco.
    /// </summary>
    public sealed class DockSystem : SimulationSystemBase
    {
        public const string SystemId = "log.dock";

        public const string DockCallsign = "JEFE DE MUELLE";

        private DockState _state;
        private EconomyState _economy;
        private ItemId _scrap;
        private bool _hasScrap;

        public override string Id => SystemId;

        public override string DisplayName => "MUELLE DE EXPEDICIÓN";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        public override int Order => 10;

        protected override string Callsign => DockCallsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<DockState>();
            _economy = Context.Services.Get<EconomyState>();
            _hasScrap = _economy.Catalog.TryGet(ItemKeys.Scrap, out _scrap);
        }

        public static bool IsUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(DockState.Unlock);
        }

        public override void Tick(in TickContext tick)
        {
            if (_state.Rules.Count == 0) return;
            if (!IsUnlocked(Context))
            {
                _state.Status = DockStatus.Locked;
                return;
            }

            Stockpile stock = _economy.Base;
            _state.EnsureCrews((int)Math.Round(Context.Modifiers.Apply(StatKeys.DockCrews, 1)));
            double speed = Context.Modifiers.Factor(StatKeys.DockSpeed);
            double dt = tick.DeltaSeconds;
            for (int i = 0; i < _state.Crews.Count; i++)
            {
                DockCrew crew = _state.Crews[i];
                if (!crew.Busy) continue;
                if (crew.Holding) Context.Counters.Add(LogisticsCounters.HeldSeconds, dt);
                else crew.Progress = Math.Min(crew.Recipe.Seconds, crew.Progress + dt * Math.Max(0, speed));
                if (crew.Progress + 1e-9 >= crew.Recipe.Seconds) Complete(stock, crew);
            }

            if (_state.Active)
            {
                for (int i = 0; i < _state.Crews.Count; i++)
                {
                    DockCrew crew = _state.Crews[i];
                    if (!crew.Busy) TryStart(stock, crew);
                }
            }

            UpdateStatus(stock);
            PeriodicReport(stock, dt);
        }

        private void Complete(Stockpile stock, DockCrew crew)
        {
            ItemAmount output = crew.Recipe.Outputs[0];
            if (stock.Free(output.Item) + 1e-9 < output.Amount)
            {
                crew.Holding = true;
                return;
            }

            double accepted = stock.Add(output.Item, output.Amount);
            string key = _economy.Catalog.KeyOf(output.Item);
            Context.Events.Publish(new ProductionCompleted(crew.Recipe.Id, key, accepted, stock.LocationId, false));
            PalletRule rule = _state.RuleForPallet(output.Item);
            if (rule != null)
            {
                rule.Built++;
                _state.PeriodPallets++;
                _state.PeriodBoxes += rule.BoxesPerPallet;
                Context.Counters.Increment(LogisticsCounters.Pallets);
                Context.Counters.Add(LogisticsCounters.PalletizedBoxes, rule.BoxesPerPallet);
                if (!rule.Announced)
                {
                    rule.Announced = true;
                    Report(LogChannel.Logistics, Precedence.Routine, "PRIMER PALÉ DE " + _economy.Catalog[rule.Box].Name + " LISTO EN MUELLE DE EXPEDICIÓN ("
                        + F0(rule.BoxesPerPallet) + " CAJAS, " + F0(_economy.Catalog[rule.Pallet].UnitMassKg) + " KG)");
                }
            }
            else
            {
                Context.Counters.Add(LogisticsCounters.Frames, accepted);
            }

            crew.Clear();
        }

        private void TryStart(Stockpile stock, DockCrew crew)
        {
            PalletRule best = null;
            double bestKg = 0;
            double pending = PendingPositions();
            bool emptyAvailable = _state.HasFrames && stock.Get(_state.EmptyPallet) + 1e-9 >= 1;
            for (int i = 0; i < _state.Rules.Count; i++)
            {
                PalletRule rule = _state.Rules[i];
                double surplus = Surplus(stock, rule);
                if (surplus + 1e-9 < rule.BoxesPerPallet || !emptyAvailable) continue;
                if (stock.Free(rule.Pallet) + 1e-9 < 1 + pending) continue;
                double kg = surplus * rule.BoxMassKg;
                if (best == null || kg > bestKg + 1e-9)
                {
                    best = rule;
                    bestKg = kg;
                }
            }

            if (best != null)
            {
                Start(stock, crew, best.Recipe);
                return;
            }

            if (NeedsFrame(stock, pending)) Start(stock, crew, _state.FrameRecipe);
        }

        /// <summary>Hay que armar un palé vacío: por debajo del objetivo, con chatarra y con posición.</summary>
        private bool NeedsFrame(Stockpile stock, double pending)
        {
            if (!_state.HasFrames) return false;
            double empty = stock.Get(_state.EmptyPallet) + PendingFrames();
            if (empty + 1e-9 >= _state.EmptyTarget) return false;
            RecipeDefinition r = _state.FrameRecipe;
            for (int i = 0; i < r.Inputs.Count; i++)
            {
                if (stock.Get(r.Inputs[i].Item) + 1e-9 < r.Inputs[i].Amount) return false;
            }

            return stock.Free(_state.EmptyPallet) * _economy.Catalog[_state.EmptyPallet].Positions + 1e-9 >= _economy.Catalog[_state.EmptyPallet].Positions + pending;
        }

        private static void Start(Stockpile stock, DockCrew crew, RecipeDefinition recipe)
        {
            for (int i = 0; i < recipe.Inputs.Count; i++) stock.Remove(recipe.Inputs[i].Item, recipe.Inputs[i].Amount);
            crew.Recipe = recipe;
            crew.Progress = 0;
            crew.Holding = false;
        }

        /// <summary>Cajas por encima de la reserva suelta (0 si la regla no paletiza).</summary>
        public static double Surplus(Stockpile stock, PalletRule rule)
        {
            if (!rule.Enabled) return 0;
            return Math.Max(0, stock.Get(rule.Box) - rule.LooseReserve);
        }

        /// <summary>Posiciones de muelle comprometidas por ciclos en curso (aún no entregados).</summary>
        private double PendingPositions()
        {
            double positions = 0;
            for (int i = 0; i < _state.Crews.Count; i++)
            {
                DockCrew c = _state.Crews[i];
                if (c.Busy) positions += c.Recipe.Outputs[0].Amount * _economy.Catalog[c.Recipe.Outputs[0].Item].Positions;
            }

            return positions;
        }

        private double PendingFrames()
        {
            double n = 0;
            for (int i = 0; i < _state.Crews.Count; i++)
            {
                DockCrew c = _state.Crews[i];
                if (c.Busy && c.Recipe == _state.FrameRecipe) n += c.Recipe.Outputs[0].Amount;
            }

            return n;
        }

        private void UpdateStatus(Stockpile stock)
        {
            DockStatus status;
            if (!_state.Active && _state.BusyCrews == 0)
            {
                status = DockStatus.Suspended;
            }
            else
            {
                bool working = false, holding = false;
                for (int i = 0; i < _state.Crews.Count; i++)
                {
                    DockCrew c = _state.Crews[i];
                    if (c.Holding) holding = true;
                    else if (c.Busy) working = true;
                }

                status = holding ? DockStatus.DockFull : working ? DockStatus.Working : _state.Active ? Blocked(stock) : DockStatus.Suspended;
            }

            if (status == _state.Status) return;
            DockStatus before = _state.Status;
            _state.Status = status;
            switch (status)
            {
                case DockStatus.DockFull:
                    Report(LogChannel.Logistics, Precedence.Priority, "MUELLE DE EXPEDICIÓN SIN POSICIONES LIBRES: " + F0(PalletsOnDock(stock)) + " PALÉS EN ESPERA DE CONVOY. PALETIZADO DETENIDO");
                    break;
                case DockStatus.NoPallets:
                    Report(LogChannel.Logistics, Precedence.Routine, "MUELLE SIN PALÉS VACÍOS NI CHATARRA PARA ARMARLOS. CAJAS CERRADAS RETENIDAS EN POLVORÍN");
                    break;
                case DockStatus.Working:
                    if (before == DockStatus.DockFull || before == DockStatus.NoPallets) Report(LogChannel.Logistics, Precedence.Routine, "MUELLE DE EXPEDICIÓN: PALETIZADO REANUDADO");
                    break;
            }
        }

        /// <summary>Por qué no trabaja ningún equipo con el muelle activo.</summary>
        private DockStatus Blocked(Stockpile stock)
        {
            bool ready = false, room = false;
            for (int i = 0; i < _state.Rules.Count; i++)
            {
                PalletRule rule = _state.Rules[i];
                if (Surplus(stock, rule) + 1e-9 < rule.BoxesPerPallet) continue;
                ready = true;
                if (stock.Free(rule.Pallet) + 1e-9 >= 1) room = true;
            }

            if (!ready) return DockStatus.Idle;
            if (!room) return DockStatus.DockFull;
            return DockStatus.NoPallets;
        }

        private void PeriodicReport(Stockpile stock, double dt)
        {
            _state.ReportSeconds += dt;
            if (_state.ReportSeconds + 1e-9 < DockState.ReportIntervalSeconds) return;
            _state.ReportSeconds = Math.Max(0, _state.ReportSeconds - DockState.ReportIntervalSeconds);
            if (_state.PeriodPallets == 0) return;
            DockManifest manifest = DockManifest.Of(stock, _state);
            Report(LogChannel.Logistics, Precedence.Routine, "PARTE DE MUELLE: " + _state.PeriodPallets + " PALÉS MONTADOS EN 6 H (" + F0(_state.PeriodBoxes)
                + " CAJAS FUERA DEL POLVORÍN). EN MUELLE " + manifest.Pallets + " PALÉS, " + DockManifest.Tonnes(manifest.MassKg) + " T, "
                + F0(manifest.Positions) + "/" + F0(manifest.Capacity) + " POSICIONES");
            _state.PeriodPallets = 0;
            _state.PeriodBoxes = 0;
        }

        private double PalletsOnDock(Stockpile stock)
        {
            double n = 0;
            for (int i = 0; i < _state.Rules.Count; i++) n += stock.Get(_state.Rules[i].Pallet);
            return n;
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
