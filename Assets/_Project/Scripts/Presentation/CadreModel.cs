using System.Collections.Generic;
using Retaguardia.Combat.Cadre;
using Retaguardia.Core;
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
        private readonly RefreshGate _gate = new RefreshGate();
        private string _shapeText, _shapeFeedback;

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

            // Puerta de refresco (0.0.71): el cuadro cambia en el minuto o por una orden. Entran las revisiones de
            // la guarnición y del personal de retaguardia, de donde salen candidatos y destinos.
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Add(s.Garrison != null ? s.Garrison.Revision : -1);
            _gate.Add(s.RearStaff != null ? s.RearStaff.Revision : -1);
            if (!_gate.End()) return;

            _shapeText = null;
            Visible = true;
            HeaderText = "CUADRO DE VETERANOS · CAMPAÑA " + s.Campaign;
            Section(s, CadreKind.Front, _front, MaxFrontRows);
            Section(s, CadreKind.Rear, _rear, MaxRearRows);

            _members.Clear();
            int serving = 0;
            for (int i = 0; i < s.Members.Count; i++)
            {
                CadreMember m = s.Members[i];
                if (m.InCadre) serving++;
                _members.Add(new CadreMemberRow
                {
                    Kind = m.Kind,
                    Serial = m.Serial,
                    Name = m.Name,
                    Post = m.Post,
                    ServiceText = CadreState.ServiceText(m.Campaigns) + " · EN EL CUADRO DESDE LA CAMPAÑA " + m.FirstCampaign
                        + (m.Relieved.Length > 0 ? " · RELEVÓ A " + m.Relieved : string.Empty),
                    StatusText = MemberStatus(s, m),
                    Fate = m.Fate,
                });
            }

            InductedText = s.InductedFront + s.InductedRear > 0
                ? "INCORPORADOS AL ABRIR LA CAMPAÑA: " + s.InductedFront + (s.InductedFront == 1 ? " VETERANO" : " VETERANOS") + " Y " + s.InductedRear
                  + (s.InductedRear == 1 ? " MAESTRO" : " MAESTROS") + " · SIGUEN EN EL CUADRO " + serving + " · BAJAS " + s.CampaignLosses
                : "CAMPAÑA ABIERTA SIN CUADRO HEREDADO";
            TotalsText = "HAN PASADO CON EL REPLIEGUE " + s.TotalCarried + (s.TotalCarried == 1 ? " HOMBRE" : " HOMBRES") + " EN TODAS LAS CAMPAÑAS · CAÍDOS DEL CUADRO "
                + s.TotalFallen;

            _memorial.Clear();
            for (int i = 0; i < s.Memorial.Count; i++)
            {
                CadreFallen f = s.Memorial[i];
                _memorial.Add(f.Name + " · " + f.Post + " · " + CadreState.ServiceText(f.Campaigns) + " · CAMPAÑA " + f.Campaign + ", " + RearPersonnelState.When(f.Minute)
                    + (f.Place.Length > 0 ? " · " + f.Place : string.Empty));
            }

            _journal.Clear();
            for (int i = 0; i < s.Journal.Count && i < MaxJournalRows; i++) _journal.Add(RearPersonnelState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text);
        }

        private void Section(CadreState s, CadreKind kind, List<CadreCandidateRow> rows, int max)
        {
            rows.Clear();
            CadreDefinition d = s.DefinitionOf(kind);
            string text = string.Empty, rule = string.Empty;
            double fill = 0;
            if (d != null)
            {
                s.Proposal(kind, _scratch);
                int capacity = s.CapacityOf(kind), selected = 0, designated = 0;
                for (int i = 0; i < _scratch.Count; i++)
                {
                    if (_scratch[i].Selected) selected++;
                    if (_scratch[i].Designated) designated++;
                }

                bool front = kind == CadreKind.Front;
                text = (front ? "VETERANOS DEL FRENTE: " : "MAESTROS DE RETAGUARDIA: ") + selected + " DE " + capacity + " PLAZAS CUBIERTAS · " + designated
                    + (designated == 1 ? " DESIGNADO · " : " DESIGNADOS · ") + _scratch.Count + (_scratch.Count == 1 ? " CANDIDATO" : " CANDIDATOS");
                rule = "MÍNIMO " + CadreState.Number(d.Minimum) + " " + CadreState.Unit(kind) + (front ? string.Empty : " · " + d.PerTrade + " POR OFICIO")
                    + " · CONSERVAN EL " + CadreState.Number(d.Retain * 100) + " % MÁS " + CadreState.Number(d.Bonus) + (front ? " DE INSTRUCCIÓN" : " DÍAS DE CURSO")
                    + " · TOPE " + CadreState.Number(d.Cap);
                fill = capacity > 0 ? (double)selected / capacity : 0;
                for (int i = 0; i < _scratch.Count && rows.Count < max; i++)
                {
                    CadreCandidate c = _scratch[i];
                    string name, reason;
                    CadreResult r = s.CanDesignate(kind, c.Serial, out name, out reason);
                    var row = new CadreCandidateRow
                    {
                        Kind = kind,
                        Serial = c.Serial,
                        Name = c.Name,
                        Detail = c.Detail,
                        ExperienceText = CadreState.Number(c.Experience) + (front ? " DE EXPERIENCIA" : " DÍAS") + " · ABRIRÍA CON " + CadreState.Number(c.Carried),
                        ServiceText = CadreState.ServiceText(c.Campaigns),
                        Selected = c.Selected,
                        Designated = c.Designated,
                        Wounded = c.Wounded,
                        Veteran = c.Campaigns > 1,
                        ActionLabel = c.Designated ? "RETIRAR DESIGNACIÓN" : "DESIGNAR",
                        CanAct = r == CadreResult.Ok,
                        Reason = r == CadreResult.Ok ? string.Empty : reason,
                    };
                    row.StatusText = (c.Designated ? "DESIGNADO · " : string.Empty) + (c.Selected ? "PASA CON EL REPLIEGUE" : "FUERA DE PLAZA")
                        + (c.Wounded ? " · HERIDO" : string.Empty);
                    rows.Add(row);
                }

                _scratch.Clear();
            }

            if (kind == CadreKind.Front)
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

        private static string MemberStatus(CadreState s, CadreMember m)
        {
            switch (m.Fate)
            {
                case CadreFate.Fallen:
                    return "CAÍDO" + (m.FatePlace.Length > 0 ? " EN " + m.FatePlace : string.Empty) + " · " + RearPersonnelState.When(m.FateAt);
                case CadreFate.Evacuated:
                    return "EVACUADO A RETAGUARDIA · " + RearPersonnelState.When(m.FateAt);
                case CadreFate.Discharged:
                    return "BAJA · " + RearPersonnelState.When(m.FateAt);
            }

            if (m.Kind == CadreKind.Front && s.Garrison != null)
            {
                Combat.Garrison.Soldier soldier = s.Garrison.BySerial(m.Serial);
                return soldier != null ? s.PostOf(soldier) : "EN EL CUADRO";
            }

            RearStaffMember staff = s.RearStaff != null ? s.RearStaff.BySerial(m.Serial) : null;
            if (staff == null) return "EN EL CUADRO";
            long now = s.Now < 0 ? 0 : s.Now;
            return staff.Injured(now) ? "LESIONADO" : staff.InTraining(now) ? "EN INSTRUCCIÓN" : "EN SU OFICIO · " + s.RearStaff.GradeName(staff.Grade);
        }

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone o cambia el aviso (0.0.71).</summary>
        public string Shape()
        {
            if (_shapeText != null && ReferenceEquals(Feedback, _shapeFeedback)) return _shapeText;
            _shapeFeedback = Feedback;
            return _shapeText = HeaderText + "|" + FrontText + "|" + RearText + "|" + InductedText + "|" + TotalsText + "|" + _front.Count + "|" + _rear.Count + "|" + _members.Count
                + "|" + _memorial.Count + "|" + _journal.Count + "|" + Feedback;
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
