using System.Collections.Generic;
using Retaguardia.Combat.Cadre;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Presentation
{
    /// <summary>Un hombre de la propuesta del cuadro de veteranos (0.0.63).</summary>
    public sealed class CadreCandidateRow
    {
        public CadreKind Kind { get; internal set; }

        public int Serial { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        /// <summary>Plaza y escuadra, u oficio y grado.</summary>
        public string Detail { get; internal set; } = string.Empty;

        /// <summary>"22.4 DE EXPERIENCIA · ABRIRÍA CON 22.2" o "37.5 DÍAS · ABRIRÍA CON 43.8".</summary>
        public string ExperienceText { get; internal set; } = string.Empty;

        /// <summary>"PRIMERA CAMPAÑA" o "3 CAMPAÑAS".</summary>
        public string ServiceText { get; internal set; } = string.Empty;

        /// <summary>"PASA CON EL REPLIEGUE" · "DESIGNADO · PASA CON EL REPLIEGUE" · "FUERA DE PLAZA".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        public bool Selected { get; internal set; }

        public bool Designated { get; internal set; }

        public bool Wounded { get; internal set; }

        /// <summary>Del cuadro heredado de la campaña anterior.</summary>
        public bool Veteran { get; internal set; }

        /// <summary>"DESIGNAR" o "RETIRAR DESIGNACIÓN".</summary>
        public string ActionLabel { get; internal set; } = string.Empty;

        public bool CanAct { get; internal set; }

        /// <summary>Motivo si no se puede designar.</summary>
        public string Reason { get; internal set; } = string.Empty;
    }

    /// <summary>Un hombre del cuadro incorporado al abrir la campaña (0.0.63).</summary>
    public sealed class CadreMemberRow
    {
        public CadreKind Kind { get; internal set; }

        public int Serial { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        public string Post { get; internal set; } = string.Empty;

        /// <summary>"3 CAMPAÑAS · EN EL CUADRO DESDE LA CAMPAÑA 1 · RELEVÓ A SDO. GARCÍA RUIZ, J.".</summary>
        public string ServiceText { get; internal set; } = string.Empty;

        /// <summary>"EN SU PLAZA" · "HERIDO EN EL PUESTO DE SOCORRO" · "CAÍDO EN PUENTE NORTE D+2 03:14" · …</summary>
        public string StatusText { get; internal set; } = string.Empty;

        public CadreFate Fate { get; internal set; }
    }

    /// <summary>
    /// Cuadro de veteranos de la pestaña PERSONAL (0.0.63): plazas del frente y de retaguardia con su propuesta para el
    /// repliegue (designados primero, después por experiencia, con la experiencia con la que abrirían la campaña
    /// siguiente), los incorporados de esta campaña con su suerte, la relación de caídos del cuadro, el diario de la
    /// sección y la respuesta a la última orden. Solo lee: designar es una orden.
    /// </summary>
    public sealed class CadreModel
    {
        public const int MaxFrontRows = 14;
        public const int MaxRearRows = 10;
        public const int MaxJournalRows = 8;

        private readonly List<CadreCandidateRow> _front = new List<CadreCandidateRow>();
        private readonly List<CadreCandidateRow> _rear = new List<CadreCandidateRow>();
        private readonly List<CadreMemberRow> _members = new List<CadreMemberRow>();
        private readonly List<string> _memorial = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private readonly List<CadreCandidate> _scratch = new List<CadreCandidate>();

        // Candidatos que la propuesta reutiliza, uno por sección, y búfer de los textos (0.0.93): el panel compone al
        // recomponer sin crear candidatos, filas ni cadenas que digan lo mismo que las que ya tiene.
        private readonly List<CadreCandidate> _frontPool = new List<CadreCandidate>();
        private readonly List<CadreCandidate> _rearPool = new List<CadreCandidate>();
        private readonly TextComposer _text = new TextComposer(256);
        private readonly RefreshGate _gate = new RefreshGate();
        private string _shapeText, _shapeLast, _shapeFeedback;

        public bool Visible { get; private set; }

        /// <summary>"CUADRO DE VETERANOS · CAMPAÑA 2".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>"VETERANOS DEL FRENTE: 6 DE 6 PLAZAS CUBIERTAS · 2 DESIGNADOS · 9 CANDIDATOS".</summary>
        public string FrontText { get; private set; } = string.Empty;

        /// <summary>"MÍNIMO 15 DE EXPERIENCIA · CONSERVAN EL 90 % MÁS 2 DE INSTRUCCIÓN · TOPE 40".</summary>
        public string FrontRuleText { get; private set; } = string.Empty;

        public double FrontFill { get; private set; }

        public string RearText { get; private set; } = string.Empty;

        public string RearRuleText { get; private set; } = string.Empty;

        public double RearFill { get; private set; }

        /// <summary>"INCORPORADOS AL ABRIR LA CAMPAÑA: 6 VETERANOS Y 5 MAESTROS · SIGUEN 10 · BAJAS 1" o "CAMPAÑA ABIERTA SIN CUADRO HEREDADO".</summary>
        public string InductedText { get; private set; } = string.Empty;

        /// <summary>"HAN PASADO CON EL REPLIEGUE 11 HOMBRES EN TODAS LAS CAMPAÑAS · CAÍDOS DEL CUADRO 1".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        public string Feedback { get; set; } = string.Empty;

        public IReadOnlyList<CadreCandidateRow> Front => _front;

        public IReadOnlyList<CadreCandidateRow> Rear => _rear;

        public IReadOnlyList<CadreMemberRow> Members => _members;

        public IReadOnlyList<string> Memorial => _memorial;

        public IReadOnlyList<string> Journal => _journal;

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.93); no cuenta los refrescos que la puerta ahorra.</summary>
        public int Compositions { get; private set; }

        public void Refresh(GameManager game)
        {
            CadreState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                Visible = false;
                _front.Clear();
                _rear.Clear();
                _members.Clear();
                _memorial.Clear();
                _journal.Clear();
                _gate.Reset();
                _shapeText = null;
                return;
            }

            // Puerta de refresco (0.0.93): el cuadro cambia en el minuto o por una orden. Entran las revisiones de
            // la guarnición y del personal de retaguardia, de donde salen candidatos y destinos.
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Add(s.Garrison != null ? s.Garrison.Revision : -1);
            _gate.Add(s.RearStaff != null ? s.RearStaff.Revision : -1);
            if (!_gate.End()) return;

            Compositions++;
            TextComposer t = _text;
            _shapeText = null;
            Visible = true;
            HeaderText = t.Begin().Add("CUADRO DE VETERANOS · CAMPAÑA ").Add(s.Campaign).Text(HeaderText);
            Section(s, CadreKind.Front, _front, MaxFrontRows);
            Section(s, CadreKind.Rear, _rear, MaxRearRows);

            int serving = 0;
            for (int i = 0; i < s.Members.Count; i++)
            {
                CadreMember m = s.Members[i];
                if (m.InCadre) serving++;
                CadreMemberRow row;
                if (i < _members.Count) row = _members[i];
                else _members.Add(row = new CadreMemberRow());
                row.Kind = m.Kind;
                row.Serial = m.Serial;
                row.Name = m.Name;
                row.Post = m.Post;
                CadreState.AddServiceText(t.Begin(), m.Campaigns).Add(" · EN EL CUADRO DESDE LA CAMPAÑA ").Add(m.FirstCampaign);
                if (m.Relieved.Length > 0) t.Add(" · RELEVÓ A ").Add(m.Relieved);
                row.ServiceText = t.Text(row.ServiceText);
                row.StatusText = AddMemberStatus(t.Begin(), s, m).Text(row.StatusText);
                row.Fate = m.Fate;
            }

            Trim(_members, s.Members.Count);
            if (s.InductedFront + s.InductedRear > 0)
            {
                t.Begin().Add("INCORPORADOS AL ABRIR LA CAMPAÑA: ").Add(s.InductedFront).Add(s.InductedFront == 1 ? " VETERANO" : " VETERANOS").Add(" Y ").Add(s.InductedRear)
                    .Add(s.InductedRear == 1 ? " MAESTRO" : " MAESTROS").Add(" · SIGUEN EN EL CUADRO ").Add(serving).Add(" · BAJAS ").Add(s.CampaignLosses);
            }
            else
            {
                t.Begin().Add("CAMPAÑA ABIERTA SIN CUADRO HEREDADO");
            }

            InductedText = t.Text(InductedText);
            TotalsText = t.Begin().Add("HAN PASADO CON EL REPLIEGUE ").Add(s.TotalCarried).Add(s.TotalCarried == 1 ? " HOMBRE" : " HOMBRES")
                .Add(" EN TODAS LAS CAMPAÑAS · CAÍDOS DEL CUADRO ").Add(s.TotalFallen).Text(TotalsText);

            for (int i = 0; i < s.Memorial.Count; i++)
            {
                CadreFallen f = s.Memorial[i];
                CadreState.AddServiceText(t.Begin().Add(f.Name).Add(" · ").Add(f.Post).Add(" · "), f.Campaigns).Add(" · CAMPAÑA ").Add(f.Campaign).Add(", ");
                RearPersonnelState.AddWhen(t, f.Minute);
                if (f.Place.Length > 0) t.Add(" · ").Add(f.Place);
                Set(_memorial, i, t);
            }

            Trim(_memorial, s.Memorial.Count);
            int journal = s.Journal.Count < MaxJournalRows ? s.Journal.Count : MaxJournalRows;
            for (int i = 0; i < journal; i++) Set(_journal, i, RearPersonnelState.AddWhen(t.Begin(), s.Journal[i].Minute).Add(" · ").Add(s.Journal[i].Text));
            Trim(_journal, journal);
        }

        private void Section(CadreState s, CadreKind kind, List<CadreCandidateRow> rows, int max)
        {
            bool front = kind == CadreKind.Front;
            CadreDefinition d = s.DefinitionOf(kind);
            string text = string.Empty, rule = string.Empty;
            double fill = 0;
            int n = 0;
            if (d != null)
            {
                TextComposer t = _text;
                s.Proposal(kind, _scratch, front ? _frontPool : _rearPool);
                int capacity = s.CapacityOf(kind), selected = 0, designated = 0;
                for (int i = 0; i < _scratch.Count; i++)
                {
                    if (_scratch[i].Selected) selected++;
                    if (_scratch[i].Designated) designated++;
                }

                t.Begin().Add(front ? "VETERANOS DEL FRENTE: " : "MAESTROS DE RETAGUARDIA: ").Add(selected).Add(" DE ").Add(capacity).Add(" PLAZAS CUBIERTAS · ").Add(designated)
                    .Add(designated == 1 ? " DESIGNADO · " : " DESIGNADOS · ").Add(_scratch.Count).Add(_scratch.Count == 1 ? " CANDIDATO" : " CANDIDATOS");
                text = t.Text(front ? FrontText : RearText);
                CadreState.AddNumber(t.Begin().Add("MÍNIMO "), d.Minimum).Add(' ').Add(CadreState.Unit(kind));
                if (!front) t.Add(" · ").Add(d.PerTrade).Add(" POR OFICIO");
                CadreState.AddNumber(t.Add(" · CONSERVAN EL "), d.Retain * 100).Add(" % MÁS ");
                CadreState.AddNumber(t, d.Bonus).Add(front ? " DE INSTRUCCIÓN" : " DÍAS DE CURSO").Add(" · TOPE ");
                CadreState.AddNumber(t, d.Cap);
                rule = t.Text(front ? FrontRuleText : RearRuleText);
                fill = capacity > 0 ? (double)selected / capacity : 0;
                for (int i = 0; i < _scratch.Count && n < max; i++)
                {
                    CadreCandidate c = _scratch[i];
                    CadreCandidateRow row;
                    if (n < rows.Count) row = rows[n];
                    else rows.Add(row = new CadreCandidateRow());
                    n++;
                    CadreResult r = s.CanDesignate(kind, c.Serial, t.Begin());
                    row.Reason = r == CadreResult.Ok ? string.Empty : t.Text(row.Reason);
                    row.Kind = kind;
                    row.Serial = c.Serial;
                    row.Name = c.Name;
                    // La reserva sigue el orden de la relación y las filas el de mérito: la fila conserva su cadena si dice lo mismo.
                    row.Detail = t.Begin().Add(c.Detail).Text(row.Detail);
                    CadreState.AddNumber(CadreState.AddNumber(t.Begin(), c.Experience).Add(front ? " DE EXPERIENCIA" : " DÍAS").Add(" · ABRIRÍA CON "), c.Carried);
                    row.ExperienceText = t.Text(row.ExperienceText);
                    row.ServiceText = CadreState.AddServiceText(t.Begin(), c.Campaigns).Text(row.ServiceText);
                    row.Selected = c.Selected;
                    row.Designated = c.Designated;
                    row.Wounded = c.Wounded;
                    row.Veteran = c.Campaigns > 1;
                    row.ActionLabel = c.Designated ? "RETIRAR DESIGNACIÓN" : "DESIGNAR";
                    row.CanAct = r == CadreResult.Ok;
                    t.Begin();
                    if (c.Designated) t.Add("DESIGNADO · ");
                    t.Add(c.Selected ? "PASA CON EL REPLIEGUE" : "FUERA DE PLAZA");
                    if (c.Wounded) t.Add(" · HERIDO");
                    row.StatusText = t.Text(row.StatusText);
                }

                _scratch.Clear();
            }

            Trim(rows, n);
            if (front)
            {
                FrontText = text;
                FrontRuleText = rule;
                FrontFill = fill;
            }
            else
            {
                RearText = text;
                RearRuleText = rule;
                RearFill = fill;
            }
        }

        private static TextComposer AddMemberStatus(TextComposer into, CadreState s, CadreMember m)
        {
            switch (m.Fate)
            {
                case CadreFate.Fallen:
                    into.Add("CAÍDO");
                    if (m.FatePlace.Length > 0) into.Add(" EN ").Add(m.FatePlace);
                    return RearPersonnelState.AddWhen(into.Add(" · "), m.FateAt);
                case CadreFate.Evacuated:
                    return RearPersonnelState.AddWhen(into.Add("EVACUADO A RETAGUARDIA · "), m.FateAt);
                case CadreFate.Discharged:
                    return RearPersonnelState.AddWhen(into.Add("BAJA · "), m.FateAt);
            }

            if (m.Kind == CadreKind.Front && s.Garrison != null)
            {
                Combat.Garrison.Soldier soldier = s.Garrison.BySerial(m.Serial);
                return soldier != null ? s.AddPostOf(into, soldier) : into.Add("EN EL CUADRO");
            }

            RearStaffMember staff = s.RearStaff != null ? s.RearStaff.BySerial(m.Serial) : null;
            if (staff == null) return into.Add("EN EL CUADRO");
            long now = s.Now < 0 ? 0 : s.Now;
            return staff.Injured(now) ? into.Add("LESIONADO") : staff.InTraining(now) ? into.Add("EN INSTRUCCIÓN") : into.Add("EN SU OFICIO · ").Add(s.RearStaff.GradeName(staff.Grade));
        }

        private static void Set(List<string> list, int i, TextComposer t)
        {
            if (i < list.Count) list[i] = t.Text(list[i]);
            else list.Add(t.ToString());
        }

        private static void Trim<T>(List<T> list, int n)
        {
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
        }

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone o cambia el aviso (0.0.93).</summary>
        public string Shape()
        {
            if (_shapeText != null && ReferenceEquals(Feedback, _shapeFeedback)) return _shapeText;
            _shapeFeedback = Feedback;
            _text.Begin().Add(HeaderText).Add('|').Add(FrontText).Add('|').Add(RearText).Add('|').Add(InductedText).Add('|').Add(TotalsText).Add('|').Add(_front.Count).Add('|')
                .Add(_rear.Count).Add('|').Add(_members.Count).Add('|').Add(_memorial.Count).Add('|').Add(_journal.Count).Add('|').Add(Feedback);
            return _shapeText = _shapeLast = _text.Text(_shapeLast);
        }

        public CadreCandidateRow Find(CadreKind kind, int serial)
        {
            List<CadreCandidateRow> rows = kind == CadreKind.Front ? _front : _rear;
            for (int i = 0; i < rows.Count; i++) if (rows[i].Serial == serial) return rows[i];
            return null;
        }

        public static DesignateCadreCommand Designate(GameManager game, CadreCandidateRow row)
        {
            if (game == null || row == null) return null;
            var c = new DesignateCadreCommand(row.Kind, row.Serial);
            game.Enqueue(c);
            return c;
        }
    }
}
