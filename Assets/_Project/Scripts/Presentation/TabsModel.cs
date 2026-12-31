using System.Collections.Generic;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Presentation
{
    public enum CommandTab
    {
        Command = 0,
        Industry = 1,
        Logistics = 2,
        Map = 3,
        Front = 4,

        /// <summary>Personal de retaguardia y raciones (0.0.56).</summary>
        Personnel = 5,

        /// <summary>Sección Técnica de Investigación y expedientes (0.0.59).</summary>
        Research = 6,
        Doctrine = 7,
        Archive = 8,

        /// <summary>Junta de Recompensas, condecoraciones e hitos del mando (0.0.64).</summary>
        Honours = 9,

        /// <summary>Registrador de tendencias: series, gráficas y pronóstico de umbral (0.0.74).</summary>
        Trends = 10,
    }

    public sealed class TabInfo
    {
        public CommandTab Tab { get; internal set; }

        public string Label { get; internal set; }

        /// <summary>Rótulo de la columna de secciones compacta (0.0.84), hasta 6 caracteres.</summary>
        public string Short { get; internal set; }

        /// <summary>Autorización que habilita la pestaña (null = siempre disponible).</summary>
        public string UnlockId { get; internal set; }

        public bool Available { get; internal set; }

        public string LockedReason { get; internal set; }

        public string Hotkey { get; internal set; }
    }

    /// <summary>Navegación por pestañas del puesto de mando, habilitadas por autorizaciones.</summary>
    public sealed class TabsModel
    {
        private readonly List<TabInfo> _tabs = new List<TabInfo>
        {
            new TabInfo { Tab = CommandTab.Command, Label = "MANDO", Short = "MANDO", Hotkey = "F1" },
            new TabInfo { Tab = CommandTab.Industry, Label = "INDUSTRIA", Short = "INDUS", UnlockId = "unl.tab.industry", Hotkey = "F2", LockedReason = "LÍNEAS DE PRODUCCIÓN NO DESPLEGADAS" },
            new TabInfo { Tab = CommandTab.Logistics, Label = "LOGÍSTICA", Short = "LOGÍS", UnlockId = "unl.tab.logistics", Hotkey = "F3", LockedReason = "SIN OBRAS DE ALMACENAMIENTO AUTORIZADAS" },
            new TabInfo { Tab = CommandTab.Map, Label = "MAPA", Short = "MAPA", UnlockId = "unl.routes", Hotkey = "F4", LockedReason = "SIN CENTRO DE CONTROL DE RUTAS" },
            new TabInfo { Tab = CommandTab.Front, Label = "FRENTE", Short = "FRENTE", UnlockId = "unl.tab.front", Hotkey = "F5", LockedReason = "SIN ENLACE CON LOS SECTORES" },
            new TabInfo { Tab = CommandTab.Personnel, Label = "PERSONAL", Short = "PERSO", Hotkey = "F6" },
            new TabInfo { Tab = CommandTab.Research, Label = "INVESTIGACIÓN", Short = "INVES", Hotkey = "F7" },
            new TabInfo { Tab = CommandTab.Doctrine, Label = "DOCTRINA", Short = "DOCTR", UnlockId = "unl.tab.doctrine", Hotkey = "F8", LockedReason = "OFICINA DE DOCTRINA SIN CONSTITUIR: ABRE TRAS DOS JORNADAS DE CAMPAÑA" },
            new TabInfo { Tab = CommandTab.Archive, Label = "ARCHIVO", Short = "ARCHI", Hotkey = "F9" },
            new TabInfo { Tab = CommandTab.Honours, Label = "HONORES", Short = "HONOR", Hotkey = "F10" },
            new TabInfo { Tab = CommandTab.Trends, Label = "TENDENCIAS", Short = "TENDE", Hotkey = "T" },
        };

        public IReadOnlyList<TabInfo> Tabs => _tabs;

        public CommandTab Selected { get; private set; } = CommandTab.Command;

        public int Revision { get; private set; }

        /// <summary>Pestaña recuadrada por la instrucción inicial (0.0.76); null sin recuadro.</summary>
        public CommandTab? Marked { get; private set; }

        /// <summary>Recuadra una pestaña (o ninguna). Devuelve si cambió.</summary>
        public bool Mark(CommandTab? tab)
        {
            if (Marked == tab) return false;
            Marked = tab;
            Revision++;
            return true;
        }

        public TabInfo Get(CommandTab tab) => _tabs[(int)tab];

        /// <summary>Selecciona si está disponible. Devuelve false si está bloqueada.</summary>
        public bool Select(CommandTab tab)
        {
            if (!Get(tab).Available) return false;
            if (Selected != tab)
            {
                Selected = tab;
                Revision++;
            }

            return true;
        }

        public void Refresh(UnlockState unlocks)
        {
            bool changed = false;
            foreach (TabInfo tab in _tabs)
            {
                bool available = tab.UnlockId == null
                    || (unlocks != null && unlocks.Definitions.Contains(tab.UnlockId) && unlocks.IsUnlocked(tab.UnlockId));
                if (available != tab.Available)
                {
                    tab.Available = available;
                    changed = true;
                }
            }

            if (!Get(Selected).Available)
            {
                Selected = CommandTab.Command;
                changed = true;
            }

            if (changed) Revision++;
        }
    }
}
