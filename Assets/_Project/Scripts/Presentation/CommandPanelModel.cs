using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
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
    }

    public sealed class UnlockRow
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public bool Granted { get; internal set; }

        public double Progress { get; internal set; }

        public string ConditionText { get; internal set; }
    }

    /// <summary>
    /// Pestaña MANDO: situación de campaña, autorizaciones (concedidas y pendientes con avance)
    /// y obras ofertadas con su estado de compra.
    /// </summary>
    public sealed class CommandPanelModel
    {
        private readonly List<UpgradeRow> _upgrades = new List<UpgradeRow>();
        private readonly List<UnlockRow> _unlocks = new List<UnlockRow>();
        private readonly RefreshGate _gate = new RefreshGate();

        public IReadOnlyList<UpgradeRow> Upgrades => _upgrades;

        public IReadOnlyList<UnlockRow> Unlocks => _unlocks;

        public string SituationText { get; private set; } = string.Empty;

        public int OfferedCount { get; private set; }

        public void Refresh(GameManager game)
        {
            // Puerta de refresco (0.0.75): la situación y las obras cambian en el minuto o por una orden; entre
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

            var sb = new StringBuilder();
            sb.Append(game.CurrentTime).Append(" · ").Append(game.CurrentPhase.ToLabel())
              .Append(" · NOCHES RESISTIDAS ").Append(game.Context.Counters.Get("cal.nights").ToString("0", CultureInfo.InvariantCulture))
              .Append(" · OBRAS ").Append(game.Context.Counters.Get("prog.upgrades.bought").ToString("0", CultureInfo.InvariantCulture));
            SituationText = sb.ToString();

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
                if (row == _upgrades.Count) _upgrades.Add(new UpgradeRow());
                UpgradeRow r = _upgrades[row++];
                PurchaseCheck check = upgrades.Evaluate(def.Id, economy.Base);
                r.Id = def.Id;
                r.Name = def.Name;
                r.Description = def.Description;
                r.CategoryText = CategoryLabel(def.Category);
                r.LevelText = "NV " + check.CurrentLevel + "/" + def.MaxLevel;
                r.Status = check.Status;
                r.CanPurchase = check.CanPurchase;
                r.CostText = check.Status == PurchaseStatus.MaxLevel ? "—" : check.Cost.Describe(economy.Catalog);
                r.EffectText = DescribeEffects(def);
                r.StatusText = StatusLabel(check);
            }

            if (_upgrades.Count > row) _upgrades.RemoveRange(row, _upgrades.Count - row);
        }

        private void RefreshUnlocks(UnlockState unlocks, GameManager game, EconomyState economy, UpgradeState upgrades)
        {
            System.Func<string, string> nameOf = id =>
            {
                UpgradeDefinition up;
                if (upgrades != null && upgrades.Definitions.TryGet(id, out up)) return up.Name;
                UnlockDefinition un;
                return unlocks.Definitions.TryGet(id, out un) ? un.Name : id.ToUpperInvariant();
            };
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
                var sb = new StringBuilder();
                for (int i = 0; i < def.Conditions.Count; i++)
                {
                    double p = unlocks.Progress(def.Conditions[i], game.Context);
                    if (p < progress) progress = p;
                    if (i > 0) sb.Append("; ");
                    sb.Append(StatLabels.DescribeCondition(def.Conditions[i], economy?.Catalog, nameOf));
                }

                r.Progress = progress;
                r.ConditionText = sb.ToString() + " (" + (progress * 100).ToString("0", CultureInfo.InvariantCulture) + "%)";
            }

            if (_unlocks.Count > row) _unlocks.RemoveRange(row, _unlocks.Count - row);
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

        private static string StatusLabel(PurchaseCheck check)
        {
            switch (check.Status)
            {
                case PurchaseStatus.Available: return "DISPONIBLE";
                case PurchaseStatus.MaxLevel: return "COMPLETADA";
                case PurchaseStatus.InsufficientResources: return "FALTA MATERIAL";
                case PurchaseStatus.RequirementMissing: return check.Detail;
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
