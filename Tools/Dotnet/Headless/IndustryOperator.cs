using System;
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
        public PlannedLine(string type, string recipe, double target = double.PositiveInfinity, string alternate = null,
            double alternateTarget = double.PositiveInfinity)
        {
            Type = type;
            Recipe = recipe;
            Target = target;
            Alternate = alternate;
            AlternateTarget = alternateTarget;
        }

        public string Type { get; }

        public string Recipe { get; }

        public double Target { get; }

        /// <summary>Utillaje alternativo: el operador cambia a él cuando el principal se queda sin material y el alternativo tiene para varios ciclos.</summary>
        public string Alternate { get; }

        public double AlternateTarget { get; }

        /// <summary>
        /// Tope dinámico de cajas cerradas: sin tope mientras el polvorín está por debajo del umbral
        /// de riesgo; al alcanzarlo, la línea se topa en sus existencias (y no alterna a producir más).
        /// </summary>
        public bool DynamicCap { get; set; }

        /// <summary>Tope como fracción de la capacidad del artículo (0 = usar <see cref="Target"/>).</summary>
        public double TargetFraction { get; set; }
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

        /// <summary>Cambios de utillaje ordenados para alternar productos en una misma línea.</summary>
        public int Retools { get; private set; }

        /// <summary>Llenado del polvorín a partir del cual se amplía (0.75 en las fases sin explosivos).</summary>
        public double MagazineThreshold { get; set; } = 0.75;

        /// <summary>Llenado del polvorín al que se topan las cajas con tope dinámico (umbral de riesgo de la planta).</summary>
        public double BoxCapFill { get; set; } = LineDefinition.HazardFillThreshold - 0.05;

        /// <summary>Obras de producción que el operador compra (si están autorizadas).</summary>
        public string[] ProductionUpgrades { get; set; } = { "upg.press.tooling", "upg.foundry.refractory", "upg.refinery.catalyst", "upg.heavy.proof", "upg.explosives.safety" };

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
            Alternate(game, lines, b);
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
            if (b.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Box9)).Fill > MagazineThreshold)
            {
                if (TryBuy(game, eco, "upg.magazine", 150))
                {
                    StorageWorks++;
                    return true;
                }

                // Si la obra de polvorín no cabe en el patio, primero se amplía el patio.
                PurchaseCheck magazine = game.Context.Services.Get<UpgradeState>().Evaluate("upg.magazine", b);
                ItemId scrapId = eco.Catalog.Require(ItemKeys.Scrap);
                if (magazine.Cost != null && magazine.Cost.AmountOf(scrapId) + 150 > 0.9 * b.EffectiveCapacity(scrapId) && TryBuy(game, eco, "upg.yard.bulk", 100))
                {
                    StorageWorks++;
                    return true;
                }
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
                RecipeDefinition recipe;
                // Una obra cuyo utillaje espera autorización no bloquea las siguientes del plan.
                if (p.Recipe != null && lines.Recipes.TryGet(p.Recipe, out recipe) && recipe.RequiredUnlock != null
                    && (unlocks == null || !unlocks.IsUnlocked(recipe.RequiredUnlock))) continue;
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
            Stockpile b = game.Context.Services.Get<EconomyState>().Base;
            var seen = new Dictionary<string, int>();
            foreach (PlannedLine p in _plan)
            {
                int n;
                seen.TryGetValue(p.Type, out n);
                seen[p.Type] = n + 1;
                ProductionLine line = Nth(lines, p.Type, n);
                if (line == null || line.Status == LineStatus.Retooling) continue;
                if (p.DynamicCap)
                {
                    double fill = MagazineFill(game);
                    if (fill >= BoxCapFill && !line.HasTarget)
                    {
                        game.Enqueue(new SetLineTargetCommand(line.Key, Math.Max(1, Math.Floor(b.Get(line.Recipe.Outputs[0].Item) + 1e-9))));
                    }
                    else if (fill < BoxCapFill - 0.1 && line.HasTarget)
                    {
                        game.Enqueue(new SetLineTargetCommand(line.Key, -1));
                    }

                    continue;
                }

                double target = line.Recipe.Id == p.Recipe ? p.Target : line.Recipe.Id == p.Alternate ? p.AlternateTarget : double.PositiveInfinity;
                if (p.TargetFraction > 0 && line.Recipe.Id == p.Recipe) target = Math.Floor(p.TargetFraction * b.Capacity(line.Recipe.Outputs[0].Item));
                if (double.IsPositiveInfinity(target)) continue;
                if (!line.TargetStock.Equals(target)) game.Enqueue(new SetLineTargetCommand(line.Key, target));
            }
        }

        /// <summary>
        /// Alterna el utillaje de las líneas con alternativa prevista: cambia cuando el producto
        /// actual no tiene material para un ciclo (o está en su tope) y el otro tiene material para
        /// tres ciclos y está por debajo de su tope.
        /// </summary>
        private void Alternate(GameManager game, LineState lines, Stockpile b)
        {
            var seen = new Dictionary<string, int>();
            foreach (PlannedLine p in _plan)
            {
                int n;
                seen.TryGetValue(p.Type, out n);
                seen[p.Type] = n + 1;
                if (p.Alternate == null) continue;
                ProductionLine line = Nth(lines, p.Type, n);
                if (line == null || line.Running || (line.Status != LineStatus.Starved && line.Status != LineStatus.AtTarget)) continue;
                bool onPrimary = line.Recipe.Id == p.Recipe;
                string other = onPrimary ? p.Alternate : p.Recipe;
                double otherTarget = onPrimary ? p.AlternateTarget : p.Target;
                if (p.DynamicCap && MagazineFill(game) >= BoxCapFill) continue;
                RecipeDefinition next;
                if (!lines.Recipes.TryGet(other, out next) || !Unlocked(game, next.RequiredUnlock)) continue;
                if (!Has(b, next.Inputs, 3 * line.Machines)) continue;
                if (b.Get(next.Outputs[0].Item) + next.Outputs[0].Amount * line.Machines > otherTarget) continue;
                game.Enqueue(new RetoolLineCommand(line.Key, other));
                Retools++;
            }
        }

        private static double MagazineFill(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            return eco.Base.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Explosive)).Fill;
        }

        private static bool Has(Stockpile b, ItemBundle inputs, double multiplier)
        {
            for (int k = 0; k < inputs.Count; k++)
            {
                if (b.Get(inputs[k].Item) < inputs[k].Amount * multiplier) return false;
            }

            return true;
        }

        private static bool Unlocked(GameManager game, string unlockId)
        {
            if (unlockId == null) return true;
            IUnlockQuery unlocks;
            return game.Context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(unlockId);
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

        /// <summary>Plan de la fase 2 hasta la versión indicada (0.0.11 prensa, cebadora y empaquetadora; 0.0.12 fundición y refinería; 0.0.13 calibre pesado y encintado; 0.0.14 planta de explosivos, cohetes AT y granadas de 81 mm).</summary>
        public static List<PlannedLine> PlanUpTo(int version)
        {
            // Desde 0.0.14 el polvorín compartido con la planta de explosivos obliga a topar las cajas
            // cerradas por llenado (no hay convoyes que las retiren hasta la fase 3): el riesgo de
            // accidente crece por encima del 60 %.
            bool capBoxes = version >= 14;
            var plan = new List<PlannedLine>
            {
                new PlannedLine("line.press", "rec.auto.press.9mm", 5000),
                new PlannedLine("line.press", "rec.auto.primer", 6000),
                new PlannedLine("line.pack", "rec.auto.pack.9mm") { DynamicCap = capBoxes },
            };
            if (version >= 12)
            {
                // Desde 0.0.14 el desguace llena el patio: las obras de polvorín de nivel alto superan los 400 kg.
                plan.Add(new PlannedLine("line.foundry", "rec.auto.salvage", 400) { TargetFraction = capBoxes ? 0.95 : 0 });
                plan.Add(new PlannedLine("line.refinery", "rec.auto.reagents", 200));
                plan.Add(new PlannedLine("line.foundry", "rec.auto.smelt.brass", 160));
                plan.Add(new PlannedLine("line.refinery", "rec.auto.powder", 90));
            }

            if (version >= 13)
            {
                plan.Add(new PlannedLine("line.foundry", "rec.auto.link", 3000));
                plan.Add(new PlannedLine("line.heavy", "rec.auto.press.762", 3000));
                plan.Add(new PlannedLine("line.pack", "rec.auto.pack.762", double.PositiveInfinity, "rec.auto.pack.127") { DynamicCap = capBoxes });
                plan.Add(new PlannedLine("line.heavy", "rec.auto.press.127", 600));
            }

            if (version >= 14)
            {
                plan.Add(new PlannedLine("line.explosives", "rec.auto.tnt", 30));
                plan.Add(new PlannedLine("line.explosives", "rec.auto.warhead", 9));
                plan.Add(new PlannedLine("line.explosives", "rec.auto.rocket.motor", 9));
                plan.Add(new PlannedLine("line.explosives", "rec.auto.at", 12, "rec.auto.mortar", 16));
                plan.Add(new PlannedLine("line.pack", "rec.auto.pack.at", 10, "rec.auto.pack.mortar", 8));
                plan.Add(new PlannedLine("line.foundry", "rec.auto.mortar.body", 12));
            }

            return plan;
        }
    }
}
