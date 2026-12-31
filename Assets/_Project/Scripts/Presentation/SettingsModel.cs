using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Presentation
{
    /// <summary>Orden de un atajo de teclado (0.0.71).</summary>
    public enum ShortcutAction
    {
        Tab,
        Pause,
        Speed1,
        Speed2,
        Speed4,
        Factory,
        Acknowledge,
        Save,
        Settings,

        /// <summary>0.0.73: cursor al campo BUSCAR de la consola de radio.</summary>
        Search,

        /// <summary>0.0.73: consola entre tráfico en vivo y libro de guardia.</summary>
        Book,

        /// <summary>0.0.75: ayuda y glosario sobre la pestaña a la vista y el parte seleccionado.</summary>
        Help,

        /// <summary>0.0.76: panel de instrucción inicial.</summary>
        Instruction,

        /// <summary>Bandeja de avisos (0.0.77).</summary>
        Notices,

        /// <summary>Paleta de órdenes (0.0.78).</summary>
        Palette,

        /// <summary>Siguiente modo de ventana (0.0.84).</summary>
        Window,

        /// <summary>Abre o cierra la ficha técnica de la pestaña en curso (0.0.85).</summary>
        Inspect,
    }

    /// <summary>Un atajo vigente: su ajuste, su orden y, si abre una pestaña, cuál.</summary>
    public readonly struct Shortcut
    {
        public Shortcut(string settingId, ShortcutAction action, CommandTab tab)
        {
            SettingId = settingId;
            Action = action;
            Tab = tab;
        }

        public string SettingId { get; }

        public ShortcutAction Action { get; }

        public CommandTab Tab { get; }
    }

    /// <summary>
    /// Mapa de atajos (0.0.71): de nombre de tecla a orden, rehecho cuando cambia la revisión de los ajustes. La consulta
    /// no asigna memoria.
    /// </summary>
    public sealed class ShortcutMap
    {
        private readonly Dictionary<string, Shortcut> _byKey = new Dictionary<string, Shortcut>(StringComparer.Ordinal);
        private int _revision = -1;

        public int Count => _byKey.Count;

        public void Refresh(CommandSettings settings)
        {
            if (settings == null || settings.Revision == _revision) return;
            _revision = settings.Revision;
            _byKey.Clear();
            IReadOnlyList<SettingDefinition> defs = settings.Definitions;
            for (int i = 0; i < defs.Count; i++)
            {
                SettingDefinition d = defs[i];
                if (d.Kind != SettingKind.Key || !TryAction(d.Id, out ShortcutAction action, out CommandTab tab)) continue;
                string key = settings.GetText(d.Id);
                if (key.Length > 0) _byKey[key] = new Shortcut(d.Id, action, tab);
            }
        }

        public bool TryGet(string key, out Shortcut shortcut) => _byKey.TryGetValue(key ?? string.Empty, out shortcut);

        /// <summary>Orden de un ajuste de atajo por su identificador ("set.key.tab.front" → pestaña FRENTE).</summary>
        public static bool TryAction(string id, out ShortcutAction action, out CommandTab tab)
        {
            tab = CommandTab.Command;
            action = ShortcutAction.Tab;
            const string tabPrefix = "set.key.tab.";
            if (id.StartsWith(tabPrefix, StringComparison.Ordinal))
            {
                switch (id.Substring(tabPrefix.Length))
                {
                    case "command": tab = CommandTab.Command; return true;
                    case "industry": tab = CommandTab.Industry; return true;
                    case "logistics": tab = CommandTab.Logistics; return true;
                    case "map": tab = CommandTab.Map; return true;
                    case "front": tab = CommandTab.Front; return true;
                    case "personnel": tab = CommandTab.Personnel; return true;
                    case "research": tab = CommandTab.Research; return true;
                    case "doctrine": tab = CommandTab.Doctrine; return true;
                    case "archive": tab = CommandTab.Archive; return true;
                    case "honours": tab = CommandTab.Honours; return true;
                    case "trends": tab = CommandTab.Trends; return true;
                    default: return false;
                }
            }

            switch (id)
            {
                case "set.key.pause": action = ShortcutAction.Pause; return true;
                case "set.key.speed1": action = ShortcutAction.Speed1; return true;
                case "set.key.speed2": action = ShortcutAction.Speed2; return true;
                case "set.key.speed4": action = ShortcutAction.Speed4; return true;
                case "set.key.factory": action = ShortcutAction.Factory; return true;
                case "set.key.acknowledge": action = ShortcutAction.Acknowledge; return true;
                case "set.key.save": action = ShortcutAction.Save; return true;
                case SettingIds.SettingsKey: action = ShortcutAction.Settings; return true;
                case SettingIds.SearchKey: action = ShortcutAction.Search; return true;
                case SettingIds.BookKey: action = ShortcutAction.Book; return true;
                case SettingIds.HelpKey: action = ShortcutAction.Help; return true;
                case SettingIds.InstructionKey: action = ShortcutAction.Instruction; return true;
                case SettingIds.NoticesKey: action = ShortcutAction.Notices; return true;
                case SettingIds.PaletteKey: action = ShortcutAction.Palette; return true;
                case SettingIds.WindowKey: action = ShortcutAction.Window; return true;
                case SettingIds.InspectKey: action = ShortcutAction.Inspect; return true;
                default: return false;
            }
        }
    }

    /// <summary>
    /// Traslado de los ajustes a los modelos de la consola (0.0.71): filtro y líneas de la radio, silencio y parpadeo de
    /// las alertas. Lo que solo toca a Unity (escala, contraste, volúmenes) lo aplica la vista.
    /// </summary>
    public static class SettingsBridge
    {
        public static RadioFilter FilterOf(CommandSettings s)
        {
            switch (s.GetText(SettingIds.RadioFilter))
            {
                case "priority": return RadioFilter.Priority;
                case "critical": return RadioFilter.Critical;
                default: return RadioFilter.All;
            }
        }

        public static string FilterValue(RadioFilter filter)
        {
            switch (filter)
            {
                case RadioFilter.Priority: return "priority";
                case RadioFilter.Critical: return "critical";
                default: return "all";
            }
        }

        public static void Apply(CommandSettings s, CommandCenterModel m)
        {
            if (s == null || m == null) return;
            m.Radio.Filter = FilterOf(s);
            m.Radio.MaxLines = (int)s.GetChoiceNumber(SettingIds.RadioLines, RadioConsoleModel.DefaultMaxLines);
            m.Radio.Channels = ChannelsOf(s);
            m.Radio.Highlight = s.GetBool(SettingIds.Highlight);
            m.Alerts.Muted = s.GetBool(SettingIds.Mute);
            m.Alerts.Steady = !s.GetBool(SettingIds.Flash);
            m.Emergency.BlinkEnabled = s.GetBool(SettingIds.Flash);
            m.Emergency.ShakeEnabled = s.GetBool(SettingIds.Shake);
            m.Instruction.SetEnabled(s.GetBool(SettingIds.Instruction));
            m.Cadence.Hz = s.GetChoiceNumber(SettingIds.PanelRefresh, RefreshCadence.DefaultHz);
        }

        /// <summary>0.0.79: ajustes de RENDIMIENTO en el núcleo (ver <see cref="PerformanceSettings"/>).</summary>
        public static void ApplyPerformance(CommandSettings s, GameManager game) => PerformanceSettings.Apply(s, game);

        /// <summary>El filtro elegido con los botones de la consola de radio pasa al ajuste (y se archiva).</summary>
        public static SettingResult SetFilter(CommandSettings s, RadioFilter filter) => s.SetChoice(SettingIds.RadioFilter, FilterValue(filter));

        /// <summary>Redes visibles en la consola según los ajustes RED DE … (0.0.73). Sin ninguna, todas.</summary>
        public static LogChannelMask ChannelsOf(CommandSettings s)
        {
            LogChannelMask mask = LogChannelMask.None;
            for (int c = 0; c < SettingIds.RadioNets.Length; c++)
            {
                string id = SettingIds.RadioNetPrefix + SettingIds.RadioNets[c];
                if (s.IndexOf(id) < 0 || s.GetBool(id)) mask |= ((LogChannel)c).ToMask();
            }

            return mask == LogChannelMask.None ? LogChannelMask.All : mask;
        }

        /// <summary>Las fichas de red de la consola pasan a los ajustes RED DE … (y se archivan).</summary>
        public static int SetChannels(CommandSettings s, LogChannelMask mask)
        {
            int changed = 0;
            for (int c = 0; c < SettingIds.RadioNets.Length; c++)
            {
                string id = SettingIds.RadioNetPrefix + SettingIds.RadioNets[c];
                if (s.IndexOf(id) < 0) continue;
                bool on = (mask & ((LogChannel)c).ToMask()) != 0;
                if (s.GetBool(id) == on) continue;
                s.SetBool(id, on);
                changed++;
            }

            return changed;
        }

        /// <summary>SILENCIAR de la banda de alertas: alterna el ajuste SEÑALES SILENCIADAS.</summary>
        public static SettingResult ToggleMute(CommandSettings s) => s.SetBool(SettingIds.Mute, !s.GetBool(SettingIds.Mute));
    }

    /// <summary>Sección del panel con su rótulo y los ajustes fuera de reglamento.</summary>
    public sealed class SettingSectionTab
    {
        public SettingSection Section;
        public string Label = string.Empty;
        public int Changed;
        public bool Selected;
        public string Text = string.Empty;
    }

    /// <summary>Fila de un ajuste en el panel.</summary>
    public sealed class SettingRow
    {
        public string Id = string.Empty;
        public SettingKind Kind;
        public string Name = string.Empty;
        public string Value = string.Empty;
        public string Description = string.Empty;
        public bool IsDefault;
        public string Status = string.Empty;

        /// <summary>Barra 0–1 de los ajustes de cifra (−1 sin barra).</summary>
        public double Fill = -1;

        public bool Capturing;

        /// <summary>Rótulos de los dos botones de paso ("−"/"+", "◂"/"▸") o del botón único (toggle y atajo).</summary>
        public string Less = string.Empty;
        public string More = string.Empty;
        public string Action = string.Empty;
        public bool AtMin;
        public bool AtMax;
    }

    /// <summary>
    /// Panel AJUSTES DE MANDO (0.0.71): secciones AUDIO, PANTALLA, RADIO, CAMPAÑA, RENDIMIENTO (0.0.79) y TECLADO; cada ajuste con su valor, su
    /// reglamento, su explicación y su orden; reasignación de atajos con intercambio; restablecer sección o todo (con
    /// confirmación). El panel se abre por encima de la consola y no detiene la simulación.
    /// </summary>
    public sealed class SettingsModel
    {
        private static readonly SettingSection[] Order =
        {
            SettingSection.Audio, SettingSection.Display, SettingSection.Radio, SettingSection.Campaign, SettingSection.Performance, SettingSection.Keys,
        };

        private readonly List<SettingSectionTab> _sections = new List<SettingSectionTab>();
        private readonly List<SettingRow> _rows = new List<SettingRow>();

        public SettingsModel()
        {
            for (int i = 0; i < Order.Length; i++) _sections.Add(new SettingSectionTab { Section = Order[i], Label = SectionName(Order[i]) });
        }

        public bool Open { get; private set; }

        public SettingSection Section { get; private set; } = SettingSection.Audio;

        /// <summary>Atajo que espera tecla (null si ninguno).</summary>
        public string Capturing { get; private set; }

        /// <summary>RESTABLECER TODO pulsado una vez: la segunda pulsación lo ejecuta.</summary>
        public bool ConfirmResetAll { get; private set; }

        public string Title => "AJUSTES DE MANDO";

        public string HeaderText { get; private set; } = string.Empty;

        public string StatusText { get; private set; } = string.Empty;

        public string FooterText { get; private set; } = string.Empty;

        public string Feedback { get; set; } = string.Empty;

        /// <summary>0.0.72: estado de la red de audio que la consola da al panel (<see cref="AudioDirector.Summary"/>).</summary>
        public string AudioNote { get; set; } = string.Empty;

        /// <summary>0.0.79: parte de rendimiento que la consola da al panel (<see cref="PerformanceModel"/>).</summary>
        public string PerformanceNote { get; set; } = string.Empty;

        /// <summary>0.0.84: pantalla, disposición y modo de ventana que la consola da al panel (<see cref="ScreenLayout"/>).</summary>
        public string DisplayNote { get; set; } = string.Empty;

        /// <summary>Nota de la sección elegida: en AUDIO, el estado de la red de audio; en RENDIMIENTO, el parte de rendimiento; en las demás, vacía.</summary>
        public string SectionNote { get; private set; } = string.Empty;

        public string ResetAllLabel => ConfirmResetAll ? "CONFIRMAR: TODO AL REGLAMENTO" : "RESTABLECER TODO";

        public string ResetSectionLabel => "RESTABLECER " + SectionName(Section);

        public IReadOnlyList<SettingSectionTab> Sections => _sections;

        public IReadOnlyList<SettingRow> Rows => _rows;

        public int Revision { get; private set; }

        public static string SectionName(SettingSection s)
        {
            switch (s)
            {
                case SettingSection.Audio: return "AUDIO";
                case SettingSection.Display: return "PANTALLA";
                case SettingSection.Radio: return "RADIO";
                case SettingSection.Campaign: return "CAMPAÑA";
                case SettingSection.Performance: return "RENDIMIENTO";
                default: return "TECLADO";
            }
        }

        public void Show()
        {
            if (Open) return;
            Open = true;
            Feedback = string.Empty;
            Revision++;
        }

        public void Hide()
        {
            if (!Open) return;
            Open = false;
            Capturing = null;
            ConfirmResetAll = false;
            Revision++;
        }

        public void Toggle()
        {
            if (Open) Hide();
            else Show();
        }

        public void Select(SettingSection section)
        {
            Section = section;
            Capturing = null;
            ConfirmResetAll = false;
            Revision++;
        }

        public void Refresh(CommandSettings s, SettingsService store)
        {
            if (s == null) return;
            int total = s.ChangedCount;
            HeaderText = Title + " · " + (total == 0 ? "TODOS DE REGLAMENTO" : total + " FUERA DE REGLAMENTO") + " · LA SIMULACIÓN SIGUE EN CURSO";
            for (int i = 0; i < _sections.Count; i++)
            {
                SettingSectionTab t = _sections[i];
                t.Changed = s.ChangedIn(t.Section);
                t.Selected = t.Section == Section;
                t.Text = t.Changed > 0 ? t.Label + " · " + t.Changed : t.Label;
            }

            _rows.Clear();
            IReadOnlyList<SettingDefinition> defs = s.Definitions;
            for (int i = 0; i < defs.Count; i++)
            {
                SettingDefinition d = defs[i];
                if (d.Section != Section) continue;
                _rows.Add(RowOf(s, d));
            }

            if (store == null) StatusText = "SIN ARCHIVO DE AJUSTES: LOS CAMBIOS RIGEN HASTA CERRAR LA CONSOLA.";
            else if (s.Dirty) StatusText = "CAMBIOS PENDIENTES DE ARCHIVAR · " + store.Where;
            else StatusText = (store.Saves > 0 ? "ARCHIVADO" : StatusName(store.Status)) + " · " + store.Where;
            SectionNote = Section == SettingSection.Audio ? AudioNote ?? string.Empty
                : Section == SettingSection.Performance ? PerformanceNote ?? string.Empty
                : Section == SettingSection.Display ? DisplayNote ?? string.Empty
                : string.Empty;
            string close = SettingKeys.Label(s.GetText(SettingIds.SettingsKey));
            FooterText = "ESC CIERRA · " + close + " ABRE Y CIERRA · LOS CAMBIOS SE APLICAN Y SE ARCHIVAN AL MOMENTO";
            Revision++;
        }

        public static string StatusName(SettingsLoadStatus status)
        {
            switch (status)
            {
                case SettingsLoadStatus.Loaded: return "CARGADOS DEL ARCHIVO";
                case SettingsLoadStatus.Repaired: return "CARGADOS CON AVISOS";
                case SettingsLoadStatus.FromBackup: return "CARGADOS DEL RESPALDO";
                case SettingsLoadStatus.Quarantined: return "ARCHIVO ILEGIBLE APARTADO; REGLAMENTO";
                default: return "REGLAMENTO, SIN ARCHIVO";
            }
        }

        private SettingRow RowOf(CommandSettings s, SettingDefinition d)
        {
            var r = new SettingRow
            {
                Id = d.Id,
                Kind = d.Kind,
                Name = d.Name,
                Value = s.ValueTextAt(d.Index),
                Description = d.Description,
                IsDefault = s.IsDefault(d.Id),
            };
            r.Status = r.IsDefault ? "REGLAMENTO" : "REGLAMENTO: " + CommandSettings.DefaultText(d);
            switch (d.Kind)
            {
                case SettingKind.Toggle:
                    r.Action = s.GetBool(d.Id) ? "DESACTIVAR" : "ACTIVAR";
                    break;
                case SettingKind.Range:
                {
                    r.Less = "−";
                    r.More = "+";
                    r.Fill = s.FillAt(d.Index);
                    double v = s.GetNumber(d.Id);
                    r.AtMin = v <= d.Min + 1e-9;
                    r.AtMax = v >= d.Max - 1e-9;
                    break;
                }
                case SettingKind.Choice:
                    r.Less = "◂";
                    r.More = "▸";
                    break;
                default:
                    r.Capturing = Capturing == d.Id;
                    r.Action = r.Capturing ? "PULSE UNA TECLA · ESC CANCELA" : "REASIGNAR";
                    break;
            }

            return r;
        }

        /// <summary>Un paso del ajuste (−1/+1) o, en los toggle, alternarlo.</summary>
        public SettingResult Step(CommandSettings s, string id, int direction)
        {
            ConfirmResetAll = false;
            SettingResult r = s.Step(id, direction);
            SettingDefinition d = s.Find(id);
            if (r == SettingResult.Ok) Feedback = d.Name + ": " + s.ValueText(id) + ".";
            else if (r == SettingResult.Unchanged && d != null) Feedback = d.Name + ": " + s.ValueText(id) + (d.Kind == SettingKind.Range ? ", EN EL LÍMITE." : ".");
            return r;
        }

        public void BeginCapture(CommandSettings s, string id)
        {
            SettingDefinition d = s.Find(id);
            if (d == null || d.Kind != SettingKind.Key) return;
            ConfirmResetAll = false;
            Capturing = id;
            Feedback = d.Name + ": PULSE LA TECLA NUEVA. ESC CANCELA.";
            Revision++;
        }

        public void CancelCapture()
        {
            if (Capturing == null) return;
            Capturing = null;
            Feedback = "REASIGNACIÓN CANCELADA.";
            Revision++;
        }

        /// <summary>
        /// Tecla pulsada con el panel abierto. Mientras se reasigna un atajo, la tecla es para él (ESC cancela); si no,
        /// ESC cierra el panel. Devuelve si la tecla se consumió aquí.
        /// </summary>
        public bool OfferKey(CommandSettings s, string key)
        {
            if (!Open) return false;
            if (Capturing == null)
            {
                if (key != SettingKeys.Reserved) return false;
                Hide();
                return true;
            }

            if (key == SettingKeys.Reserved)
            {
                CancelCapture();
                return true;
            }

            string id = Capturing;
            SettingDefinition d = s.Find(id);
            string before = s.GetText(id);
            SettingResult r = s.SetKey(id, key, out SettingDefinition swapped);
            switch (r)
            {
                case SettingResult.Ok:
                    Capturing = null;
                    Feedback = swapped != null
                        ? d.Name + ": " + SettingKeys.Label(key) + ". " + swapped.Name + " PASA A " + SettingKeys.Label(before) + "."
                        : d.Name + ": " + SettingKeys.Label(key) + ".";
                    break;
                case SettingResult.Unchanged:
                    Capturing = null;
                    Feedback = d.Name + ": SIGUE EN " + SettingKeys.Label(key) + ".";
                    break;
                default:
                    Feedback = "TECLA NO ADMITIDA EN LOS ATAJOS. PULSE OTRA O ESC PARA CANCELAR.";
                    break;
            }

            Revision++;
            return true;
        }

        public SettingResult Reset(CommandSettings s, string id)
        {
            ConfirmResetAll = false;
            SettingDefinition d = s.Find(id);
            string before = d != null && d.Kind == SettingKind.Key ? s.GetText(id) : null;
            SettingDefinition owner = d != null && d.Kind == SettingKind.Key ? s.KeyOwner(d.DefaultValue) : null;
            SettingResult r = s.Reset(id);
            if (r == SettingResult.Ok)
            {
                Feedback = d.Name + " AL REGLAMENTO: " + s.ValueText(id) + "."
                           + (owner != null && owner != d ? " " + owner.Name + " PASA A " + SettingKeys.Label(before) + "." : string.Empty);
            }

            return r;
        }

        public int ResetSection(CommandSettings s)
        {
            ConfirmResetAll = false;
            int n = s.ResetSection(Section);
            Feedback = n == 0 ? SectionName(Section) + ": YA ESTÁ EN EL REGLAMENTO." : SectionName(Section) + " AL REGLAMENTO: " + n + (n == 1 ? " AJUSTE." : " AJUSTES.");
            return n;
        }

        /// <summary>Primera pulsación: pide confirmación. Segunda: todo al reglamento. Devuelve los ajustes cambiados.</summary>
        public int ResetAll(CommandSettings s)
        {
            if (!ConfirmResetAll)
            {
                ConfirmResetAll = true;
                Feedback = "PULSE OTRA VEZ PARA DEVOLVER TODOS LOS AJUSTES AL REGLAMENTO.";
                Revision++;
                return 0;
            }

            ConfirmResetAll = false;
            int n = s.ResetAll();
            Revision++;
            Feedback = n == 0 ? "TODOS LOS AJUSTES YA ESTÁN EN EL REGLAMENTO." : "AJUSTES AL REGLAMENTO: " + n + (n == 1 ? " CAMBIO." : " CAMBIOS.");
            return n;
        }
    }
}
