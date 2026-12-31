using System;
using System.Collections.Generic;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Término reconocido en un texto: la ficha y el tramo de caracteres que ocupa.</summary>
    public readonly struct GlossaryHit
    {
        public GlossaryHit(GlossaryEntry entry, int start, int length)
        {
            Entry = entry;
            Start = start;
            Length = length;
        }

        public GlossaryEntry Entry { get; }

        public int Start { get; }

        public int Length { get; }
    }

    /// <summary>
    /// Lector de términos del glosario (0.0.75). Recorre un texto por palabras (letras y cifras; el resto separa, así que
    /// "AMT-2/HC" son AMT, 2 y HC) y reconoce las formas de las fichas sin distinguir mayúsculas ni acentos. En cada palabra
    /// gana la forma más larga que empieza en ella (TRC BAJO antes que TRC) y la lectura sigue tras ella: los términos no
    /// se solapan. Sin asignaciones por texto: las palabras se comparan contra el original plegando al vuelo y los tramos
    /// van a búferes que se reutilizan.
    /// </summary>
    public sealed class GlossaryMatcher
    {
        private sealed class Form
        {
            public GlossaryEntry Entry;
            public string[] Words;
        }

        private readonly Dictionary<int, Form[]> _byFirst = new Dictionary<int, Form[]>();

        /// <summary>Huellas de la primera palabra de las formas de cada ficha, por índice: criba de <see cref="Mentions"/>.</summary>
        private readonly int[][] _firstOf;
        private int[] _starts = new int[64];
        private int[] _lengths = new int[64];
        private int _words;

        public GlossaryMatcher(GlossaryCatalog glossary)
        {
            Glossary = glossary ?? GlossaryCatalog.Empty;
            var build = new Dictionary<int, List<Form>>();
            _firstOf = new int[Glossary.Entries.Count][];
            var firsts = new List<int>();
            foreach (GlossaryEntry e in Glossary.Entries)
            {
                firsts.Clear();
                for (int i = 0; i < e.FormWords.Count; i++)
                {
                    string[] words = e.FormWords[i];
                    if (words.Length == 0) continue;
                    int h = TextFold.WordHash(words[0], 0, words[0].Length);
                    if (!firsts.Contains(h)) firsts.Add(h);
                    if (!build.TryGetValue(h, out List<Form> list)) build[h] = list = new List<Form>();
                    list.Add(new Form { Entry = e, Words = words });
                    MaxWords = Math.Max(MaxWords, words.Length);
                    FormCount++;
                }

                _firstOf[e.Index] = firsts.ToArray();
            }

            foreach (KeyValuePair<int, List<Form>> p in build)
            {
                // La forma más larga primero; a igual longitud, por orden de lectura del glosario.
                p.Value.Sort((a, b) => a.Words.Length != b.Words.Length ? b.Words.Length.CompareTo(a.Words.Length) : a.Entry.Index.CompareTo(b.Entry.Index));
                _byFirst[p.Key] = p.Value.ToArray();
            }
        }

        public GlossaryCatalog Glossary { get; }

        public int FormCount { get; }

        /// <summary>Palabras de la forma más larga.</summary>
        public int MaxWords { get; }

        /// <summary>Textos leídos (para el coste del escenario).</summary>
        public long Scanned { get; private set; }

        /// <summary>Reconoce los términos de <paramref name="text"/> en orden. Devuelve cuántos añadió a <paramref name="hits"/>.</summary>
        public int Scan(string text, List<GlossaryHit> hits)
        {
            if (hits == null) throw new ArgumentNullException(nameof(hits));
            Scanned++;
            if (string.IsNullOrEmpty(text) || _byFirst.Count == 0) return 0;
            Split(text);
            return ScanWords(text, hits);
        }

        private int ScanWords(string text, List<GlossaryHit> hits)
        {
            int added = 0;
            int w = 0;
            while (w < _words)
            {
                int consumed = 0;
                if (_byFirst.TryGetValue(TextFold.WordHash(text, _starts[w], _lengths[w]), out Form[] forms))
                {
                    for (int f = 0; f < forms.Length; f++)
                    {
                        Form form = forms[f];
                        int n = form.Words.Length;
                        if (w + n > _words) continue;
                        bool ok = true;
                        for (int k = 0; k < n && ok; k++) ok = TextFold.WordEquals(text, _starts[w + k], _lengths[w + k], form.Words[k]);
                        if (!ok) continue;
                        int start = _starts[w];
                        int end = _starts[w + n - 1] + _lengths[w + n - 1];
                        hits.Add(new GlossaryHit(form.Entry, start, end - start));
                        added++;
                        consumed = n;
                        break;
                    }
                }

                w += consumed > 0 ? consumed : 1;
            }

            return added;
        }

        private readonly List<GlossaryHit> _scratch = new List<GlossaryHit>(16);

        /// <summary>Fichas distintas de un texto, en orden de primera aparición (como mucho <paramref name="max"/>).</summary>
        public int Terms(string text, List<GlossaryEntry> into, int max = int.MaxValue)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            _scratch.Clear();
            Scan(text, _scratch);
            int added = 0;
            for (int i = 0; i < _scratch.Count && added < max; i++)
            {
                GlossaryEntry e = _scratch[i].Entry;
                if (into.Contains(e)) continue;
                into.Add(e);
                added++;
            }

            return added;
        }

        /// <summary>
        /// El texto nombra la ficha (con la regla de la forma más larga). Criba primero: si ninguna palabra empieza una forma
        /// de la ficha, no hace falta leer el texto entero.
        /// </summary>
        public bool Mentions(string text, GlossaryEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(text) || _byFirst.Count == 0) return false;
            if (entry.Index >= _firstOf.Length || Glossary.Entries[entry.Index] != entry) return false;
            int[] firsts = _firstOf[entry.Index];
            if (firsts.Length == 0) return false;
            Scanned++;
            Split(text);
            bool candidate = false;
            for (int w = 0; w < _words && !candidate; w++)
            {
                int h = TextFold.WordHash(text, _starts[w], _lengths[w]);
                for (int k = 0; k < firsts.Length && !candidate; k++) candidate = firsts[k] == h;
            }

            if (!candidate) return false;
            _scratch.Clear();
            ScanWords(text, _scratch);
            for (int i = 0; i < _scratch.Count; i++)
                if (_scratch[i].Entry == entry) return true;
            return false;
        }

        private void Split(string text)
        {
            _words = 0;
            int i = 0;
            while (i < text.Length)
            {
                if (!TextFold.IsWordChar(text[i]))
                {
                    i++;
                    continue;
                }

                int start = i;
                while (i < text.Length && TextFold.IsWordChar(text[i])) i++;
                if (_words == _starts.Length)
                {
                    Array.Resize(ref _starts, _starts.Length * 2);
                    Array.Resize(ref _lengths, _lengths.Length * 2);
                }

                _starts[_words] = start;
                _lengths[_words] = i - start;
                _words++;
            }
        }
    }
}
