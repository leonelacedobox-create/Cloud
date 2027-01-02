using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Executive;
using Retaguardia.Progression.Incidents;
using Retaguardia.Progression.Opening;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Scenario;
using Retaguardia.Progression.Staff;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Progression
{
    /// <summary>Progresión de la retaguardia: escenario de campaña (0.0.95), autorizaciones (0.0.5), mejoras (0.0.3), Sección Técnica de Investigación (0.0.59), repliegue estratégico con su valoración y hoja de servicios (0.0.60) y Oficina de Doctrina con sus expedientes codificados entre campañas (0.0.61) y Árbol Permanente de Doctrina con sus normas adoptadas entre campañas (0.0.62).</summary>
    public sealed class ProgressionModule : IGameModule
    {
        public const string ModuleName = "PROGRESIÓN";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            // 0.0.95: el escenario de campaña se abre antes que nadie lea las existencias iniciales o sus ajustes.
            game.Context.Services.Register(new ScenarioState(catalog, game.Context.Modifiers, game.Context.Services.Get<EconomyState>()));
            game.RegisterSystem(new ScenarioSystem());
            UnlockState unlocks = game.Context.Services.Register(new UnlockState(catalog.Unlocks));
            game.Context.Services.Alias<IUnlockQuery>(unlocks);
            UpgradeState upgrades = game.Context.Services.Register(new UpgradeState(catalog.Upgrades, unlocks.IsUnlocked));
            game.Context.Services.Alias<IUpgradeWorks>(upgrades);
            game.RegisterSystem(new UnlockSystem());
            game.Context.Services.Register(new ResearchState(catalog, game.Context.Services.Get<EconomyState>(), game.Context.Modifiers, game.Context.Counters));
            game.RegisterSystem(new ResearchSystem());
            PrestigeState prestige = game.Context.Services.Register(new PrestigeState(catalog, game.Context.Services.Get<EconomyState>(), game.Context.Modifiers, game.Context.Counters));
            game.RegisterSystem(new PrestigeSystem());
            game.Context.Gauges.Register(PrestigeState.CampaignGauge, () => prestige.Campaign);
            game.Context.Services.Register(new DoctrineState(catalog, game.Context.Services.Get<EconomyState>(), game.Context.Modifiers, game.Context.Counters, unlocks, prestige));
            game.RegisterSystem(new DoctrineSystem());
            game.Context.Services.Register(new DoctrineTreeState(catalog, game.Context.Services.Get<EconomyState>(), game.Context.Modifiers, unlocks, prestige));
            game.RegisterSystem(new DoctrineTreeSystem());
            game.Context.Services.Register(new DoctrineBoardState(catalog, game.Context.Modifiers, game.Context.Services.Get<DoctrineState>(),
                game.Context.Services.Get<DoctrineTreeState>(), prestige));
            game.RegisterSystem(new DoctrineBoardSystem());
            game.Context.Services.Register(new ExecutiveState(catalog, game.Context.Services.Get<EconomyState>(), game.Context.Modifiers, unlocks));
            game.RegisterSystem(new ExecutiveSystem());
            RearPersonnelState rear;
            game.Context.Services.TryGet(out rear);
            game.Context.Services.Register(new IncidentState(catalog, game.Context.Services.Get<EconomyState>(), game.Context.Modifiers, unlocks, rear));
            game.RegisterSystem(new IncidentSystem());
            game.Context.Services.Register(new ContractState(catalog, game.Context.Services.Get<EconomyState>(), game.Context.Modifiers, game.Context.Counters, unlocks));
            game.RegisterSystem(new ContractSystem());
            game.Context.Services.Register(new HqStaffState(catalog, game.Context.Services.Get<EconomyState>(), game.Context.Counters,
                game.Context.Services.Get<ResearchState>(), game.Context.Services.Get<DoctrineBoardState>(), game.Context.Services.Get<ContractState>(), prestige, rear));
            game.RegisterSystem(new HqStaffSystem());
            game.Context.Services.Register(new OpeningState(catalog, game.Context.Modifiers, unlocks));
            game.RegisterSystem(new OpeningSystem());
        }
    }
}
