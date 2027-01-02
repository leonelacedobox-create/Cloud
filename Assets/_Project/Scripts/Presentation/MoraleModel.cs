using System;
using System.Collections.Generic;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Text;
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
        private readonly TextComposer _text = new TextComposer(256);
        private string _shapeText;
        private bool _shapeStale;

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

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone (0.0.92), y la misma cadena mientras dice lo mismo.</summary>
        public string Shape()
        {
            if (!_shapeStale && _shapeText != null) return _shapeText;
            _shapeStale = false;
            return _shapeText = _text.Begin().Add(Visible ? "True" : "False").Add(':').Add(_sectors.Count).Add(':').Add(_squads.Count).Add(':').Add(_changes.Count)
                .Text(_shapeText);
        }

        /// <summary>
        /// Puerta de refresco (0.0.92): la moral cambia en el minuto o por una orden; entre minutos, las raciones de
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

            // Al recomponer (0.0.92), las filas se reutilizan y cada texto se compone y se conserva si dice lo mismo.
            _shapeStale = true;
            Visible = true;
            long now = Math.Max(0, s.Now);
            _parts.Clear();
            double target = s.RearTargetNow(_parts);
            RearLevel = (int)s.RearLevel;
            RearFill = Clamp(s.RearMorale / 100);
            MoraleState.AddPoints(_text.Begin().Add("MORAL DE LA RETAGUARDIA: ").Add(s.LevelName(s.RearLevel)).Add(' '), s.RearMorale).Add(" · OBJETIVO ");
            RearText = AddTrend(MoraleState.AddPoints(_text, target), s.RearMorale, target).Text(RearText);
            RearFactors = _parts.Count > 0 ? MoraleState.AddFactorsText(_text.Begin().Add("FACTORES: "), _parts, 5).Text(RearFactors) : "SIN FACTORES EN CONTRA NI A FAVOR.";
            MoraleDefinition e = s.Catalog.MoraleOf(s.RearLevel);
            if (e == null)
            {
                RearEffects = string.Empty;
            }
            else
            {
                AddPercent(_text.Begin().Add("OFICIOS: RENDIMIENTO "), e.Efficiency).Add(" · ACCIDENTES DE SERVICIO ×").Add(e.Accidents, "0.00").Add(" · APRENDIZAJE ×");
                RearEffects = _text.Add(e.Learning, "0.00").Text(RearEffects);
            }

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
            _text.Begin().Add("MORAL DE LAS ESCUADRAS: ");
            if (front < 0) _text.Add("SIN ESCUADRAS");
            else MoraleState.AddPoints(_text.Add("MEDIA "), front);
            for (int i = 0; i < Levels.Length; i++) _text.Add(" · ").Add(Levels[i]).Add(' ').Add(s.LevelAbbr((MoraleLevel)i));
            MoraleDefinition fe = s.Catalog.MoraleOf((MoraleLevel)worst);
            if (fe != null && worst != (int)MoraleLevel.Steady && front >= 0)
                AddPercent(_text.Add(". LA MÁS BAJA TIRA AL "), fe.Fire).Add(" Y ARRIESGA ×").Add(fe.Risk, "0.00");
            FrontText = _text.Text(FrontText);

            MoraleDefinition mess = s.Catalog.Mess;
            int ordered = s.MessOrdered;
            if (mess == null)
            {
                MessText = string.Empty;
            }
            else
            {
                _text.Begin().Add("RANCHO CALIENTE AL FRENTE: ");
                if (ordered == 0) _text.Add("SIN ORDENAR");
                else RearPersonnelState.AddAmount(_text.Add(ordered).Add(ordered == 1 ? " SECTOR · " : " SECTORES · "), s.MessDaily).Add(" RACIONES DIARIAS");
                ThreatState.AddClock(_text.Add(" A LAS "), mess.Minute).Add(" · ");
                MoraleState.AddSigned(_text, mess.Bonus).Add(" DE MORAL DURANTE ").Add(mess.Hours, "0").Add(" H");
                if (s.Rear != null) RearPersonnelState.AddAmount(_text.Add(" · EXISTENCIAS "), s.Rear.Stock);
                MessText = _text.Text(MessText);
            }

            ExtraText = ExtraLine(s);

            CanOrderAll = false;
            CanStopAll = false;
            for (int i = 0; i < s.Mess.Count; i++)
            {
                SectorMess m = s.Mess[i];
                FrontSector f = m.Front;
                if (!f.Fallen && !m.Ordered) CanOrderAll = true;
                if (m.Ordered) CanStopAll = true;
                if (i == _sectors.Count) _sectors.Add(new MoraleSectorRow());
                SectorRow(s, m, now, _sectors[i]);
            }

            Trim(_sectors, s.Mess.Count);
            _order.Clear();
            for (int i = 0; i < s.Perimeter.Sectors.Count; i++)
            {
                FrontSector f = s.Perimeter.Sectors[i];
                for (int j = 0; j < f.Squads.Count; j++)
                    if (MoraleState.Counts(f.Squads[j])) _order.Add(f.Squads[j]);
            }

            _order.Sort(ByMorale);
            int squads = Math.Min(_order.Count, MaxSquadRows);
            for (int i = 0; i < squads; i++)
            {
                if (i == _squads.Count) _squads.Add(new MoraleSquadRow());
                SquadRow(s, _order[i], now, _squads[i]);
            }

            Trim(_squads, squads);
            if (s.Reports.Count > 0)
            {
                MoraleReport r = s.Reports[0];
                ReportTitle = ThreatState.AddClock(_text.Begin().Add("PARTE DE MORAL D+").Add(r.Day).Add(' '), r.Minute).Text(ReportTitle);
                ReportText = r.Text;
            }
            else
            {
                ReportTitle = "PARTE DE MORAL";
                ReportText = "SIN PARTE TODAVÍA: LA SECCIÓN DE PERSONAL LO EMITE A LAS 0600.";
            }

            for (int i = 0; i < s.Changes.Count; i++)
            {
                MoraleChange c = s.Changes[i];
                ThreatState.AddClock(_text.Begin().Add("D+").Add(c.Minute / 1440).Add(' '), c.Minute).Add(" · ").Add(c.Text);
                if (i < _changes.Count) _changes[i] = _text.Text(_changes[i]);
                else _changes.Add(_text.ToString());
            }

            Trim(_changes, s.Changes.Count);
            _text.Begin().Add("CAMBIOS DE NIVEL ").Add(s.TotalChanges).Add(" · CAÍDAS A BAJA O PEOR ").Add(s.TotalDrops).Add(" · RANCHOS SERVIDOS ").Add(s.TotalMeals).Add(" (");
            Totals = RearPersonnelState.AddAmount(_text, s.TotalRations).Add(" RACIONES) · HORAS-ESCUADRA EN MORAL BAJA ").Add(s.LowHours).Text(Totals);
        }

        private static readonly Comparison<Squad> ByMorale = (a, b) => a.Morale != b.Morale ? a.Morale.CompareTo(b.Morale) : a.Id.CompareTo(b.Id);

        /// <summary>Deja en la lista las <paramref name="count"/> primeras filas.</summary>
        private static void Trim<T>(List<T> list, int count)
        {
            if (list.Count > count) list.RemoveRange(count, list.Count - count);
        }

        private void SectorRow(MoraleState s, SectorMess m, long now, MoraleSectorRow row)
        {
            FrontSector f = m.Front;
            row.Id = f.Sector.Id;
            row.Callsign = f.Callsign;
            row.Fallen = f.Fallen;
            row.MessOrdered = m.Ordered;
            row.MessLabel = m.Ordered ? "RANCHO CALIENTE: SÍ" : "RANCHO CALIENTE: NO";
            row.Level = (int)MoraleLevel.Steady;
            double avg = s.SectorMorale(f);
            Squad low = s.Lowest(f);
            int n = 0;
            for (int j = 0; j < f.Squads.Count; j++)
                if (MoraleState.Counts(f.Squads[j])) n++;
            if (f.Fallen || avg < 0)
            {
                row.Text = _text.Begin().Add(f.Callsign).Add(" · ").Add(f.Fallen ? "SECTOR CAÍDO" : "SIN ESCUADRAS").Text(row.Text);
                row.Lowest = string.Empty;
                row.Fill = 0;
            }
            else
            {
                MoraleLevel avgLevel = s.Catalog.MoraleLevelFor(avg, MoraleLevel.Steady);
                MoraleState.AddPoints(_text.Begin().Add(f.Callsign).Add(" · MEDIA "), avg).Add(' ').Add(s.LevelName(avgLevel)).Add(" · ").Add(n).Add(n == 1 ? " ESCUADRA" : " ESCUADRAS");
                row.Text = _text.Text(row.Text);
                row.Fill = Clamp(avg / 100);
                if (low != null)
                {
                    _parts.Clear();
                    s.FrontTarget(low, now, _parts);
                    row.Level = (int)low.MoraleLevel;
                    MoraleState.AddPoints(_text.Begin().Add("MÁS BAJA ").Add(low.Callsign).Add(": ").Add(s.LevelName(low.MoraleLevel)).Add(' '), low.Morale);
                    if (_parts.Count > 0) MoraleState.AddFactorsText(_text.Add(" ("), _parts, 3).Add(')');
                    row.Lowest = _text.Text(row.Lowest);
                }
                else
                {
                    row.Lowest = string.Empty;
                }
            }

            RearPersonnelState.AddAmount(_text.Begin().Add(s.MessMen(f)).Add(" HOMBRES · "), s.MessCost(f)).Add(" RACIONES DIARIAS");
            if (m.LastServed >= 0)
                AddPercent(ThreatState.AddClock(_text.Add(" · ÚLTIMO D+").Add(m.LastServed / 1440).Add(' '), m.LastServed).Add(" ("), m.LastShare).Add(')');
            row.MessText = _text.Text(row.MessText);
        }

        private void SquadRow(MoraleState s, Squad q, long now, MoraleSquadRow row)
        {
            _parts.Clear();
            double target = s.FrontTarget(q, now, _parts);
            row.Id = q.Id;
            row.Level = (int)q.MoraleLevel;
            row.Fill = Clamp(q.Morale / 100);
            MoraleState.AddPoints(_text.Begin().Add(q.Callsign).Add(" · ").Add(s.LevelName(q.MoraleLevel)).Add(' '), q.Morale).Add(" → ");
            row.Text = MoraleState.AddPoints(_text, target).Text(row.Text);
            row.Factors = _parts.Count > 0 ? MoraleState.AddFactorsText(_text.Begin(), _parts, 4).Text(row.Factors) : "SIN FACTORES";
        }

        private string ExtraLine(MoraleState s)
        {
            MoraleDefinition r = s.Catalog.RearMorale;
            if (r == null || r.Orders.Count <= GameCatalog.ExtraRationOrder) return string.Empty;
            RationingDefinition d = s.Catalog.RationOrderOf(GameCatalog.ExtraRationOrder);
            if (d == null) return string.Empty;
            MoraleState.AddSigned(_text.Begin().Add(d.Name).Add(": "), r.Orders[GameCatalog.ExtraRationOrder]).Add(" DE MORAL A LA RETAGUARDIA A CAMBIO DEL ");
            MoraleState.AddSigned(AddPercent(_text, d.Share).Add(" DE LA RACIÓN. RACIONADA: "), r.Orders.Count > 1 ? r.Orders[1] : 0).Add("; ESTRICTA: ");
            return MoraleState.AddSigned(_text, r.Orders.Count > 2 ? r.Orders[2] : 0).Add('.').Text(ExtraText);
        }

        private static TextComposer AddTrend(TextComposer into, double value, double target)
        {
            double d = target - value;
            if (Math.Abs(d) < 0.5) return into.Add(" · ESTABLE");
            return into.Add(d > 0 ? " · SUBE" : " · BAJA");
        }

        private static double Clamp(double v) => Math.Max(0, Math.Min(1, v));

        /// <summary>"94 %": <c>Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + " %"</c>.</summary>
        private static TextComposer AddPercent(TextComposer into, double v) => into.Add(Math.Round(v * 100), null).Add(" %");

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
