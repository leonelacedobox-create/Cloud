using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Data.Definitions;

namespace Retaguardia.SaveSystem.Settings
{
    /// <summary>Resultado de una orden sobre un ajuste.</summary>
    public enum SettingResult
    {
        Ok,
        Unknown,
        Invalid,
        Unchanged,
        Reserved,
    }

    /// <summary>Identificadores de los ajustes que la consola y el anfitrión aplican (0.0.71).</summary>
    public static class SettingIds
    {
        public const string MasterVolume = "set.audio.master";
        public const string AlertVolume = "set.audio.alerts";
        public const string Mute = "set.audio.mute";
        public const string BackgroundSound = "set.audio.background";
        public const string Scale = "set.display.scale";

        /// <summary>Modo de ventana: full, window o compact (0.0.84, display.json).</summary>
        public const string Window = "set.display.window";

        /// <summary>Atajo que pasa al siguiente modo de ventana (0.0.84).</summary>
        public const string WindowKey = "set.key.window";

        /// <summary>Atajo de la FICHA TÉCNICA (0.0.85).</summary>
        public const string InspectKey = "set.key.inspect";
        public const string Contrast = "set.display.contrast";
        public const string Flash = "set.display.flash";

        /// <summary>Sacudida sutil del panel de radio con el tráfico O y Z (0.0.82).</summary>
        public const string Shake = "set.display.shake";
        public const string Grid = "set.display.grid";

        /// <summary>Transiciones suaves del plano de operaciones (0.0.81).</summary>
        public const string Motion = "set.display.motion";
        public const string Hints = "set.display.hints";
        public const string RadioFilter = "set.radio.filter";
        public const string RadioLines = "set.radio.lines";
        public const string Transcript = "set.radio.transcript";
        public const string OpenSpeed = "set.campaign.speed";
        public const string FocusPause = "set.campaign.focus";
        public const string Autosave = "set.campaign.autosave";

        /// <summary>Régimen de ausencia (0.0.92): cómputo completo, alto en un suceso o sin cómputo.</summary>
        public const string AbsenceRegime = "set.campaign.absence";

        /// <summary>Límite de ausencia computada, en horas reales (0.0.92).</summary>
        public const string AbsenceCap = "set.campaign.absence.cap";
        public const string SettingsKey = "set.key.settings";
        public const string Highlight = "set.radio.highlight";
        public const string SearchKey = "set.key.search";
        public const string BookKey = "set.key.book";
        public const string HelpKey = "set.key.help";

        /// <summary>Panel de instrucción inicial a la vista (0.0.76).</summary>
        public const string Instruction = "set.campaign.instruction";

        public const string InstructionKey = "set.key.instruction";

        /// <summary>Atajo de la bandeja de avisos (0.0.77).</summary>
        public const string NoticesKey = "set.key.notices";

        /// <summary>Paleta de órdenes (0.0.78).</summary>
        public const string PaletteKey = "set.key.palette";

        /// <summary>Cadencia de los paneles, en refrescos por segundo (0.0.79).</summary>
        public const string PanelRefresh = "set.perf.refresh";

        /// <summary>Presupuesto de simulación por cuadro, en milisegundos; 0 sin límite (0.0.79).</summary>
        public const string FrameBudget = "set.perf.budget";

        /// <summary>Medición del coste por subsistema (0.0.79).</summary>
        public const string SystemProfile = "set.perf.profile";

        /// <summary>Prefijo de los ajustes RED DE … (0.0.73): "set.radio.net." + system, command, industry, logistics, combat, intel o doctrine.</summary>
        public const string RadioNetPrefix = "set.radio.net.";

        public static readonly string[] RadioNets = { "system", "command", "industry", "logistics", "combat", "intel", "doctrine" };
    }

    /// <summary>
    /// Valores de los AJUSTES DE MANDO (0.0.71): uno por definición de settings.json, con el reglamento como valor
    /// inicial. La lectura no asigna memoria; cada cambio sube la revisión y marca los ajustes como pendientes de
    /// archivar. Los atajos no se repiten: reasignar una tecla ocupada la intercambia con el atajo que la tenía. Nada
    /// de aquí toca la simulación: son preferencias de la consola y del anfitrión.
    /// </summary>
    public sealed class CommandSettings
    {
        public const int Schema = 1;

