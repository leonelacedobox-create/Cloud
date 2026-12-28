using System;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Economy.Personnel
{
    public enum RearResult : byte
    {
        Ok = 0,

        /// <summary>Sin jefatura de personal en la partida.</summary>
        NotReady = 1,

        Invalid = 2,

        /// <summary>La plantilla con lo pedido pasaría del tope del oficio.</summary>
        AtMax = 3,

        /// <summary>El Alto Mando ya atiende hoy todas las incorporaciones que permite su cupo.</summary>
        NoQuota = 4,

        /// <summary>No queda nadie en el oficio (o nadie en servicio para reconvertir).</summary>
        NoneAvailable = 5,

        SameTrade = 6,

        NotFound = 7,

        Unchanged = 8,
    }

    /// <summary>Comprobaciones y textos comunes de las órdenes de personal (las usa también la presentación).</summary>
    public static class RearPersonnelActions
    {
        public static string Describe(RearResult r)
        {
            switch (r)
            {
                case RearResult.Ok: return "CURSADA";
                case RearResult.NotReady: return "SIN JEFATURA DE PERSONAL";
                case RearResult.AtMax: return "PLANTILLA AL TOPE DEL OFICIO";
                case RearResult.NoQuota: return "CUPO DE INCORPORACIONES DEL DÍA AGOTADO";
                case RearResult.NoneAvailable: return "SIN EFECTIVOS DISPONIBLES EN EL OFICIO";
                case RearResult.SameTrade: return "MISMO OFICIO";
                case RearResult.NotFound: return "NO CONSTA";
                case RearResult.Unchanged: return "SIN CAMBIOS";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        internal static bool Ready(SimulationContext context, out RearPersonnelState state, out RearResult result)
        {
            state = null;
            result = RearResult.NotReady;
            if (context == null || !context.Services.TryGet(out state) || state == null || !state.Configured) return false;
            result = RearResult.Ok;
            return true;
        }

        /// <summary>Efectivos que aún se pueden pedir hoy al Alto Mando.</summary>
        public static int QuotaLeft(RearPersonnelState s) => Math.Max(0, s.Commissary.Quota - s.DayRequested);

        /// <summary>Plazas del cupo diario que consume una petición (los titulares trasladados cuentan más).</summary>
        public static int QuotaCost(RearPersonnelState s, int count, bool seasoned)
        {
            int per = seasoned && s.Catalog.Service != null ? s.Catalog.Service.TransferQuota : 1;
            return count * per;
        }

        /// <summary>Horas hasta la llegada de una petición del oficio (los titulares trasladados tardan más).</summary>
        public static int ArrivalHours(RearPersonnelState s, TradeRoster r, bool seasoned)
        {
            int delay = seasoned && s.Catalog.Service != null ? s.Catalog.Service.TransferDelay : 1;
            return r.Definition.ArrivalHours * delay;
        }

        public static RearResult CanRequest(RearPersonnelState s, RearTrade trade, int count, bool seasoned = false)
        {
            TradeRoster r = s.Of(trade);
            if (r == null || count < 1 || count > RearPersonnelState.MaxRequestHeads) return RearResult.Invalid;
            if (seasoned && !s.HasExperience) return RearResult.Invalid;
            if (r.Present + r.Inbound + count > r.Definition.Max) return RearResult.AtMax;
            if (QuotaCost(s, count, seasoned) > QuotaLeft(s)) return RearResult.NoQuota;
            return RearResult.Ok;
        }

        public static RearResult CanDischarge(RearPersonnelState s, RearTrade trade)
        {
            TradeRoster r = s.Of(trade);
            if (r == null) return RearResult.Invalid;
            return r.Present > 0 ? RearResult.Ok : RearResult.NoneAvailable;
        }

        public static RearResult CanRetrain(RearPersonnelState s, RearTrade from, RearTrade to)
        {
            TradeRoster a = s.Of(from), b = s.Of(to);
            if (a == null || b == null) return RearResult.Invalid;
            if (from == to) return RearResult.SameTrade;
            if (a.OnDuty <= 0) return RearResult.NoneAvailable;
            if (b.Present + b.Inbound + 1 > b.Definition.Max) return RearResult.AtMax;
            return RearResult.Ok;
        }

        internal static void Say(SimulationContext context, RearPersonnelState state, long now, RearEntryKind kind, string text)
        {
            state.Record(now, kind, text);
            context.Log.Routine(LogChannel.Command, RearPersonnelSystem.RadioCallsign, text);
        }

        internal static long Now(RearPersonnelState state, in TickContext tick) => Math.Max(state.Now, tick.CampaignTime.TotalSeconds / 60);

        /// <summary>Tras un cambio de plantilla: recuento y efectos al momento.</summary>
        internal static void Refresh(RearPersonnelState state, long now)
        {
            state.Recount(now);
            state.Apply();
            state.Touch();
        }
    }

    /// <summary>
    /// Petición de personal al Alto Mando: llega a la base tras la demora del oficio. Desde la 0.0.57 llegan
    /// bisoños; con <see cref="Seasoned"/>, titulares trasladados de otra unidad, que tardan más y consumen
    /// más cupo.
    /// </summary>
    public sealed class RequestRearStaffCommand : ISimCommand
    {
        public RequestRearStaffCommand(RearTrade trade, int count = 1, bool seasoned = false)
        {
            Trade = trade;
            Count = count;
            Seasoned = seasoned;
        }

        public RearTrade Trade { get; }

        public int Count { get; }

        public bool Seasoned { get; }

        public string Name => "PETICIÓN DE PERSONAL";

        public RearResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RearPersonnelState s;
            RearResult result;
            if (!RearPersonnelActions.Ready(context, out s, out result))
            {
                Result = result;
                return;
            }

            Result = RearPersonnelActions.CanRequest(s, Trade, Count, Seasoned);
            if (Result != RearResult.Ok) return;
            long now = RearPersonnelActions.Now(s, tick);
            TradeRoster r = s.Of(Trade);
            RearRequest q = s.AddRequest(Trade, Count, now, now + RearPersonnelActions.ArrivalHours(s, r, Seasoned) * 60L, Seasoned);
            s.DayRequested += RearPersonnelActions.QuotaCost(s, Count, Seasoned);
            RearPersonnelActions.Say(context, s, now, RearEntryKind.Request, "PETICIÓN " + q.Number + " AL ALTO MANDO: " + RearPersonnelState.HeadsText(r.Definition, Count)
                + (s.HasExperience ? Seasoned ? ", TRASLADO DE TITULARES DE OTRA UNIDAD" : ", REEMPLAZO SIN EXPERIENCIA" : string.Empty) + ". INCORPORACIÓN PREVISTA " + RearPersonnelState.When(q.ArrivesAt) + ". CONSUMO TRAS LA LLEGADA: "
                + RearPersonnelState.Amount(s.DailyNeed + Count * r.Definition.Rations * s.Share) + " RACIONES DIARIAS.");
            RearPersonnelActions.Refresh(s, now);
        }
    }

    /// <summary>Anula una petición en curso; el cupo del día no se recupera.</summary>
    public sealed class CancelRearRequestCommand : ISimCommand
    {
        public CancelRearRequestCommand(int number)
        {
            Number = number;
        }

        public int Number { get; }

        public string Name => "ANULACIÓN DE PETICIÓN DE PERSONAL";

        public RearResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RearPersonnelState s;
            RearResult result;
            if (!RearPersonnelActions.Ready(context, out s, out result))
            {
                Result = result;
                return;
            }

            for (int i = 0; i < s.Requests.Count; i++)
            {
                RearRequest q = s.Requests[i];
                if (q.Number != Number) continue;
                long now = RearPersonnelActions.Now(s, tick);
                TradeRoster r = s.Of(q.Trade);
                s.RemoveRequestAt(i);
                RearPersonnelActions.Say(context, s, now, RearEntryKind.Request, "PETICIÓN " + q.Number + " ANULADA: " + (r != null ? RearPersonnelState.HeadsText(r.Definition, q.Count) : q.Count + " EFECTIVOS")
                    + " NO SE INCORPORAN.");
                RearPersonnelActions.Refresh(s, now);
                Result = RearResult.Ok;
                return;
            }

            Result = RearResult.NotFound;
        }
    }

    /// <summary>
    /// Baja de un efectivo: pasa a la reserva del Alto Mando y deja de consumir raciones. Sin número de
    /// filiación causa baja el más moderno del oficio.
    /// </summary>
    public sealed class DischargeRearStaffCommand : ISimCommand
    {
        public DischargeRearStaffCommand(RearTrade trade, int serial = 0)
        {
            Trade = trade;
            Serial = serial;
        }

        public RearTrade Trade { get; }

        public int Serial { get; }

        public string Name => "BAJA DE PERSONAL";

        public RearResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RearPersonnelState s;
            RearResult result;
            if (!RearPersonnelActions.Ready(context, out s, out result))
            {
                Result = result;
                return;
            }

            Result = RearPersonnelActions.CanDischarge(s, Trade);
            if (Result != RearResult.Ok) return;
            long now = RearPersonnelActions.Now(s, tick);
            RearStaffMember m = Serial > 0 ? s.Find(Serial) : s.Newest(Trade, false, now);
            if (m == null || m.Trade != Trade)
            {
                Result = RearResult.NotFound;
                return;
            }

            TradeRoster r = s.Of(Trade);
            s.RemoveMember(m);
            r.TotalDischarged++;
            s.TotalDischarges++;
            RearPersonnelActions.Say(context, s, now, RearEntryKind.Discharge, "BAJA EN LA PLANTILLA: " + m.Name + ", " + r.Definition.Singular
                + (s.HasExperience ? " " + s.GradeName(m.Grade) : string.Empty) + " CON "
                + s.DaysInTrade(m) + " DÍAS EN EL OFICIO, PASA A LA RESERVA DEL ALTO MANDO. " + r.Definition.Name + ": " + (r.Present - 1) + " DE " + r.Definition.Establishment + ".");
            RearPersonnelActions.Refresh(s, now);
        }
    }

    /// <summary>
    /// Reconversión: el efectivo en su puesto con menos experiencia de un oficio pasa a otro y queda en
    /// instrucción las horas del oficio de destino; mientras tanto come pero no rinde, empieza de cero su
    /// antigüedad y conserva solo la parte de su experiencia que fija el servicio (0.0.57).
    /// </summary>
    public sealed class RetrainRearStaffCommand : ISimCommand
    {
        public RetrainRearStaffCommand(RearTrade from, RearTrade to)
        {
            From = from;
            To = to;
        }

        public RearTrade From { get; }

        public RearTrade To { get; }

        public string Name => "RECONVERSIÓN DE PERSONAL";

        public RearResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RearPersonnelState s;
            RearResult result;
            if (!RearPersonnelActions.Ready(context, out s, out result))
            {
                Result = result;
                return;
            }

            Result = RearPersonnelActions.CanRetrain(s, From, To);
            if (Result != RearResult.Ok) return;
            long now = RearPersonnelActions.Now(s, tick);
            RearStaffMember m = s.Newest(From, true, now);
            if (m == null)
            {
                Result = RearResult.NoneAvailable;
                return;
            }

            TradeRoster a = s.Of(From), b = s.Of(To);
            m.Trade = To;
            m.Origin = RearOrigin.Retrained;
            m.Since = now;
            m.TrainingUntil = now + b.Definition.RetrainHours * 60L;
            ExperienceDefinition service = s.Catalog.Service;
            s.SetExperience(m, m.Experience * (service != null ? service.RetainShare : 0));
            a.TotalRetrainedOut++;
            b.TotalRetrainedIn++;
            s.TotalRetrained++;
            RearPersonnelActions.Say(context, s, now, RearEntryKind.Retrain, "RECONVERSIÓN: " + m.Name + " DEJA " + a.Definition.Name + " Y PASA A " + b.Definition.Name
                + "; EN INSTRUCCIÓN HASTA " + RearPersonnelState.When(m.TrainingUntil) + (s.HasExperience ? ". SE INCORPORA COMO " + s.GradeName(m.Grade) : string.Empty) + ".");
            RearPersonnelActions.Refresh(s, now);
        }
    }

    /// <summary>
    /// Instrucción intensiva de los bisoños de un oficio (0.0.57): aprenden más deprisa y con menos
    /// accidentes, a costa del rendimiento de los titulares que los instruyen.
    /// </summary>
    public sealed class SetTradeInstructionCommand : ISimCommand
    {
        public SetTradeInstructionCommand(RearTrade trade, bool on)
        {
            Trade = trade;
            On = on;
        }

        public RearTrade Trade { get; }

        public bool On { get; }

        public string Name => "INSTRUCCIÓN INTENSIVA";

        public RearResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RearPersonnelState s;
            RearResult result;
            if (!RearPersonnelActions.Ready(context, out s, out result))
            {
                Result = result;
                return;
            }

            TradeRoster r = s.Of(Trade);
            ExperienceDefinition ins = s.Catalog.Instruction;
            if (r == null || ins == null || !s.HasExperience)
            {
                Result = RearResult.Invalid;
                return;
            }

            if (r.Instruction == On)
            {
                Result = RearResult.Unchanged;
                return;
            }

            long now = RearPersonnelActions.Now(s, tick);
            r.Instruction = On;
            RearPersonnelActions.Refresh(s, now);
            string text = On
                ? ins.Name + " EN " + r.Definition.Name + ": " + r.Greens + " BISOÑOS EN SU PUESTO, " + r.Tutors + " INSTRUCTORES DISPONIBLES. APRENDIZAJE x"
                  + ins.LearnRate.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + ", RENDIMIENTO DE LOS INSTRUCTORES −" + Math.Round(ins.TutorCost * 100) + " %."
                : "FIN DE LA " + ins.Name + " EN " + r.Definition.Name + ": LOS TITULARES VUELVEN A JORNADA COMPLETA.";
            RearPersonnelActions.Say(context, s, now, RearEntryKind.Instruction, text);
            Result = RearResult.Ok;
        }
    }

    /// <summary>Orden de racionamiento: ración normal, reducida o mínima en todas las comidas.</summary>
    public sealed class SetRationOrderCommand : ISimCommand
    {
        public SetRationOrderCommand(int level)
        {
            Level = level;
        }

        public int Level { get; }

        public string Name => "ORDEN DE RACIONAMIENTO";

        public RearResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RearPersonnelState s;
            RearResult result;
            if (!RearPersonnelActions.Ready(context, out s, out result))
            {
                Result = result;
                return;
            }

            if (s.Catalog.RationOrderOf(Level) == null)
            {
                Result = RearResult.Invalid;
                return;
            }

            if (Level == s.RationOrder)
            {
                Result = RearResult.Unchanged;
                return;
            }

            long now = RearPersonnelActions.Now(s, tick);
            int before = s.RationOrder;
            s.RationOrder = Level;
            RearPersonnelActions.Say(context, s, now, RearEntryKind.Order, "ORDEN DE RACIONAMIENTO: " + s.OrderName(Level) + " (ANTES " + s.OrderName(before) + "). CONSUMO "
                + RearPersonnelState.Amount(s.DailyNeed) + " RACIONES DIARIAS; EXISTENCIAS PARA " + RearPersonnelState.Days(s.DaysLeft) + ".");
            RearPersonnelActions.Refresh(s, now);
            Result = RearResult.Ok;
        }
    }

    /// <summary>Prioridad de un oficio en el reparto cuando no alcanzan las raciones.</summary>
    public sealed class SetRationPriorityCommand : ISimCommand
    {
        public SetRationPriorityCommand(RearTrade trade, bool priority)
        {
            Trade = trade;
            Priority = priority;
        }

        public RearTrade Trade { get; }

        public bool Priority { get; }

        public string Name => "PRIORIDAD EN EL REPARTO DE RACIONES";

        public RearResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RearPersonnelState s;
            RearResult result;
            if (!RearPersonnelActions.Ready(context, out s, out result))
            {
                Result = result;
                return;
            }

            TradeRoster r = s.Of(Trade);
            if (r == null)
            {
                Result = RearResult.Invalid;
                return;
            }

            if (r.Priority == Priority)
            {
                Result = RearResult.Unchanged;
                return;
            }

            long now = RearPersonnelActions.Now(s, tick);
            r.Priority = Priority;
            RearPersonnelActions.Say(context, s, now, RearEntryKind.Order, Priority
                ? "PRIORIDAD EN EL REPARTO DE RACIONES PARA " + r.Definition.Name + ": COMEN ANTES QUE EL RESTO SI NO ALCANZA."
                : "SE RETIRA LA PRIORIDAD EN EL REPARTO DE RACIONES A " + r.Definition.Name + ".");
            s.Touch();
            Result = RearResult.Ok;
        }
    }
}
