using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Plants
{
    public enum ReformOrderStatus
    {
        Unknown = 0,
        Done = 1,
        Locked = 2,
        NotReached = 3,
        InsufficientResources = 4,
        Invalid = 5,
        InProgress = 6,
        Completed = 7,
    }

    /// <summary>
    /// Reforma del siguiente hito de una planta (0.0.21): paga su coste y para las líneas de la
    /// planta los minutos de obra. Los hitos se reforman en orden.
    /// </summary>
    public sealed class PlantReformCommand : ISimCommand
    {
        public PlantReformCommand(string plantOrLineId)
        {
            PlantId = Guard.NotNullOrWhiteSpace(plantOrLineId, nameof(plantOrLineId));
        }

        /// <summary>Planta ("plant.press") o su tipo de línea ("line.press").</summary>
        public string PlantId { get; }

        public string Name => "REFORMA DE PLANTA";

        public ReformOrderStatus Status { get; private set; } = ReformOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            Status = Check(context, PlantId, true);
            if (Status != ReformOrderStatus.Done) return;
            PlantState plants = context.Services.Get<PlantState>();
            PlantRecord record;
            plants.TryGet(PlantId, out record);
            PlantMilestone milestone = record.PendingMilestone;
            if (!LineOrders.Pay(context, milestone.Cost, "REFORMA " + milestone.Name))
            {
                Status = ReformOrderStatus.InsufficientResources;
                return;
            }

            plants.BeginReform(record, milestone, context);
            if (record.InReform)
            {
                context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, record.Definition.Name + ": REFORMA " + milestone.Name + " INICIADA. LÍNEAS "
                    + record.Line.Abbreviation + " PARADAS " + PlantState.Num(milestone.Minutes) + " MIN. CONSUMO: " + LineOrders.Describe(context, milestone.Cost));
            }
        }

        /// <summary>
        /// Comprueba la orden sin ejecutarla (la presentación la usa para habilitar el botón). Con
        /// <paramref name="report"/> informa por radio del motivo de la denegación.
        /// </summary>
        public static ReformOrderStatus Check(SimulationContext context, string plantId, bool report)
        {
            PlantState plants;
            PlantRecord record;
            if (!context.Services.TryGet(out plants) || !plants.TryGet(plantId, out record))
            {
                if (report) Deny(context, "PLANTA DESCONOCIDA " + (plantId ?? "?").ToUpperInvariant());
                return ReformOrderStatus.Invalid;
            }

            if (!LineOrders.IsUnlocked(context, record.Line.RequiredUnlock))
            {
                if (report) Deny(context, record.Definition.Name + ". PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO");
                return ReformOrderStatus.Locked;
            }

            PlantMilestone milestone = record.PendingMilestone;
            if (milestone == null)
            {
                if (report) Deny(context, record.Definition.Name + ". TODAS LAS REFORMAS CONCLUIDAS");
                return ReformOrderStatus.Completed;
            }

            if (record.InReform)
            {
                if (report) Deny(context, record.Definition.Name + ". REFORMA " + record.Reforming.Name + " EN CURSO");
                return ReformOrderStatus.InProgress;
            }

            if (record.Level < milestone.Level)
            {
                if (report) Deny(context, record.Definition.Name + " EN NIVEL " + PlantState.Num(record.Level) + ". LA REFORMA " + milestone.Name + " REQUIERE NIVEL " + PlantState.Num(milestone.Level));
                return ReformOrderStatus.NotReached;
            }

            if (!report && !context.Services.Get<EconomyState>().Base.CanAfford(milestone.Cost)) return ReformOrderStatus.InsufficientResources;
            return ReformOrderStatus.Done;
        }

        private static void Deny(SimulationContext context, string why)
        {
            context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, "REFORMA DENEGADA: " + why);
        }
    }
}
