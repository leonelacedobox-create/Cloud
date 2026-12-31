using System;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Línea de ayuda contextual: en ejecución UI Toolkit no muestra "tooltip", así que la
    /// descripción del elemento bajo el puntero se publica en la cabecera de la consola.
    /// </summary>
    internal sealed class HintLine
    {
        private readonly Label _label;
        private object _owner;
        private Func<string> _source;

        public HintLine(Label label)
        {
            _label = label;
        }

        /// <summary>Ajuste LÍNEA DE AYUDA (0.0.71): desactivada, la línea queda en blanco.</summary>
        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                if (!value) Ui.SetText(_label, string.Empty);
            }
        }

        private bool _enabled = true;

        /// <summary>Texto de la ayuda bajo el puntero (0.0.75: contexto de AYUDA Y GLOSARIO); vacío fuera de un elemento.</summary>
        public string Current => _source != null ? _source() ?? string.Empty : string.Empty;

        public void Attach(VisualElement element, Func<string> text)
        {
            element.RegisterCallback<PointerEnterEvent>(_ =>
            {
                _owner = element;
                _source = text;
                if (_enabled) Ui.SetText(_label, text());
            });
            element.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (_owner != element) return;
                _owner = null;
                _source = null;
                Ui.SetText(_label, string.Empty);
            });
        }

        /// <summary>Reevalúa la ayuda activa (el contenido puede cambiar mientras el puntero sigue encima).</summary>
        public void Refresh()
        {
            if (_source != null && _enabled) Ui.SetText(_label, _source());
        }
    }
}
