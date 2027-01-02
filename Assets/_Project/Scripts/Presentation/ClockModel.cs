using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;

namespace Retaguardia.Presentation
{
    /// <summary>Reloj de campaña y control de cadencia.</summary>
    public sealed class ClockModel
    {
        public string TimeText { get; private set; } = string.Empty;

        public string PhaseText { get; private set; } = string.Empty;

        public string StatusText { get; private set; } = string.Empty;

        public DayPhase Phase { get; private set; }

        public SimSpeed Speed { get; private set; }

        public bool LowVisibility { get; private set; }

        public bool Faulted { get; private set; }

        /// <summary>Recomposiciones de los textos del reloj (0.0.79: solo al cambiar el minuto, la cadencia o el estado).</summary>
        public long Rebuilds { get; private set; }

        // Lo último compuesto (0.0.93): la hora y la fase del día solo muestran el minuto de campaña.
        private long _shownMinute = long.MinValue;
        private SimSpeed _shownSpeed;
        private bool _shownFaulted, _statusSet;

        // 0.0.93: la hora se compone en un búfer; en cada minuto solo asigna su cadena, que siempre es otra.
        private readonly TextComposer _text = new TextComposer(16);

        public void Refresh(GameManager game)
        {
            CampaignTime now = game.CurrentTime;
            SimSpeed speed = game.Speed;
            bool faulted = game.State == GameState.Faulted;
            long minute = now.TotalSeconds / CampaignTime.SecondsPerMinute;
            // 0.0.79: el reloj se consulta a cada cuadro; sus textos solo se recomponen cuando cambia lo que muestran.
            if (minute == _shownMinute && speed == _shownSpeed && faulted == _shownFaulted) return;
            bool minuteChanged = minute != _shownMinute;
            bool statusChanged = !_statusSet || speed != _shownSpeed || faulted != _shownFaulted;
            _shownMinute = minute;
            _shownSpeed = speed;
            _shownFaulted = faulted;
            _statusSet = true;
            Rebuilds++;
            Phase = game.CurrentPhase;
            Speed = speed;
            Faulted = faulted;
            LowVisibility = Phase.IsLowVisibility();
            if (minuteChanged) TimeText = now.AddTo(_text.Begin()).ToString(); // otro minuto, otra hora
            PhaseText = Phase.ToLabel();
            if (!statusChanged) return;
            StatusText = Faulted ? "FALLA: SIMULACIÓN DETENIDA"
                : Speed == SimSpeed.Paused ? "RELOJ EN PAUSA"
                : SpeedText(Speed);
        }

        private static string SpeedText(SimSpeed speed)
        {
            switch (speed)
            {
                case SimSpeed.X1: return "CADENCIA X1";
                case SimSpeed.X2: return "CADENCIA X2";
                case SimSpeed.X4: return "CADENCIA X4";
                default: return string.Format(CultureInfo.InvariantCulture, "CADENCIA {0}", speed.ToLabel().ToUpperInvariant());
            }
        }

        public static void SetSpeed(GameManager game, SimSpeed speed)
        {
            if (game != null && game.State == GameState.Running) game.SetSpeed(speed);
        }

        public static void TogglePause(GameManager game)
        {
            if (game != null && game.State == GameState.Running) game.TogglePause();
        }
    }
}
