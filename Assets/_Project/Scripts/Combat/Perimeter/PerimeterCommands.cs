using System;
using System.Globalization;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Perimeter
{
    /// <summary>Resultado de una orden al mando del perímetro.</summary>
    public enum PerimeterResult : byte
    {
        Invalid = 0,
        Locked = 1,
        NoChange = 2,
        NoMaterial = 3,
        Done = 4,

        /// <summary>El sector ha caído (0.0.46): sin guarnición ni posiciones que mandar.</summary>
        Fallen = 5,
    }

    public static class PerimeterResults
    {
        public static string Label(PerimeterResult result)
        {
            switch (result)
            {
                case PerimeterResult.Locked: return "SIN ENLACE CON LOS SECTORES";
                case PerimeterResult.NoChange: return "SIN CAMBIOS";
                case PerimeterResult.NoMaterial: return "MATERIAL INSUFICIENTE EN BASE CENTRAL";
                case PerimeterResult.Done: return "ORDEN CURSADA";
                case PerimeterResult.Fallen: return "SECTOR CAÍDO";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }

    /// <summary>
    /// Postura de la guarnición de un sector (0.0.41): VIGILANCIA NORMAL, ALERTA REFORZADA o MÁXIMA
    /// ALERTA. Más alerta detecta antes y desgasta menos las posiciones, a cambio de más consumo de
    /// munición y suministros y obras más lentas.
    /// </summary>
    public sealed class SetSectorPostureCommand : ISimCommand
    {
        public SetSectorPostureCommand(string sectorId, SectorPosture posture)
        {
            SectorId = sectorId ?? string.Empty;
            Posture = posture;
        }

        public string SectorId { get; }

        public SectorPosture Posture { get; }

        public string Name => "POSTURA DE SECTOR";

        public PerimeterResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            PerimeterState state;
            FrontSector sector;
            if (!context.Services.TryGet(out state) || Posture > SectorPosture.Maximum || (sector = state.Find(SectorId)) == null)
            {
                Result = PerimeterResult.Invalid;
                return;
            }

            if (!state.Active)
            {
                Result = PerimeterResult.Locked;
                return;
            }

            if (sector.Fallen)
            {
                Result = PerimeterResult.Fallen;
                return;
            }

            if (sector.Posture == Posture)
            {
                Result = PerimeterResult.NoChange;
                return;
            }

            SectorPosture before = sector.Posture;
            sector.Posture = Posture;
            state.ApplyPosture(sector);
            state.Touch();
            string text = sector.Callsign + ": " + PerimeterState.Label(Posture) + " (ANTES " + PerimeterState.Label(before) + "). " + Effects(Posture);
            if (Posture > before) context.Log.Priority(LogChannel.Combat, PerimeterState.Callsign, text);
            else context.Log.Routine(LogChannel.Combat, PerimeterState.Callsign, text);
            Result = PerimeterResult.Done;
        }

        /// <summary>Efectos de la postura para el parte: "CONSUMO ×1.6, DESGASTE ×0.5, OBRAS AL 50 %".</summary>
        /// <summary>El mismo texto que <see cref="Effects"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddEffects(TextComposer into, SectorPosture posture)
        {
            if (posture == SectorPosture.Normal) return into.Add("CONSUMO Y OBRAS A RITMO NORMAL");
            into.Add("CONSUMO DEL SECTOR ×").Add(PerimeterState.UpkeepFactor(posture), "0.##").Add(", DESGASTE DE POSICIONES ×").Add(PerimeterState.WearFactor(posture), "0.##")
                .Add(", VIGILANCIA +").Add(Math.Round(PerimeterState.WatchBonus(posture) * 100), "0").Add(" PUNTOS, OBRAS AL ");
            return PerimeterState.AddPercent(into, PerimeterState.WorksFactor(posture));
        }

        public static string Effects(SectorPosture posture)
        {
            if (posture == SectorPosture.Normal) return "CONSUMO Y OBRAS A RITMO NORMAL";
            return "CONSUMO DEL SECTOR ×" + PerimeterState.UpkeepFactor(posture).ToString("0.##", CultureInfo.InvariantCulture)
                + ", DESGASTE DE POSICIONES ×" + PerimeterState.WearFactor(posture).ToString("0.##", CultureInfo.InvariantCulture)
                + ", VIGILANCIA +" + Math.Round(PerimeterState.WatchBonus(posture) * 100).ToString("0", CultureInfo.InvariantCulture)
                + " PUNTOS, OBRAS AL " + PerimeterState.Percent(PerimeterState.WorksFactor(posture));
        }
    }

    /// <summary>
    /// Obra sobre una posición (0.0.41): sin construir, la construye con material de Base Central
    /// (sale con el destacamento de zapadores y tarda el traslado hasta el sector); construida y
    /// dañada, pone su reparación al frente de la cola del sector.
    /// </summary>
    public sealed class OrderFortificationCommand : ISimCommand
    {
        public OrderFortificationCommand(string positionId)
        {
            PositionId = positionId ?? string.Empty;
        }

        public string PositionId { get; }

        public string Name => "OBRA DE FORTIFICACIÓN";

        public PerimeterResult Result { get; private set; }

        /// <summary>Obra abierta o adelantada.</summary>
        public int JobId { get; private set; }

        /// <summary>Material que falta en Base Central (vacío si alcanza).</summary>
        public string Missing { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            PerimeterState state;
            EconomyState economy;
            FieldPosition position;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out economy) || (position = state.FindPosition(PositionId)) == null)
            {
                Result = PerimeterResult.Invalid;
                return;
            }

            IUnlockQuery unlocks;
            if (!state.Active || (position.Definition.Unlock.Length > 0 && (!context.Services.TryGet(out unlocks) || !unlocks.IsUnlocked(position.Definition.Unlock))))
            {
                Result = PerimeterResult.Locked;
                return;
            }

            FrontSector sector = position.Sector;
            if (sector.Fallen)
            {
                Result = PerimeterResult.Fallen;
                return;
            }

            string origin = PerimeterState.Callsign;
            if (!position.Built)
            {
                if (position.Job != null)
                {
                    Result = PerimeterResult.NoChange;
                    return;
                }

                if (!economy.Base.TrySpend(position.Definition.Cost))
                {
                    Missing = MissingText(economy, position.Definition.Cost);
                    Result = PerimeterResult.NoMaterial;
                    context.Log.Routine(LogChannel.Combat, origin, sector.Callsign + ": SIN MATERIAL PARA " + position.Name + ". FALTA " + Missing);
                    return;
                }

                var job = new FortificationJob(state.NextJobId++, FortificationJobKind.Build, position, false)
                {
                    TransitMinutes = TransitMinutes(sector),
                    Total = position.Definition.BuildHours * 60,
                };
                position.Job = job;
                sector.JobList.Add(job);
                state.Touch();
                JobId = job.Id;
                context.Log.Routine(LogChannel.Combat, origin, sector.Callsign + ": ORDEN DE CONSTRUIR " + position.Name + ". MATERIAL EN CAMINO DESDE BASE CENTRAL ("
                    + position.Definition.Cost.Describe(economy.Catalog) + "), LLEGADA EN " + Hours(job.TransitMinutes) + "; " + Hours(job.Total) + " DE TRABAJO DE UNA SECCIÓN DE ZAPADORES");
                Result = PerimeterResult.Done;
                return;
            }

            if (position.Condition >= 1 - 1e-9 && position.Job == null)
            {
                Result = PerimeterResult.NoChange;
                return;
            }

            FortificationJob current = position.Job;
            if (current != null && sector.JobList.Count > 0 && sector.JobList[0] == current)
            {
                Result = PerimeterResult.NoChange;
                return;
            }

            if (current == null)
            {
                current = new FortificationJob(state.NextJobId++, FortificationJobKind.Repair, position, false)
                {
                    Total = Math.Max(1, position.MaxIntegrity - position.Integrity),
                };
                position.Job = current;
            }
            else
            {
                sector.JobList.Remove(current);
            }

            sector.JobList.Insert(0, current);
            state.Touch();
            JobId = current.Id;
            context.Log.Routine(LogChannel.Combat, origin, sector.Callsign + ": REPARACIÓN PRIORITARIA DE " + position.Name + " (AL " + PerimeterState.Percent(position.Condition) + ")");
            Result = PerimeterResult.Done;
        }

        /// <summary>Minutos de traslado del material desde Base Central hasta el sector.</summary>
        public static double TransitMinutes(FrontSector sector) => Math.Ceiling(sector.Sector.DistanceKm / PerimeterState.TransitKmh * 60);

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddHours(TextComposer into, double minutes)
        {
            double h = Math.Max(0, minutes) / 60;
            return (h < 10 ? into.Add(h, "0.#") : into.Add(Math.Round(h), "0")).Add(" H");
        }

        public static string Hours(double minutes)
        {
            double h = Math.Max(0, minutes) / 60;
            return h < 10 ? h.ToString("0.#", CultureInfo.InvariantCulture) + " H" : Math.Round(h).ToString("0", CultureInfo.InvariantCulture) + " H";
        }

        /// <summary>Lo que falta en Base Central: "40 CHATARRA, 2 PALÉS VACÍOS".</summary>
        /// <summary>El mismo texto que <see cref="MissingText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddMissingText(TextComposer into, EconomyState economy, Data.Items.ItemBundle cost)
        {
            bool any = false;
            for (int i = 0; i < cost.Count; i++)
            {
                double lack = cost[i].Amount - economy.Base.Get(cost[i].Item);
                if (lack <= 1e-9) continue;
                if (any) into.Add(", ");
                any = true;
                into.Add(Math.Ceiling(lack), "0").Add(' ').Add(economy.Catalog[cost[i].Item].Name);
            }

            return into;
        }

        public static string MissingText(EconomyState economy, Data.Items.ItemBundle cost)
        {
            var parts = new System.Text.StringBuilder();
            for (int i = 0; i < cost.Count; i++)
            {
                double lack = cost[i].Amount - economy.Base.Get(cost[i].Item);
                if (lack <= 1e-9) continue;
                if (parts.Length > 0) parts.Append(", ");
                parts.Append(Math.Ceiling(lack).ToString("0", CultureInfo.InvariantCulture)).Append(' ').Append(economy.Catalog[cost[i].Item].Name);
            }

            return parts.ToString();
        }
    }

    /// <summary>
    /// Anula una obra (0.0.41). Una construcción cuyo material aún no ha llegado lo devuelve a Base
    /// Central; empezado el trabajo, el material queda en el sector y se pierde lo hecho.
    /// </summary>
    public sealed class CancelFortificationCommand : ISimCommand
    {
        public CancelFortificationCommand(int jobId)
        {
            JobId = jobId;
        }

        public int JobId { get; }

        public string Name => "ANULACIÓN DE OBRA DE FORTIFICACIÓN";

        public PerimeterResult Result { get; private set; }

        public bool Refunded { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            PerimeterState state;
            EconomyState economy;
            FortificationJob job;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out economy) || (job = state.FindJob(JobId)) == null)
            {
                Result = PerimeterResult.Invalid;
                return;
            }

            FieldPosition position = job.Position;
            job.Sector.JobList.Remove(job);
            position.Job = null;
            string text;
            if (job.Kind == FortificationJobKind.Build && job.Progress <= 1e-9)
            {
                economy.Base.AddAll(position.Definition.Cost);
                Refunded = true;
                text = job.Sector.Callsign + ": ANULADA LA CONSTRUCCIÓN DE " + position.Name + ". EL MATERIAL VUELVE A BASE CENTRAL";
            }
            else if (job.Kind == FortificationJobKind.Build)
            {
                text = job.Sector.Callsign + ": ANULADA LA CONSTRUCCIÓN DE " + position.Name + " AL " + PerimeterState.Percent(job.Fraction) + ". EL MATERIAL EMPLEADO SE PIERDE";
            }
            else
            {
                if (job.Auto) job.Sector.AutoRepair = false;
                text = job.Sector.Callsign + ": ANULADA LA REPARACIÓN DE " + position.Name + " (AL " + PerimeterState.Percent(position.Condition) + ")"
                    + (job.Auto ? ". MANTENIMIENTO AUTOMÁTICO DEL SECTOR SUSPENDIDO" : string.Empty);
            }

            state.Touch();
            context.Log.Routine(LogChannel.Combat, PerimeterState.Callsign, text);
            Result = PerimeterResult.Done;
        }
    }

    /// <summary>Activa o suspende el mantenimiento automático de las posiciones de un sector (0.0.41).</summary>
    public sealed class SetAutoRepairCommand : ISimCommand
    {
        public SetAutoRepairCommand(string sectorId, bool enabled)
        {
            SectorId = sectorId ?? string.Empty;
            Enabled = enabled;
        }

        public string SectorId { get; }

        public bool Enabled { get; }

        public string Name => "MANTENIMIENTO DE POSICIONES";

        public PerimeterResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            PerimeterState state;
            FrontSector sector;
            if (!context.Services.TryGet(out state) || (sector = state.Find(SectorId)) == null)
            {
                Result = PerimeterResult.Invalid;
                return;
            }

            if (!state.Active)
            {
                Result = PerimeterResult.Locked;
                return;
            }

            if (sector.AutoRepair == Enabled)
            {
                Result = PerimeterResult.NoChange;
                return;
            }

            sector.AutoRepair = Enabled;
            state.Touch();
            context.Log.Routine(LogChannel.Combat, PerimeterState.Callsign, sector.Callsign + (Enabled
                ? ": MANTENIMIENTO AUTOMÁTICO EN SERVICIO. LOS ZAPADORES REPARAN LAS POSICIONES POR DEBAJO DEL " + PerimeterState.Percent(PerimeterState.AutoRepairBelow)
                : ": MANTENIMIENTO AUTOMÁTICO SUSPENDIDO. SOLO REPARACIONES POR ORDEN DEL MANDO"));
            Result = PerimeterResult.Done;
        }
    }
}
