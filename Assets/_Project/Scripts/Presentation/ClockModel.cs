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

        public void Refresh(GameManager game)
        {
            CampaignTime now = game.CurrentTime;
            Phase = game.CurrentPhase;
            Speed = game.Speed;
            Faulted = game.State == GameState.Faulted;
            LowVisibility = Phase.IsLowVisibility();
            TimeText = now.ToString();
            PhaseText = Phase.ToLabel();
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
