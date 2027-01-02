using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Progression.Upgrades
{
    public enum PurchaseStatus
    {
        Available = 0,
        MaxLevel = 1,
        RequirementMissing = 2,
        InsufficientResources = 3,
        Unknown = 4,
        Locked = 5,
    }

    /// <summary>Resultado de evaluar la compra del siguiente nivel de una mejora.</summary>
    public readonly struct PurchaseCheck
    {
        public PurchaseCheck(PurchaseStatus status, int currentLevel, ItemBundle cost, ItemBundle shortfall, string detail)
        {
            Status = status;
            CurrentLevel = currentLevel;
            Cost = cost ?? ItemBundle.Empty;
            Shortfall = shortfall ?? ItemBundle.Empty;
            Detail = detail ?? string.Empty;
        }

        public PurchaseStatus Status { get; }

        public int CurrentLevel { get; }

        public ItemBundle Cost { get; }

        /// <summary>Lo que falta para poder pagar (vacío si alcanza).</summary>
        public ItemBundle Shortfall { get; }

        public string Detail { get; }

        public bool CanPurchase => Status == PurchaseStatus.Available;
    }

    /// <summary>
    /// Niveles adquiridos de cada mejora. Cada mejora es una fuente de modificadores
    /// "upg:&lt;id&gt;" cuyo efecto es el efecto por nivel escalado por el nivel actual.
    /// Atiende las obras que piden otros módulos (<see cref="IUpgradeWorks"/>, 0.0.25).
    /// </summary>
    public sealed class UpgradeState : IStateHashContributor, ISaveParticipant, IUpgradeWorks
    {
        public const string SourcePrefix = "upg:";

        private readonly SortedDictionary<string, int> _levels = new SortedDictionary<string, int>(StringComparer.Ordinal);

        public UpgradeState(DefinitionTable<UpgradeDefinition> definitions, Func<string, bool> isUnlocked = null)
        {
            Definitions = Guard.NotNull(definitions, nameof(definitions));
            IsUnlocked = isUnlocked ?? (_ => true);
        }

        /// <summary>Consulta de autorizaciones (inyectada por el módulo).</summary>
        public Func<string, bool> IsUnlocked { get; }

        /// <summary>Mejoras visibles en la oferta: autorizadas y no al máximo.</summary>
        public bool IsOffered(UpgradeDefinition def) => IsUnlocked(def.RequiredUnlock);

        public DefinitionTable<UpgradeDefinition> Definitions { get; }

        public long TotalPurchases { get; private set; }

        public IReadOnlyDictionary<string, int> Levels => _levels;

        public int GetLevel(string upgradeId)
        {
            int level;
            return upgradeId != null && _levels.TryGetValue(upgradeId, out level) ? level : 0;
        }

        int IUpgradeWorks.LevelOf(string upgradeId) => GetLevel(upgradeId);

        /// <summary>Autorizada, por debajo de su nivel máximo y con sus requisitos cumplidos (sin mirar existencias).</summary>
        public bool CanOrder(string upgradeId)
        {
            UpgradeDefinition def;
            if (!Definitions.TryGet(upgradeId, out def) || !IsUnlocked(def.RequiredUnlock) || GetLevel(upgradeId) >= def.MaxLevel) return false;
            for (int i = 0; i < def.Requires.Count; i++)
            {
                if (GetLevel(def.Requires[i].UpgradeId) < def.Requires[i].Level) return false;
            }

            return true;
        }

        public WorksOrderResult Order(SimulationContext context, in TickContext tick, string upgradeId)
        {
            var purchase = new PurchaseUpgradeCommand(upgradeId);
            purchase.Execute(context, tick);
            if (purchase.Succeeded) return WorksOrderResult.Done;
            return purchase.Status == PurchaseStatus.InsufficientResources ? WorksOrderResult.InsufficientResources : WorksOrderResult.Refused;
        }

        public PurchaseCheck Evaluate(string upgradeId, Stockpile wallet)
        {
            UpgradeDefinition def;
            if (!Definitions.TryGet(upgradeId, out def))
            {
                return new PurchaseCheck(PurchaseStatus.Unknown, 0, null, null, "MEJORA NO CATALOGADA " + upgradeId);
            }

            int level = GetLevel(upgradeId);
            if (!IsUnlocked(def.RequiredUnlock))
            {
                return new PurchaseCheck(PurchaseStatus.Locked, level, def.CostForNextLevel(level), null, "PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO");
            }

            if (level >= def.MaxLevel)
            {
                return new PurchaseCheck(PurchaseStatus.MaxLevel, level, null, null, "NIVEL MÁXIMO " + def.MaxLevel + " ALCANZADO");
            }

            for (int i = 0; i < def.Requires.Count; i++)
            {
                UpgradeRequirement req = def.Requires[i];
                if (GetLevel(req.UpgradeId) < req.Level)
                {
                    string name = Definitions.TryGet(req.UpgradeId, out UpgradeDefinition reqDef) ? reqDef.Name : req.UpgradeId;
                    return new PurchaseCheck(PurchaseStatus.RequirementMissing, level, def.CostForNextLevel(level), null,
                        "REQUIERE " + name + " NIVEL " + req.Level);
                }
            }

            ItemBundle cost = def.CostForNextLevel(level);
            var missing = new List<ItemAmount>();
            for (int i = 0; i < cost.Count; i++)
            {
                // Has es la misma cuenta (lo que hay más el margen alcanza la cantidad) y, en una lectura abierta, anota
                // solo la comprobación: un panel que no muestra lo que falta no depende de cada unidad que se gaste.
                // Solo se lee la cantidad de lo que falta.
                if (wallet.Has(cost[i].Item, cost[i].Amount)) continue;
                missing.Add(new ItemAmount(cost[i].Item, cost[i].Amount - wallet.Get(cost[i].Item)));
            }

            if (missing.Count > 0)
            {
                return new PurchaseCheck(PurchaseStatus.InsufficientResources, level, cost, new ItemBundle(missing), "RECURSOS INSUFICIENTES");
            }

            return new PurchaseCheck(PurchaseStatus.Available, level, cost, null, string.Empty);
        }

        /// <summary>
        /// El estado y el nivel que da <see cref="Evaluate"/>, sin crear el coste, lo que falta ni el detalle (0.0.95). Comprueba
        /// lo mismo y en el mismo orden; de las existencias mira, como <see cref="Evaluate"/>, si alcanza cada entrada del
        /// coste, pero no lee cuánto falta. Con <see cref="PurchaseStatus.RequirementMissing"/>, <paramref name="requirement"/>
        /// es la primera obra previa que falta, la que nombra el detalle (<see cref="AddRequirementText"/>).
        /// </summary>
        public PurchaseStatus Check(string upgradeId, Stockpile wallet, out int level, out UpgradeRequirement requirement)
        {
            requirement = default;
            level = 0;
            UpgradeDefinition def;
            if (!Definitions.TryGet(upgradeId, out def)) return PurchaseStatus.Unknown;
            level = GetLevel(upgradeId);
            if (!IsUnlocked(def.RequiredUnlock)) return PurchaseStatus.Locked;
            if (level >= def.MaxLevel) return PurchaseStatus.MaxLevel;
            for (int i = 0; i < def.Requires.Count; i++)
            {
                UpgradeRequirement req = def.Requires[i];
                if (GetLevel(req.UpgradeId) < req.Level)
                {
                    requirement = req;
                    return PurchaseStatus.RequirementMissing;
                }
            }

            // Las cantidades de CostForNextLevel(level), sin crear el lote: cada entrada escalada, y fuera las que no
            // quedan en positivo, como al crearlo.
            double factor = Math.Pow(def.CostGrowth, level);
            bool short_ = false;
            for (int i = 0; i < def.BaseCost.Count; i++)
            {
                ItemAmount entry = def.BaseCost[i].Scale(factor);
                if (!(entry.Amount > 0)) continue;
                if (!wallet.Has(entry.Item, entry.Amount)) short_ = true;
            }

            return short_ ? PurchaseStatus.InsufficientResources : PurchaseStatus.Available;
        }

        /// <summary>
        /// El detalle de <see cref="Evaluate"/> cuando falta la obra previa <paramref name="requirement"/> ("REQUIERE … NIVEL
        /// 2"), compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).
        /// </summary>
        public Core.Text.TextComposer AddRequirementText(Core.Text.TextComposer into, UpgradeRequirement requirement)
        {
            UpgradeDefinition reqDef;
            return into.Add("REQUIERE ").Add(Definitions.TryGet(requirement.UpgradeId, out reqDef) ? reqDef.Name : requirement.UpgradeId)
                .Add(" NIVEL ").Add(requirement.Level);
        }

        /// <summary>Fija el nivel (carga de partida, doctrina) y reaplica modificadores.</summary>
        public void SetLevel(string upgradeId, int level, ModifierRegistry modifiers)
        {
            UpgradeDefinition def = Definitions.Require(upgradeId);
            if (level < 0 || level > def.MaxLevel) throw new ArgumentOutOfRangeException(nameof(level));
            if (level == 0) _levels.Remove(upgradeId);
            else _levels[upgradeId] = level;
            Apply(def, level, modifiers);
        }

        internal void Increment(UpgradeDefinition def, ModifierRegistry modifiers)
        {
            int level = GetLevel(def.Id) + 1;
            _levels[def.Id] = level;
            TotalPurchases++;
            Apply(def, level, modifiers);
        }

        /// <summary>Reconstruye todas las fuentes de modificadores desde los niveles (tras cargar partida).</summary>
        public void ApplyAll(ModifierRegistry modifiers)
        {
            modifiers.ClearSourcesWithPrefix(SourcePrefix);
            foreach (KeyValuePair<string, int> pair in _levels)
            {
                UpgradeDefinition def;
                if (Definitions.TryGet(pair.Key, out def)) Apply(def, pair.Value, modifiers);
            }
        }

        public void ResetAll(ModifierRegistry modifiers)
        {
            _levels.Clear();
            modifiers.ClearSourcesWithPrefix(SourcePrefix);
        }

        public string SaveKey => "prog.upgrades";

        public JsonObject CaptureState()
        {
            var levels = new JsonObject();
            foreach (KeyValuePair<string, int> pair in _levels)
            {
                levels.Set(pair.Key, pair.Value);
            }

            return new JsonObject().Set("levels", levels).Set("purchases", TotalPurchases);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _levels.Clear();
            JsonObject levels = state.GetObject("levels");
            foreach (string id in levels.Keys)
            {
                UpgradeDefinition def;
                if (!Definitions.TryGet(id, out def))
                {
                    context.Warn("MEJORA RETIRADA DEL CATÁLOGO: " + id);
                    continue;
                }

                int level = System.Math.Min(System.Math.Max(0, levels.GetInt(id)), def.MaxLevel);
                if (level > 0) _levels[id] = level;
            }

            TotalPurchases = state.GetLong("purchases", 0);
            ApplyAll(context.Simulation.Modifiers);
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_levels.Count).Add(TotalPurchases);
            foreach (KeyValuePair<string, int> pair in _levels)
            {
                hasher.Add(pair.Key).Add(pair.Value);
            }
        }

        private static void Apply(UpgradeDefinition def, int level, ModifierRegistry modifiers)
        {
            if (level <= 0)
            {
                modifiers.ClearSource(SourcePrefix + def.Id);
                return;
            }

            var list = new StatModifier[def.EffectsPerLevel.Count];
            for (int i = 0; i < list.Length; i++)
            {
                list[i] = def.EffectsPerLevel[i].Scaled(level);
            }

            modifiers.SetSource(SourcePrefix + def.Id, list);
        }
    }
}
