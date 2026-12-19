using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Headless
{
    /// <summary>Obra de línea prevista por el operador: tipo, utillaje y tope de su salida principal.</summary>
    internal sealed class PlannedLine
    {
        public PlannedLine(string type, string recipe, double target = double.PositiveInfinity)
        {
            Type = type;
            Recipe = recipe;
            Target = target;
        }

        public string Type { get; }

        public string Recipe { get; }

        public double Target { get; }
    }

    /// <summary>
    /// Jugador sin cabeza de la fase 2. Cada minuto de campaña: mantiene los puestos manuales de
    /// materia prima mientras ninguna línea los sustituya, construye las líneas de su plan en
    /// orden en cuanto hay autorización y material, fija sus topes, amplía la línea que produce
    /// el cuello de botella principal, compra obras de producción y de almacén con margen, y
    /// hasta tener empaquetadora pide cadenas de cajas al planificador. Solo emite órdenes que
    /// el jugador puede dar desde la interfaz.
    /// </summary>
    internal sealed class IndustryOperator
    {
        private readonly List<PlannedLine> _plan;
        private readonly List<Bottleneck> _bottlenecks = new List<Bottleneck>();
        private readonly int _maxMachines;
        private readonly HashSet<string> _paused = new HashSet<string>();
        private int _savingMinutes;

        public IndustryOperator(IEnumerable<PlannedLine> plan, int maxMachines = 4)
        {
            _plan = new List<PlannedLine>(plan);
            _maxMachines = maxMachines;
        }

        public int Builds { get; private set; }

        public int Expansions { get; private set; }

        public int Upgrades { get; private set; }

        public int StorageWorks { get; private set; }

        /// <summary>Paradas ordenadas para ahorrar material para una obra.</summary>
        public int Rationed { get; private set; }

        /// <summary>Obras de producción que el operador compra (si están autorizadas).</summary>
        public string[] ProductionUpgrades { get; set; } = { "upg.press.tooling", "upg.foundry.refractory", "upg.refinery.catalyst" };

        public void Decide(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            LineState lines = game.Context.Services.Get<LineState>();
            Stockpile b = eco.Base;
            double scrap = Get(eco, ItemKeys.Scrap);
            double brass = Get(eco, ItemKeys.Brass);
            double chem = Get(eco, ItemKeys.Chemicals);
            double powder = Get(eco, ItemKeys.Powder);
            double crates = Get(eco, ItemKeys.EmptyCrate);

            // Materia prima a mano mientras ninguna línea la cubra.
            if (b.FillRatio(eco.Catalog.Require(ItemKeys.Scrap)) < 0.85 && !Produces(lines, "rec.auto.salvage")) Keep(game, manual, "rec.manual.scrap", 3);
            if (brass < 120 && scrap >= 24 && !Produces(lines, "rec.auto.smelt.brass")) Keep(game, manual, "rec.manual.smelt.brass", 2);
            if (chem < 40 && !Produces(lines, "rec.auto.reagents")) Keep(game, manual, "rec.manual.reagents", 2);
            if (powder < 10 && chem >= 3 && !Produces(lines, "rec.auto.powder")) Keep(game, manual, "rec.manual.powder", 2);
            bool hasPack = lines.CountOf("line.pack") > 0;
            if (hasPack && crates < 6 && scrap >= 10) Keep(game, manual, "rec.manual.crate", 3);
            if (lines.Lines.Count > 0 && !Produces(lines, "rec.auto.primer")) Keep(game, manual, "rec.manual.primer", 2);

            if (StorageWork(game, eco)) return;
            ItemBundle saving;
            if (BuildNext(game, lines, b, out saving)) return;
            _savingMinutes = saving != null ? _savingMinutes + 1 : 0;
            if (saving != null)
            {
                // Lo que falta para la obra se pide a los puestos manuales.
                if (Get(eco, ItemKeys.Chemicals) < saving.AmountOf(eco.Catalog.Require(ItemKeys.Chemicals))) Keep(game, manual, "rec.manual.reagents", 3);
                if (brass < saving.AmountOf(eco.Catalog.Require(ItemKeys.Brass)) && scrap >= 24) Keep(game, manual, "rec.manual.smelt.brass", 3);
                if (scrap < saving.AmountOf(eco.Catalog.Require(ItemKeys.Scrap))) Keep(game, manual, "rec.manual.scrap", 3);
            }

            // El ahorro para líneas consumidoras dura como mucho 6 h de campaña seguidas.
            Ration(game, lines, eco, _savingMinutes <= 360 ? saving : null);
            SetTargets(game, lines);
            if (saving != null) return;
            if (Expand(game, eco, lines, manual)) return;
            if (BuyUpgrade(game, eco, scrap)) return;
            if (hasPack) return;

            // Sin empaquetadora: cadenas de cajas del planificador cuando los subcomponentes están libres.
            if (game.Context.Services.Get<ChainOrderBook>().Orders.Count > 0 || !FeedersIdle(manual)) return;
            if (lines.CountOf("line.press") > 0)
            {
                Keep(game, manual, "rec.manual.crate", crates < 2 ? 1 : 0);
                if (Get(eco, ItemKeys.Ammo9) >= 1000) Keep(game, manual, "rec.manual.pack.9mm", 1);
                return;
            }

            game.Enqueue(new PlanOrderCommand(ItemKeys.Box9, 1));
        }

        private bool StorageWork(GameManager game, EconomyState eco)
        {
            Stockpile b = eco.Base;
            if (b.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Box9)).Fill > 0.75 && TryBuy(game, eco, "upg.magazine", 150))
            {
                StorageWorks++;
                return true;
            }

            if (b.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Scrap)).Fill > 0.85 && TryBuy(game, eco, "upg.yard.bulk", 100))
            {
                StorageWorks++;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Construye la siguiente obra del plan. Si está autorizada pero no hay material, devuelve
        /// su coste en <paramref name="saving"/>: el operador ahorra (para las líneas que consumen
        /// lo que falta y no compra otras obras) hasta poder pagarla.
        /// </summary>
        private bool BuildNext(GameManager game, LineState lines, Stockpile b, out ItemBundle saving)
        {
            saving = null;
            var seen = new Dictionary<string, int>();
            foreach (PlannedLine p in _plan)
            {
                int n;
                seen.TryGetValue(p.Type, out n);
                seen[p.Type] = n + 1;
                if (lines.CountOf(p.Type) > n) continue;
                LineDefinition def = lines.Definitions.Require(p.Type);
                IUnlockQuery unlocks;
                game.Context.Services.TryGet(out unlocks);
                if (def.RequiredUnlock != null && (unlocks == null || !unlocks.IsUnlocked(def.RequiredUnlock))) return false;
                if (!b.CanAfford(def.BuildCost))
                {
                    saving = def.BuildCost;
                    return false;
                }

                game.Enqueue(new BuildLineCommand(p.Type, p.Recipe));
                Builds++;
                return true;
            }

            return false;
        }

        /// <summary>Para las líneas que consumen lo que falta para la obra prevista; las reanuda después.</summary>
        private void Ration(GameManager game, LineState lines, EconomyState eco, ItemBundle saving)
        {
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                bool consumesShort = false;
                if (saving != null)
                {
                    for (int k = 0; k < saving.Count; k++)
                    {
                        if (l.Recipe.Inputs.AmountOf(saving[k].Item) > 0 && eco.Base.Get(saving[k].Item) < saving[k].Amount) consumesShort = true;
                    }
                }

                if (consumesShort && l.Enabled)
                {
                    game.Enqueue(new ToggleLineCommand(l.Key, false));
                    _paused.Add(l.Key);
                    Rationed++;
                }
                else if (!consumesShort && !l.Enabled && _paused.Remove(l.Key))
                {
                    game.Enqueue(new ToggleLineCommand(l.Key, true));
                }
            }
        }

        private void SetTargets(GameManager game, LineState lines)
        {
            var seen = new Dictionary<string, int>();
            foreach (PlannedLine p in _plan)
            {
                int n;
                seen.TryGetValue(p.Type, out n);
                seen[p.Type] = n + 1;
                ProductionLine line = Nth(lines, p.Type, n);
                if (line == null || double.IsPositiveInfinity(p.Target) || line.Recipe.Id != p.Recipe) continue;
                if (!line.TargetStock.Equals(p.Target)) game.Enqueue(new SetLineTargetCommand(line.Key, p.Target));
            }
        }

        /// <summary>Amplía la línea cuya salida principal es el cuello de botella principal.</summary>
        private bool Expand(GameManager game, EconomyState eco, LineState lines, ManualProductionState manual)
        {
            ProductionPlanning planning = game.Context.Services.Get<ProductionPlanning>();
            BottleneckAnalysis.Analyze(manual, lines, eco.Base, planning.Graph, _bottlenecks);
            for (int k = 0; k < _bottlenecks.Count && k < 3; k++)
            {
                if (!_bottlenecks[k].Shortage) continue;
                ItemId item = _bottlenecks[k].Item;
                for (int i = 0; i < lines.Lines.Count; i++)
                {
                    ProductionLine l = lines.Lines[i];
                    if (l.Recipe.Outputs[0].Item != item || !l.CanExpand || l.Machines >= _maxMachines || !l.Enabled) continue;
                    ItemBundle cost = l.Definition.CostForMachine(l.Machines);
                    if (!eco.Base.CanAfford(cost) || Get(eco, ItemKeys.Scrap) < cost.AmountOf(eco.Catalog.Require(ItemKeys.Scrap)) + 120) continue;
                    game.Enqueue(new ExpandLineCommand(l.Key));
                    Expansions++;
                    return true;
                }
            }

            return false;
        }

        private bool BuyUpgrade(GameManager game, EconomyState eco, double scrap)
        {
            foreach (string id in ProductionUpgrades)
            {
                if (TryBuy(game, eco, id, 250))
                {
                    Upgrades++;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Compra la obra si está ofertada y, tras pagarla, quedan <paramref name="scrapMargin"/> kg de chatarra.</summary>
        private static bool TryBuy(GameManager game, EconomyState eco, string upgradeId, double scrapMargin)
        {
            UpgradeState upgrades = game.Context.Services.Get<UpgradeState>();
            PurchaseCheck check = upgrades.Evaluate(upgradeId, eco.Base);
            if (!check.CanPurchase) return false;
            if (Get(eco, ItemKeys.Scrap) < check.Cost.AmountOf(eco.Catalog.Require(ItemKeys.Scrap)) + scrapMargin) return false;
            game.Enqueue(new PurchaseUpgradeCommand(upgradeId));
            return true;
        }

        private static ProductionLine Nth(LineState lines, string type, int n)
        {
            int seen = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                if (lines.Lines[i].Definition.Id != type) continue;
                if (seen++ == n) return lines.Lines[i];
            }

            return null;
        }

        public static bool Produces(LineState lines, string recipeId)
        {
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                if (lines.Lines[i].Recipe.Id == recipeId) return true;
            }

            return false;
        }

        private static double Get(EconomyState eco, string key) => eco.Base.Get(eco.Catalog.Require(key));

        private static void Keep(GameManager game, ManualProductionState manual, string id, int target)
        {
            ManualStation s;
            if (target <= 0 || !manual.TryGet(id, out s) || s.Pending >= target) return;
            game.Enqueue(new ManualOrderCommand(id, target - s.Pending));
        }

        private static bool FeedersIdle(ManualProductionState manual)
        {
            foreach (ManualStation s in manual.Stations)
            {
                string id = s.Id;
                if ((id.Contains(".casing.") || id.Contains(".bullet.") || id.EndsWith(".primer", System.StringComparison.Ordinal)) && s.Pending > 0) return false;
            }

            return true;
        }

        /// <summary>Plan de la fase 2 hasta la versión indicada (0.0.11: prensa, cebadora y empaquetadora).</summary>
        public static List<PlannedLine> PlanUpTo(int version)
        {
            var plan = new List<PlannedLine>
            {
                new PlannedLine("line.press", "rec.auto.press.9mm", 5000),
                new PlannedLine("line.press", "rec.auto.primer", 6000),
                new PlannedLine("line.pack", "rec.auto.pack.9mm"),
            };
            if (version >= 12)
            {
                plan.Add(new PlannedLine("line.foundry", "rec.auto.salvage", 400));
                plan.Add(new PlannedLine("line.refinery", "rec.auto.reagents", 200));
                plan.Add(new PlannedLine("line.foundry", "rec.auto.smelt.brass", 160));
                plan.Add(new PlannedLine("line.refinery", "rec.auto.powder", 90));
            }

            return plan;
        }
    }
}
