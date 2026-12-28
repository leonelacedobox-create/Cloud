using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Escuadra del sector seleccionado con su fatiga, su ritmo y sus órdenes de rotación.</summary>
    public sealed class FatigueSquadRow
    {
        public int Id { get; internal set; }

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"FUS-1/HC · ESCUADRA DE FUSILEROS · AVENIDA DEL HOSPITAL".</summary>
        public string Title { get; internal set; } = string.Empty;

        public SquadStatus Status { get; internal set; }

        /// <summary>"EN POSICIÓN 18 H · 4 CONTACTOS", "EN DESCANSO 2.1 H" o "RELEVO EN CURSO: FUS-4/HC EN POSICIÓN EN 12 MIN".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>Fatiga (0–100).</summary>
        public double Fatigue { get; internal set; }

        /// <summary>Fatiga frente a 100 (0–1).</summary>
        public double Fill { get; internal set; }

        public FatigueLevel Level { get; internal set; }

        /// <summary>"FATIGA 58 · CANSADA".</summary>
        public string LevelText { get; internal set; } = string.Empty;

        /// <summary>"+2.5/H · AGOTADA EN 4.8 H", "−9/H · DESCANSADA EN 3.2 H" o "ESTABLE EN 30 (EQUILIBRIO DE LA POSTURA)".</summary>
        public string TrendText { get; internal set; } = string.Empty;

        /// <summary>"FUEGO −10 %, CONSUMO DE MUNICIÓN +12 %, BAJAS EN CONTACTO +10 %" o "SIN EFECTO EN EL COMBATE".</summary>
        public string EffectsText { get; internal set; } = string.Empty;

        public bool Resting { get; internal set; }

        public bool CanRest { get; internal set; }

        public bool CanReturn { get; internal set; }

        public bool CanRelieve { get; internal set; }

        /// <summary>Escuadra en descanso que relevaría a esta (0 sin relevo disponible).</summary>
        public int RelieverId { get; internal set; }

        /// <summary>"RELEVAR CON FUS-4/HC (FATIGA 18)" o "SIN RELEVO EN EL SECTOR".</summary>
        public string RelieveText { get; internal set; } = string.Empty;

        /// <summary>"EL PUESTO QUEDA SIN GUARNECER" si el descanso deja el acceso sin fuego.</summary>
        public string RestWarning { get; internal set; } = string.Empty;

        /// <summary>Agotada o peor en su puesto.</summary>
        public bool Alert { get; internal set; }

        /// <summary>Relevo en curso sobre la escuadra o hecho por ella.</summary>
        public bool InRelief { get; internal set; }
    }

    /// <summary>Relevo en el puesto en curso.</summary>
    public sealed class FatigueReliefRow
    {
        public int Number { get; internal set; }

        /// <summary>"RELEVO 3 · HC · AVENIDA DEL HOSPITAL · ROTACIÓN".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"FUS-4/HC (FATIGA 18) RELEVA A FUS-1/HC (FATIGA 71) · EN POSICIÓN EN 12 MIN".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>Marcha del relevo (0–1).</summary>
        public double Progress { get; internal set; }

        public bool Auto { get; internal set; }

        public bool OnSelected { get; internal set; }
    }

    /// <summary>Fatiga de un sector del frente.</summary>
    public sealed class FatigueFrontRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"PEOR 74 AGOTADA · MEDIA 52 · 1 EN DESCANSO · ROTACIÓN".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>Fatiga de la peor escuadra en posición (0–100).</summary>
        public double Worst { get; internal set; }

        public FatigueLevel Level { get; internal set; }

        public bool Auto { get; internal set; }

        public bool Selected { get; internal set; }

        public bool Fallen { get; internal set; }
    }

    /// <summary>
    /// Panel "FATIGA Y ROTACIÓN" de la pestaña FRENTE (0.0.50): peor escuadra del sector seleccionado,
    /// equilibrio de su postura y reserva de rotación; una fila por escuadra con la barra de fatiga
    /// (marcas de CANSADA, AGOTADA y EXTENUADA), su nivel, su ritmo y las horas al siguiente nivel, sus
    /// efectos en el combate, el tiempo en posición y los contactos, con DESCANSO, VOLVER AL PUESTO y
    /// RELEVAR CON; rotación automática del sector; relevos en curso en todo el frente; fatiga de los seis
    /// sectores, historial de rotaciones y totales.
    /// </summary>
    public sealed class FatiguePanel
    {
        private readonly List<FatigueSquadRow> _squads = new List<FatigueSquadRow>();
        private readonly List<FatigueReliefRow> _reliefs = new List<FatigueReliefRow>();
        private readonly List<FatigueFrontRow> _front = new List<FatigueFrontRow>();
        private readonly List<string> _history = new List<string>();
        private readonly double[] _marks = new double[3];

        public bool Visible { get; private set; }

        public string SectorId { get; private set; } = string.Empty;

        /// <summary>Nivel de la peor escuadra en posición del sector.</summary>
        public FatigueLevel Level { get; private set; }

        /// <summary>"PEOR ESCUADRA: AMT-2/HC · FATIGA 74 · AGOTADA" o "SIN ESCUADRAS EN POSICIÓN".</summary>
        public string WorstText { get; private set; } = string.Empty;

        /// <summary>"ALERTA REFORZADA: EN SU PUESTO LAS ESCUADRAS TIENDEN A FATIGA 48 (56 DE NOCHE) · NOCHE".</summary>
        public string EquilibriumText { get; private set; } = string.Empty;

        /// <summary>"RESERVA DE ROTACIÓN: 1 ESCUADRA EN DESCANSO · 1 PUESTO DOBLADO" o "SIN RESERVA DE ROTACIÓN: …".</summary>
        public string ReserveText { get; private set; } = string.Empty;

        /// <summary>Sin escuadra con la que rotar sin dejar un acceso sin guarnecer.</summary>
        public bool NoReserve { get; private set; }

        /// <summary>Suelos de CANSADA, AGOTADA y EXTENUADA frente a 100 (0–1), para las marcas de la barra.</summary>
        public IReadOnlyList<double> Marks => _marks;

        public IReadOnlyList<FatigueSquadRow> Squads => _squads;

        public bool Auto { get; private set; }

        /// <summary>"ROTACIÓN AUTOMÁTICA EN HC: …" o "ROTACIÓN A ORDEN DEL MANDO EN HC".</summary>
        public string AutoText { get; private set; } = string.Empty;

        public bool CanToggle { get; private set; }

        public IReadOnlyList<FatigueReliefRow> Reliefs => _reliefs;

        public IReadOnlyList<FatigueFrontRow> Front => _front;

        /// <summary>"FRENTE: 18 OPERATIVAS O MEJOR · 3 CANSADAS · 1 AGOTADA · 2 EN DESCANSO · ROTACIÓN EN 4 SECTORES".</summary>
        public string FrontText { get; private set; } = string.Empty;

        public IReadOnlyList<string> History => _history;

        /// <summary>"DESDE EL ENLACE: 4 RELEVOS · 9 DESCANSOS · 3 VUELTAS AL PUESTO · 0 BAJAS POR AGOTAMIENTO · 120 H-ESCUADRA CANSADAS, 4 AGOTADAS".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>Alguna escuadra del sector agotada o peor en su puesto.</summary>
        public bool Alert { get; private set; }

        internal string Shape() => Visible ? "T" + _squads.Count + "." + _reliefs.Count + "." + _front.Count + "." + _history.Count : "-";

        internal void Refresh(GameManager game, FrontSector front)
        {
            FatigueState state;
            SectorRotation r;
            if (game == null || front == null || !game.Context.Services.TryGet(out state) || !state.Active || (r = state.Of(front)) == null)
            {
                Visible = false;
                _squads.Clear();
                _reliefs.Clear();
                _front.Clear();
                _history.Clear();
                return;
            }

            Visible = true;
            SectorId = front.Sector.Id;
            bool running = game.State == GameState.Running;
            _marks[0] = state.FloorOf(FatigueLevel.Tired) / GarrisonState.MaxFatigue;
            _marks[1] = state.FloorOf(FatigueLevel.Exhausted) / GarrisonState.MaxFatigue;
            _marks[2] = state.FloorOf(FatigueLevel.Spent) / GarrisonState.MaxFatigue;
            BindHeader(state, front);
            BindSquads(state, front, running);
            Auto = r.Auto;
            CanToggle = running && !front.Fallen;
            AutoText = r.Auto
                ? "ROTACIÓN AUTOMÁTICA EN " + front.Callsign + ": RELEVA LAS CANSADAS CON LAS DESCANSADAS, DA DESCANSO A LAS CANSADAS CON EL PUESTO GUARNECIDO POR OTRA ESCUADRA Y A LAS AGOTADAS CON EL SECTOR TRANQUILO, Y LAS DEVUELVE A SU PUESTO AL QUEDAR DESCANSADAS O ANTE LA AMENAZA"
                : "ROTACIÓN A ORDEN DEL MANDO EN " + front.Callsign + ": NINGUNA ESCUADRA DEJA SU PUESTO SIN ORDEN";
            BindReliefs(state, front);
            BindFront(state, front);
            _history.Clear();
            for (int i = 0; i < state.History.Count; i++)
            {
                RotationRecord h = state.History[i];
                _history.Add(h.When + " · " + h.Sector + " · " + Kind(h.Kind) + (h.Auto ? " (ROTACIÓN)" : h.Kind == RotationKind.Collapse ? string.Empty : " (MANDO)") + " · " + h.Text);
            }

            TotalsText = "DESDE EL ENLACE: " + state.TotalReliefs + (state.TotalReliefs == 1 ? " RELEVO · " : " RELEVOS · ") + state.TotalRests + (state.TotalRests == 1 ? " DESCANSO · " : " DESCANSOS · ")
                + state.TotalReturns + (state.TotalReturns == 1 ? " VUELTA AL PUESTO · " : " VUELTAS AL PUESTO · ") + state.TotalCollapses
                + (state.TotalCollapses == 1 ? " BAJA POR AGOTAMIENTO · " : " BAJAS POR AGOTAMIENTO · ") + Num0(state.TiredMinutes / 60.0) + " H-ESCUADRA CANSADAS O PEOR, "
                + Num0(state.ExhaustedMinutes / 60.0) + " AGOTADAS O PEOR";
        }

        private static string Kind(RotationKind kind)
        {
            switch (kind)
            {
                case RotationKind.Relief: return "RELEVO";
                case RotationKind.Rest: return "DESCANSO";
                case RotationKind.Return: return "VUELTA AL PUESTO";
                default: return "BAJA POR AGOTAMIENTO";
            }
        }

        private void BindHeader(FatigueState state, FrontSector front)
        {
            Squad worst = FatigueState.Worst(front);
            Level = worst != null ? worst.FatigueLevel : FatigueLevel.Rested;
            Alert = worst != null && worst.FatigueLevel >= FatigueLevel.Exhausted;
            WorstText = front.Fallen ? "SECTOR CAÍDO: SIN GUARNICIÓN EN SUS PUESTOS"
                : worst == null ? "SIN ESCUADRAS EN POSICIÓN"
                : "PEOR ESCUADRA: " + worst.Callsign + " · FATIGA " + FatigueState.Points(worst.Fatigue) + " · " + state.LevelName(worst) + " · MEDIA DEL SECTOR "
                  + FatigueState.Points(FatigueState.Mean(front));
            double day = FatigueState.Equilibrium(front, false), night = FatigueState.Equilibrium(front, true);
            EquilibriumText = PerimeterState.Label(front.Posture) + ": EN SU PUESTO LAS ESCUADRAS TIENDEN A FATIGA " + FatigueState.Points(day) + " ("
                + FatigueState.Points(night) + " DE NOCHE)" + (state.Night ? " · NOCHE" : string.Empty) + (state.Disturbed(front) ? " · CONTACTO RECIENTE: EL DESCANSO EN EL SECTOR SE INTERRUMPE" : string.Empty);

            int resting = 0, doubled = 0, single = 0;
            for (int i = 0; i < front.Squads.Count; i++)
            {
                Squad q = front.Squads[i];
                if (q.Status == SquadStatus.Resting) resting++;
                else if (q.Status == SquadStatus.Posted && !q.IsIndirect)
                {
                    if (FatigueState.PostKept(q)) doubled++;
                    else single++;
                }
            }

            NoReserve = resting == 0 && doubled == 0;
            if (NoReserve)
            {
                ReserveText = "SIN RESERVA DE ROTACIÓN: CADA ESCUADRA GUARNECE SOLA SU ACCESO; DESCANSAR UNA DEJA EL ACCESO SIN GUARNECER"
                              + (GarrisonState.SlotsUsed(front) < front.Definition.GarrisonSlots ? ". FORMAR OTRA ESCUADRA DA RESERVA DE ROTACIÓN" : ". SIN PLAZAS PARA OTRA ESCUADRA");
                return;
            }

            ReserveText = "RESERVA DE ROTACIÓN: " + resting + (resting == 1 ? " ESCUADRA EN DESCANSO · " : " ESCUADRAS EN DESCANSO · ") + doubled
                          + (doubled == 1 ? " ESCUADRA EN PUESTO DOBLADO" : " ESCUADRAS EN PUESTOS DOBLADOS") + " · " + single + (single == 1 ? " SOLA EN SU ACCESO" : " SOLAS EN SU ACCESO");
        }

        private void BindSquads(FatigueState state, FrontSector front, bool running)
        {
            int n = front.Squads.Count;
            while (_squads.Count < n) _squads.Add(new FatigueSquadRow());
            while (_squads.Count > n) _squads.RemoveAt(_squads.Count - 1);
            bool locked = !running || front.Fallen;
            for (int i = 0; i < n; i++)
            {
                Squad q = front.Squads[i];
                FatigueSquadRow row = _squads[i];
                row.Id = q.Id;
                row.Callsign = q.Callsign;
                row.Title = q.Callsign + " · " + q.Definition.Name + " · " + (q.Post != null ? q.Post.Name : "ASENTAMIENTO DE MORTEROS");
                row.Status = q.Status;
                row.Resting = q.Status == SquadStatus.Resting;
                row.Fatigue = q.Fatigue;
                row.Fill = Math.Max(0, Math.Min(1, q.Fatigue / GarrisonState.MaxFatigue));
                row.Level = q.FatigueLevel;
                row.LevelText = "FATIGA " + FatigueState.Points(q.Fatigue) + " · " + state.LevelName(q);
                row.EffectsText = FatigueSystem.Effects(state.Def(q.FatigueLevel));
                row.Alert = q.Status == SquadStatus.Posted && q.FatigueLevel >= FatigueLevel.Exhausted;
                ReliefOperation of = state.ReliefOf(q), by = state.ReliefBy(q);
                row.InRelief = of != null || by != null;
                row.StatusText = Status(state, q, of, by);
                row.TrendText = Trend(state, q);

                Squad reliever = state.BestReliever(q);
                row.RelieverId = reliever != null ? reliever.Id : 0;
                row.CanRelieve = !locked && state.CheckRelief(q, reliever) == RotationResult.Done;
                row.RelieveText = q.Status != SquadStatus.Posted ? string.Empty
                    : reliever != null ? "RELEVAR CON " + reliever.Callsign + " (FATIGA " + FatigueState.Points(reliever.Fatigue) + ")"
                    : "SIN RELEVO EN EL SECTOR";
                row.CanRest = !locked && state.CheckRest(q) == RotationResult.Done;
                row.RestWarning = q.Status == SquadStatus.Posted && !FatigueState.PostKept(q)
                    ? q.IsIndirect ? "EL SECTOR QUEDA SIN APOYO DE MORTERO" : "EL ACCESO QUEDA SIN GUARNECER"
                    : string.Empty;
                row.CanReturn = !locked && state.CheckReturn(q) == RotationResult.Done;
            }
        }

        private static string Status(FatigueState state, Squad q, ReliefOperation of, ReliefOperation by)
        {
            if (of != null) return "EN POSICIÓN · RELEVO EN CURSO: " + of.Reliever.Callsign + " EN POSICIÓN EN " + GarrisonState.Minutes(Math.Max(0, of.Reliever.Remaining));
            if (by != null) return "EN MARCHA PARA RELEVAR A " + by.Relieved.Callsign + " · EN POSICIÓN EN " + GarrisonState.Minutes(Math.Max(0, q.Remaining));
            switch (q.Status)
            {
                case SquadStatus.Posted:
                {
                    double hours = q.LineSince >= 0 ? (state.Now - q.LineSince) / 60.0 : 0;
                    return "EN POSICIÓN " + FatigueState.Hours(hours) + " · " + q.LineContacts + (q.LineContacts == 1 ? " CONTACTO" : " CONTACTOS");
                }

                case SquadStatus.Resting:
                {
                    double hours = q.RestSince >= 0 ? (state.Now - q.RestSince) / 60.0 : 0;
                    return "EN DESCANSO " + FatigueState.Hours(hours) + (state.Disturbed(q.Sector) ? " · DESCANSO INTERRUMPIDO POR CONTACTO" : string.Empty);
                }

                case SquadStatus.Moving:
                    return "EN MARCHA · EN POSICIÓN EN " + GarrisonState.Minutes(Math.Max(0, q.Remaining));
                case SquadStatus.Forming:
                    return "EN FORMACIÓN EN BASE CENTRAL";
                case SquadStatus.Withdrawing:
                    return "EN REPLIEGUE A BASE CENTRAL";
                default:
                    return "EN ASALTO DE RECAPTURA";
            }
        }

        private static string Trend(FatigueState state, Squad q)
        {
            double rate = state.RatePerHour(q, state.Night);
            if (Math.Abs(rate) < 1e-9)
                return "ESTABLE EN " + FatigueState.Points(q.Fatigue) + (q.Status == SquadStatus.Posted ? " (EQUILIBRIO DE LA POSTURA)" : string.Empty) + " · LOS CONTACTOS LA CARGAN";
            double hours = state.HoursToNext(q, state.Night);
            var sb = new StringBuilder(80);
            sb.Append(rate > 0 ? "+" : "−").Append(Num1(Math.Abs(rate))).Append("/H");
            if (q.Status == SquadStatus.Resting)
            {
                sb.Append(double.IsPositiveInfinity(hours) ? " · SIN RECUPERACIÓN" : hours <= 0 ? " · DESCANSADA" : " · DESCANSADA EN " + FatigueState.Hours(hours));
            }
            else if (q.Status == SquadStatus.Posted)
            {
                double e = FatigueState.Equilibrium(q.Sector, state.Night);
                sb.Append(rate > 0 ? " HASTA " : " BAJANDO A ").Append(FatigueState.Points(e));
                if (!double.IsPositiveInfinity(hours) && q.FatigueLevel < FatigueLevel.Spent)
                {
                    FatigueLevelDefinition next = state.Def(q.FatigueLevel + 1);
                    if (next != null) sb.Append(" · ").Append(next.Name).Append(" EN ").Append(FatigueState.Hours(hours));
                }
            }

            return sb.Append(" · LOS CONTACTOS LA CARGAN").ToString();
        }

        private void BindReliefs(FatigueState state, FrontSector front)
        {
            int n = state.Reliefs.Count;
            while (_reliefs.Count < n) _reliefs.Add(new FatigueReliefRow());
            while (_reliefs.Count > n) _reliefs.RemoveAt(_reliefs.Count - 1);
            for (int i = 0; i < n; i++)
            {
                ReliefOperation op = state.Reliefs[i];
                FatigueReliefRow row = _reliefs[i];
                row.Number = op.Number;
                row.Auto = op.Auto;
                row.OnSelected = op.Sector == front;
                row.Title = "RELEVO " + op.Number + " · " + op.Sector.Callsign + " · " + op.PostName + (op.Auto ? " · ROTACIÓN" : " · MANDO");
                row.Text = op.Reliever.Callsign + " (FATIGA " + FatigueState.Points(op.Reliever.Fatigue) + ") RELEVA A " + op.Relieved.Callsign + " (FATIGA "
                           + FatigueState.Points(op.Relieved.Fatigue) + ") · EN POSICIÓN EN " + GarrisonState.Minutes(Math.Max(0, op.Reliever.Remaining));
                double span = Math.Max(1, op.DueAt - op.StartAt);
                row.Progress = Math.Max(0, Math.Min(1, (state.Now - op.StartAt) / span));
            }
        }

        private void BindFront(FatigueState state, FrontSector selected)
        {
            int n = state.Sectors.Count;
            while (_front.Count < n) _front.Add(new FatigueFrontRow());
            while (_front.Count > n) _front.RemoveAt(_front.Count - 1);
            int auto = 0;
            for (int i = 0; i < n; i++)
            {
                SectorRotation r = state.Sectors[i];
                FrontSector s = r.Front;
                FatigueFrontRow row = _front[i];
                row.Id = s.Sector.Id;
                row.Callsign = s.Callsign;
                row.Selected = s == selected;
                row.Fallen = s.Fallen;
                row.Auto = r.Auto;
                if (r.Auto) auto++;
                Squad worst = FatigueState.Worst(s);
                row.Worst = worst != null ? worst.Fatigue : 0;
                row.Level = worst != null ? worst.FatigueLevel : FatigueLevel.Rested;
                if (s.Fallen)
                {
                    row.Text = "CAÍDO";
                    continue;
                }

                int resting = 0;
                for (int k = 0; k < s.Squads.Count; k++) if (s.Squads[k].Status == SquadStatus.Resting) resting++;
                var sb = new StringBuilder(80);
                if (worst != null) sb.Append("PEOR ").Append(FatigueState.Points(worst.Fatigue)).Append(' ').Append(state.LevelName(worst)).Append(" · MEDIA ").Append(FatigueState.Points(FatigueState.Mean(s)));
                else sb.Append("SIN ESCUADRAS EN POSICIÓN");
                if (resting > 0) sb.Append(" · ").Append(resting).Append(" EN DESCANSO");
                if (r.Auto) sb.Append(" · ROTACIÓN");
                row.Text = sb.ToString();
            }

            int good = state.CountPosted(FatigueLevel.Rested) + state.CountPosted(FatigueLevel.Fit), tired = state.CountPosted(FatigueLevel.Tired),
                exhausted = state.CountPosted(FatigueLevel.Exhausted), spent = state.CountPosted(FatigueLevel.Spent), rest = state.CountResting();
            var text = new StringBuilder("FRENTE: ", 160);
            text.Append(good).Append(good == 1 ? " OPERATIVA O MEJOR" : " OPERATIVAS O MEJOR");
            if (tired > 0) text.Append(" · ").Append(tired).Append(tired == 1 ? " CANSADA" : " CANSADAS");
            if (exhausted > 0) text.Append(" · ").Append(exhausted).Append(exhausted == 1 ? " AGOTADA" : " AGOTADAS");
            if (spent > 0) text.Append(" · ").Append(spent).Append(spent == 1 ? " EXTENUADA" : " EXTENUADAS");
            text.Append(" · ").Append(rest).Append(" EN DESCANSO · ").Append(state.Reliefs.Count).Append(state.Reliefs.Count == 1 ? " RELEVO EN CURSO" : " RELEVOS EN CURSO")
                .Append(" · ROTACIÓN AUTOMÁTICA EN ").Append(auto).Append(auto == 1 ? " SECTOR" : " SECTORES");
            FrontText = text.ToString();
        }

        private static string Num0(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

        private static string Num1(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- Órdenes

        public static RestSquadCommand Rest(GameManager game, FatigueSquadRow row)
        {
            if (game == null || row == null || !row.CanRest || game.State != GameState.Running) return null;
            var cmd = new RestSquadCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        public static ReturnSquadCommand Return(GameManager game, FatigueSquadRow row)
        {
            if (game == null || row == null || !row.CanReturn || game.State != GameState.Running) return null;
            var cmd = new ReturnSquadCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        public static RelieveSquadCommand Relieve(GameManager game, FatigueSquadRow row)
        {
            if (game == null || row == null || !row.CanRelieve || game.State != GameState.Running) return null;
            var cmd = new RelieveSquadCommand(row.Id, row.RelieverId);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetRotationCommand ToggleRotation(GameManager game, FatiguePanel panel)
        {
            if (game == null || panel == null || !panel.Visible || !panel.CanToggle || game.State != GameState.Running) return null;
            var cmd = new SetRotationCommand(panel.SectorId, !panel.Auto);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
