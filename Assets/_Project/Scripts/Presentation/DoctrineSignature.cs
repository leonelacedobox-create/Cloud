using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Economy;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Upgrades;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// Firma común de los paneles de investigación y doctrina (0.0.81): sección de investigación, oficina de
    /// doctrina, Junta del árbol y cuadro de indicadores.
    /// </summary>
    /// <remarks>
    /// Los cuatro estados corren en el minuto y se cruzan: el cuadro recomienda expedientes de la oficina y
    /// normas del árbol, y el árbol cuenta la bonificación del archivo del repliegue. Entran sus revisiones, los
    /// contadores (las pruebas de cada expediente), Base Central (el archivo y el material), las autorizaciones
    /// (la oficina se constituye con una), los expedientes que cuentan del archivo, el aprendizaje por la moral
    /// de la retaguardia y las salas de análisis. Firmar de más solo hace recomponer antes. Los contadores y
    /// Base Central se declaran con <see cref="RefreshGate.Watch(Retaguardia.Core.Stats.CampaignCounters)"/>: cuentan
    /// las claves y los artículos que cada panel lee, y el panel compone dentro de <see cref="RefreshGate.Record"/>.
    /// </remarks>
    internal static class DoctrineSignature
    {
        public static void Add(RefreshGate gate, SimulationContext context)
        {
            ServiceRegistry services = context.Services;
            ResearchState research;
            DoctrineState doctrine;
            DoctrineTreeState tree;
            DoctrineBoardState board;
            PrestigeState prestige;
            EconomyState economy;
            UnlockState unlocks;
            UpgradeState upgrades;
            gate.Watch(context.Counters);
            gate.Watch(services.TryGet(out economy) ? economy.Base : null);
            gate.Add(services.TryGet(out unlocks) ? unlocks.GrantedCount : -1);
            gate.Add(services.TryGet(out research) ? research.Revision : -1);
            gate.Add(research != null ? research.Learning : -1);
            gate.Add(services.TryGet(out upgrades) ? upgrades.GetLevel(ResearchModel.RoomUpgrade) : -1);
            gate.Add(services.TryGet(out doctrine) ? doctrine.Revision : -1);
            gate.Add(services.TryGet(out tree) ? tree.Revision : -1);
            gate.Add(services.TryGet(out board) ? board.Revision : -1);
            gate.Add(services.TryGet(out prestige) && prestige.Configured ? prestige.Counted : -1);
        }
    }
}
