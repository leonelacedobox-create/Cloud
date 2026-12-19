using System;
using System.Collections.Generic;
using System.Text;

namespace Retaguardia.Data.Catalog
{
    /// <summary>El catálogo no supera la validación. Contiene todos los errores encontrados, no solo el primero.</summary>
    public sealed class CatalogException : Exception
    {
        public CatalogException(IReadOnlyList<string> errors)
            : base(BuildMessage(errors))
        {
            Errors = errors;
        }

        public IReadOnlyList<string> Errors { get; }

        private static string BuildMessage(IReadOnlyList<string> errors)
        {
            var sb = new StringBuilder();
            sb.Append("Catálogo inválido: ").Append(errors.Count).Append(" error(es).");
            int shown = Math.Min(errors.Count, 25);
            for (int i = 0; i < shown; i++)
            {
                sb.Append('\n').Append(" - ").Append(errors[i]);
            }

            if (errors.Count > shown) sb.Append("\n - ... ").Append(errors.Count - shown).Append(" más.");
            return sb.ToString();
        }
    }
}
