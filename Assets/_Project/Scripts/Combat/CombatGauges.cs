using System;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Morale;
using Retaguardia.Core.Trends;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Combat
{
    /// <summary>Indicadores del frente para el registrador de tendencias (0.0.74). Sin enlace con el frente leen NaN.</summary>
    public static class CombatGauges
    {
        public const string IntegrityMean = "cmb.integrity.mean";
        public const string IntegrityWorst = "cmb.integrity.worst";
        public const string EnduranceWorst = "cmb.endurance.worst";
        public const string MoraleRear = "cmb.morale.rear";
        public const string MoraleFront = "cmb.morale.front";
        public const string Men = "cmb.men";

        /// <summary>Cartuchos disparados en la campaña, todos los calibres (0.0.92).</summary>
        public const string FiredTotal = "cmb.fired.total";

        /// <summary>Alertas de frente abiertas y, de ellas, sin acuse de recibo (0.0.92).</summary>
        public const string AlertsOpen = "cmb.alerts.open";
        public const string AlertsUnacknowledged = "cmb.alerts.unacked";

        public static void Register(GaugeRegistry gauges, SectorIntegrityState integrity, EnduranceState endurance, GarrisonState garrison, MoraleState morale)
        {
            gauges.Register(IntegrityMean, () => Integrity(integrity, false));
            gauges.Register(IntegrityWorst, () => Integrity(integrity, true));
            gauges.Register(EnduranceWorst, () => WorstEndurance(endurance));
            gauges.Register(MoraleRear, () => morale != null && morale.Configured && morale.Started ? morale.RearMorale : double.NaN);
            gauges.Register(MoraleFront, () => SquadMorale(garrison));
            gauges.Register(Men, () => MenInLine(garrison));
            // 0.0.75: lecturas por sector para las fichas del glosario ("integrity:sec.pn", "endurance:sec.pn").
            gauges.RegisterFamily(GaugeKeys.Integrity, id => SectorIntegrityOf(integrity, id));
            gauges.RegisterFamily(GaugeKeys.Endurance, id => SectorEnduranceOf(endurance, id));
        }

        /// <summary>
        /// Consumo y alertas para el parte de ausencia (0.0.92): cartuchos disparados por calibre ("fired:cal.9mm") y en
        /// total, y alertas abiertas y sin acuse. Sin enlace con el frente leen NaN.
        /// </summary>
        public static void RegisterSupply(GaugeRegistry gauges, Ammunition.AmmunitionState ammo, Alerts.FrontAlertState alerts)
        {
            gauges.Register(FiredTotal, () => FiredOf(ammo, null));
            gauges.RegisterFamily(GaugeKeys.Fired, id => ammo == null ? null : (Func<double>)(() => FiredOf(ammo, id)));
            gauges.Register(AlertsOpen, () => alerts != null && alerts.Configured ? alerts.Count(false) : double.NaN);
            gauges.Register(AlertsUnacknowledged, () => alerts != null && alerts.Configured ? alerts.Count(true) : double.NaN);
        }

        private static double FiredOf(Ammunition.AmmunitionState ammo, string caliberId)
        {
            if (ammo == null) return double.NaN;
            long fired = 0;
            bool found = caliberId == null;
            foreach (Ammunition.AmmoCaliber c in ammo.Calibers)
            {
                if (caliberId != null && c.Definition.Id != caliberId) continue;
                fired += c.Fired;
                found = true;
            }

            return found ? fired : double.NaN;
        }

        /// <summary>Integridad del sector (0 si cayó); nulo si el perímetro no tiene ese sector.</summary>
        private static Func<double> SectorIntegrityOf(SectorIntegrityState state, string sectorId)
        {
            if (state == null) return null;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorIntegrity s = state.Sectors[i];
                if (s.Sector.Id != sectorId) continue;
                return () => !state.Active ? double.NaN : s.Fallen ? 0 : s.Index;
            }

            return null;
        }

        /// <summary>Horas de combate del sector al consumo actual (NaN sin seguimiento).</summary>
        private static Func<double> SectorEnduranceOf(EnduranceState state, string sectorId)
        {
            if (state == null) return null;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorEndurance e = state.Sectors[i];
                if (e.Front.Sector.Id != sectorId) continue;
                return () => state.EnduranceActive && e.Tracked ? e.Hours : double.NaN;
            }

            return null;
        }

        /// <summary>Índice medio (o el mínimo) de los sectores en pie, de 0 a 1.</summary>
        public static double Integrity(SectorIntegrityState state, bool worst)
        {
            if (state == null || !state.Active) return double.NaN;
            double sum = 0, min = double.PositiveInfinity;
            int n = 0;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorIntegrity s = state.Sectors[i];
                if (s.Fallen) continue;
                sum += s.Index;
                if (s.Index < min) min = s.Index;
                n++;
            }

            if (n == 0) return 0;
            return worst ? min : sum / n;
        }

        /// <summary>Horas de combate que le quedan al sector con menos autonomía (infinito si ninguno consume).</summary>
        public static double WorstEndurance(EnduranceState state)
        {
            if (state == null || !state.EnduranceActive) return double.NaN;
            double min = double.PositiveInfinity;
            bool any = false;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorEndurance e = state.Sectors[i];
                if (!e.Tracked || double.IsNaN(e.Hours)) continue;
                any = true;
                if (e.Hours < min) min = e.Hours;
            }

            return any ? min : double.NaN;
        }

        /// <summary>Moral media de las escuadras en su sector.</summary>
        public static double SquadMorale(GarrisonState garrison)
        {
            if (garrison == null) return double.NaN;
            double sum = 0;
            int n = 0;
            for (int i = 0; i < garrison.Squads.Count; i++)
            {
                Squad q = garrison.Squads[i];
                if (!q.InSector) continue;
                sum += q.Morale;
                n++;
            }

            return n > 0 ? sum / n : double.NaN;
        }

        /// <summary>Hombres presentes en las escuadras de los sectores.</summary>
        public static double MenInLine(GarrisonState garrison)
        {
            if (garrison == null) return double.NaN;
            int men = 0;
            for (int i = 0; i < garrison.Squads.Count; i++)
            {
                Squad q = garrison.Squads[i];
                if (q.InSector) men += q.Present;
            }

            return men;
        }
    }
}
