using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Precedencia de un aviso de la bandeja (0.0.77): ordena la lista y decide si la barra superior lo destaca.</summary>
    public enum NoticeLevel
    {
        /// <summary>Novedad para conocimiento del mando.</summary>
        Routine = 0,

        /// <summary>Pide una decisión cuando convenga.</summary>
        Priority = 1,

        /// <summary>Pide una decisión con plazo: la barra superior lo destaca hasta leerlo.</summary>
        Immediate = 2,
    }

    /// <summary>
    /// Fuentes de la bandeja de avisos. Cada clase de notices.json nombra una; la consola sabe leerla del estado de la
    /// partida (sondas que se mantienen mientras dura la condición) o del bus de eventos (novedades que se agrupan).
    /// </summary>
    public static class NoticeSources
    {
        public const string Unlock = "unlock";
        public const string UpgradeDone = "upgrade.done";
        public const string UpgradeReady = "upgrade.ready";
        public const string StorageFull = "storage.full";
        public const string Waste = "waste";
        public const string ResearchClosed = "research.closed";
        public const string ResearchIdle = "research.idle";
        public const string IncidentOpen = "incident.open";
        public const string ContractOffer = "contract.offer";
        public const string ContractDue = "contract.due";
        public const string HonourProposal = "honour.proposal";
        public const string RegroupAdvised = "regroup.advised";

        /// <summary>La última inspección horaria de integridad (0.0.89) encontró faltas en el estado de la campaña.</summary>
        public const string IntegrityFault = "integrity.fault";

        /// <summary>Todas las fuentes, en el orden en que la consola las sondea.</summary>
        public static readonly string[] All =
        {
            Unlock, UpgradeDone, UpgradeReady, StorageFull, Waste, ResearchClosed, ResearchIdle, IncidentOpen, ContractOffer,
            ContractDue, HonourProposal, RegroupAdvised, IntegrityFault,
        };

        /// <summary>Fuentes de estado: el aviso sigue EN CURSO mientras dure la condición y queda RESUELTO al cesar.</summary>
        public static bool IsHeld(string source) =>
            source == UpgradeReady || source == StorageFull || source == ResearchIdle || source == IncidentOpen || source == ContractOffer
            || source == ContractDue || source == HonourProposal || source == RegroupAdvised || source == IntegrityFault;

        /// <summary>Fuentes con cantidad que se acumula en un mismo aviso dentro de la ventana de agrupación.</summary>
        public static bool IsAccumulated(string source) => source == Waste;

        public static bool IsKnown(string source) => Array.IndexOf(All, source) >= 0;
    }

    /// <summary>Una clase de aviso de notices.json (0.0.77).</summary>
    public sealed class NoticeDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        /// <summary>Rótulo de la clase en la lista ("AUTORIZACIÓN", "OBRA").</summary>
        public string Name { get; set; } = string.Empty;

        public int Order { get; set; }

        /// <summary>Fuente (<see cref="NoticeSources"/>).</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>Clave de pestaña (industry, logistics...) a la que lleva VER; vacía para la pestaña MANDO.</summary>
        public string Tab { get; set; } = string.Empty;

        public NoticeLevel Level { get; set; }

        /// <summary>Plantilla del titular: {name}, {detail}, {n}, {amount}, {unit}, {when}, {left}.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Lo que se espera del mando (barra de detalle).</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>Minutos de campaña en que una novedad repetida del mismo asunto se suma al aviso abierto (0: nunca).</summary>
        public int Coalesce { get; set; }

        /// <summary>Para contract.due: horas de campaña que faltan al plazo para avisar.</summary>
        public int Lead { get; set; }

        /// <summary>Mientras está sin leer, la barra superior lo destaca.</summary>
        public bool Urgent => Level == NoticeLevel.Immediate;

        /// <summary>Posición en el catálogo.</summary>
        public int Index { get; internal set; }
    }

    /// <summary>Clases de aviso resueltas por fuente (0.0.77).</summary>
    public sealed class NoticeCatalog
    {
        private readonly Dictionary<string, NoticeDefinition> _bySource = new Dictionary<string, NoticeDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, NoticeDefinition> _byId = new Dictionary<string, NoticeDefinition>(StringComparer.Ordinal);

        public NoticeCatalog(IReadOnlyList<NoticeDefinition> kinds)
        {
            Kinds = kinds ?? Array.Empty<NoticeDefinition>();
            for (int i = 0; i < Kinds.Count; i++)
            {
                Kinds[i].Index = i;
                _byId[Kinds[i].Id] = Kinds[i];
                if (!_bySource.ContainsKey(Kinds[i].Source)) _bySource[Kinds[i].Source] = Kinds[i];
            }
        }

        public static NoticeCatalog Empty { get; } = new NoticeCatalog(null);

        public IReadOnlyList<NoticeDefinition> Kinds { get; }

        public int Count => Kinds.Count;

        public bool IsEmpty => Kinds.Count == 0;

        /// <summary>La clase de una fuente; null si notices.json no la declara (la fuente no avisa).</summary>
        public NoticeDefinition OfSource(string source) => source != null && _bySource.TryGetValue(source, out NoticeDefinition d) ? d : null;

        public bool TryGet(string id, out NoticeDefinition kind) => _byId.TryGetValue(id ?? string.Empty, out kind);
    }
}
