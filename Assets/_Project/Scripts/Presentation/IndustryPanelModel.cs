using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Manual;

namespace Retaguardia.Presentation
{
    /// <summary>Puesto manual tal como lo muestra la pestaña INDUSTRIA.</summary>
    public sealed class StationRow
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public string Group { get; internal set; }

        public string InputText { get; internal set; }

        public string OutputText { get; internal set; }

        public string CycleText { get; internal set; }

        public string StatusText { get; internal set; }

        public string QueueText { get; internal set; }

        public string Description { get; internal set; }

        public StationStatus Status { get; internal set; }

        /// <summary>Avance del ciclo en curso según el último ciclo de simulación.</summary>
        public double Progress { get; internal set; }

        /// <summary>Avance interpolado entre ciclos para una barra fluida (solo visual).</summary>
        public double DisplayProgress { get; internal set; }

        public int Pending { get; internal set; }

        public int QueueLimit { get; internal set; }

        public bool CanOrder { get; internal set; }

        public bool CanCancel { get; internal set; }

        /// <summary>Cambia con cada ciclo completado: la vista lo usa para el destello de entrega.</summary>
        public long CompletedSerial { get; internal set; }

        internal double ProgressSeconds;
        internal double BaseSeconds;
        internal double SpeedFactor;
    }

    /// <summary>Pestaña INDUSTRIA (0.0.7): puestos manuales con ciclo, cola y órdenes.</summary>
    public sealed class IndustryPanelModel
    {
        public static readonly int[] OrderSizes = { 1, 5, 10 };

        private readonly List<StationRow> _rows = new List<StationRow>();
        private readonly RefreshGate _gate = new RefreshGate();

        public IReadOnlyList<StationRow> Rows => _rows;

        public string SummaryText { get; private set; } = string.Empty;

        public int QueueLimit { get; private set; }

        /// <summary>0.0.79: ciclos completados cuando se tomó el último refresco; la interpolación avanza desde ahí.</summary>
        private long _snapshotTicks;

        public void Refresh(GameManager game)
        {
            _snapshotTicks = game.Engine.CompletedTicks;
            ManualProductionState manual;
            EconomyState economy;
            if (!game.Context.Services.TryGet(out manual) || !game.Context.Services.TryGet(out economy))
            {
                _rows.Clear();
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.81): los puestos manuales avanzan en cada ciclo, y el resumen lee los contadores.
            // Sin ciclo de por medio solo se interpola el avance.
            _gate.Begin(game);
            _gate.Add(game.CurrentTick);
            _gate.Add(game.Context.Counters.Revision);
            if (!_gate.End())
            {
                Interpolate(game);
                return;
            }

            QueueLimit = ManualProductionState.QueueLimit(game.Context.Modifiers);
            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            for (int i = 0; i < manual.Stations.Count; i++)
            {
                if (i == _rows.Count) _rows.Add(new StationRow());
                Bind(_rows[i], manual.Stations[i], economy, QueueLimit, unlocks);
            }

            if (_rows.Count > manual.Stations.Count) _rows.RemoveRange(manual.Stations.Count, _rows.Count - manual.Stations.Count);

            SummaryText = "CARTUCHOS FABRICADOS " + F0(game.Context.Counters.Get(ProductionCounters.Rounds))
                + " · CAJAS CERRADAS " + F0(game.Context.Counters.Get(ProductionCounters.Boxes))
                + " · CHATARRA RECUPERADA " + F0(game.Context.Counters.Get(ProductionCounters.ScrapCollected)) + " KG"
                + " · CICLOS " + F0(game.Context.Counters.Get(ProductionCounters.ManualCycles))
                + " · COLA MÁX. " + QueueLimit;
            Interpolate(game);
        }

        /// <summary>Solo avance visual (cada cuadro): interpola dentro del ciclo de simulación pendiente.</summary>
        public void Interpolate(GameManager game)
        {
            bool advancing = game.State == GameState.Running && game.Speed != SimSpeed.Paused;
            // 0.0.79: los paneles se refrescan a su cadencia; entre refrescos la barra avanza con los ciclos ya
            // completados desde el refresco más la fracción del siguiente, sin pasar del avance real.
            long since = game.Engine.CompletedTicks - _snapshotTicks;
            double extra = advancing ? (Math.Max(0, since) + game.Engine.Alpha) * game.Engine.TickDuration : 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                StationRow r = _rows[i];
                if (r.Status != StationStatus.Running || r.BaseSeconds <= 0)
                {
                    r.DisplayProgress = r.Progress;
                    continue;
                }

                double p = (r.ProgressSeconds + extra * r.SpeedFactor) / r.BaseSeconds;
                r.DisplayProgress = p < 0 ? 0 : (p > 1 ? 1 : p);
            }
        }

        public static ManualOrderCommand Order(GameManager game, string recipeId, int cycles)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new ManualOrderCommand(recipeId, cycles);
            game.Enqueue(cmd);
            return cmd;
        }

        public static ManualCancelCommand Cancel(GameManager game, string recipeId)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new ManualCancelCommand(recipeId);
            game.Enqueue(cmd);
            return cmd;
        }

        private static void Bind(StationRow r, ManualStation s, EconomyState economy, int limit, IUnlockQuery unlocks)
        {
            RecipeDefinition recipe = s.Recipe;
            if (r.Id != recipe.Id)
            {
                r.Id = recipe.Id;
                r.Name = recipe.Name;
                r.Group = recipe.Group;
                r.Description = recipe.Description;
                r.InputText = recipe.Inputs.IsEmpty ? "SIN CONSUMO" : recipe.Inputs.Describe(economy.Catalog);
            }

            r.OutputText = recipe.Outputs.Scale(s.YieldFactor).Describe(economy.Catalog);
            r.Status = s.Status;
            r.Progress = s.Progress;
            r.ProgressSeconds = s.ProgressSeconds;
            r.BaseSeconds = recipe.Seconds;
            r.SpeedFactor = s.SpeedFactor;
            r.Pending = s.Pending;
            r.QueueLimit = limit;
            r.CompletedSerial = s.CyclesCompleted;
            r.CycleText = "CICLO " + s.EffectiveCycleSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " S"
                + (s.SpeedFactor > 1 + 1e-9 ? " (+" + ((s.SpeedFactor - 1) * 100).ToString("0", CultureInfo.InvariantCulture) + "%)" : string.Empty);
            r.QueueText = "COLA " + s.Pending + "/" + limit;
            r.CanOrder = s.Unlocked && s.Pending < limit;
            r.CanCancel = s.Queued > 0;
            switch (s.Status)
            {
                case StationStatus.Running:
                    r.StatusText = "EN CURSO · FALTAN " + s.SecondsRemaining.ToString("0.0", CultureInfo.InvariantCulture) + " S";
                    break;
                case StationStatus.Blocked:
                    r.StatusText = "DETENIDO · " + s.BlockDetail;
                    break;
                case StationStatus.Locked:
                    r.StatusText = "SIN AUTORIZACIÓN DEL ALTO MANDO";
                    break;
                default:
                    r.StatusText = "EN ESPERA DE ÓRDENES";
                    break;
            }
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
