using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Timing;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Barra superior: identificación, indicadores de existencias y reloj con cadencia.</summary>
    internal sealed class TopBarView
    {
        private static readonly SimSpeed[] Speeds = { SimSpeed.Paused, SimSpeed.X1, SimSpeed.X2, SimSpeed.X4 };
        private static readonly string[] SpeedLabels = { "PAUSA", "X1", "X2", "X4" };

        private readonly VisualElement _chipRow;
        private readonly List<ChipView> _chips = new List<ChipView>();
        private readonly Label _time;
        private readonly Label _phase;
        private readonly VisualElement _clock;
        private readonly Button[] _speedButtons = new Button[Speeds.Length];
        private readonly HintLine _hints;
        private readonly System.Func<GameManager> _game;
        private readonly NoticeTrayModel _notices;
        private readonly Button _noticeButton;
        private int _noticesSeen = -1;

        /// <param name="openSettings">0.0.71: botón AJUSTES, que abre el panel de ajustes de mando.</param>
        /// <param name="keyLabel">0.0.71: tecla vigente de un atajo por su ajuste, para las ayudas.</param>
        /// <param name="openHelp">0.0.75: botón AYUDA, que abre la ayuda y el glosario sobre la pestaña a la vista.</param>
        /// <param name="notices">0.0.77: bandeja de avisos, cuyo botón muestra los avisos sin leer.</param>
        /// <param name="openNotices">0.0.77: botón AVISOS, que abre o cierra la bandeja.</param>
        public TopBarView(HintLine hints, System.Func<GameManager> game, System.Action openSettings = null, System.Func<string, string> keyLabel = null,
            System.Action openHelp = null, NoticeTrayModel notices = null, System.Action openNotices = null)
        {
            _hints = hints;
            _game = game;
            _notices = notices;
            System.Func<string, string> key = keyLabel ?? (id => string.Empty);
            Root = Ui.Box("top-bar");

            VisualElement ident = Ui.Box("ident");
            ident.Add(Ui.Text(GameVersion.Codename, "ident__name"));
            ident.Add(Ui.Text("PUESTO DE MANDO · " + GameVersion.Current, "ident__sub"));
            Root.Add(ident);

            _chipRow = Ui.Box("chips");
            Root.Add(_chipRow);

            _clock = Ui.Box("clock");
            _time = Ui.Text(string.Empty, "clock__time");
            _phase = Ui.Text(string.Empty, "clock__phase");
            _clock.Add(_time);
            _clock.Add(_phase);
            VisualElement speed = Ui.Box("speed");
            for (int i = 0; i < Speeds.Length; i++)
            {
                SimSpeed target = Speeds[i];
                Button b = Ui.Command(SpeedLabels[i], () => ClockModel.SetSpeed(_game(), target));
                _speedButtons[i] = b;
                speed.Add(b);
                string shortcut = target == SimSpeed.Paused ? "set.key.pause" : target == SimSpeed.X1 ? "set.key.speed1" : target == SimSpeed.X2 ? "set.key.speed2" : "set.key.speed4";
                _hints.Attach(b, () => (target == SimSpeed.Paused
                    ? "DETIENE EL RELOJ DE CAMPAÑA. LAS ÓRDENES QUEDAN EN COLA."
                    : "CADENCIA " + SpeedLabels[System.Array.IndexOf(Speeds, target)] + ": " + ((int)target) + " MINUTO(S) DE CAMPAÑA POR SEGUNDO REAL.")
                    + Bracket(key(shortcut)));
            }

            if (openSettings != null)
            {
                Button settings = Ui.Command("AJUSTES", openSettings, "top-bar__settings");
                speed.Add(settings);
                _hints.Attach(settings, () => "AJUSTES DE MANDO: AUDIO, PANTALLA, RADIO, CAMPAÑA Y TECLADO." + Bracket(key("set.key.settings")));
            }

            if (openHelp != null)
            {
                Button help = Ui.Command("AYUDA", openHelp, "top-bar__settings");
                speed.Add(help);
                _hints.Attach(help, () => "AYUDA Y GLOSARIO: TÉRMINOS, ABREVIATURAS Y LECTURAS DE LA PESTAÑA A LA VISTA." + Bracket(key("set.key.help")));
            }

            if (notices != null && openNotices != null)
            {
                _noticeButton = Ui.Command("AVISOS", openNotices, "top-bar__settings", "top-bar__notices");
                speed.Add(_noticeButton);
                _hints.Attach(_noticeButton, () => _notices.Header + "." + Bracket(key("set.key.notices")));
            }

            _clock.Add(speed);
            Root.Add(_clock);
            _hints.Attach(_clock, () => "RELOJ DE CAMPAÑA. 1 SEGUNDO REAL A X1 = 1 MINUTO DE OPERACIONES.");
        }

        public VisualElement Root { get; }

        private static string Bracket(string key) => string.IsNullOrEmpty(key) ? string.Empty : " [" + key + "]";

        /// <summary>0.0.77: rótulo del botón AVISOS con los avisos sin leer; ámbar con avisos sin leer, rojo con inmediatos.</summary>
        public void RefreshNotices()
        {
            if (_noticeButton == null || _noticesSeen == _notices.Revision) return;
            _noticesSeen = _notices.Revision;
            _noticeButton.text = _notices.Badge;
            Ui.Toggle(_noticeButton, "top-bar__notices--unread", _notices.Unread > 0);
            Ui.Toggle(_noticeButton, "top-bar__notices--urgent", _notices.UrgentUnread > 0);
            Ui.Toggle(_noticeButton, "cc-button--selected", _notices.Open);
        }

        public void RefreshFast(ClockModel clock)
        {
            Ui.SetText(_time, clock.TimeText);
            Ui.SetText(_phase, clock.PhaseText + " · " + clock.StatusText);
            Ui.Toggle(_clock, "clock--night", clock.LowVisibility);
            Ui.Toggle(_clock, "clock--fault", clock.Faulted);
            for (int i = 0; i < Speeds.Length; i++)
            {
                Ui.Toggle(_speedButtons[i], "cc-button--selected", clock.Speed == Speeds[i]);
                _speedButtons[i].SetEnabled(!clock.Faulted);
            }
        }

        public void RefreshSlow(TopBarModel model)
        {
            IReadOnlyList<ResourceChip> chips = model.Chips;
            while (_chips.Count < chips.Count)
            {
                int index = _chips.Count;
                var view = new ChipView();
                _chips.Add(view);
                _chipRow.Add(view.Root);
                _hints.Attach(view.Root, () => index < model.Chips.Count ? model.Chips[index].Tooltip : string.Empty);
            }

            for (int i = 0; i < _chips.Count; i++)
            {
                if (i < chips.Count)
                {
                    _chips[i].Root.style.display = DisplayStyle.Flex;
                    _chips[i].Bind(chips[i]);
                }
                else
                {
                    _chips[i].Root.style.display = DisplayStyle.None;
                }
            }
        }

        private sealed class ChipView
        {
            private readonly Label _abbr;
            private readonly Label _rate;
            private readonly Label _value;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;

            public ChipView()
            {
                Root = Ui.Box("chip");
                VisualElement head = Ui.Box("chip__head");
                _abbr = Ui.Text(string.Empty, "chip__abbr");
                _rate = Ui.Text(string.Empty, "chip__rate");
                head.Add(_abbr);
                head.Add(_rate);
                Root.Add(head);
                _value = Ui.Text(string.Empty, "chip__value");
                Root.Add(_value);
                _bar = Ui.Box("chip__bar");
                _fill = Ui.Box("chip__fill");
                _bar.Add(_fill);
                Root.Add(_bar);
            }

            public VisualElement Root { get; }

            public void Bind(ResourceChip chip)
            {
                Ui.SetText(_abbr, chip.Abbreviation);
                Ui.SetText(_rate, chip.RateText);
                Ui.SetText(_value, chip.Unbounded ? chip.AmountText : chip.AmountText + "/" + chip.CapacityText);
                Ui.Toggle(_rate, "chip__rate--up", chip.RateSign > 0);
                Ui.Toggle(_rate, "chip__rate--down", chip.RateSign < 0);
                Ui.Toggle(Root, "chip--warning", chip.State == FillState.Warning);
                Ui.Toggle(Root, "chip--full", chip.State == FillState.Full);
                Ui.Toggle(Root, "chip--empty", chip.State == FillState.Empty);
                _bar.style.display = chip.Unbounded ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetWidthPercent(_fill, chip.Fill);
            }
        }
    }
}
