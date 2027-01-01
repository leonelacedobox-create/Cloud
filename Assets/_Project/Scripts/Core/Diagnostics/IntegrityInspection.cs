using System;
using System.Collections.Generic;
using System.Globalization;

namespace Retaguardia.Core.Diagnostics
{
    /// <summary>
    /// Inspección de integridad del estado de la campaña (0.0.89, C# puro): recorre los servicios que la admiten
    /// (<see cref="IIntegrityParticipant"/>), cuenta las comprobaciones y guarda las faltas con su ámbito. Detecta lo que
    /// rompe una economía: valores no finitos (NaN, infinito), cantidades negativas, existencias por encima de su
    /// capacidad y carga en ruta que no cuadra con su libro de custodia. No modifica nada, y una inspección limpia no asigna
    /// memoria: los rótulos (<see cref="IntegrityLabel"/>) solo se componen en texto al anotar una falta.
    /// </summary>
    public sealed class IntegrityInspection
    {
        /// <summary>Faltas que se guardan con detalle; el resto solo se cuenta.</summary>
        public const int MaxFindings = 32;

        /// <summary>Holgura de las comparaciones de cantidades.</summary>
        public const double Tolerance = 1e-6;

        private readonly List<string> _findings = new List<string>();
        private readonly Dictionary<string, int> _byScope = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Ámbito en curso (la clave del participante que se inspecciona).</summary>
        public string Scope { get; set; } = string.Empty;

        public int Checks { get; private set; }

        public int Faults { get; private set; }

        public int Participants { get; private set; }

        public bool Clean => Faults == 0;

        /// <summary>Faltas con detalle, "ámbito: qué detalle", hasta <see cref="MaxFindings"/>.</summary>
        public IReadOnlyList<string> Findings => _findings;

        /// <summary>Faltas por ámbito.</summary>
        public IReadOnlyDictionary<string, int> FaultsByScope => _byScope;

        /// <summary>Inspección nueva de los servicios registrados que la admiten.</summary>
        public static IntegrityInspection Run(IReadOnlyList<object> services)
        {
            var inspection = new IntegrityInspection();
            inspection.Inspect(services);
            return inspection;
        }

        /// <summary>Vacía la inspección para reutilizarla.</summary>
        public void Reset()
        {
            _findings.Clear();
            _byScope.Clear();
            Scope = string.Empty;
            Checks = 0;
            Faults = 0;
            Participants = 0;
        }

        /// <summary>
        /// Vacía e inspecciona los servicios que la admiten, en su orden. Un participante que falla al inspeccionarse es una
        /// falta de su ámbito, y la inspección sigue con el siguiente.
        /// </summary>
        public void Inspect(IReadOnlyList<object> services)
        {
            Reset();
            for (int i = 0; services != null && i < services.Count; i++)
            {
                if (!(services[i] is IIntegrityParticipant p)) continue;
                Participants++;
                Scope = p.IntegrityKey ?? p.GetType().Name;
                try
                {
                    p.Inspect(this);
                }
                catch (Exception ex)
                {
                    Fault("INSPECCIÓN INTERRUMPIDA", ex.GetType().Name + ": " + ex.Message);
                }
            }

            Scope = string.Empty;
        }

        /// <summary>El valor es un número finito.</summary>
        public bool Finite(in IntegrityLabel what, double value)
        {
            Checks++;
            if (!double.IsNaN(value) && !double.IsInfinity(value)) return true;
            Fault(what, "NO FINITO (" + Text(value) + ")");
            return false;
        }

        /// <summary>El valor es finito y no negativo.</summary>
        public bool NonNegative(in IntegrityLabel what, double value)
        {
            if (!Finite(what, value)) return false;
            Checks++;
            if (value >= -Tolerance) return true;
            Fault(what, "NEGATIVO (" + Text(value) + ")");
            return false;
        }

        /// <summary>El valor es finito y estrictamente positivo (líneas de carga, cantidades que existen).</summary>
        public bool Positive(in IntegrityLabel what, double value)
        {
            if (!Finite(what, value)) return false;
            Checks++;
            if (value > 0) return true;
            Fault(what, "NO POSITIVO (" + Text(value) + ")");
            return false;
        }

        /// <summary>El valor es finito y está en [min, max] (un máximo infinito no limita).</summary>
        public bool Within(in IntegrityLabel what, double value, double min, double max)
        {
            if (!Finite(what, value)) return false;
            Checks++;
            if (value >= min - Tolerance && (double.IsPositiveInfinity(max) || value <= max + Tolerance * Math.Max(1, Math.Abs(max)))) return true;
            Fault(what, "FUERA DE RANGO (" + Text(value) + " EN " + Text(min) + "–" + Text(max) + ")");
            return false;
        }

        /// <summary>Dos cantidades que deben cuadrar (libro de custodia, sumas de control).</summary>
        public bool Balanced(in IntegrityLabel what, double expected, double actual)
        {
            if (!Finite(what, expected) || !Finite(what, actual)) return false;
            Checks++;
            if (Math.Abs(expected - actual) <= Tolerance * Math.Max(1, Math.Abs(expected))) return true;
            Fault(what, "NO CUADRA (" + Text(expected) + " FRENTE A " + Text(actual) + ")");
            return false;
        }

        /// <summary>Condición general del estado; el detalle debe ser un texto fijo.</summary>
        public bool That(in IntegrityLabel what, bool condition, string detail = null)
        {
            Checks++;
            if (condition) return true;
            Fault(what, string.IsNullOrEmpty(detail) ? "INCUMPLIDO" : detail);
            return false;
        }

        /// <summary>Anota una falta en el ámbito en curso.</summary>
        public void Fault(in IntegrityLabel what, string detail)
        {
            Faults++;
            string scope = Scope ?? string.Empty;
            _byScope.TryGetValue(scope, out int n);
            _byScope[scope] = n + 1;
            if (_findings.Count < MaxFindings) _findings.Add((scope.Length > 0 ? scope + ": " : string.Empty) + what.ToString() + " " + detail);
        }

        public static string Text(double value)
        {
            if (double.IsNaN(value)) return "NAN";
            if (double.IsPositiveInfinity(value)) return "+INF";
            if (double.IsNegativeInfinity(value)) return "-INF";
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }
    }
}
