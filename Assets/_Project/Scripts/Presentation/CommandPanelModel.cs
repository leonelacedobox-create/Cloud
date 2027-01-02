using System.Collections.Generic;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Presentation
{
    public sealed class UpgradeRow
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public string CategoryText { get; internal set; }

        public string LevelText { get; internal set; }

        public string CostText { get; internal set; }

        public string EffectText { get; internal set; }

        public string StatusText { get; internal set; }

        public PurchaseStatus Status { get; internal set; }

        public bool CanPurchase { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>La obra de la fila: mientras sea la misma, sus efectos no se vuelven a escribir.</summary>
        internal UpgradeDefinition Definition;
    }

    public sealed class UnlockRow
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public bool Granted { get; internal set; }

        public double Progress { get; internal set; }

        public string ConditionText { get; internal set; }

        /// <summary>
        /// La autorización de la fila y con qué se escribieron sus condiciones: mientras sean los mismos, las condiciones
        /// sin el avance no se vuelven a escribir.
        /// </summary>
        internal UnlockDefinition Definition;

        internal ItemCatalog Catalog;

        internal UpgradeState Upgrades;

        internal UnlockState State;

        internal string Conditions;
    }

    /// <summary>
    /// Pestaña MANDO: situación de campaña, autorizaciones (concedidas y pendientes con avance)
    /// y obras ofertadas con su estado de compra.
    /// </summary>
    public sealed class CommandPanelModel
    {
        private readonly List<UpgradeRow> _upgrades = new List<UpgradeRow>();

        /// <summary>
        /// La fila de cada obra que se ha ofrecido (0.0.96): al ofrecerse otra en medio, las siguientes no pasan a la fila de
        /// otra obra ni vuelven a escribir sus efectos y su coste.
        /// </summary>
        private readonly Dictionary<string, UpgradeRow> _upgradeRows = new Dictionary<string, UpgradeRow>(System.StringComparer.Ordinal);
        private readonly List<UnlockRow> _unlocks = new List<UnlockRow>();
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer();

        public IReadOnlyList<UpgradeRow> Upgrades => _upgrades;

        public IReadOnlyList<UnlockRow> Unlocks => _unlocks;

        public string SituationText { get; private set; } = string.Empty;

        public int OfferedCount { get; private set; }

        /// <summary>
        /// Veces que el panel ha recompuesto (0.0.96): sus textos conservan la cadena mientras dicen lo mismo, así que la
        /// cadena ya no dice si ha recompuesto.
        /// </summary>
        public int Compositions { get; private set; }

        public void Refresh(GameManager game)
        {
            // Puerta de refresco (0.0.96): la situación y las obras cambian en el minuto o por una orden; entre
            // minutos, las existencias de Base Central (obras y autorizaciones) y los contadores de campaña
            // (autorizaciones), que cuentan por lo que se lee de ellos. Entran también las autorizaciones concedidas
            // y las obras compradas.
            UpgradeState offer;
            EconomyState stock;
            UnlockState granted;
            _gate.Begin(game);
            _gate.Watch(game.Context.Counters);
            _gate.Watch(game.Context.Services.TryGet(out stock) ? stock.Base : null);
            _gate.Add(game.Context.Services.TryGet(out granted) ? granted.GrantedCount : -1);
            _gate.Add(game.Context.Services.TryGet(out offer) ? offer.TotalPurchases : -1);
            _gate.Add(offer != null ? offer.Levels.Count : -1);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;

            // Textos compuestos (0.0.96): lo que dice lo mismo conserva su cadena.
            TextComposer t = game.CurrentTime.AddTo(_text.Begin()).Add(" · ").Add(game.CurrentPhase.ToLabel())
              .Add(" · NOCHES RESISTIDAS ").Add(game.Context.Counters.Get("cal.nights"), "0")
              .Add(" · OBRAS ").Add(game.Context.Counters.Get("prog.upgrades.bought"), "0");
            SituationText = t.Text(SituationText);

            UpgradeState upgrades = null;
            EconomyState economy = null;
            if (game.Context.Services.TryGet(out upgrades) && game.Context.Services.TryGet(out economy))
            {
                RefreshUpgrades(upgrades, economy);
            }

            UnlockState unlocks;
            if (game.Context.Services.TryGet(out unlocks))
            {
                RefreshUnlocks(unlocks, game, economy, upgrades);
            }
        }

        /// <summary>Ordena la obra (se valida y paga dentro del siguiente ciclo).</summary>
        public static PurchaseUpgradeCommand Purchase(GameManager game, string upgradeId)
        {
            if (game == null || game.State != GameState.Running) return null;
            var command = new PurchaseUpgradeCommand(upgradeId);
            game.Enqueue(command);
            return command;
        }

        private void RefreshUpgrades(UpgradeState upgrades, EconomyState economy)
        {
            int row = 0;
            OfferedCount = 0;
            foreach (UpgradeDefinition def in upgrades.Definitions)
            {
                if (!upgrades.IsOffered(def)) continue;
                OfferedCount++;
                UpgradeRow r;
                if (!_upgradeRows.TryGetValue(def.Id, out r))
                {
                    r = new UpgradeRow();
                    _upgradeRows.Add(def.Id, r);
                }

                if (row == _upgrades.Count) _upgrades.Add(r);
                else _upgrades[row] = r;
                row++;
                // El estado de Evaluate, sin crear el coste ni lo que falta (0.0.96); el coste se escribe sin crear el lote.
                PurchaseStatus status = upgrades.Check(def.Id, economy.Base, out int level, out UpgradeRequirement requirement);
                r.Id = def.Id;
                r.Name = def.Name;
                r.Description = def.Description;
                r.CategoryText = CategoryLabel(def.Category);
                r.LevelText = _text.Begin().Add("NV ").Add(level).Add('/').Add(def.MaxLevel).Text(r.LevelText);
                r.Status = status;
                r.CanPurchase = status == PurchaseStatus.Available;
                r.CostText = status == PurchaseStatus.MaxLevel ? "—"
                    : def.BaseCost.AddDescribeScaled(_text.Begin(), economy.Catalog, System.Math.Pow(def.CostGrowth, level)).Text(r.CostText);
                if (!ReferenceEquals(r.Definition, def))
                {
                    r.Definition = def;
                    r.EffectText = DescribeEffects(def);
                }

                r.StatusText = status == PurchaseStatus.RequirementMissing
                    ? upgrades.AddRequirementText(_text.Begin(), requirement).Text(r.StatusText)
                    : StatusLabel(status);
            }

            if (_upgrades.Count > row) _upgrades.RemoveRange(row, _upgrades.Count - row);
        }

        private void RefreshUnlocks(UnlockState unlocks, GameManager game, EconomyState economy, UpgradeState upgrades)
        {
            ItemCatalog catalog = economy?.Catalog;
            int row = 0;
            foreach (UnlockDefinition def in unlocks.Definitions)
            {
                if (def.Conditions.Count == 0) continue;
                if (row == _unlocks.Count) _unlocks.Add(new UnlockRow());
                UnlockRow r = _unlocks[row++];
                r.Id = def.Id;
                r.Name = def.Name;
                r.Granted = unlocks.IsUnlocked(def.Id);
                if (r.Granted)
                {
                    // Concedida: ni el progreso ni las condiciones se muestran, y sus contadores no se leen.
                    r.Progress = 1;
                    r.ConditionText = "CONCEDIDA";
                    continue;
                }

                double progress = 1;
                for (int i = 0; i < def.Conditions.Count; i++)
                {
                    double p = unlocks.Progress(def.Conditions[i], game.Context);
                    if (p < progress) progress = p;
                }

                // Las condiciones solo dependen de la autorización y de los nombres de artículos, obras y autorizaciones
                // (0.0.96): se escriben una vez y en cada refresco se compone el avance.
                if (!ReferenceEquals(r.Definition, def) || !ReferenceEquals(r.Catalog, catalog) || !ReferenceEquals(r.Upgrades, upgrades)
                    || !ReferenceEquals(r.State, unlocks))
                {
                    r.Definition = def;
                    r.Catalog = catalog;
                    r.Upgrades = upgrades;
                    r.State = unlocks;
                    r.Conditions = DescribeConditions(def, catalog, upgrades, unlocks);
                }

                r.Progress = progress;
                r.ConditionText = _text.Begin().Add(r.Conditions).Add(" (").Add(progress * 100, "0").Add(" %)").Text(r.ConditionText);
            }

            if (_unlocks.Count > row) _unlocks.RemoveRange(row, _unlocks.Count - row);
        }

        /// <summary>Las condiciones de la autorización, como las escribía cada refresco antes del avance.</summary>
        private static string DescribeConditions(UnlockDefinition def, ItemCatalog catalog, UpgradeState upgrades, UnlockState unlocks)
        {
            System.Func<string, string> nameOf = id =>
            {
                UpgradeDefinition up;
                if (upgrades != null && upgrades.Definitions.TryGet(id, out up)) return up.Name;
                UnlockDefinition un;
                return unlocks.Definitions.TryGet(id, out un) ? un.Name : id.ToUpperInvariant();
            };
            var sb = new StringBuilder();
            for (int i = 0; i < def.Conditions.Count; i++)
            {
                if (i > 0) sb.Append("; ");
                sb.Append(StatLabels.DescribeCondition(def.Conditions[i], catalog, nameOf));
            }

            return sb.ToString();
        }

        public static string CategoryLabel(UpgradeCategory category)
        {
            switch (category)
            {
                case UpgradeCategory.Storage: return "ALMACENAMIENTO";
                case UpgradeCategory.Production: return "PRODUCCIÓN";
                case UpgradeCategory.Power: return "ENERGÍA";
                case UpgradeCategory.Logistics: return "LOGÍSTICA";
                case UpgradeCategory.Defense: return "DEFENSA";
                default: return "MANDO";
            }
        }

        /// <summary>El estado de una obra; con una obra previa que falta, el detalle lo compone quien llama.</summary>
        private static string StatusLabel(PurchaseStatus status)
        {
            switch (status)
            {
                case PurchaseStatus.Available: return "DISPONIBLE";
                case PurchaseStatus.MaxLevel: return "COMPLETADA";
                case PurchaseStatus.InsufficientResources: return "FALTA MATERIAL";
                case PurchaseStatus.Locked: return "SIN AUTORIZACIÓN";
                default: return "NO DISPONIBLE";
            }
        }

        private static string DescribeEffects(UpgradeDefinition def)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < def.EffectsPerLevel.Count; i++)
            {
                if (i > 0) sb.Append("; ");
                StatModifier m = def.EffectsPerLevel[i];
                sb.Append(StatLabels.Describe(m));
            }

            return sb.Append(" POR NIVEL").ToString();
        }
    }
}
