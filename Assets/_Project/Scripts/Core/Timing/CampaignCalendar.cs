using System;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Core.Timing
{
    /// <summary>
    /// Conversión determinista entre ciclos de simulación y tiempo de campaña.
    /// Todo se calcula con aritmética entera a partir del índice de ciclo, por lo que
    /// el calendario es idéntico sin importar la cadencia o la frecuencia de cuadros.
    /// </summary>
    public sealed class CampaignCalendar
    {
        private readonly long _campaignSecondsPerSimSecond;
        private readonly long _ticksPerSecond;

        public CampaignCalendar(int ticksPerSecond, int campaignSecondsPerSimSecond, CampaignTime start, int dawnHour, int duskHour)
        {
            Guard.InRange(ticksPerSecond, 1, TickEngine.MaxTicksPerSecond, nameof(ticksPerSecond));
            Guard.InRange(campaignSecondsPerSimSecond, 1, CampaignTime.SecondsPerDay, nameof(campaignSecondsPerSimSecond));
            Guard.InRange(dawnHour, 0, 20, nameof(dawnHour));
            Guard.InRange(duskHour, dawnHour + 2, 22, nameof(duskHour));

            _ticksPerSecond = ticksPerSecond;
            _campaignSecondsPerSimSecond = campaignSecondsPerSimSecond;
            Start = start;
            DawnHour = dawnHour;
            DuskHour = duskHour;
        }

        /// <summary>Instante de campaña correspondiente al ciclo 0.</summary>
        public CampaignTime Start { get; }

        /// <summary>Hora de inicio del amanecer (dura una hora).</summary>
        public int DawnHour { get; }

        /// <summary>Hora de inicio del crepúsculo (dura una hora; después, noche).</summary>
        public int DuskHour { get; }

        public int TicksPerSecond => (int)_ticksPerSecond;

        /// <summary>Segundos de campaña que transcurren por segundo de simulación.</summary>
        public int CampaignSecondsPerSimSecond => (int)_campaignSecondsPerSimSecond;

        /// <summary>Segundos de campaña que cubre un ciclo (puede ser fraccionario).</summary>
        public double CampaignSecondsPerTick => _campaignSecondsPerSimSecond / (double)_ticksPerSecond;

        /// <summary>Instante de campaña al cierre del ciclo indicado.</summary>
        public CampaignTime TimeAtTick(long tick)
        {
            Guard.NonNegative(tick, nameof(tick));
            return Start.AddSeconds(checked(tick * _campaignSecondsPerSimSecond) / _ticksPerSecond);
        }

        /// <summary>Primer ciclo cuyo instante de campaña es igual o posterior a <paramref name="time"/>.</summary>
        public long FirstTickAtOrAfter(CampaignTime time)
        {
            long delta = time.TotalSeconds - Start.TotalSeconds;
            if (delta <= 0)
            {
                return 0;
            }

            // techo(delta * tps / ratio) con enteros.
            long numerator = checked(delta * _ticksPerSecond);
            return (numerator + _campaignSecondsPerSimSecond - 1) / _campaignSecondsPerSimSecond;
        }

        /// <summary>Número de ciclos que abarcan una duración de campaña (redondeo hacia arriba).</summary>
        public long TicksForCampaignSeconds(long campaignSeconds)
        {
            Guard.NonNegative(campaignSeconds, nameof(campaignSeconds));
            long numerator = checked(campaignSeconds * _ticksPerSecond);
            return (numerator + _campaignSecondsPerSimSecond - 1) / _campaignSecondsPerSimSecond;
        }

        public DayPhase PhaseAt(CampaignTime time)
        {
            int hour = time.Hour;
            if (hour == DawnHour)
            {
                return DayPhase.Dawn;
            }

            if (hour > DawnHour && hour < DuskHour)
            {
                return DayPhase.Day;
            }

            if (hour == DuskHour)
            {
                return DayPhase.Dusk;
            }

            return DayPhase.Night;
        }

        public DayPhase PhaseAtTick(long tick)
        {
            return PhaseAt(TimeAtTick(tick));
        }

        /// <summary>Descripción de la escala temporal para partes de arranque, p. ej. "1 S = 1 MIN DE CAMPAÑA".</summary>
        public string DescribeScale()
        {
            long ratio = _campaignSecondsPerSimSecond;
            if (ratio % CampaignTime.SecondsPerHour == 0)
            {
                return "1 S = " + (ratio / CampaignTime.SecondsPerHour) + " H DE CAMPAÑA";
            }

            if (ratio % CampaignTime.SecondsPerMinute == 0)
            {
                return "1 S = " + (ratio / CampaignTime.SecondsPerMinute) + " MIN DE CAMPAÑA";
            }

            return "1 S = " + ratio + " S DE CAMPAÑA";
        }

        public override string ToString()
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Calendario(inicio={0}, escala={1}, amanecer={2:00}h, crepúsculo={3:00}h)",
                Start, DescribeScale(), DawnHour, DuskHour);
        }
    }
}
