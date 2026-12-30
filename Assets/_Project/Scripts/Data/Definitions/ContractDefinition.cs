using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de contracts.json (0.0.69).</summary>
    public enum ContractKind
    {
        /// <summary>Enlace del Alto Mando: pliego diario, plazas, crédito y su efecto sobre ofertas y recompensas.</summary>
        Office = 0,

        /// <summary>Contrato que el Alto Mando puede ofrecer en el pliego.</summary>
        Contract = 1,
    }

    /// <summary>Qué exige un contrato.</summary>
    public enum ContractGoal
    {
        /// <summary>Que un contador de campaña suba al menos la cantidad antes del plazo.</summary>
        Reach = 0,

        /// <summary>Que un contador de campaña no suba más de la cantidad hasta el plazo; se cumple al vencer.</summary>
        Limit = 1,

        /// <summary>Entregar la cantidad de un ítem de Base Central antes del plazo (órdenes de entrega, parciales).</summary>
        Deliver = 2,
    }

    /// <summary>Área a la que sirve un contrato, la misma del cuadro de mando doctrinal.</summary>
    public enum ContractBranch
    {
        Industry = 0,
        Logistics = 1,
        Front = 2,
        Rear = 3,
    }

    /// <summary>
    /// Entrada de contracts.json (0.0.69): el Enlace del Alto Mando (jornada del primer pliego, minuto del pliego,
    /// ofertas por pliego y las que suma el crédito, plazas de contrato en curso, crédito inicial y su efecto sobre la
    /// recompensa) o un contrato (objetivo, cantidad y su crecimiento por jornada, plazo, autorización, recompensa en
    /// Base Central, crédito que da y que quita, medidas temporales al cumplir y al incumplir, enfriamiento).
    /// </summary>
    public sealed class ContractDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public ContractKind Kind { get; internal set; }

        public string Name { get; internal set; }

        public string Abbr { get; internal set; } = string.Empty;

        public ContractBranch Branch { get; internal set; }

        public ContractGoal Goal { get; internal set; }

        /// <summary>Contador de campaña que se mide (Reach y Limit).</summary>
        public string Counter { get; internal set; } = string.Empty;

        /// <summary>Ítem que se entrega (Deliver); <see cref="ItemId.None"/> en los demás.</summary>
        public ItemId Item { get; internal set; } = ItemId.None;

        /// <summary>Rótulo de la cantidad ("CARTUCHOS FABRICADOS").</summary>
        public string Label { get; internal set; } = string.Empty;

        /// <summary>Cantidad en la jornada 1 (Limit: lo más que puede subir el contador; 0 si no puede subir).</summary>
        public double Amount { get; internal set; }

        /// <summary>Crecimiento de la cantidad por jornada de campaña tras la primera (fracción).</summary>
        public double Growth { get; internal set; }

        /// <summary>Tope del crecimiento (factor sobre la cantidad base).</summary>
        public double MaxScale { get; internal set; } = 1;

        /// <summary>Plazo en horas desde la aceptación.</summary>
        public int Hours { get; internal set; }

        public string Unlock { get; internal set; } = string.Empty;

        /// <summary>Primera jornada en que puede ofrecerse.</summary>
        public int MinDay { get; internal set; }

        /// <summary>Peso en el sorteo del pliego.</summary>
        public double Weight { get; internal set; } = 1;

        /// <summary>Recompensa en Base Central al cumplirse, antes del factor de crédito.</summary>
        public ItemBundle Reward { get; internal set; } = ItemBundle.Empty;

        /// <summary>Crédito ante el Alto Mando que suma al cumplirse.</summary>
        public int Credit { get; internal set; }

        /// <summary>Crédito que resta al incumplirse o al renunciar.</summary>
        public int Penalty { get; internal set; }

        /// <summary>Medidas temporales al cumplirse (fuente hcc:&lt;id&gt;).</summary>
        public IReadOnlyList<StatModifier> Effects { get; internal set; } = new StatModifier[0];

        public int EffectHours { get; internal set; }

        public string Legend { get; internal set; } = string.Empty;

        /// <summary>Medidas temporales al incumplirse (fuente hcc:&lt;id&gt;:fail).</summary>
        public IReadOnlyList<StatModifier> FailEffects { get; internal set; } = new StatModifier[0];

        public int FailHours { get; internal set; }

        public string FailLegend { get; internal set; } = string.Empty;

        /// <summary>Horas sin volver a ofrecerse tras cerrarse.</summary>
        public int Cooldown { get; internal set; }

        // ---------------------------------------------------------------- Enlace

        /// <summary>Jornada del primer pliego.</summary>
        public int StartDay { get; internal set; }

        /// <summary>Minuto del día del pliego.</summary>
        public int PliegoMinute { get; internal set; }

        /// <summary>Ofertas por pliego con el crédito por debajo del primer escalón.</summary>
        public int Offers { get; internal set; }

        /// <summary>Contratos en curso a la vez.</summary>
        public int Slots { get; internal set; }

        /// <summary>Crédito inicial de la primera campaña.</summary>
        public int StartCredit { get; internal set; }

        /// <summary>Escalones de crédito: cada uno alcanzado suma una oferta al pliego.</summary>
        public IReadOnlyList<int> CreditSteps { get; internal set; } = new int[0];

        /// <summary>Crédito a partir del cual la recompensa crece.</summary>
        public int Pivot { get; internal set; }

        /// <summary>Recompensa adicional por punto de crédito sobre el pivote.</summary>
        public double RewardPerCredit { get; internal set; }

        /// <summary>Tope del factor de recompensa.</summary>
        public double MaxReward { get; internal set; } = 1;

        public int Order { get; internal set; }

        public string Description { get; internal set; } = string.Empty;
    }
}
