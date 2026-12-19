using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    public enum ConditionKind
    {
        /// <summary>Existencias actuales en Base Central de un artículo.</summary>
        Amount = 0,

        /// <summary>Total histórico ingresado en Base Central de un artículo.</summary>
        Received = 1,

        /// <summary>Contador de campaña.</summary>
        Counter = 2,

        /// <summary>Día de campaña (D+n).</summary>
        Day = 3,

        /// <summary>Nivel de una mejora.</summary>
        UpgradeLevel = 4,

        /// <summary>Otra autorización concedida.</summary>
        Unlock = 5,
    }

    /// <summary>Condición de autorización: "clave ≥ umbral" de un tipo concreto.</summary>
    public sealed class Condition
    {
        public ConditionKind Kind { get; internal set; }

        public string Key { get; internal set; }

        public double AtLeast { get; internal set; }

        public string Describe()
        {
            string n = AtLeast.ToString("0.##", CultureInfo.InvariantCulture);
            switch (Kind)
            {
                case ConditionKind.Amount: return Key + " EN BASE >= " + n;
                case ConditionKind.Received: return Key + " RECIBIDO >= " + n;
                case ConditionKind.Counter: return Key + " >= " + n;
                case ConditionKind.Day: return "D+" + n;
                case ConditionKind.UpgradeLevel: return Key + " NIVEL " + n;
                default: return "AUTORIZACIÓN " + Key;
            }
        }
    }

    public enum UnlockKind
    {
        Feature = 0,
        Upgrade = 1,
        Recipe = 2,
        Vehicle = 3,
        Sector = 4,
        Order = 5,
    }

    /// <summary>Autorización del Alto Mando: se concede cuando se cumplen todas sus condiciones.</summary>
    public sealed class UnlockDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public UnlockKind Kind { get; internal set; }

        public IReadOnlyList<Condition> Conditions { get; internal set; }

        /// <summary>Texto del parte de radio al concederse.</summary>
        public string Message { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }
}