        private readonly SettingDefinition[] _defs;
        private readonly Dictionary<string, int> _index = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly double[] _numbers;
        private readonly string[] _texts;

        public CommandSettings(IReadOnlyList<SettingDefinition> definitions)
        {
            _defs = new SettingDefinition[definitions != null ? definitions.Count : 0];
            for (int i = 0; i < _defs.Length; i++)
            {
                _defs[i] = definitions[i];
                _index[_defs[i].Id] = i;
            }

            _numbers = new double[_defs.Length];
            _texts = new string[_defs.Length];
            for (int i = 0; i < _defs.Length; i++) ApplyDefault(i);
        }

        public IReadOnlyList<SettingDefinition> Definitions => _defs;

        public int Count => _defs.Length;

        /// <summary>Sube con cada cambio de valor.</summary>
        public int Revision { get; private set; }

        /// <summary>Hay cambios sin archivar.</summary>
        public bool Dirty { get; private set; }

        /// <summary>Ajustes fuera del reglamento.</summary>
        public int ChangedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _defs.Length; i++) if (!IsDefaultAt(i)) n++;
                return n;
            }
        }

        public void MarkSaved() => Dirty = false;

        public int IndexOf(string id) => id != null && _index.TryGetValue(id, out int i) ? i : -1;

        public SettingDefinition Find(string id)
        {
            int i = IndexOf(id);
            return i >= 0 ? _defs[i] : null;
        }

        // ---------------------------------------------------------------- Lectura

        public bool GetBool(string id)
        {
            int i = IndexOf(id);
            return i >= 0 && _numbers[i] > 0.5;
        }

        public double GetNumber(string id)
        {
            int i = IndexOf(id);
            return i >= 0 ? _numbers[i] : 0;
        }

        /// <summary>Valor de la opción elegida (Choice) o nombre de la tecla (Key).</summary>
        public string GetText(string id)
        {
            int i = IndexOf(id);
            return i >= 0 ? _texts[i] ?? string.Empty : string.Empty;
        }

        /// <summary>Valor de un ajuste de lista leído como número (líneas, segundos de autoguardado).</summary>
        public double GetChoiceNumber(string id, double fallback)
        {
            string text = GetText(id);
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;
        }

        /// <summary>Volumen 0–1 de un ajuste en %.</summary>
        public float Fraction(string id) => (float)Math.Max(0, Math.Min(1, GetNumber(id) / 100.0));

        public bool IsDefault(string id)
        {
            int i = IndexOf(id);
            return i < 0 || IsDefaultAt(i);
        }

        /// <summary>Atajo que tiene la tecla (null si ninguno).</summary>
        public SettingDefinition KeyOwner(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < _defs.Length; i++)
            {
                if (_defs[i].Kind == SettingKind.Key && string.Equals(_texts[i], key, StringComparison.Ordinal)) return _defs[i];
            }

            return null;
        }

        /// <summary>Texto del valor en la consola: "80 %", "ACTIVADO", el rótulo de la opción o la tecla.</summary>
        public string ValueText(string id)
        {
            int i = IndexOf(id);
            return i >= 0 ? ValueTextAt(i) : string.Empty;
        }

        public string ValueTextAt(int i)
        {
            SettingDefinition d = _defs[i];
            switch (d.Kind)
            {
                case SettingKind.Toggle:
                    return _numbers[i] > 0.5 ? "ACTIVADO" : "DESACTIVADO";
                case SettingKind.Range:
                    return Number(_numbers[i]) + " " + d.Unit;
                case SettingKind.Choice:
                {
                    int k = d.OptionIndex(_texts[i]);
                    return k >= 0 ? d.Options[k].Label : _texts[i];
                }
                default:
                    return SettingKeys.Label(_texts[i]);
            }
        }

        /// <summary>Texto del valor de reglamento.</summary>
        public static string DefaultText(SettingDefinition d)
        {
            switch (d.Kind)
            {
                case SettingKind.Toggle:
                    return d.DefaultOn ? "ACTIVADO" : "DESACTIVADO";
                case SettingKind.Range:
                    return Number(d.DefaultNumber) + " " + d.Unit;
                case SettingKind.Choice:
                {
                    int k = d.OptionIndex(d.DefaultValue);
                    return k >= 0 ? d.Options[k].Label : d.DefaultValue;
                }
                default:
                    return SettingKeys.Label(d.DefaultValue);
            }
        }

        /// <summary>Posición 0–1 de un ajuste de cifra en su intervalo.</summary>
        public double FillAt(int i)
        {
            SettingDefinition d = _defs[i];
            if (d.Kind != SettingKind.Range || d.Max <= d.Min) return 0;
            return Math.Max(0, Math.Min(1, (_numbers[i] - d.Min) / (d.Max - d.Min)));
        }

        // ---------------------------------------------------------------- Órdenes

        public SettingResult SetBool(string id, bool on)
        {
            int i = IndexOf(id);
            if (i < 0) return SettingResult.Unknown;
            if (_defs[i].Kind != SettingKind.Toggle) return SettingResult.Invalid;
            return Store(i, on ? 1 : 0, null);
        }

        /// <summary>Cifra de un ajuste Range, ajustada al intervalo y al paso más próximo.</summary>
        public SettingResult SetNumber(string id, double value)
        {
            int i = IndexOf(id);
            if (i < 0) return SettingResult.Unknown;
            SettingDefinition d = _defs[i];
            if (d.Kind != SettingKind.Range || double.IsNaN(value) || double.IsInfinity(value)) return SettingResult.Invalid;
            return Store(i, Snap(d, value), null);
        }

        public SettingResult SetChoice(string id, string value)
        {
            int i = IndexOf(id);
            if (i < 0) return SettingResult.Unknown;
            SettingDefinition d = _defs[i];
            if (d.Kind != SettingKind.Choice || d.OptionIndex(value) < 0) return SettingResult.Invalid;
            return Store(i, 0, value);
        }

        /// <summary>
        /// Asigna una tecla a un atajo. Si otro atajo la tenía, ese pasa a la tecla que deja este (<paramref name="swapped"/>).
        /// ESC está reservada.
        /// </summary>
        public SettingResult SetKey(string id, string key, out SettingDefinition swapped)
        {
            swapped = null;
            int i = IndexOf(id);
            if (i < 0) return SettingResult.Unknown;
            if (_defs[i].Kind != SettingKind.Key) return SettingResult.Invalid;
            if (key == SettingKeys.Reserved) return SettingResult.Reserved;
            if (!SettingKeys.IsAllowed(key)) return SettingResult.Invalid;
            if (string.Equals(_texts[i], key, StringComparison.Ordinal)) return SettingResult.Unchanged;
            SettingDefinition owner = KeyOwner(key);
            if (owner != null)
            {
                _texts[owner.Index] = _texts[i];
                swapped = owner;
            }

            _texts[i] = key;
            Touch();
            return SettingResult.Ok;
        }

        /// <summary>
        /// Un paso del ajuste: alterna un Toggle, suma o resta el paso de un Range (sin salir del intervalo) y
        /// recorre en círculo las opciones de un Choice. No vale para atajos.
        /// </summary>
        public SettingResult Step(string id, int direction)
        {
            int i = IndexOf(id);
            if (i < 0) return SettingResult.Unknown;
            SettingDefinition d = _defs[i];
            int dir = direction < 0 ? -1 : 1;
            switch (d.Kind)
            {
                case SettingKind.Toggle:
                    return Store(i, _numbers[i] > 0.5 ? 0 : 1, null);
                case SettingKind.Range:
                    return Store(i, Snap(d, _numbers[i] + dir * d.Step), null);
                case SettingKind.Choice:
                {
                    int k = d.OptionIndex(_texts[i]);
                    int n = d.Options.Count;
                    int next = ((k < 0 ? 0 : k) + dir + n) % n;
                    return Store(i, 0, d.Options[next].Value);
                }
                default:
                    return SettingResult.Invalid;
            }
        }

        /// <summary>Vuelve un ajuste al reglamento. Un atajo cuya tecla de reglamento tiene otro la intercambia con él.</summary>
        public SettingResult Reset(string id)
        {
            int i = IndexOf(id);
            if (i < 0) return SettingResult.Unknown;
            if (IsDefaultAt(i)) return SettingResult.Unchanged;
            if (_defs[i].Kind == SettingKind.Key) return SetKey(id, _defs[i].DefaultValue, out _);
            ApplyDefault(i);
            Touch();
            return SettingResult.Ok;
        }

        /// <summary>Vuelve al reglamento toda una sección; devuelve los ajustes que cambiaron.</summary>
        public int ResetSection(SettingSection section)
        {
            int n = 0;
            for (int i = 0; i < _defs.Length; i++)
            {
                if (_defs[i].Section != section || IsDefaultAt(i)) continue;
                ApplyDefault(i);
                n++;
            }

            if (n > 0) Touch();
            return n;
        }

        public int ResetAll()
        {
            int n = 0;
            for (int i = 0; i < _defs.Length; i++)
            {
                if (IsDefaultAt(i)) continue;
                ApplyDefault(i);
                n++;
            }

            if (n > 0) Touch();
            return n;
        }

        public int ChangedIn(SettingSection section)
        {
            int n = 0;
            for (int i = 0; i < _defs.Length; i++) if (_defs[i].Section == section && !IsDefaultAt(i)) n++;
            return n;
        }

        // ---------------------------------------------------------------- Archivo

        /// <summary>Solo los ajustes fuera del reglamento: un cambio de reglamento en una versión nueva llega a todos.</summary>
        public JsonObject Capture()
        {
            var values = new JsonObject();
            for (int i = 0; i < _defs.Length; i++)
            {
                if (IsDefaultAt(i)) continue;
                SettingDefinition d = _defs[i];
                switch (d.Kind)
                {
                    case SettingKind.Toggle: values.Set(d.Id, _numbers[i] > 0.5); break;
                    case SettingKind.Range: values.Set(d.Id, _numbers[i]); break;
                    default: values.Set(d.Id, _texts[i]); break;
                }
            }

            return new JsonObject().Set("schema", Schema).Set("values", values);
        }

        /// <summary>
        /// Repone los ajustes archivados sobre el reglamento. Devuelve un aviso por cada valor que no se admite (ajuste
        /// desconocido, clase o valor no válido, tecla repetida o reservada), que se queda en el reglamento.
        /// </summary>
        public List<string> Restore(JsonObject doc)
        {
            var warnings = new List<string>();
            for (int i = 0; i < _defs.Length; i++) ApplyDefault(i);
            JsonObject values = doc != null && doc.TryGet("values", out JsonValue v) && v.Type == JsonType.Object ? v.AsObject() : null;
            if (values == null)
            {
                if (doc != null) warnings.Add("ARCHIVO SIN VALORES; AJUSTES DE REGLAMENTO.");
                Touch();
                return warnings;
            }

            var keysTaken = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int k = 0; k < values.Keys.Count; k++)
            {
                string id = values.Keys[k];
                int i = IndexOf(id);
                if (i < 0)
                {
                    warnings.Add("AJUSTE DESCONOCIDO " + id + " DESCARTADO.");
                    continue;
                }

                SettingDefinition d = _defs[i];
                JsonValue x = values[id];
                switch (d.Kind)
                {
                    case SettingKind.Toggle:
                        if (x.Type == JsonType.Bool) _numbers[i] = x.AsBool() ? 1 : 0;
                        else warnings.Add(d.Name + ": VALOR NO VÁLIDO; QUEDA EN " + DefaultText(d) + ".");
                        break;
                    case SettingKind.Range:
                        if (x.Type == JsonType.Number)
                        {
                            double raw = x.AsDouble(), snapped = Snap(d, raw);
                            if (Math.Abs(snapped - raw) > 1e-9) warnings.Add(d.Name + ": " + Number(raw) + " " + d.Unit + " AJUSTADO A " + Number(snapped) + " " + d.Unit + ".");
                            _numbers[i] = snapped;
                        }
                        else warnings.Add(d.Name + ": VALOR NO VÁLIDO; QUEDA EN " + DefaultText(d) + ".");
                        break;
                    case SettingKind.Choice:
                        if (x.Type == JsonType.String && d.OptionIndex(x.AsString()) >= 0) _texts[i] = x.AsString();
                        else warnings.Add(d.Name + ": OPCIÓN NO VÁLIDA; QUEDA EN " + DefaultText(d) + ".");
                        break;
                    default:
                        if (x.Type != JsonType.String || !SettingKeys.IsAllowed(x.AsString()))
                            warnings.Add(d.Name + ": TECLA NO VÁLIDA; QUEDA EN " + DefaultText(d) + ".");
                        else _texts[i] = x.AsString();
                        break;
                }
            }

            // Atajos repetidos tras reponer: el primero por orden del panel conserva la tecla; los demás vuelven al reglamento.
            for (int i = 0; i < _defs.Length; i++)
            {
                if (_defs[i].Kind != SettingKind.Key) continue;
                if (keysTaken.TryGetValue(_texts[i], out string other))
                {
                    string taken = _texts[i];
                    _texts[i] = _defs[i].DefaultValue;
                    warnings.Add(_defs[i].Name + ": TECLA " + SettingKeys.Label(taken) + " YA ASIGNADA A " + other + "; QUEDA EN " + SettingKeys.Label(_texts[i]) + ".");
                }

                keysTaken[_texts[i]] = _defs[i].Name;
            }

            // Si al volver al reglamento un atajo choca con otro ya repuesto, ambos vuelven al reglamento.
            if (HasKeyClash())
            {
                for (int i = 0; i < _defs.Length; i++)
                {
                    if (_defs[i].Kind == SettingKind.Key) _texts[i] = _defs[i].DefaultValue;
                }

                warnings.Add("ATAJOS INCOMPATIBLES EN EL ARCHIVO; TECLADO DE REGLAMENTO.");
            }

            Touch();
            return warnings;
        }

        private bool HasKeyClash()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _defs.Length; i++)
            {
                if (_defs[i].Kind == SettingKind.Key && !seen.Add(_texts[i])) return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- Interno

        private bool IsDefaultAt(int i)
        {
            SettingDefinition d = _defs[i];
            switch (d.Kind)
            {
                case SettingKind.Toggle: return (_numbers[i] > 0.5) == d.DefaultOn;
                case SettingKind.Range: return Math.Abs(_numbers[i] - d.DefaultNumber) < 1e-9;
                default: return string.Equals(_texts[i], d.DefaultValue, StringComparison.Ordinal);
            }
        }

        private void ApplyDefault(int i)
        {
            SettingDefinition d = _defs[i];
            _numbers[i] = d.Kind == SettingKind.Toggle ? (d.DefaultOn ? 1 : 0) : d.Kind == SettingKind.Range ? d.DefaultNumber : 0;
            _texts[i] = d.Kind == SettingKind.Choice || d.Kind == SettingKind.Key ? d.DefaultValue : null;
        }

        private SettingResult Store(int i, double number, string text)
        {
            if (Math.Abs(_numbers[i] - number) < 1e-9 && string.Equals(_texts[i], text, StringComparison.Ordinal)) return SettingResult.Unchanged;
            _numbers[i] = number;
            _texts[i] = text;
            Touch();
            return SettingResult.Ok;
        }

        private void Touch()
        {
            Revision++;
            Dirty = true;
        }

        private static double Snap(SettingDefinition d, double value)
        {
            double v = Math.Max(d.Min, Math.Min(d.Max, value));
            if (d.Step > 0) v = d.Min + Math.Round((v - d.Min) / d.Step, MidpointRounding.AwayFromZero) * d.Step;
            return Math.Max(d.Min, Math.Min(d.Max, v));
        }

        internal static string Number(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 0.0.79: lo que los ajustes de RENDIMIENTO fijan en el núcleo: presupuesto de simulación por cuadro y medición por
    /// subsistema. Ninguno cambia la simulación: el presupuesto solo reparte los ciclos entre cuadros.
    /// </summary>
    public static class PerformanceSettings
    {
        /// <summary>Presupuesto de simulación por cuadro de reglamento (ms).</summary>
        public const double DefaultBudgetMs = 8;

        public static void Apply(CommandSettings s, GameManager game)
        {
            if (s == null || game == null) return;
            game.SetFrameBudget(s.GetChoiceNumber(SettingIds.FrameBudget, DefaultBudgetMs));
            game.Systems.ProfilingEnabled = s.GetBool(SettingIds.SystemProfile);
        }
    }
}
