using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Acciones del mando sobre la red eléctrica de retaguardia.</summary>
    internal sealed class PowerActions
    {
        public Action<string> Build;
        public Action<string> Toggle;
    }

    /// <summary>
    /// RED ELÉCTRICA DE RETAGUARDIA en la pestaña INDUSTRIA: barra de demanda frente a capacidad,
    /// estado del disyuntor, gasóleo y autonomía, una fila por fuente y obras de grupo.
    /// </summary>
    internal sealed class PowerView
    {
        private readonly PowerModel _model;
        private readonly HintLine _hints;
        private readonly PowerActions _actions;
        private readonly Label _summary;
        private readonly Label _breaker;
        private readonly Label _fuel;
        private readonly VisualElement _fill;
        private readonly VisualElement _sources;
        private readonly List<SourceRow> _rows = new List<SourceRow>();
        private readonly VisualElement _buildHost;
        private readonly List<BuildRow> _build = new List<BuildRow>();

        public PowerView(PowerModel model, HintLine hints, PowerActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("RED ELÉCTRICA DE RETAGUARDIA", out body, "power");
            _summary = Ui.Text(string.Empty, "power__summary");
            body.Add(_summary);
            VisualElement bar = Ui.Box("power__bar");
            _fill = Ui.Box("power__fill");
            bar.Add(_fill);
            body.Add(bar);
            _breaker = Ui.Text(string.Empty, "power__breaker");
            body.Add(_breaker);
            _fuel = Ui.Text(string.Empty, "power__fuel");
            body.Add(_fuel);
            _sources = Ui.Box("power__sources");
            body.Add(_sources);
            _buildHost = Ui.Box("lines__build", "power__build");
            body.Add(_buildHost);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_summary, _model.SummaryText);
            Ui.SetText(_breaker, _model.BreakerText);
            Ui.SetText(_fuel, _model.FuelText);
            Ui.SetWidthPercent(_fill, Math.Min(1, _model.LoadFraction));
            Ui.Toggle(Root, "power--alert", _model.Alert);
            Ui.Toggle(_fill, "power__fill--over", _model.LoadFraction > 1 + 1e-9);

            IReadOnlyList<GeneratorCard> sources = _model.Sources;
            while (_rows.Count < sources.Count)
            {
                int index = _rows.Count;
                var row = new SourceRow(() => index < _model.Sources.Count ? _model.Sources[index].Key : null, _actions.Toggle);
                _rows.Add(row);
                _sources.Add(row.Root);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                bool visible = i < sources.Count;
                _rows[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _rows[i].Bind(sources[i]);
            }

            IReadOnlyList<GeneratorBuildOption> options = _model.BuildOptions;
            while (_build.Count < options.Count)
            {
                int index = _build.Count;
                var b = new BuildRow(() => index < _model.BuildOptions.Count ? _model.BuildOptions[index].TypeId : null, _actions.Build);
                _build.Add(b);
                _buildHost.Add(b.Root);
                _hints.Attach(b.Root, () => index < _model.BuildOptions.Count ? _model.BuildOptions[index].Name + ": " + _model.BuildOptions[index].Description : string.Empty);
            }

            for (int i = 0; i < _build.Count; i++)
            {
                bool visible = i < options.Count;
                _build[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _build[i].Bind(options[i]);
            }
        }

        private sealed class SourceRow
        {
            private readonly Label _name;
            private readonly Label _load;
            private readonly Label _status;
            private readonly VisualElement _fill;
            private readonly Button _toggle;

            public SourceRow(Func<string> key, Action<string> toggle)
            {
                Root = Ui.Box("power__source");
                _name = Ui.Text(string.Empty, "power__source-name");
                Root.Add(_name);
                VisualElement bar = Ui.Box("power__source-bar");
                _fill = Ui.Box("power__source-fill");
                bar.Add(_fill);
                Root.Add(bar);
                _load = Ui.Text(string.Empty, "power__source-load");
                Root.Add(_load);
                _status = Ui.Text(string.Empty, "power__source-status");
                Root.Add(_status);
                _toggle = Ui.Command(string.Empty, () =>
                {
                    string k = key();
                    if (k != null) toggle(k);
                }, "power__source-toggle");
                Root.Add(_toggle);
            }

            public VisualElement Root { get; }

            public void Bind(GeneratorCard c)
            {
                Ui.SetText(_name, c.Callsign + " · " + c.Name);
                Ui.SetText(_load, c.LoadText);
                Ui.SetText(_status, c.StatusText);
                Ui.SetWidthPercent(_fill, Math.Min(1, c.Load));
                _toggle.style.display = c.Fixed ? DisplayStyle.None : DisplayStyle.Flex;
                _toggle.text = c.Enabled ? "PARAR GRUPO" : "ARRANCAR GRUPO";
                Ui.Toggle(_status, "power__source-status--alert", c.Starved);
            }
        }

        private sealed class BuildRow
        {
            private readonly Button _button;
            private readonly Label _status;

            public BuildRow(Func<string> typeId, Action<string> build)
            {
                Root = Ui.Box("lines__option");
                _button = Ui.Command(string.Empty, () =>
                {
                    string id = typeId();
                    if (id != null) build(id);
                }, "lines__build-button");
                _status = Ui.Text(string.Empty, "lines__option-status");
                Root.Add(_button);
                Root.Add(_status);
            }

            public VisualElement Root { get; }

            public void Bind(GeneratorBuildOption o)
            {
                _button.text = "INSTALAR " + o.Name + " · " + o.CostText;
                _button.SetEnabled(o.CanBuild);
                Ui.SetText(_status, o.StatusText);
            }
        }
    }
}
