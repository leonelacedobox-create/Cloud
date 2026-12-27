using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Salvage
{
    /// <summary>Base de las órdenes del salvamento en ruta: servicios y autorización.</summary>
    public abstract class SalvageOrder : ISimCommand
    {
        public abstract string Name { get; }

        public SalvageOrderResult Result { get; private set; }

        public string Detail { get; protected set; } = string.Empty;

        public bool Succeeded => Result == SalvageOrderResult.Done;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            SalvageState state;
            RouteNetworkState network;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out network) || !network.HasNetwork || !state.HasCatalog)
            {
                Result = SalvageOrderResult.Invalid;
                return;
            }

            if (!SalvageSites.IsUnlocked(context))
            {
                Result = SalvageOrderResult.Locked;
                return;
            }

            state.EnsureTeams(SalvageSites.TeamCount(context));
            Result = Apply(context, state, network);
        }

        protected abstract SalvageOrderResult Apply(SimulationContext context, SalvageState state, RouteNetworkState network);
    }

    /// <summary>
    /// Hace salir un equipo de recuperación hacia unos restos: el indicado o el primero libre.
    /// Exige restos sin equipo asignado e itinerario transitable desde Base Central.
    /// </summary>
    public sealed class DispatchSalvageCommand : SalvageOrder
    {
        public DispatchSalvageCommand(int siteNumber, int team = 0)
        {
            SiteNumber = siteNumber;
            TeamIndex = team;
        }

        public int SiteNumber { get; }

        /// <summary>Equipo pedido (0: el primero en Base Central).</summary>
        public int TeamIndex { get; }

        public override string Name => "SALIDA DE RECUPERACIÓN";

        protected override SalvageOrderResult Apply(SimulationContext context, SalvageState state, RouteNetworkState network)
        {
            SalvageSite site = state.Site(SiteNumber);
            if (site == null) return SalvageOrderResult.Invalid;
            SalvageTeam team = null;
            if (TeamIndex > 0)
            {
                team = state.Team(TeamIndex);
                if (team == null) return SalvageOrderResult.Invalid;
                if (team.Phase != SalvageTeamPhase.Idle) team = null;
            }
            else
            {
                for (int i = 0; i < state.Teams.Count && team == null; i++)
                {
                    if (state.Teams[i].Phase == SalvageTeamPhase.Idle) team = state.Teams[i];
                }
            }

            string detail;
            SalvageOrderResult result = SalvageSites.Dispatch(context, state, network, site, team, false, out detail);
            Detail = detail;
            return result;
        }
    }

    /// <summary>Ordena a un equipo en camino o cargando que regrese a Base Central con lo que lleve.</summary>
    public sealed class RecallSalvageCommand : SalvageOrder
    {
        public RecallSalvageCommand(int team)
        {
            TeamIndex = team;
        }

        public int TeamIndex { get; }

        public override string Name => "REPLIEGUE DE RECUPERACIÓN";

        protected override SalvageOrderResult Apply(SimulationContext context, SalvageState state, RouteNetworkState network)
        {
            SalvageTeam team = state.Team(TeamIndex);
            if (team == null) return SalvageOrderResult.Invalid;
            if (team.Phase != SalvageTeamPhase.Outbound && team.Phase != SalvageTeamPhase.Working) return SalvageOrderResult.NoChange;
            SalvageSite site = state.Site(team.Site);
            SalvageSites.TurnBack(state, team);
            Detail = team.Callsign + " RECIBE ORDEN DE REPLIEGUE" + (site != null ? " ANTES DE COMPLETAR " + site.Title : string.Empty)
                + ": REGRESA A BASE CENTRAL, " + RouteNetworkSystem.Km(team.RemainingKm);
            context.Log.Routine(LogChannel.Logistics, SalvageState.Callsign, Detail);
            return SalvageOrderResult.Done;
        }
    }

    /// <summary>Cambia la política de salida automática de los equipos.</summary>
    public sealed class SetSalvagePolicyCommand : SalvageOrder
    {
        public SetSalvagePolicyCommand(SalvagePolicy policy)
        {
            Policy = policy;
        }

        public SalvagePolicy Policy { get; }

        public override string Name => "POLÍTICA DE SALVAMENTO";

        protected override SalvageOrderResult Apply(SimulationContext context, SalvageState state, RouteNetworkState network)
        {
            if (Policy < SalvagePolicy.Manual || Policy > SalvagePolicy.All) return SalvageOrderResult.Invalid;
            if (state.Policy == Policy) return SalvageOrderResult.NoChange;
            state.Policy = Policy;
            state.Touch();
            Detail = "POLÍTICA DE SALIDA DE LOS EQUIPOS DE RECUPERACIÓN: " + SalvagePolicies.Label(Policy);
            context.Log.Routine(LogChannel.Logistics, SalvageState.Callsign, Detail);
            return SalvageOrderResult.Done;
        }
    }

    /// <summary>Da de baja unos restos sin equipo asignado: el mando renuncia a recuperarlos.</summary>
    public sealed class DiscardSalvageCommand : SalvageOrder
    {
        public DiscardSalvageCommand(int siteNumber)
        {
            SiteNumber = siteNumber;
        }

        public int SiteNumber { get; }

        public override string Name => "BAJA DE RESTOS EN RUTA";

        protected override SalvageOrderResult Apply(SimulationContext context, SalvageState state, RouteNetworkState network)
        {
            SalvageSite site = state.Site(SiteNumber);
            if (site == null) return SalvageOrderResult.Invalid;
            if (site.Team != 0)
            {
                Detail = "VA EN CAMINO " + state.Team(site.Team)?.Callsign + ": ORDENE ANTES SU REPLIEGUE";
                return SalvageOrderResult.NoChange;
            }

            state.SiteList.Remove(site);
            state.Touch();
            Detail = site.Title + " EN " + SalvageSites.Where(site) + " DADOS DE BAJA DEL REGISTRO POR ORDEN DEL MANDO";
            context.Log.Routine(LogChannel.Logistics, SalvageState.Callsign, Detail);
            return SalvageOrderResult.Done;
        }
    }
}
