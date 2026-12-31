using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Core.Json;
using Retaguardia.Data.Catalog;
using Retaguardia.Presentation;

namespace Retaguardia.Tests
{
    /// <summary>0.0.85: auditoría de tono sobre todos los textos de los catálogos y casos de cada falta.</summary>
    public sealed class ToneAuditTests
    {
        [TestCase("¡ATENCIÓN!", ToneStyle.Label, "EXCLAMACIÓN")]
        [TestCase("LÍNEA LISTA \u2705", ToneStyle.Label, "EMOTICONO O SÍMBOLO DECORATIVO")]
        [TestCase("SECTOR FUERTE \u2605", ToneStyle.Label, "EMOTICONO O SÍMBOLO DECORATIVO")]
        [TestCase("AUTONOMÍA NaN H", ToneStyle.Message, "VALOR NO NUMÉRICO")]
        [TestCase("AUTONOMÍA ∞ H", ToneStyle.Message, "VALOR INFINITO")]
        [TestCase("AUTONOMÍA Infinity H", ToneStyle.Message, "VALOR INFINITO")]
        [TestCase("CONVOY {0} EN RUTA", ToneStyle.Message, "MARCADOR SIN RESOLVER")]
        [TestCase("CONVOY {name} EN RUTA", ToneStyle.Message, "MARCADOR SIN RESOLVER")]
        [TestCase("CONVOY {name EN RUTA", ToneStyle.Label, "MARCADOR MAL FORMADO")]
        [TestCase("CONVOY  EN RUTA", ToneStyle.Message, "DOBLE ESPACIO")]
        [TestCase(" CONVOY EN RUTA", ToneStyle.Message, "ESPACIOS EN LOS EXTREMOS")]
        [TestCase("", ToneStyle.Message, "VACÍO")]
        [TestCase("GENIAL, SECTOR LIMPIO", ToneStyle.Message, "REGISTRO COLOQUIAL")]
        [TestCase("Puesto avanzado", ToneStyle.Label, "MINÚSCULAS EN UN RÓTULO")]
        [TestCase("almacén de base central.", ToneStyle.Prose, "PROSA QUE EMPIEZA EN MINÚSCULA")]
        [TestCase("Almacén de base central", ToneStyle.Prose, "PROSA SIN PUNTO FINAL")]
        public void EachFaultIsNamed(string text, ToneStyle style, string fault)
        {
            Assert.AreEqual(fault, ToneAudit.Fault(text, style));
        }

        [TestCase("CAMINANTES ABATIDOS EN FERNANDO: 1 200", ToneStyle.Message)]
        [TestCase("FULMINANTES 4 kg · 12 km · 40 kW", ToneStyle.Label)]
        [TestCase("INCIDENTE {detail}: {name} · DECISIÓN ANTES DE {when}", ToneStyle.Label)]
        [TestCase("Carga de 2 kg por palé (sin escolta).", ToneStyle.Prose)]
        [TestCase("ESTADO −12 % × 1.5 «PUENTE»", ToneStyle.Message)]
        [TestCase("SUPERIOR A LO PREVISTO", ToneStyle.Message)]
        public void MilitaryTextPasses(string text, ToneStyle style)
        {
            Assert.IsNull(ToneAudit.Fault(text, style));
        }

        [Test]
        public void EveryCatalogTextKeepsTheMilitaryTone()
        {
            var source = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            var faults = new List<string>();
            int labels = 0, prose = 0;
            foreach (string name in CatalogDocuments.All)
            {
                JsonObject doc = JsonReader.ParseObject(source.Get(name));
                Walk(doc, null, name, faults, ref labels, ref prose);
            }

            Assert.IsEmpty(faults, string.Join("\n", faults.Take(20)));
            Assert.Greater(labels, 1900, "Rótulos auditados.");
            Assert.Greater(prose, 800, "Descripciones auditadas.");
        }

        private static void Walk(JsonValue v, string key, string doc, List<string> faults, ref int labels, ref int prose)
        {
            if (v is JsonObject o)
            {
                foreach (string k in o.Keys) Walk(o[k], k, doc, faults, ref labels, ref prose);
                return;
            }

            if (v is JsonArray a)
            {
                foreach (JsonValue x in a.Items) Walk(x, key, doc, faults, ref labels, ref prose);
                return;
            }

            // Un campo de texto vacío es opcional (mensaje de autorización sin parte, por ejemplo): no se audita.
            if (!(v is JsonString s) || key == null || s.Value.Length == 0) return;
            ToneStyle style;
            if (ToneAudit.IsLabelField(key))
            {
                style = ToneStyle.Label;
                labels++;
            }
            else if (ToneAudit.IsProseField(key))
            {
                style = ToneStyle.Prose;
                prose++;
            }
            else
            {
                return;
            }

            string fault = ToneAudit.Fault(s.Value, style);
            if (fault != null) faults.Add(doc + "." + key + ": " + fault + " · " + s.Value);
        }
    }
}
