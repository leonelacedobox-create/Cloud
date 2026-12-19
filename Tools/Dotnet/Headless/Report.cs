using System;
using System.Collections.Generic;

namespace Retaguardia.Headless
{
    /// <summary>Lista de verificaciones con veredicto CONFORME/FALLO y código de salida.</summary>
    internal sealed class Report
    {
        private readonly List<KeyValuePair<string, bool>> _checks = new List<KeyValuePair<string, bool>>();

        public void Check(string name, bool passed)
        {
            _checks.Add(new KeyValuePair<string, bool>(name, passed));
        }

        public int Print()
        {
            Console.WriteLine();
            Console.WriteLine("-- VERIFICACIONES --");
            int failed = 0;
            foreach (KeyValuePair<string, bool> check in _checks)
            {
                Console.WriteLine("   [" + (check.Value ? "CONFORME" : "FALLO   ") + "] " + check.Key);
                if (!check.Value)
                {
                    failed++;
                }
            }

            Console.WriteLine();
            Console.WriteLine(failed == 0
                ? "RESULTADO: " + _checks.Count + "/" + _checks.Count + " CONFORMES."
                : "RESULTADO: " + failed + " FALLO(S) DE " + _checks.Count + ".");
            return failed == 0 ? 0 : 1;
        }
    }
}
