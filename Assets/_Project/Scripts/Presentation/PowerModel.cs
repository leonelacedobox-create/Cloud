using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Numerics;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Workshop;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Presentation
{
    /// <summary>Fuente de la red tal como la muestra la pestaña INDUSTRIA.</summary>
    public sealed class GeneratorCard
    {
        public string Key { get; internal set; }

        public string Callsign { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>"60 KW · CARGA 42 KW (70%) · 12.6 L/H".</summary>
        public string LoadText { get; internal set; }

        public string StatusText { get; internal set; }

        public double Load { get; internal set; }

        public bool Fixed { get; internal set; }

        public bool Enabled { get; internal set; }

        /// <summary>Parado por falta de gasóleo (en servicio pero sin combustible).</summary>
        public bool Starved { get; internal set; }
    }

    /// <summary>Obra de grupo electrógeno.</summary>
    public sealed class GeneratorBuildOption
    {
        public string TypeId { get; internal set; }

        public string Name { get; internal set; }

        public string CostText { get; internal set; }

        public string StatusText { get; internal set; }

        public string Description { get; internal set; }

        public bool CanBuild { get; internal set; }
    }

    /// <summary>
    /// RED ELÉCTRICA DE RETAGUARDIA (0.0.15) en la pestaña INDUSTRIA: demanda frente a
    /// capacidad, disyuntor, gasóleo y autonomía, fuentes y obras de grupo.
    /// </summary>
    public sealed class PowerModel
    {
        private readonly List<GeneratorCard> _sources = new List<GeneratorCard>();
        private readonly List<GeneratorBuildOption> _build = new List<GeneratorBuildOption>();
        private readonly RefreshGate _gate = new RefreshGate();

        public bool Visible { get; private set; }

        /// <summary>"DEMANDA 74 KW · CAPACIDAD 140 KW (53%) · DISYUNTOR CERRADO".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>"GASÓLEO 210 L · CONSUMO 12.4 L/H · AUTONOMÍA 16.9 H · CUPO 100 L EN 3.2 H".</summary>
        public string FuelText { get; private set; } = string.Empty;

        /// <summary>Estado de la protección: apagón, sobrecarga, deslastre o normal.</summary>
        public string BreakerText { get; private set; } = string.Empty;

        /// <summary>Demanda / capacidad (puede superar 1 en sobrecarga).</summary>
        public double LoadFraction { get; private set; }

        /// <summary>Apagón, sobrecarga, deslastre o grupos sin gasóleo: la vista lo resalta.</summary>
        public bool Alert { get; private set; }

        public IReadOnlyList<GeneratorCard> Sources => _sources;

        public IReadOnlyList<GeneratorBuildOption> BuildOptions => _build;

        public void Refresh(GameManager game)
        {
            PowerGridState grid;
            EconomyState economy;
            LineState lines;
            if (!game.Context.Services.TryGet(out grid) || !game.Context.Services.TryGet(out economy) || !game.Context.Services.TryGet(out lines))
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.75): la red se calcula en cada ciclo.
            _gate.Begin(game);
            _gate.Add(game.CurrentTick);
            _gate.Add(grid.Revision);
            _gate.Add(economy.Base.Revision);
            _gate.Add(lines.Revision);
            UnlockState granted;
            _gate.Add(game.Context.Services.TryGet(out granted) ? granted.GrantedCount : -1);
            ServiceState workshop;
            _gate.Add(game.Context.Services.TryGet(out workshop) ? workshop.Revision : -1);
            if (!_gate.End()) return;

            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            ServiceState service;
            game.Context.Services.TryGet(out service);
            bool gridUnlocked = unlocks != null && unlocks.IsUnlocked(PowerGridState.GridUnlock);
            Visible = lines.Lines.Count > 0 || gridUnlocked;
            ItemCatalog items = economy.Catalog;
            double capacity = grid.CapacityKw;
            LoadFraction = capacity > 0 ? grid.DemandKw / capacity : (grid.DemandKw > 0 ? 1 : 0);
            SummaryText = "DEMANDA " + PowerSystem.Kw(grid.DemandKw) + " · CAPACIDAD " + PowerSystem.Kw(capacity) + " ("
                + NumberFormatter.FormatPercent(LoadFraction) + ") · BARRA ALTA " + PowerSystem.Kw(grid.HighDemandKw)
                + " · APERTURAS DEL DISYUNTOR " + grid.Trips.ToString(CultureInfo.InvariantCulture);

            Alert = grid.Tripped || grid.Overloaded || grid.ShedLines > 0 || grid.FuelOut;
            if (grid.Tripped)
            {
                BreakerText = "DISYUNTOR GENERAL ABIERTO · APAGÓN EN LÍNEAS SIN PRIORIDAD ALTA · REARME EN "
                    + Math.Ceiling(grid.TripRemaining).ToString("0", CultureInfo.InvariantCulture) + " MIN";
            }
            else if (grid.ShedLines > 0)
            {
                BreakerText = "DESLASTRE AUTOMÁTICO · " + grid.ShedLines + (grid.ShedLines == 1 ? " LÍNEA DESCONECTADA" : " LÍNEAS DESCONECTADAS");
            }
            else if (grid.Overloaded)
            {
                BreakerText = "SOBRECARGA · DISYUNTOR ABRE EN "
                    + Math.Max(0, PowerGridState.TripGraceSeconds - grid.OverloadSeconds).ToString("0.0", CultureInfo.InvariantCulture) + " MIN";
            }
            else
            {
                BreakerText = "DISYUNTOR CERRADO" + (grid.SheddingInstalled ? " · DESLASTRE AUTOMÁTICO INSTALADO" : " · SIN DESLASTRE: UNA SOBRECARGA SOSTENIDA ABRE EL DISYUNTOR");
            }

            ItemId fuel;
            if (items.TryGet(ItemKeys.Fuel, out fuel))
            {
                double liters = economy.Base.Get(fuel);
                string autonomy = grid.FuelPerHour > 1e-9 ? (liters / grid.FuelPerHour).ToString("0.0", CultureInfo.InvariantCulture) + " H" : "SIN CONSUMO";
                FuelText = "GASÓLEO " + liters.ToString("0", CultureInfo.InvariantCulture) + " L · CONSUMO "
                    + grid.FuelPerHour.ToString("0.0", CultureInfo.InvariantCulture) + " L/H · AUTONOMÍA " + autonomy
                    + (gridUnlocked
                        ? " · CUPO " + (PowerGridState.RationLiters * game.Context.Modifiers.Factor(StatKeys.PowerRation)).ToString("0", CultureInfo.InvariantCulture) + " L EN "
                          + ((PowerGridState.RationIntervalSeconds - grid.RationSeconds) / 60.0).ToString("0.0", CultureInfo.InvariantCulture) + " H"
                        : " · SIN CUPO ASIGNADO");
                if (grid.FuelOut) FuelText = "SIN GASÓLEO: GRUPOS PARADOS · " + FuelText;
            }
            else
            {
                FuelText = string.Empty;
            }

            for (int i = 0; i < grid.Generators.Count; i++)
            {
                if (i == _sources.Count) _sources.Add(new GeneratorCard());
                Bind(_sources[i], grid.Generators[i], grid, service);
            }

            if (_sources.Count > grid.Generators.Count) _sources.RemoveRange(grid.Generators.Count, _sources.Count - grid.Generators.Count);

            int b = 0;
            foreach (GeneratorDefinition def in grid.Definitions)
            {
                if (def.Fixed) continue;
                if (b == _build.Count) _build.Add(new GeneratorBuildOption());
                GeneratorBuildOption o = _build[b++];
                bool unlocked = def.RequiredUnlock == null || (unlocks != null && unlocks.IsUnlocked(def.RequiredUnlock));
                int built = grid.CountOf(def.Id);
                bool room = built < def.MaxInstances;
                bool affordable = economy.Base.CanAfford(def.BuildCost);
                o.TypeId = def.Id;
                o.Name = def.Name;
                o.Description = def.Description;
                o.CostText = def.BuildCost.Describe(items);
                o.CanBuild = unlocked && room && affordable;
                o.StatusText = !unlocked ? "PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO"
                    : !room ? "BANCADAS COMPLETAS · " + built + "/" + def.MaxInstances + " GRUPOS"
                    : built + "/" + def.MaxInstances + " GRUPOS · " + PowerSystem.Kw(def.CapacityKw) + " · "
                      + def.FuelPerKwh.ToString("0.00", CultureInfo.InvariantCulture) + " L/KWH" + (affordable ? string.Empty : " · RECURSOS INSUFICIENTES");
            }

            if (_build.Count > b) _build.RemoveRange(b, _build.Count - b);
        }

        private static void Bind(GeneratorCard c, Generator g, PowerGridState grid, ServiceState service)
        {
            double fuelPerHour = g.OutputKw * g.Definition.FuelPerKwh * g.FuelFactor;
            c.Key = g.Key;
            c.Callsign = g.Callsign;
            c.Name = g.Definition.Name;
            c.Fixed = g.Fixed;
            c.Enabled = g.Enabled;
            c.Starved = !g.Fixed && g.Runnable && grid.FuelOut;
            c.Load = g.LoadFraction;
            c.LoadText = PowerSystem.Kw(g.CapacityKw) + " · CARGA " + PowerSystem.Kw(g.OutputKw) + " (" + NumberFormatter.FormatPercent(g.LoadFraction) + ")"
                + (g.Definition.UsesFuel ? " · " + fuelPerHour.ToString("0.0", CultureInfo.InvariantCulture) + " L/H NOMINALES" : string.Empty)
                + " · ENTREGADO " + NumberFormatter.Format(g.EnergyKwh) + " KWH";
            c.StatusText = g.Fixed ? (g.CapacityKw < g.Definition.CapacityKw - 1e-9 ? "ACOMETIDA FIJA · SUBESTACIÓN SATURADA: CUPO DE " + PowerSystem.Kw(g.CapacityKw) + " DE " + PowerSystem.Kw(g.Definition.CapacityKw) : "ACOMETIDA FIJA · SIN COMBUSTIBLE")
                : !g.Enabled ? "PARADO POR ORDEN DEL MANDO"
                : g.OutOfService ? Workshop(g, service)
                : c.Starved ? "PARADO: SIN GASÓLEO"
                : g.OutputKw > 1e-9 ? "EN CARGA" : "EN VACÍO · RESERVA";
        }

        /// <summary>Grupo parado en taller (0.0.23): revisión en curso o avería por falta de revisión.</summary>
        private static string Workshop(Generator g, ServiceState service)
        {
            ServiceRecord r = service != null ? service.Find(g.Key) : null;
            if (r == null) return "PARADO EN TALLER";
            return r.InService ? (r.Repair ? "EN REPARACIÓN: " : "EN REVISIÓN: ") + ServiceState.Num(Math.Ceiling(r.Remaining - 1e-9)) + " MIN"
                : "AVERIADO POR FALTA DE REVISIÓN: FUERA DE SERVICIO";
        }

        public static BuildGeneratorCommand Build(GameManager game, string typeId)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(typeId)) return null;
            var cmd = new BuildGeneratorCommand(typeId);
            game.Enqueue(cmd);
            return cmd;
        }

        public static ToggleGeneratorCommand Toggle(GameManager game, string key)
        {
            PowerGridState grid;
            Generator g;
            if (game == null || game.State != GameState.Running || !game.Context.Services.TryGet(out grid) || !grid.TryGet(key, out g) || g.Fixed) return null;
            var cmd = new ToggleGeneratorCommand(key, !g.Enabled);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
