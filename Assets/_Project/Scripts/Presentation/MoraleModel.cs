using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Logistics.Outposts;

namespace Retaguardia.Presentation
{
    /// <summary>Un sector del frente en el panel de moral: media, escuadra más baja y rancho caliente.</summary>
    public sealed class MoraleSectorRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"PN · MEDIA 58 FIRME · 4 ESCUADRAS".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>"MÁS BAJA PN-2: BAJA 31 (FATIGA AGOTADA −16, BAJAS −9)".</summary>
        public string Lowest { get; internal set; } = string.Empty;

        /// <summary>Nivel de la escuadra más baja (0 QUEBRANTADA – 4 EXCELENTE).</summary>
        public int Level { get; internal set; } = (int)MoraleLevel.Steady;

        /// <summary>Media del sector (0–1).</summary>
        public double Fill { get; internal set; }

        public bool Fallen { get; internal set; }

        public bool MessOrdered { get; internal set; }

        /// <summary>"RANCHO CALIENTE: SÍ" / "RANCHO CALIENTE: NO".</summary>
        public string MessLabel { get; internal set; } = string.Empty;

        /// <summary>"26 HOMBRES · 6.5 RACIONES DIARIAS · ÚLTIMO D+3 1300 (100 %)".</summary>
        public string MessText { get; internal set; } = string.Empty;
    }

    /// <summary>Una escuadra en la relación de moral, de la más baja a la más alta.</summary>
    public sealed class MoraleSquadRow
    {
        public int Id { get; internal set; }

        /// <summary>"PN-2 · BAJA 31 → 44".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>"FATIGA AGOTADA −16 · BAJAS −9 · RANCHO CALIENTE +12".</summary>
        public string Factors { get; internal set; } = string.Empty;

        public int Level { get; internal set; } = (int)MoraleLevel.Steady;

        public double Fill { get; internal set; }
    }

    /// <summary>
    /// Panel MORAL OPERATIVA de la pestaña PERSONAL (0.0.58): moral de la retaguardia con su objetivo,
    /// factores y efectos en los oficios; moral de las escuadras por nivel, por sector (media, la más baja y el
    /// rancho caliente al frente con su coste) y por escuadra; último parte de moral y cambios recientes.
    /// Solo lee <see cref="MoraleState"/>; las órdenes se encolan con los métodos estáticos.
    /// </summary>
    public sealed class MoraleModel
    {
        public const int MaxSquadRows = 12;

        private readonly List<MoraleSectorRow> _sectors = new List<MoraleSectorRow>();
        private readonly List<MoraleSquadRow> _squads = new List<MoraleSquadRow>();
        private readonly List<string> _changes = new List<string>();
        private readonly List<MoraleFactor> _parts = new List<MoraleFactor>();
        private readonly List<Squad> _order = new List<Squad>();
        private readonly RefreshGate _gate = new RefreshGate();
        private string _shapeText;

        public bool Visible { get; private set; }

        /// <summary>"MORAL DE LA RETAGUARDIA: FIRME 58 · OBJETIVO 52".</summary>
        public string RearText { get; private set; } = string.Empty;

        public int RearLevel { get; private set; } = (int)MoraleLevel.Steady;

        public double RearFill { get; private set; }

        /// <summary>"ESTADO DE RACIÓN −8 · ACCIDENTES Y NOTICIAS DEL FRENTE −4".</summary>
        public string RearFactors { get; private set; } = string.Empty;

        /// <summary>"OFICIOS: RENDIMIENTO 100 % · ACCIDENTES ×1.00 · APRENDIZAJE ×1.00".</summary>
        public string RearEffects { get; private set; } = string.Empty;

        /// <summary>"MORAL DE LAS ESCUADRAS: MEDIA 60 · 0 QBR · 1 BAJ · 10 FIR · 2 ALT · 0 EXC".</summary>
        public string FrontText { get; private set; } = string.Empty;

        /// <summary>Peor nivel entre las escuadras (para el color del encabezado).</summary>
        public int FrontLevel { get; private set; } = (int)MoraleLevel.Steady;

        public double FrontFill { get; private set; }

        /// <summary>Escuadras por nivel, de QUEBRANTADA a EXCELENTE.</summary>
        public int[] Levels { get; } = new int[5];

        /// <summary>"RANCHO CALIENTE: 2 SECTORES · 13 RACIONES DIARIAS A LAS 1300 · +12 DE MORAL DURANTE 24 H".</summary>
        public string MessText { get; private set; } = string.Empty;

        /// <summary>Hay sectores sin caer sin rancho ordenado (para ORDENAR EN TODOS).</summary>
        public bool CanOrderAll { get; private set; }

        /// <summary>Hay algún rancho ordenado (para SUSPENDER EN TODOS).</summary>
        public bool CanStopAll { get; private set; }

        /// <summary>"LA RACIÓN EXTRAORDINARIA SUBE LA MORAL DE LA RETAGUARDIA +12 Y GASTA 125 %".</summary>
        public string ExtraText { get; private set; } = string.Empty;

        public string ReportTitle { get; private set; } = string.Empty;

        public string ReportText { get; private set; } = string.Empty;

        public string Totals { get; private set; } = string.Empty;

        public IReadOnlyList<MoraleSectorRow> Sectors => _sectors;

        public IReadOnlyList<MoraleSquadRow> Squads => _squads;

        public IReadOnlyList<string> Changes => _changes;

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone (0.0.73).</summary>
        public string Shape() => _shapeText ?? (_shapeText = Visible + ":" + _sectors.Count + ":" + _squads.Count + ":" + _changes.Count);

        /// <summary>
        /// Puerta de refresco (0.0.73): la moral cambia en el minuto o por una orden; entre minutos, las raciones de
        /// Base Central. Entran las revisiones de lo que lee: retaguardia, perímetro, guarnición, fatiga, puestos
        /// avanzados y el depósito de cada sector (el abastecimiento de las escuadras).
        /// </summary>
        private bool Unchanged(GameManager game, MoraleState s)
        {
            OutpostState outposts;
            FatigueState fatigue;
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Add(s.Rear != null ? s.Rear.Revision : -1);
            _gate.Watch(s.Rear != null && s.Rear.Economy != null ? s.Rear.Economy.Base : null);
            _gate.Add(s.Perimeter != null ? s.Perimeter.Revision : -1);
            _gate.Add(s.Garrison != null ? s.Garrison.Revision : -1);
            _gate.Add(game.Context.Services.TryGet(out fatigue) ? fatigue.Revision : -1);
            _gate.Add(game.Context.Services.TryGet(out outposts) ? outposts.Revision : -1);
            if (s.Supply != null && s.Perimeter != null)
            {
                for (int i = 0; i < s.Perimeter.Sectors.Count; i++)
                {
                    Stockpile depot = s.Supply.DepotOf(s.Perimeter.Sectors[i].Sector);
                    _gate.Add(depot != null ? depot.Revision : -1);
                }
            }

            return !_gate.End();
        }

        public void Refresh(GameManager game)
        {
            MoraleState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                Visible = false;
                _sectors.Clear();
                _squads.Clear();
                _changes.Clear();
                _gate.Reset();
                _shapeText = null;
                return;
            }

            if (Unchanged(game, s)) return;
            using RefreshGate.Reading reads = _gate.Record();

            _shapeText = null;
            Visible = true;
            long now = Math.Max(0, s.Now);
            _parts.Clear();
            double target = s.RearTargetNow(_parts);
            RearLevel = (int)s.RearLevel;
            RearFill = Clamp(s.RearMorale / 100);
            RearText = "MORAL DE LA RETAGUARDIA: " + s.LevelName(s.RearLevel) + " " + MoraleState.Points(s.RearMorale) + " · OBJETIVO " + MoraleState.Points(target)
                + Trend(s.RearMorale, target);
            RearFactors = _parts.Count > 0 ? "FACTORES: " + MoraleState.FactorsText(_parts, 5) : "SIN FACTORES EN CONTRA NI A FAVOR.";
            MoraleDefinition e = s.Catalog.MoraleOf(s.RearLevel);
            RearEffects = e == null ? string.Empty
                : "OFICIOS: RENDIMIENTO " + Percent(e.Efficiency) + " · ACCIDENTES DE SERVICIO ×" + Factor(e.Accidents) + " · APRENDIZAJE ×" + Factor(e.Learning);

            Array.Clear(Levels, 0, Levels.Length);
            s.CountLevels(Levels);
            int worst = (int)MoraleLevel.Steady;
            for (int i = 0; i < Levels.Length; i++)
            {
                if (Levels[i] <= 0) continue;
                worst = i;
                break;
            }

            FrontLevel = worst;
            double front = s.FrontMorale;
            FrontFill = front < 0 ? 0 : Clamp(front / 100);
            var sb = new StringBuilder("MORAL DE LAS ESCUADRAS: ");
            sb.Append(front < 0 ? "SIN ESCUADRAS" : "MEDIA " + MoraleState.Points(front));
            for (int i = 0; i < Levels.Length; i++) sb.Append(" · ").Append(Levels[i]).Append(' ').Append(s.LevelAbbr((MoraleLevel)i));
            MoraleDefinition fe = s.Catalog.MoraleOf((MoraleLevel)worst);
            if (fe != null && worst != (int)MoraleLevel.Steady && front >= 0)
                sb.Append(". LA MÁS BAJA TIRA AL ").Append(Percent(fe.Fire)).Append(" Y ARRIESGA ×").Append(Factor(fe.Risk));
            FrontText = sb.ToString();

            MoraleDefinition mess = s.Catalog.Mess;
            int ordered = s.MessOrdered;
            MessText = mess == null ? string.Empty
                : "RANCHO CALIENTE AL FRENTE: " + (ordered == 0 ? "SIN ORDENAR" : ordered + (ordered == 1 ? " SECTOR · " : " SECTORES · ") + RearPersonnelState.Amount(s.MessDaily) + " RACIONES DIARIAS")
                  + " A LAS " + ThreatState.Clock(mess.Minute) + " · " + MoraleState.Signed(mess.Bonus) + " DE MORAL DURANTE " + mess.Hours.ToString("0", CultureInfo.InvariantCulture) + " H"
                  + (s.Rear != null ? " · EXISTENCIAS " + RearPersonnelState.Amount(s.Rear.Stock) : string.Empty);
            ExtraText = ExtraLine(s);

            CanOrderAll = false;
            CanStopAll = false;
            _sectors.Clear();
            for (int i = 0; i < s.Mess.Count; i++)
            {
                SectorMess m = s.Mess[i];
                FrontSector f = m.Front;
                if (!f.Fallen && !m.Ordered) CanOrderAll = true;
                if (m.Ordered) CanStopAll = true;
                _sectors.Add(SectorRow(s, m, now));
            }

            _order.Clear();
            for (int i = 0; i < s.Perimeter.Sectors.Count; i++)
            {
                FrontSector f = s.Perimeter.Sectors[i];
                for (int j = 0; j < f.Squads.Count; j++)
                    if (MoraleState.Counts(f.Squads[j])) _order.Add(f.Squads[j]);
            }

            _order.Sort((a, b) => a.Morale != b.Morale ? a.Morale.CompareTo(b.Morale) : a.Id.CompareTo(b.Id));
            _squads.Clear();
            for (int i = 0; i < _order.Count && i < MaxSquadRows; i++) _squads.Add(SquadRow(s, _order[i], now));

            if (s.Reports.Count > 0)
            {
                MoraleReport r = s.Reports[0];
                ReportTitle = "PARTE DE MORAL D+" + r.Day + " " + ThreatState.Clock(r.Minute);
                ReportText = r.Text;
            }
            else
            {
                ReportTitle = "PARTE DE MORAL";
                ReportText = "SIN PARTE TODAVÍA: LA SECCIÓN DE PERSONAL LO EMITE A LAS 0600.";
            }

            _changes.Clear();
            for (int i = 0; i < s.Changes.Count; i++)
            {
                MoraleChange c = s.Changes[i];
                _changes.Add("D+" + (c.Minute / 1440) + " " + ThreatState.Clock(c.Minute) + " · " + c.Text);
            }

            Totals = "CAMBIOS DE NIVEL " + s.TotalChanges + " · CAÍDAS A BAJA O PEOR " + s.TotalDrops + " · RANCHOS SERVIDOS " + s.TotalMeals
                + " (" + RearPersonnelState.Amount(s.TotalRations) + " RACIONES) · HORAS-ESCUADRA EN MORAL BAJA " + s.LowHours;
        }

        private MoraleSectorRow SectorRow(MoraleState s, SectorMess m, long now)
        {
            FrontSector f = m.Front;
            var row = new MoraleSectorRow
            {
                Id = f.Sector.Id,
                Callsign = f.Callsign,
                Fallen = f.Fallen,
                MessOrdered = m.Ordered,
                MessLabel = "RANCHO CALIENTE: " + (m.Ordered ? "SÍ" : "NO"),
            };

            double avg = s.SectorMorale(f);
            Squad low = s.Lowest(f);
            int n = 0;
            for (int j = 0; j < f.Squads.Count; j++)
                if (MoraleState.Counts(f.Squads[j])) n++;
            if (f.Fallen || avg < 0)
            {
                row.Text = f.Callsign + " · " + (f.Fallen ? "SECTOR CAÍDO" : "SIN ESCUADRAS");
                row.Lowest = string.Empty;
                row.Fill = 0;
            }
            else
            {
                MoraleLevel avgLevel = s.Catalog.MoraleLevelFor(avg, MoraleLevel.Steady);
                row.Text = f.Callsign + " · MEDIA " + MoraleState.Points(avg) + " " + s.LevelName(avgLevel) + " · " + n + (n == 1 ? " ESCUADRA" : " ESCUADRAS");
                row.Fill = Clamp(avg / 100);
                if (low != null)
                {
                    _parts.Clear();
                    s.FrontTarget(low, now, _parts);
                    row.Level = (int)low.MoraleLevel;
                    row.Lowest = "MÁS BAJA " + low.Callsign + ": " + s.LevelName(low.MoraleLevel) + " " + MoraleState.Points(low.Morale)
                        + (_parts.Count > 0 ? " (" + MoraleState.FactorsText(_parts, 3) + ")" : string.Empty);
                }
            }

            int men = s.MessMen(f);
            var t = new StringBuilder();
            t.Append(men).Append(" HOMBRES · ").Append(RearPersonnelState.Amount(s.MessCost(f))).Append(" RACIONES DIARIAS");
            if (m.LastServed >= 0)
                t.Append(" · ÚLTIMO D+").Append(m.LastServed / 1440).Append(' ').Append(ThreatState.Clock(m.LastServed)).Append(" (").Append(Percent(m.LastShare)).Append(')');
            row.MessText = t.ToString();
            return row;
        }

        private MoraleSquadRow SquadRow(MoraleState s, Squad q, long now)
        {
            _parts.Clear();
            double target = s.FrontTarget(q, now, _parts);
            return new MoraleSquadRow
            {
                Id = q.Id,
                Level = (int)q.MoraleLevel,
                Fill = Clamp(q.Morale / 100),
                Text = q.Callsign + " · " + s.LevelName(q.MoraleLevel) + " " + MoraleState.Points(q.Morale) + " → " + MoraleState.Points(target),
                Factors = _parts.Count > 0 ? MoraleState.FactorsText(_parts, 4) : "SIN FACTORES",
            };
        }

        private static string ExtraLine(MoraleState s)
        {
            MoraleDefinition r = s.Catalog.RearMorale;
            if (r == null || r.Orders.Count <= GameCatalog.ExtraRationOrder) return string.Empty;
            RationingDefinition d = s.Catalog.RationOrderOf(GameCatalog.ExtraRationOrder);
            if (d == null) return string.Empty;
            return d.Name + ": " + MoraleState.Signed(r.Orders[GameCatalog.ExtraRationOrder]) + " DE MORAL A LA RETAGUARDIA A CAMBIO DEL " + Percent(d.Share)
                + " DE LA RACIÓN. RACIONADA: " + MoraleState.Signed(r.Orders.Count > 1 ? r.Orders[1] : 0) + "; ESTRICTA: " + MoraleState.Signed(r.Orders.Count > 2 ? r.Orders[2] : 0) + ".";
        }

        private static string Trend(double value, double target)
        {
            double d = target - value;
            if (Math.Abs(d) < 0.5) return " · ESTABLE";
            return d > 0 ? " · SUBE" : " · BAJA";
        }

        private static double Clamp(double v) => Math.Max(0, Math.Min(1, v));

        private static string Percent(double v) => Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + " %";

        private static string Factor(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- Órdenes

        public static SetHotMealCommand ToggleMess(GameManager game, MoraleSectorRow row)
        {
            if (game == null || row == null) return null;
            var c = new SetHotMealCommand(row.Id, !row.MessOrdered);
            game.Enqueue(c);
            return c;
        }

        public static SetHotMealCommand SetAll(GameManager game, bool on)
        {
            if (game == null) return null;
            var c = new SetHotMealCommand(null, on);
            game.Enqueue(c);
            return c;
        }
    }
}
