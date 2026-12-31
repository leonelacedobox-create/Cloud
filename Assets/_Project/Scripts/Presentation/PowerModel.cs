using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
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

        internal readonly TextKey CostKey = new TextKey();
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

        // Textos (0.0.80): se componen en cada ciclo en este búfer y solo crean la cadena si dicen otra cosa.
        private readonly TextComposer _t = new TextComposer(256);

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

            // Puerta de refresco (0.0.80): la red se calcula en cada ciclo.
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
            PowerSystem.AddKw(_t.Begin().Add("DEMANDA "), grid.DemandKw).Add(" · CAPACIDAD ");
            PowerSystem.AddKw(_t, capacity).Add(" (");
            NumberFormatter.AddPercent(_t, LoadFraction).Add(") · BARRA ALTA ");
            PowerSystem.AddKw(_t, grid.HighDemandKw).Add(" · APERTURAS DEL DISYUNTOR ").Add((double)grid.Trips, "0");
            SummaryText = _t.Text(SummaryText);

            Alert = grid.Tripped || grid.Overloaded || grid.ShedLines > 0 || grid.FuelOut;
            _t.Begin();
            if (grid.Tripped)
            {
                _t.Add("DISYUNTOR GENERAL ABIERTO · APAGÓN EN LÍNEAS SIN PRIORIDAD ALTA · REARME EN ").Add(Math.Ceiling(grid.TripRemaining), "0").Add(" MIN");
            }
            else if (grid.ShedLines > 0)
            {
                _t.Add("DESLASTRE AUTOMÁTICO · ").Add(grid.ShedLines).Add(grid.ShedLines == 1 ? " LÍNEA DESCONECTADA" : " LÍNEAS DESCONECTADAS");
            }
            else if (grid.Overloaded)
            {
                _t.Add("SOBRECARGA · DISYUNTOR ABRE EN ").Add(Math.Max(0, PowerGridState.TripGraceSeconds - grid.OverloadSeconds), "0.0").Add(" MIN");
            }
            else
            {
                _t.Add("DISYUNTOR CERRADO").Add(grid.SheddingInstalled ? " · DESLASTRE AUTOMÁTICO INSTALADO" : " · SIN DESLASTRE: UNA SOBRECARGA SOSTENIDA ABRE EL DISYUNTOR");
            }

            BreakerText = _t.Text(BreakerText);

            ItemId fuel;
            if (items.TryGet(ItemKeys.Fuel, out fuel))
            {
                double liters = economy.Base.Get(fuel);
                _t.Begin();
                if (grid.FuelOut) _t.Add("SIN GASÓLEO: GRUPOS PARADOS · ");
                _t.Add("GASÓLEO ").Add(liters, "0").Add(" L · CONSUMO ").Add(grid.FuelPerHour, "0.0").Add(" L/H · AUTONOMÍA ");
                if (grid.FuelPerHour > 1e-9) _t.Add(liters / grid.FuelPerHour, "0.0").Add(" H");
                else _t.Add("SIN CONSUMO");
                if (gridUnlocked)
                {
                    _t.Add(" · CUPO ").Add(PowerGridState.RationLiters * game.Context.Modifiers.Factor(StatKeys.PowerRation), "0").Add(" L EN ")
                        .Add((PowerGridState.RationIntervalSeconds - grid.RationSeconds) / 60.0, "0.0").Add(" H");
                }
                else
                {
                    _t.Add(" · SIN CUPO ASIGNADO");
                }

                FuelText = _t.Text(FuelText);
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
                if (o.CostKey.Begin().AddRef(def).AddRef(items).Changed()) o.CostText = def.BuildCost.Describe(items);
                o.CanBuild = unlocked && room && affordable;
                if (!unlocked)
                {
                    o.StatusText = "PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO";
                }
                else if (!room)
                {
                    o.StatusText = _t.Begin().Add("BANCADAS COMPLETAS · ").Add(built).Add('/').Add(def.MaxInstances).Add(" GRUPOS").Text(o.StatusText);
                }
                else
                {
                    _t.Begin().Add(built).Add('/').Add(def.MaxInstances).Add(" GRUPOS · ");
                    PowerSystem.AddKw(_t, def.CapacityKw).Add(" · ").Add(def.FuelPerKwh, "0.00").Add(" L/KWH");
                    if (!affordable) _t.Add(" · RECURSOS INSUFICIENTES");
                    o.StatusText = _t.Text(o.StatusText);
                }
            }

            if (_build.Count > b) _build.RemoveRange(b, _build.Count - b);
        }

        private void Bind(GeneratorCard c, Generator g, PowerGridState grid, ServiceState service)
        {
            double fuelPerHour = g.OutputKw * g.Definition.FuelPerKwh * g.FuelFactor;
            c.Key = g.Key;
            c.Callsign = g.Callsign;
            c.Name = g.Definition.Name;
            c.Fixed = g.Fixed;
            c.Enabled = g.Enabled;
            c.Starved = !g.Fixed && g.Runnable && grid.FuelOut;
            c.Load = g.LoadFraction;
            PowerSystem.AddKw(_t.Begin(), g.CapacityKw).Add(" · CARGA ");
            PowerSystem.AddKw(_t, g.OutputKw).Add(" (");
            NumberFormatter.AddPercent(_t, g.LoadFraction).Add(")");
            if (g.Definition.UsesFuel) _t.Add(" · ").Add(fuelPerHour, "0.0").Add(" L/H NOMINALES");
            NumberFormatter.AddFormat(_t.Add(" · ENTREGADO "), g.EnergyKwh).Add(" KWH");
            c.LoadText = _t.Text(c.LoadText);
            if (g.Fixed)
            {
                if (g.CapacityKw < g.Definition.CapacityKw - 1e-9)
                {
                    PowerSystem.AddKw(_t.Begin().Add("ACOMETIDA FIJA · SUBESTACIÓN SATURADA: CUPO DE "), g.CapacityKw).Add(" DE ");
                    c.StatusText = PowerSystem.AddKw(_t, g.Definition.CapacityKw).Text(c.StatusText);
                }
                else
                {
                    c.StatusText = "ACOMETIDA FIJA · SIN COMBUSTIBLE";
                }
            }
            else
            {
                c.StatusText = !g.Enabled ? "PARADO POR ORDEN DEL MANDO"
                    : g.OutOfService ? Workshop(g, service, c.StatusText)
                    : c.Starved ? "PARADO: SIN GASÓLEO"
                    : g.OutputKw > 1e-9 ? "EN CARGA" : "EN VACÍO · RESERVA";
            }
        }

        /// <summary>Grupo parado en taller (0.0.23): revisión en curso o avería por falta de revisión.</summary>
        private string Workshop(Generator g, ServiceState service, string current)
        {
            ServiceRecord r = service != null ? service.Find(g.Key) : null;
            if (r == null) return "PARADO EN TALLER";
            if (!r.InService) return "AVERIADO POR FALTA DE REVISIÓN: FUERA DE SERVICIO";
            return _t.Begin().Add(r.Repair ? "EN REPARACIÓN: " : "EN REVISIÓN: ").Add(Math.Ceiling(r.Remaining - 1e-9), "0").Add(" MIN").Text(current);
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
