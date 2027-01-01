using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Modifiers;

namespace Retaguardia.Simulation.Integrity
{
    /// <summary>
    /// Vigilancia de integridad de la campaña (0.0.89, C# puro): inspección horaria de todos los servicios que la admiten
    /// (existencias, contadores, carga en ruta y su custodia, parque, guarniciones, sectores, modificadores). Solo lee: no
    /// corrige, no se guarda ni entra en la huella de estado, y deja constancia de la última inspección y de la primera falta.
    /// </summary>
    public sealed class IntegrityState
    {
        /// <summary>Minutos de campaña entre inspecciones.</summary>
        public const int IntervalMinutes = 60;

        private readonly ModifierRegistry _modifiers;
        private readonly List<object> _scope = new List<object>();
        private readonly IntegrityInspection _inspection = new IntegrityInspection();

        public IntegrityState(ModifierRegistry modifiers)
        {
            _modifiers = modifiers;
        }

        /// <summary>Última inspección (null antes de la primera); se reutiliza en la siguiente.</summary>
        public IntegrityInspection Last { get; private set; }

        public long LastAt { get; private set; } = -1;

        public int Runs { get; private set; }

        /// <summary>Inspecciones con alguna falta.</summary>
        public int FaultyRuns { get; private set; }

        public long TotalFaults { get; private set; }

        public long TotalChecks { get; private set; }

        /// <summary>Primera falta registrada en la sesión, con su minuto, o vacío.</summary>
        public string FirstFault { get; private set; } = string.Empty;

        public long FirstFaultAt { get; private set; } = -1;

        public bool Clean => FaultyRuns == 0;

        public bool Due(long minute) => minute > 0 && minute % IntervalMinutes == 0 && minute != LastAt;

        /// <summary>Inspecciona los servicios y el registro de modificadores; devuelve la inspección.</summary>
        public IntegrityInspection Run(IReadOnlyList<object> services, long minute)
        {
            _scope.Clear();
            for (int i = 0; services != null && i < services.Count; i++) _scope.Add(services[i]);
            if (_modifiers != null && !_scope.Contains(_modifiers)) _scope.Add(_modifiers);
            IntegrityInspection inspection = _inspection;
            inspection.Inspect(_scope);
            _scope.Clear();
            Last = inspection;
            LastAt = minute;
            Runs++;
            TotalChecks += inspection.Checks;
            if (inspection.Faults > 0)
            {
                FaultyRuns++;
                TotalFaults += inspection.Faults;
                if (FirstFaultAt < 0)
                {
                    FirstFaultAt = minute;
                    FirstFault = inspection.Findings.Count > 0 ? inspection.Findings[0] : string.Empty;
                }
            }

            return inspection;
        }
    }
}
