using System;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Ammunition
{
    /// <summary>
    /// Municionamiento de las guarniciones (0.0.45). Cada minuto, el fuego de posición de las escuadras
    /// (barrido, hostigamiento y, de noche, iluminación); cada 20 minutos, la reposición de su dotación a
    /// mano por cajas enteras del depósito del puesto del sector o, sin sostenimiento de los puestos, del
    /// Alto Mando. Da parte de las escuadras que pasan a munición escasa o se quedan sin ella, de las que
    /// la recuperan y de los depósitos que no pueden reponer.
    /// </summary>
    public sealed class AmmunitionSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.ammo";

        private AmmunitionState _state;
        private PerimeterState _perimeter;
        private ISectorSupply _supply;
        private readonly StringBuilder _alerts = new StringBuilder(128);
        private readonly StringBuilder _restored = new StringBuilder(128);
        private readonly StringBuilder _short = new StringBuilder(128);

        public override string Id => SystemId;

        public override string DisplayName => "MUNICIONAMIENTO DE LAS GUARNICIONES";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 15;

        protected override string Callsign => AmmunitionState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<AmmunitionState>();
            _perimeter = _state.Perimeter;
            Context.Services.TryGet(out _supply);
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_perimeter.Active) return;
            if (!_state.Active) Activate();
            _state.Minute++;
            if (_state.Minute % 60 == 0) _state.AdvanceHour();
            bool night = tick.DayPhase == DayPhase.Night;
            bool changed = false;
            for (int i = 0; i < _perimeter.Sectors.Count; i++)
            {
                FrontSector s = _perimeter.Sectors[i];
                _alerts.Length = 0;
                for (int k = 0; k < s.SquadList.Count; k++)
                {
                    Squad q = s.SquadList[k];
                    if (q.Status != SquadStatus.Posted) continue;
                    _state.Watch(q, night);
                    changed |= _state.Settle(q, _alerts);
                    changed |= q.AmmoStale;
                }

                if (_alerts.Length > 0) Report(LogChannel.Combat, Precedence.Priority, s.Callsign + ": " + _alerts);
            }

            if (_state.Minute % AmmunitionState.ResupplyMinutes == 0) changed |= Resupply();
            if (changed) _perimeter.Evaluate();
        }

        private void Activate()
        {
            _state.Active = true;
            _state.Touch();
            var sb = new StringBuilder();
            for (int i = 0; i < _state.Calibers.Count; i++)
            {
                AmmoCaliber c = _state.Calibers[i];
                long rounds = 0;
                for (int k = 0; k < _state.Garrison.Squads.Count; k++)
                {
                    Squad q = _state.Garrison.Squads[k];
                    if (q.Definition.Caliber == c.Definition) rounds += q.Rounds;
                    if (q.Definition.Sidearm == c.Definition) rounds += q.SideRounds;
                }

                if (rounds <= 0) continue;
                sb.Append(sb.Length > 0 ? ", " : string.Empty).Append(c.Short).Append(' ').Append(AmmunitionState.Num(rounds));
            }

            bool depots = _supply != null && _supply.SupplyActive;
            Report(LogChannel.Combat, Precedence.Routine, "MUNICIONAMIENTO DE LAS GUARNICIONES EN MARCHA. DOTACIÓN A MANO: " + sb + ". LAS ESCUADRAS REPONEN CADA "
                + AmmunitionState.ResupplyMinutes + " MIN POR CAJAS ENTERAS " + (depots ? "DEL DEPÓSITO DEL PUESTO DE SU SECTOR" : "QUE ENTREGA EL ALTO MANDO, A FALTA DE SOSTENIMIENTO DE LOS PUESTOS")
                + ". CON MENOS DE LA CUARTA PARTE DE SU DOTACIÓN RACIONAN EL FUEGO; SIN ELLA, LAS DOTACIONES DE ARMA SIGUEN CON SUS ARMAS CORTAS");
        }

        /// <summary>Repone la dotación a mano de las escuadras en posición. Devuelve si cambió el fuego de alguna.</summary>
        private bool Resupply()
        {
            bool depots = _supply != null && _supply.SupplyActive;
            bool changed = false;
            for (int i = 0; i < _perimeter.Sectors.Count; i++)
            {
                FrontSector s = _perimeter.Sectors[i];
                _restored.Length = 0;
                _short.Length = 0;
                for (int k = 0; k < s.SquadList.Count; k++)
                {
                    Squad q = s.SquadList[k];
                    // También se reponen las escuadras en descanso en el sector (0.0.50).
                    if (!q.InSector) continue;
                    SquadDefinition def = q.Definition;
                    AmmoStatus before = q.AmmoReported;
                    int owed = q.Owed, sideOwed = q.SideOwed;
                    if (q.Rounds < def.AmmoLoad) q.Rounds += Refill(s, def.Caliber, def.AmmoLoad - q.Rounds, depots, q, ref owed);
                    else owed = 0;
                    if (def.Sidearm != null && q.SideRounds < def.SideLoad) q.SideRounds += Refill(s, def.Sidearm, def.SideLoad - q.SideRounds, depots, q, ref sideOwed);
                    else sideOwed = 0;
                    q.Owed = owed;
                    q.SideOwed = sideOwed;
                    changed |= q.AmmoStale;
                    if (q.Ammo == before) continue;
                    _state.Settle(q, null);
                    changed = true;
                    if (q.Ammo != AmmoStatus.Normal || before == AmmoStatus.Normal) continue;
                    _restored.Append(_restored.Length > 0 ? ", " : string.Empty).Append(q.Callsign).Append(" (").Append(AmmunitionState.LoadText(q)).Append(')');
                }

                if (_restored.Length > 0)
                {
                    Report(LogChannel.Combat, Precedence.Routine, s.Callsign + ": MUNICIÓN REPUESTA " + (depots ? "DESDE EL DEPÓSITO DEL PUESTO" : "POR EL ALTO MANDO") + ". RECUPERAN EL FUEGO: " + _restored);
                }

                if (_short.Length > 0) Report(LogChannel.Combat, Precedence.Priority, s.Callsign + ": " + _short);
            }

            return changed;
        }

        /// <summary>
        /// Cajas enteras para cubrir la falta; devuelve los disparos repuestos. <paramref name="owed"/> lleva
        /// las cajas que la escuadra ya pidió sin que se le sirvieran: la falta solo se anota una vez.
        /// </summary>
        private int Refill(FrontSector s, CaliberDefinition caliber, int need, bool depots, Squad q, ref int owed)
        {
            AmmoCaliber c = _state.Of(caliber);
            if (c == null || need <= 0) return 0;
            int boxes = (need + caliber.RoundsPerBox - 1) / caliber.RoundsPerBox;
            int got;
            if (depots)
            {
                got = _supply.Draw(s.Sector, caliber.BoxItem, boxes, owed);
                c.Drawn += got;
                c.Unserved += Math.Max(0, boxes - got - owed);
                owed = boxes - got;
                if (got < boxes)
                {
                    if (!c.DepotShort[s.Index])
                    {
                        c.DepotShort[s.Index] = true;
                        _state.Touch();
                        _short.Append(_short.Length > 0 ? ". " : string.Empty).Append("EL DEPÓSITO DEL PUESTO NO TIENE CAJAS DE ").Append(caliber.ShortName)
                            .Append(": ").Append(q.Callsign).Append(" SIN REPOSICIÓN (").Append(AmmunitionState.LoadText(q)).Append(")");
                    }
                }
                else if (c.DepotShort[s.Index])
                {
                    c.DepotShort[s.Index] = false;
                    _state.Touch();
                }
            }
            else
            {
                got = boxes;
                c.HighCommand += got;
                owed = 0;
            }

            if (got > 0) _state.TotalResupplies++;
            return got * caliber.RoundsPerBox;
        }
    }
}
