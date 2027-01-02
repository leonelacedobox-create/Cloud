using System;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Endurance
{
    /// <summary>
    /// TIEMPO RESTANTE DE COMBATE (0.0.48, Frontline, orden 35, tras la recuperación de sectores), cada
    /// minuto con el municionamiento en marcha: anota los disparos del minuto, mide el tiempo de fuego de
    /// cada sector con la munición a mano, en el depósito y en camino, cambia su nivel con histéresis y da
    /// parte: al empeorar, con la precedencia del nivel y el detalle del calibre que limita; al mejorar
    /// (30 min sostenido con el margen), de rutina. Al cierre de cada hora anota el tiempo en el historial.
    /// </summary>
    public sealed class EnduranceSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "cmb.endurance";

        private EnduranceState _state;
        private AmmunitionState _ammo;

        public override string Id => SystemId;

        public override string DisplayName => "TIEMPO RESTANTE DE COMBATE";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 35;

        protected override string Callsign => EnduranceState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<EnduranceState>();
            _ammo = _state.Ammo;
            ISectorSupply supply;
            if (Context.Services.TryGet(out supply)) _state.Supply = supply;
            ISectorInbound inbound;
            if (Context.Services.TryGet(out inbound)) _state.Inbound = inbound;
        }

        public void OnRestoreCompleted(RestoreContext context) => _state.Resume();

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_ammo.Active) return;
            bool night = tick.DayPhase == DayPhase.Night;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            if (!_state.Active)
            {
                Activate(now, night);
                return;
            }

            _state.Minute++;
            _state.Now = now;
            _state.Record();
            _state.Measure(night);
            bool settling = _state.Minute <= EnduranceState.SettleMinutes;
            for (int i = 0; i < _state.Sectors.Count; i++) Evaluate(_state.Sectors[i], now, settling);
            if (_state.Minute == EnduranceState.SettleMinutes) Summary();
            if (_state.Minute % 60 == 0) _state.Sample(_state.Minute / 60);
            _state.Touch();
        }

        private void Activate(long now, bool night)
        {
            _state.Active = true;
            _state.Now = now;
            _state.Sync();
            _state.Measure(night);
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorEndurance e = _state.Sectors[i];
                e.Level = e.Worst = e.Tracked ? _state.LevelFor(e.Hours) : EnduranceLevel.Sustained;
                e.LevelSince = -1;
                e.PendingSince = -1;
            }

            _state.Touch();
        }

        /// <summary>Resumen al terminar el asentamiento: tiempo de cada sector y cómo se mide.</summary>
        private void Summary()
        {
            string clause = _state.SitrepClause();
            Report(LogChannel.Combat, Precedence.Routine, (clause.Length > 0 ? clause.Replace("TIEMPO RESTANTE DE COMBATE: ", "TIEMPO RESTANTE DE COMBATE EN SEGUIMIENTO: ") : "TIEMPO RESTANTE DE COMBATE EN SEGUIMIENTO")
                + ". CUENTA LA MUNICIÓN A MANO DE LAS ESCUADRAS EN POSICIÓN, LA DEL DEPÓSITO DE CADA PUESTO Y LA QUE VA EN CAMINO, AL CONSUMO DE LAS ÚLTIMAS 3 H Y COMO MÍNIMO AL FUEGO DE POSICIÓN; LIMITA EL CALIBRE QUE ANTES SE AGOTA");
        }

        private void Evaluate(SectorEndurance e, long now, bool settling)
        {
            if (!e.Tracked)
            {
                // Sector caído o sin nadie en posición: el seguimiento vuelve a empezar cuando haya escuadras.
                e.Level = EnduranceLevel.Sustained;
                e.PendingSince = -1;
                return;
            }

            EnduranceLevel target = _state.LevelFor(e.Hours);
            if (settling)
            {
                // Asentamiento: el nivel sigue al tiempo sin histéresis ni parte y no cuenta como el peor.
                e.Level = e.Worst = target;
                e.LevelSince = -1;
                e.PendingSince = -1;
                return;
            }

            if (target > e.Level)
            {
                Change(e, target, now, true);
                return;
            }

            EnduranceLevel better = target < e.Level ? _state.ImproveTo(e.Hours, e.Level) : e.Level;
            if (better >= e.Level)
            {
                e.PendingSince = -1;
                return;
            }

            if (e.PendingSince < 0) e.PendingSince = now;
            if (now - e.PendingSince >= EnduranceState.ImproveMinutes) Change(e, better, now, false);
        }

        private void Change(SectorEndurance e, EnduranceLevel level, long now, bool worse)
        {
            EnduranceLevel from = e.Level;
            e.Level = level;
            e.LevelSince = now;
            e.PendingSince = -1;
            if (level > e.Worst) e.Worst = level;

            // Las mejoras solo se notifican al salir de tiempo bajo o peor: entre sostenido y ajustado
            // el nivel cambia sin parte. Desde la 0.0.96 se mira antes de componer el parte, que en
            // ese caso se tiraba (584 B por cambio).
            if (!worse && from < EnduranceLevel.Low) return;
            EnduranceLevelDefinition d = _state.LevelDefinition(level);
            var sb = new StringBuilder(256);
            sb.Append(e.Front.Callsign).Append(": TIEMPO RESTANTE DE COMBATE ").Append(_state.Label(level));
            if (worse)
            {
                e.Alerts++;
                _state.TotalAlerts++;
                Context.Counters.Increment(CombatCounters.EnduranceAlerts);
                if (level >= EnduranceLevel.Critical)
                {
                    e.CriticalEntries++;
                    _state.TotalCritical++;
                    Context.Counters.Increment(CombatCounters.EnduranceCritical);
                }

                if (level == EnduranceLevel.Exhausted) _state.TotalExhausted++;
                sb.Append(": ").Append(EnduranceState.Duration(e.Hours)).Append(" AL CONSUMO ACTUAL. ").Append(_state.DetailText(e));
                if (level >= EnduranceLevel.Critical && e.Limiting != null && !double.IsInfinity(e.Hours))
                {
                    if (e.Hours * 60 < 1) sb.Append(". MUNICIÓN DE ").Append(e.Limiting.Definition.ShortName).Append(" AGOTADA EN EL SECTOR");
                    else
                    {
                        sb.Append(". AGOTAMIENTO PREVISTO HACIA LAS ").Append(ThreatState.Clock(now + (long)Math.Floor(e.Hours * 60)));
                        // El perfil de 24 h adelanta el agotamiento cuando el sector entra en sus horas de más fuego (0.0.91):
                        // el parte da también esa hora, la prudente, si la adelanta en una hora o más.
                        if (!double.IsNaN(e.ForecastHours) && e.ForecastHours <= e.Hours - 1)
                            sb.Append("; CON EL PERFIL DE FUEGO DE 24 H, HACIA LAS ").Append(ThreatState.Clock(now + (long)Math.Floor(e.ForecastHours * 60)));
                    }
                }

                Report(LogChannel.Combat, d != null ? (Precedence)d.Precedence : Precedence.Priority, sb.ToString());
                return;
            }

            sb.Append(", ").Append(EnduranceState.Duration(e.Hours)).Append(" AL CONSUMO ACTUAL");
            if (e.Limiting != null) sb.Append(" (LIMITA ").Append(EnduranceState.CaliberText(e.Limiting.Definition)).Append(')');
            Report(LogChannel.Combat, Precedence.Routine, sb.ToString());
        }
    }
}
