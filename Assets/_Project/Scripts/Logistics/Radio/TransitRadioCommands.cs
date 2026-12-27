using System;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Radio
{
    /// <summary>Resultado de una orden de la red de tránsito.</summary>
    public enum TransitOrderResult
    {
        Invalid = 0,
        Locked = 1,
        NoChange = 2,
        NoMaterial = 3,
        Done = 4,
    }

    /// <summary>Base de las órdenes de la red de tránsito: exige red de rutas, catálogo de radio y autorización.</summary>
    public abstract class TransitOrder : ISimCommand
    {
        public abstract string Name { get; }

        public TransitOrderResult Result { get; private set; }

        public string Detail { get; protected set; } = string.Empty;

        public bool Succeeded => Result == TransitOrderResult.Done;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            TransitRadioState state;
            RouteNetworkState network;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out network) || !network.HasNetwork || !state.HasCatalog)
            {
                Result = TransitOrderResult.Invalid;
                return;
            }

            if (!TransitRadio.IsUnlocked(context))
            {
                Result = TransitOrderResult.Locked;
                return;
            }

            Result = Apply(context, state, network);
        }

        protected abstract TransitOrderResult Apply(SimulationContext context, TransitRadioState state, RouteNetworkState network);

        protected static void Log(SimulationContext context, Precedence precedence, string text)
        {
            switch (precedence)
            {
                case Precedence.Flash: context.Log.Flash(LogChannel.Logistics, TransitRadioState.Callsign, text); break;
                case Precedence.Immediate: context.Log.Immediate(LogChannel.Logistics, TransitRadioState.Callsign, text); break;
                case Precedence.Priority: context.Log.Priority(LogChannel.Logistics, TransitRadioState.Callsign, text); break;
                default: context.Log.Routine(LogChannel.Logistics, TransitRadioState.Callsign, text); break;
            }
        }

        public static string Text(TransitOrderResult result)
        {
            switch (result)
            {
                case TransitOrderResult.Done: return "ORDEN CURSADA";
                case TransitOrderResult.Locked: return "RED DE TRÁNSITO NO AUTORIZADA";
                case TransitOrderResult.NoChange: return "SIN CAMBIOS";
                case TransitOrderResult.NoMaterial: return "MATERIAL INSUFICIENTE";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }

    /// <summary>
    /// Ordena instalar un repetidor de campaña: entrega su material al ordenarlo y lo pone en la cola de
    /// trabajos de las secciones de transmisiones.
    /// </summary>
    public sealed class InstallRelayCommand : TransitOrder
    {
        public InstallRelayCommand(string siteId)
        {
            SiteId = siteId ?? string.Empty;
        }

        public string SiteId { get; }

        public override string Name => "INSTALAR REPETIDOR";

        protected override TransitOrderResult Apply(SimulationContext context, TransitRadioState state, RouteNetworkState network)
        {
            RadioSiteState site = state.Site(SiteId);
            if (site == null || !site.Definition.Relay) return TransitOrderResult.Invalid;
            if (site.Installed || site.Work != RelayWork.None)
            {
                Detail = site.Installed ? "YA INSTALADO" : "YA EN LA COLA DE TRABAJOS";
                return TransitOrderResult.NoChange;
            }

            IUnlockQuery unlocks;
            if (site.Definition.Unlock.Length > 0 && (!context.Services.TryGet(out unlocks) || !unlocks.IsUnlocked(site.Definition.Unlock)))
            {
                Detail = "EXIGE AUTORIZACIÓN";
                return TransitOrderResult.Locked;
            }

            EconomyState economy;
            if (!context.Services.TryGet(out economy)) return TransitOrderResult.Invalid;
            ItemBundle cost = site.Definition.Cost;
            if (!economy.Base.TrySpend(cost))
            {
                Detail = "FALTAN " + BuildDepotCommand.Missing(economy, cost);
                return TransitOrderResult.NoMaterial;
            }

            site.Work = RelayWork.Install;
            site.WorkLeft = site.Definition.InstallHours;
            site.Queue = state.NextQueue();
            state.Touch();
            Detail = site.Definition.Name;
            Log(context, Precedence.Routine, "ORDEN DE INSTALACIÓN: " + site.Definition.Name + ". MATERIAL ENTREGADO: " + cost.Describe(economy.Catalog) + ". PLAZO "
                + RouteNetworkSystem.Hours(site.Definition.InstallHours * 60) + " DE TRABAJO DE LA SECCIÓN DE TRANSMISIONES");
            return TransitOrderResult.Done;
        }
    }

    /// <summary>Pide su posición a una unidad en tránsito: si recibe la petición, da parte de posición en el minuto siguiente.</summary>
    public sealed class RequestPositionCommand : TransitOrder
    {
        public RequestPositionCommand(string unitKey)
        {
            UnitKey = unitKey ?? string.Empty;
        }

        public string UnitKey { get; }

        public override string Name => "PETICIÓN DE POSICIÓN";

        protected override TransitOrderResult Apply(SimulationContext context, TransitRadioState state, RouteNetworkState network)
        {
            TransitTrack t = state.Track(UnitKey);
            if (t == null) return TransitOrderResult.Invalid;
            if (t.Requested)
            {
                Detail = "PETICIÓN YA EN CURSO";
                return TransitOrderResult.NoChange;
            }

            t.Requested = true;
            state.TotalRequests++;
            state.QueueList.Add(new TransitMessage
            {
                Number = state.NextNumber++,
                Created = state.Minute,
                Key = t.Key,
                Unit = t.Callsign,
                Outbound = true,
                Kind = TransitReportKind.Request,
                Precedence = Precedence.Priority,
                Text = "PETICIÓN DE POSICIÓN A " + t.Callsign + ": DÉ SU POSICIÓN Y ESTADO",
                Airtime = TransitRadioState.BriefAirtime,
            });
            state.Touch();
            Detail = "PETICIÓN DE POSICIÓN A " + t.Callsign + " EN COLA";
            return TransitOrderResult.Done;
        }
    }

    /// <summary>Fija la cadencia de los partes de posición (15, 30 o 60 minutos).</summary>
    public sealed class SetTransitCadenceCommand : TransitOrder
    {
        public SetTransitCadenceCommand(int minutes)
        {
            Minutes = minutes;
        }

        public int Minutes { get; }

        public override string Name => "CADENCIA DE POSICIÓN";

        protected override TransitOrderResult Apply(SimulationContext context, TransitRadioState state, RouteNetworkState network)
        {
            if (Array.IndexOf(TransitRadioState.Cadences, Minutes) < 0) return TransitOrderResult.Invalid;
            if (state.Cadence == Minutes) return TransitOrderResult.NoChange;
            state.Cadence = Minutes;
            state.Touch();
            Detail = "PARTE DE POSICIÓN CADA " + Minutes + " MIN";
            Log(context, Precedence.Routine, "CADENCIA DE LA RED DE TRÁNSITO: PARTE DE POSICIÓN CADA " + Minutes + " MIN"
                + (Minutes < TransitRadioState.DefaultCadence ? ". MÁS TRÁFICO EN LA RED" : Minutes > TransitRadioState.DefaultCadence ? ". MENOS TRÁFICO, POSICIONES MENOS RECIENTES" : string.Empty));
            return TransitOrderResult.Done;
        }

        /// <summary>Cadencia siguiente del ciclo 15 → 30 → 60 → 15.</summary>
        public static int Next(int minutes)
        {
            int i = Array.IndexOf(TransitRadioState.Cadences, minutes);
            return TransitRadioState.Cadences[(i + 1) % TransitRadioState.Cadences.Length];
        }
    }
}
