using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de objetivo de un paso de instruction.json (0.0.76).</summary>
    public enum InstructionGoalKind
    {
        /// <summary>Un indicador del registro (counter:, stock:, clave fija) alcanza su cifra.</summary>
        Gauge = 0,

        /// <summary>Una autorización queda concedida.</summary>
        Unlock = 1,

        /// <summary>El mando hace algo en la consola: elegir un parte, abrir una pestaña, guardar...</summary>
        Console = 2,
    }

    /// <summary>Cómo cuenta un objetivo de indicador.</summary>
    public enum InstructionGoalMode
    {
        /// <summary>El valor del indicador llega a la cifra, se partiera de donde se partiera.</summary>
        AtLeast = 0,

        /// <summary>El indicador sube la cifra desde que empezó el paso.</summary>
        Rise = 1,
    }

    /// <summary>Hechos de consola que la instrucción observa. Los anota el puesto de mando; ninguno entra en la simulación.</summary>
    public enum InstructionFact
    {
        /// <summary>Un parte elegido en la consola de radio.</summary>
        RadioSelect = 0,

        /// <summary>La campaña detenida (PAUSA).</summary>
        Pause = 1,

        /// <summary>La campaña reanudada a una cadencia; con argumento, la cadencia (X2, X4).</summary>
        Cadence = 2,

        /// <summary>Una pestaña a la vista; el argumento es su clave (industry, logistics...).</summary>
        Tab = 3,

        /// <summary>La ayuda abierta.</summary>
        HelpOpen = 4,

        /// <summary>Una remisión VÉASE seguida en la ayuda.</summary>
        HelpFollow = 5,

        /// <summary>Una serie llevada a la gráfica de TENDENCIAS.</summary>
        TrendSelect = 6,

        /// <summary>Un parte anotado en el libro de guardia.</summary>
        BookNote = 7,

        /// <summary>La campaña guardada a mano.</summary>
        Save = 8,

        /// <summary>Los AJUSTES DE MANDO abiertos.</summary>
        Settings = 9,

        /// <summary>Las alertas acusadas.</summary>
        Acknowledge = 10,
    }

    /// <summary>Un objetivo verificable de un paso.</summary>
    public sealed class InstructionGoal
    {
        public InstructionGoalKind Kind { get; set; }

        /// <summary>Rótulo del objetivo en el panel (CHATARRA EN BASE CENTRAL).</summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>Indicador: clave del registro de indicadores.</summary>
        public string Gauge { get; set; } = string.Empty;

        public InstructionGoalMode Mode { get; set; }

        /// <summary>Indicador: la cifra a alcanzar o a subir, en unidades del indicador.</summary>
        public double Target { get; set; }

        /// <summary>Indicador: unidad que acompaña a la cifra (KG, CAJAS); vacía para cuentas.</summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>Indicador: decimales de la cifra en el panel.</summary>
        public int Decimals { get; set; }

        /// <summary>Autorización: su identificador.</summary>
        public string Unlock { get; set; } = string.Empty;

        /// <summary>Consola: el hecho observado.</summary>
        public InstructionFact Fact { get; set; }

        /// <summary>Consola: argumento del hecho (clave de la pestaña, cadencia); vacío vale cualquiera.</summary>
        public string Argument { get; set; } = string.Empty;
    }

    /// <summary>Un paso de la instrucción inicial (0.0.76): qué ordena, dónde, por qué y cómo se comprueba.</summary>
    public sealed class InstructionDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        /// <summary>Rótulo del paso (RECOLECCIÓN DE CHATARRA).</summary>
        public string Name { get; set; } = string.Empty;

        public int Order { get; set; }

        /// <summary>La orden al mando, en imperativo.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>Para qué sirve lo que se ordena (opcional).</summary>
        public string Purpose { get; set; } = string.Empty;

        /// <summary>Pestaña donde se cumple (clave de set.key.tab.*); vacía si es la consola de radio o la barra superior.</summary>
        public string Tab { get; set; } = string.Empty;

        /// <summary>Términos del glosario que el paso enseña.</summary>
        public string[] Terms { get; set; } = Array.Empty<string>();

        public InstructionGoal[] Goals { get; set; } = Array.Empty<InstructionGoal>();

        /// <summary>Posición del paso en la instrucción (la fija <see cref="InstructionCatalog"/>).</summary>
        public int Index { get; internal set; }
    }

    /// <summary>Los pasos de la instrucción inicial, en su orden.</summary>
    public sealed class InstructionCatalog
    {
        private readonly Dictionary<string, InstructionDefinition> _byId = new Dictionary<string, InstructionDefinition>(StringComparer.Ordinal);

        public InstructionCatalog(IReadOnlyList<InstructionDefinition> steps)
        {
            Steps = steps ?? Array.Empty<InstructionDefinition>();
            for (int i = 0; i < Steps.Count; i++)
            {
                Steps[i].Index = i;
                _byId[Steps[i].Id] = Steps[i];
            }
        }

        public static InstructionCatalog Empty { get; } = new InstructionCatalog(null);

        public IReadOnlyList<InstructionDefinition> Steps { get; }

        public int Count => Steps.Count;

        public bool IsEmpty => Steps.Count == 0;

        public bool TryGet(string id, out InstructionDefinition step) => _byId.TryGetValue(id ?? string.Empty, out step);

        public InstructionDefinition Get(string id) => TryGet(id, out InstructionDefinition s) ? s : null;

        /// <summary>Objetivos de todos los pasos.</summary>
        public int GoalCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Steps.Count; i++) n += Steps[i].Goals.Length;
                return n;
            }
        }
    }
}
