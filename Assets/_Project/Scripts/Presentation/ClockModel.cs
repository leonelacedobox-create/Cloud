using System.Globalization;
using Retaguardia.Core;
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

        // Lo último compuesto (0.0.73): el reloj se refresca en cada cuadro y sus textos solo cambian con el
        // minuto de campaña, la cadencia o la falla.
        private long _minute = long.MinValue;
        private SimSpeed _statusSpeed;
        private bool _statusFaulted, _statusSet;

        public void Refresh(GameManager game)
        {
            CampaignTime now = game.CurrentTime;
            Phase = game.CurrentPhase;
            Speed = game.Speed;
            Faulted = game.State == GameState.Faulted;
            LowVisibility = Phase.IsLowVisibility();
            long minute = now.TotalSeconds / CampaignTime.SecondsPerMinute;
            if (minute != _minute)
            {
                _minute = minute;
                TimeText = now.ToString();
            }

            PhaseText = Phase.ToLabel();
            if (_statusSet && Speed == _statusSpeed && Faulted == _statusFaulted) return;
            _statusSet = true;
            _statusSpeed = Speed;
            _statusFaulted = Faulted;
            StatusText = Faulted ? "FALLA: SIMULACIÓN DETENIDA"
                : Speed == SimSpeed.Paused ? "RELOJ EN PAUSA"
                : string.Format(CultureInfo.InvariantCulture, "CADENCIA {0}", Speed.ToLabel().ToUpperInvariant());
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
