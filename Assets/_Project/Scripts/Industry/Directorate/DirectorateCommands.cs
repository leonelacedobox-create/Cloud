using System;
using Retaguardia.Core.Commands;
using Retaguardia.Data.Definitions;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Directorate
{
    /// <summary>
    /// Delega o retira una competencia de la dirección de producción (0.0.25). Al retirar el
    /// equilibrio, las líneas quedan sin tope; al retirar las obras, el acopio en curso se anula y
    /// las líneas paradas por él vuelven a la marcha.
    /// </summary>
    public sealed class SetDelegationCommand : ISimCommand
    {
        public SetDelegationCommand(Delegation delegation, bool enabled)
        {
            Delegation = delegation;
            Enabled = enabled;
        }

        public Delegation Delegation { get; }

        public bool Enabled { get; }

        public string Name => "DELEGACIÓN EN LA DIRECCIÓN DE PRODUCCIÓN";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DirectorateState state;
            LineState lines;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out lines) || (int)Delegation < 0 || (int)Delegation > 2)
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!DirectorateState.IsActive(context))
            {
                Status = LineOrderStatus.Locked;
                context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, "DELEGACIÓN DENEGADA: DIRECCIÓN DE PRODUCCIÓN PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO");
                return;
            }

            if (state.IsDelegated(Delegation) == Enabled)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            state.SetDelegated(Delegation, Enabled);
            string name = DirectorateOperations.DelegationName(Delegation);
            string text = Enabled ? "EL MANDO DELEGA " + name + " EN LA DIRECCIÓN DE PRODUCCIÓN" : "EL MANDO RETIRA LA DELEGACIÓN DE " + name;
            if (!Enabled && Delegation == Delegation.Balance)
            {
                int released = DirectorateOperations.ReleaseTargets(state, lines);
                if (released > 0) text += ". TOPES DE EQUILIBRIO RETIRADOS EN " + released + (released == 1 ? " LÍNEA" : " LÍNEAS");
            }

            state.Note(DirectorateEntryKind.Delegation, text);
            context.Log.Routine(LogChannel.Command, DirectorateState.Callsign, text);
            if (!Enabled && Delegation == Delegation.Works && state.AcopioActive)
            {
                state.AcopiosAbandoned++;
                DirectorateOperations.EndAcopio(context, state, lines, "ACOPIO ANULADO AL RETIRAR LAS OBRAS: " + state.AcopioText + ". LÍNEAS EN MARCHA");
            }

            if (!Enabled && Delegation == Delegation.Works && state.HasCommission)
            {
                state.ClearCommission();
                state.Note(DirectorateEntryKind.Commission, "ENCARGO DE OBRA ANULADO AL RETIRAR LAS OBRAS");
            }

            Status = LineOrderStatus.Done;
        }
    }

    /// <summary>Horas de cobertura base de los topes de equilibrio (1, 2, 4 u 8).</summary>
    public sealed class SetCoverageCommand : ISimCommand
    {
        public SetCoverageCommand(double hours)
        {
            Hours = hours;
        }

        public double Hours { get; }

        public string Name => "COBERTURA DE EQUILIBRIO";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DirectorateState state;
            if (!context.Services.TryGet(out state) || Array.IndexOf(DirectorateState.CoverageSteps, Hours) < 0)
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!DirectorateState.IsActive(context))
            {
                Status = LineOrderStatus.Locked;
                return;
            }

            if (state.CoverageHours.Equals(Hours))
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            state.CoverageHours = Hours;
            state.Revision++;
            string text = "COBERTURA DE LOS TOPES DE EQUILIBRIO FIJADA EN " + DirectorateOperations.Hours(Hours) + " DE CONSUMO";
            state.Note(DirectorateEntryKind.Delegation, text);
            context.Log.Routine(LogChannel.Command, DirectorateState.Callsign, text);
            Status = LineOrderStatus.Done;
        }
    }

    /// <summary>Anula el acopio en curso: las líneas paradas por él vuelven a la marcha.</summary>
    public sealed class CancelAcopioCommand : ISimCommand
    {
        public string Name => "ANULAR ACOPIO";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DirectorateState state;
            LineState lines;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out lines))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!state.AcopioActive)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            state.AcopiosAbandoned++;
            DirectorateOperations.EndAcopio(context, state, lines, "ACOPIO ANULADO POR ORDEN DEL MANDO: " + state.AcopioText + ". LÍNEAS EN MARCHA");
            Status = LineOrderStatus.Done;
        }
    }

    /// <summary>
    /// Encarga a la dirección de producción una línea nueva (0.0.25). Con las obras delegadas, la
    /// dirección la levanta en cuanto hay material, antes que sus obras propias: si falta, abre el
    /// acopio (plazo de hasta 12 h) y, si la red no soporta la línea, levanta antes su grupo
    /// electrógeno. Un encargo nuevo sustituye al pendiente.
    /// </summary>
    public sealed class CommissionBuildCommand : ISimCommand
    {
        public CommissionBuildCommand(string typeId, string recipeId = null)
        {
            TypeId = typeId;
            RecipeId = recipeId;
        }

        public string TypeId { get; }

        /// <summary>Utillaje (null: el de serie del tipo).</summary>
        public string RecipeId { get; }

        public string Name => "ENCARGO DE OBRA A LA DIRECCIÓN";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DirectorateState state;
            LineState lines;
            LineDefinition def;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out lines) || TypeId == null || !lines.Definitions.TryGet(TypeId, out def))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            RecipeDefinition recipe = null;
            if (RecipeId != null && (!lines.Recipes.TryGet(RecipeId, out recipe) || recipe.Station != def.Station))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            string refusal = !DirectorateState.IsActive(context) ? "DIRECCIÓN DE PRODUCCIÓN PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO"
                : !state.IsDelegated(Delegation.Works) ? "LAS OBRAS NO ESTÁN DELEGADAS EN LA DIRECCIÓN"
                : !LineOrders.IsUnlocked(context, def.RequiredUnlock) ? def.Name + " PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO"
                : recipe != null && !LineOrders.IsAvailable(context, recipe) ? "UTILLAJE " + recipe.Name + " NO DISPONIBLE"
                : null;
            if (refusal != null)
            {
                Status = LineOrderStatus.Locked;
                context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, "ENCARGO DENEGADO: " + refusal);
                return;
            }

            if (lines.CountOf(def.Id) >= def.MaxInstances)
            {
                Status = LineOrderStatus.LimitReached;
                context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, "ENCARGO DENEGADO: NAVE DE " + def.Name + " COMPLETA");
                return;
            }

            if (state.CommissionType == def.Id && state.CommissionRecipe == RecipeId)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            if (state.AcopioCommission)
            {
                state.AcopiosAbandoned++;
                DirectorateOperations.EndAcopio(context, state, lines, "ACOPIO ANULADO: ENCARGO SUSTITUIDO (" + state.AcopioText + "). LÍNEAS EN MARCHA");
            }

            state.SetCommission(def.Id, RecipeId);
            string text = "EL MANDO ENCARGA A LA DIRECCIÓN: " + DirectorateState.CommissionText(def, recipe);
            state.Note(DirectorateEntryKind.Commission, text);
            context.Log.Routine(LogChannel.Command, DirectorateState.Callsign, text);
            Status = LineOrderStatus.Done;
        }
    }

    /// <summary>Retira el encargo de obra pendiente (y su acopio, si lo hay).</summary>
    public sealed class CancelCommissionCommand : ISimCommand
    {
        public string Name => "RETIRAR ENCARGO DE OBRA";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DirectorateState state;
            LineState lines;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out lines))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!state.HasCommission)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            if (state.AcopioCommission)
            {
                state.AcopiosAbandoned++;
                DirectorateOperations.EndAcopio(context, state, lines, "ACOPIO ANULADO: ENCARGO RETIRADO POR EL MANDO (" + state.AcopioText + "). LÍNEAS EN MARCHA");
            }

            string type = state.CommissionType;
            state.ClearCommission();
            string text = "EL MANDO RETIRA EL ENCARGO DE OBRA (" + type + ")";
            LineDefinition def;
            if (lines.Definitions.TryGet(type, out def)) text = "EL MANDO RETIRA EL ENCARGO: CONSTRUIR " + def.Name;
            state.Note(DirectorateEntryKind.Commission, text);
            context.Log.Routine(LogChannel.Command, DirectorateState.Callsign, text);
            Status = LineOrderStatus.Done;
        }
    }
}
