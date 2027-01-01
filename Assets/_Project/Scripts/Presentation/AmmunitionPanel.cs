using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Economy.Costing;

namespace Retaguardia.Presentation
{
    /// <summary>Calibre del sector seleccionado en el panel de munición.</summary>
    public sealed class AmmoCaliberRow
    {
        /// <summary>"7.62X51MM OTAN".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"A MANO 2.160 · DOTACIÓN 2.400 (90 %) · 2 ESCUADRAS". Las cajas se reparten enteras: lo que sobra de la última queda con la escuadra.</summary>
        public string HandText { get; internal set; } = string.Empty;

        /// <summary>"GASTO 24 H 3.120 (7,8 CAJAS) · PREVISTO 2.900/DÍA".</summary>
        public string FireText { get; internal set; } = string.Empty;

        /// <summary>"DEPÓSITO DEL PUESTO 96 CAJAS · 12,3 DÍAS AL GASTO" / "REPONE EL ALTO MANDO".</summary>
        public string DepotText { get; internal set; } = string.Empty;

        /// <summary>Munición a mano respecto de la dotación (0–1).</summary>
        public double Share { get; internal set; }

        /// <summary>Alguna escuadra sin munición o el depósito sin cajas.</summary>
        public bool Alert { get; internal set; }

        /// <summary>Alguna escuadra con munición escasa o depósito por debajo de un día.</summary>
        public bool Warning { get; internal set; }
    }

    /// <summary>Escuadra pesada en la tabla RENDIMIENTO POR CALIBRE del panel de munición (0.0.91).</summary>
    public sealed class ArmamentLine
    {
        internal ArmamentRow Source;
        internal FrontSector SpendSector;
        internal long SpendFired = -1;
        internal int SpendSquads = -1;

        /// <summary>"PIEZA DE AMETRALLADORA PESADA (AMP) · 12.7X99MM".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"FABRICACIÓN 1.32 MIN DE MÁQUINA POR DISPARO · CAJA DE 100 EN 132 MIN · FORMACIÓN 2.140 MIN".</summary>
        public string CostText { get; internal set; } = string.Empty;

        /// <summary>"MATERIAS POR CAJA: 3,2 CHATARRA, 1,1 LATÓN, 0,8 PÓLVORA".</summary>
        public string RawText { get; internal set; } = string.Empty;

        /// <summary>"FUEGO AÑADIDO Y MIN DE MÁQUINA POR CONTACTO: GRUPOS +26 % 91 · MASAS +51 % 88 · …".</summary>
        public string ClassText { get; internal set; } = string.Empty;

        /// <summary>"EMPLEO: MEJOR RENDIMIENTO CONTRA MASAS Y OLEADAS · MÁS FUEGO POR PUESTO CONTRA GRUPOS Y CORREDORES".</summary>
        public string RoleText { get; internal set; } = string.Empty;

        /// <summary>"EN EL SECTOR: 1 ESCUADRA · DESDE EL ENLACE 1.240 DISPAROS, 1.637 MIN DE MÁQUINA".</summary>
        public string SpendText { get; internal set; } = string.Empty;

        /// <summary>Tiene empleo preferente y ninguna otra la supera en todo.</summary>
        public bool Useful { get; internal set; }

        /// <summary>Hay escuadras de este tipo en el sector seleccionado.</summary>
        public bool InSector { get; internal set; }
    }

    /// <summary>
    /// Panel "MUNICIÓN DEL SECTOR" de la pestaña FRENTE (0.0.45): munición a mano de las escuadras por
    /// calibre, gasto de 24 h frente al previsto, existencias del depósito del puesto y días de fuego,
    /// origen de la reposición y totales de campaña del municionamiento.
    /// </summary>
    public sealed class AmmunitionPanel
    {
        private readonly List<AmmoCaliberRow> _rows = new List<AmmoCaliberRow>();
        private readonly List<AmmoCaliber> _used = new List<AmmoCaliber>();
        private readonly List<ArmamentLine> _armament = new List<ArmamentLine>();
        private ArmamentAppraisal _appraisal;

        public bool Visible { get; private set; }

        /// <summary>Alguna escuadra del sector sin munición o algún depósito sin cajas.</summary>
        public bool Alert { get; private set; }

        /// <summary>"3 DE 5 ESCUADRAS CON MUNICIÓN NORMAL · 1 ESCASA · 1 SIN MUNICIÓN".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"REPOSICIÓN CADA 20 MIN POR CAJAS ENTERAS DEL DEPÓSITO DEL PUESTO DE SU SECTOR".</summary>
        public string SourceText { get; private set; } = string.Empty;

        /// <summary>"DESDE EL ENLACE: 1.204 REPOSICIONES · 412 CAJAS DEL DEPÓSITO · 3 ESCUADRAS SIN MUNICIÓN".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        public IReadOnlyList<AmmoCaliberRow> Rows => _rows;

        /// <summary>"RENDIMIENTO POR CALIBRE: FUEGO AÑADIDO A UN ACCESO CON UNA ESCUADRA DE FUSILEROS …" (0.0.91).</summary>
        public string ArmamentText { get; private set; } = string.Empty;

        /// <summary>"CONTACTOS DE REFERENCIA: GRUPO DE 8 CAMINANTES · 5 CORREDORES · MASA DE 17 · OLEADA DE 29 · 3 ACORAZADOS".</summary>
        public string ProfileText { get; private set; } = string.Empty;

        /// <summary>Escuadras pesadas del catálogo con su tasación, en orden de catálogo (0.0.91).</summary>
        public IReadOnlyList<ArmamentLine> Armament => _armament;

        internal string Shape() => Visible ? "A" + _rows.Count + "." + _armament.Count : "-";

        internal void Refresh(GameManager game, FrontSector s)
        {
            AmmunitionState state;
            if (game == null || s == null || !game.Context.Services.TryGet(out state) || !state.Active)
            {
                Visible = false;
                _rows.Clear();
                return;
            }

            Visible = true;
            ISectorSupply supply;
            game.Context.Services.TryGet(out supply);
            bool depots = supply != null && supply.SupplyActive;
            int posted = 0, scarce = 0, dry = 0;
            _used.Clear();
            for (int i = 0; i < s.Squads.Count; i++)
            {
                Squad q = s.Squads[i];
                Use(state.Of(q.Definition.Caliber));
                Use(state.Of(q.Definition.Sidearm));
                if (q.Status != SquadStatus.Posted) continue;
                posted++;
                if (q.Ammo == AmmoStatus.Scarce) scarce++;
                else if (q.Ammo == AmmoStatus.Dry) dry++;
            }

            _used.Sort((a, b) => a.Index.CompareTo(b.Index));
            StatusText = posted == 0
                ? "SIN ESCUADRAS EN POSICIÓN"
                : (posted - scarce - dry) + " DE " + posted + (posted == 1 ? " ESCUADRA" : " ESCUADRAS") + " CON MUNICIÓN NORMAL"
                  + (scarce > 0 ? " · " + scarce + (scarce == 1 ? " ESCASA" : " ESCASAS") : string.Empty) + (dry > 0 ? " · " + dry + " SIN MUNICIÓN" : string.Empty);
            SourceText = "REPOSICIÓN CADA " + AmmunitionState.ResupplyMinutes + " MIN POR CAJAS ENTERAS " + (depots ? "DEL DEPÓSITO DEL PUESTO DEL SECTOR" : "QUE ENTREGA EL ALTO MANDO (SIN SOSTENIMIENTO DE LOS PUESTOS)");
            Alert = dry > 0;
            while (_rows.Count < _used.Count) _rows.Add(new AmmoCaliberRow());
            while (_rows.Count > _used.Count) _rows.RemoveAt(_rows.Count - 1);
            for (int i = 0; i < _used.Count; i++)
            {
                AmmoCaliberRow row = _rows[i];
                Bind(row, state, _used[i], s, depots ? supply : null);
                if (row.Alert) Alert = true;
            }

            long fired = 0, drawn = 0, highCommand = 0;
            for (int i = 0; i < state.Calibers.Count; i++)
            {
                drawn += state.Calibers[i].Drawn;
                highCommand += state.Calibers[i].HighCommand;
                fired += state.Calibers[i].FiredIn(s);
            }

            BindArmament(game, state, s);
            TotalsText = "DESDE EL ENLACE: " + AmmunitionState.Num(state.TotalResupplies) + " REPOSICIONES · " + AmmunitionState.Num(drawn) + " CAJAS DE LOS DEPÓSITOS · "
                + AmmunitionState.Num(highCommand) + " DEL ALTO MANDO · " + state.TotalScarce + " VECES MUNICIÓN ESCASA · " + state.TotalDry + " ESCUADRAS SIN MUNICIÓN ("
                + state.TotalSilenced + " SIN FUEGO) · " + AmmunitionState.Num(fired) + " DISPAROS EN " + s.Callsign;
        }

        /// <summary>
        /// Tabla de rendimiento (0.0.91): los textos de la tasación se componen una vez por partida; el gasto de
        /// campaña del sector, solo cuando cambia el sector, el número de escuadras o los disparos.
        /// </summary>
        private void BindArmament(GameManager game, AmmunitionState state, FrontSector s)
        {
            ArmamentAppraisal appraisal;
            if (!game.Context.Services.TryGet(out appraisal)) appraisal = null;
            if (!ReferenceEquals(appraisal, _appraisal))
            {
                _appraisal = appraisal;
                _armament.Clear();
                if (appraisal != null) Compose(appraisal, game);
            }

            for (int i = 0; i < _armament.Count; i++)
            {
                ArmamentLine line = _armament[i];
                SquadDefinition d = line.Source.Squad;
                int squads = 0;
                for (int k = 0; k < s.Squads.Count; k++)
                {
                    if (s.Squads[k].Definition == d) squads++;
                }

                AmmoCaliber c = state.Of(d.Caliber);
                long fired = c != null ? c.FiredIn(s) : 0;
                if (ReferenceEquals(line.SpendSector, s) && line.SpendFired == fired && line.SpendSquads == squads) continue;
                line.SpendSector = s;
                line.SpendFired = fired;
                line.SpendSquads = squads;
                line.InSector = squads > 0;
                line.SpendText = "EN EL SECTOR: " + (squads == 0 ? "NINGUNA" : squads + (squads == 1 ? " ESCUADRA" : " ESCUADRAS")) + " · DESDE EL ENLACE "
                    + AmmunitionState.Num(fired) + " DISPAROS DE " + d.Caliber.ShortName + ", " + AmmunitionState.Num(fired * line.Source.MinutesPerRound) + " MIN DE MÁQUINA";
            }
        }

        private void Compose(ArmamentAppraisal appraisal, GameManager game)
        {
            var sb = new StringBuilder("CONTACTOS DE REFERENCIA: ");
            for (int c = 0; c < appraisal.Classes.Count; c++)
            {
                EngagementProfile p = appraisal.Classes[c];
                if (c > 0) sb.Append(" · ");
                string name = ArmamentAppraisal.NameOf(p.Class);
                string noun = p.Infected != null ? p.Infected.Noun : "INFECTADOS";
                sb.Append(name).Append(": ").Append(p.Size);
                if (noun != name) sb.Append(' ').Append(noun);
            }

            ProfileText = sb.ToString();
            ArmamentText = "RENDIMIENTO POR CALIBRE: FUEGO QUE AÑADE CADA ESCUADRA A UN ACCESO CON UNA " + (appraisal.Reference != null ? appraisal.Reference.Name : "ESCUADRA DE FUSILEROS")
                + " Y MINUTOS DE MÁQUINA QUE CUESTA FABRICAR LA MUNICIÓN DE CADA CONTACTO";
            EconomyState economy;
            game.Context.Services.TryGet(out economy);
            for (int i = 0; i < appraisal.Rows.Count; i++)
            {
                ArmamentRow row = appraisal.Rows[i];
                SquadDefinition d = row.Squad;
                var line = new ArmamentLine { Source = row };
                line.Title = d.Name + " (" + d.Short + ") · " + d.Caliber.Name;
                line.CostText = "FABRICACIÓN " + ArmamentAppraisal.Number(row.MinutesPerRound) + " MIN DE MÁQUINA POR DISPARO · CAJA DE " + AmmunitionState.Num(d.Caliber.RoundsPerBox)
                    + " EN " + AmmunitionState.Num(row.MinutesPerBox) + " MIN · MATERIAL DE FORMACIÓN " + AmmunitionState.Num(row.FormMinutes) + " MIN";
                line.RawText = "MATERIAS POR CAJA: " + (economy != null ? appraisal.Cost.RawOf(d.Caliber.BoxItem).Describe(economy.Catalog) : "—");
                sb.Clear().Append("FUEGO AÑADIDO Y MIN DE MÁQUINA POR CONTACTO: ");
                for (int c = 0; c < appraisal.Classes.Count; c++)
                {
                    ArmamentCell cell = row.Cells[c];
                    if (c > 0) sb.Append(" · ");
                    sb.Append(ArmamentAppraisal.NameOf(appraisal.Classes[c].Class)).Append(" +").Append(PerimeterState.Percent(cell.Gain)).Append(' ')
                        .Append(AmmunitionState.Num(cell.Minutes));
                    if (cell.LeadsEfficiency || cell.LeadsSlot) sb.Append(cell.LeadsEfficiency && cell.LeadsSlot ? " (R·P)" : cell.LeadsEfficiency ? " (R)" : " (P)");
                }

                line.ClassText = sb.ToString();
                line.RoleText = row.RoleText + (row.DominatedBy != null ? " · SUPERADA EN TODO POR " + row.DominatedBy.Name : string.Empty);
                line.Useful = row.Useful && row.DominatedBy == null;
                _armament.Add(line);
            }
        }

        private void Use(AmmoCaliber c)
        {
            if (c != null && !_used.Contains(c)) _used.Add(c);
        }

        private static void Bind(AmmoCaliberRow row, AmmunitionState state, AmmoCaliber c, FrontSector s, ISectorSupply supply)
        {
            CaliberDefinition def = c.Definition;
            long hand = 0, load = 0;
            int squads = 0;
            bool scarce = false, dry = false;
            for (int i = 0; i < s.Squads.Count; i++)
            {
                Squad q = s.Squads[i];
                if (q.Definition.Caliber == def)
                {
                    hand += q.Rounds;
                    load += q.Definition.AmmoLoad;
                    squads++;
                    if (q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Scarce) scarce = true;
                    if (q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Dry) dry = true;
                }
                else if (q.Definition.Sidearm == def)
                {
                    hand += q.SideRounds;
                    load += q.Definition.SideLoad;
                    squads++;
                }
            }

            row.Title = def.Name;
            row.Share = load > 0 ? Math.Min(1, hand / (double)load) : 0;
            row.HandText = "A MANO " + AmmunitionState.Num(hand) + " · DOTACIÓN " + AmmunitionState.Num(load) + " (" + PerimeterState.Percent(row.Share) + ") · "
                + squads + (squads == 1 ? " ESCUADRA" : " ESCUADRAS");
            double last = state.FiredLastDay(s, c);
            double planned = state.PlannedPerDay(s, c);
            row.FireText = "GASTO 24 H " + AmmunitionState.Num(last) + " (" + Boxes(last / def.RoundsPerBox) + ")" + (planned > 0 ? " · PREVISTO " + AmmunitionState.Num(planned) + "/DÍA" : string.Empty);
            bool depotShort = false, low = false;
            if (supply != null)
            {
                Stockpile depot = supply.DepotOf(s.Sector);
                double boxes = depot != null ? depot.Get(def.BoxItem) : 0;
                double perDay = state.PerDayOf(s.Sector, def.BoxItem);
                double days = perDay > 1e-9 ? boxes / perDay : double.PositiveInfinity;
                depotShort = boxes < 1;
                low = days < 1;
                row.DepotText = "DEPÓSITO DEL PUESTO " + Boxes(boxes) + (double.IsInfinity(days) ? string.Empty : " · " + days.ToString("0.0", CultureInfo.InvariantCulture) + " DÍAS AL GASTO");
            }
            else
            {
                row.DepotText = "REPONE EL ALTO MANDO";
            }

            row.Alert = dry || (depotShort && squads > 0);
            row.Warning = !row.Alert && (scarce || low);
        }

        private static string Boxes(double n)
        {
            double r = Math.Round(n, 1);
            string text = Math.Abs(r - Math.Round(r)) < 1e-9 ? AmmunitionState.Num(r) : r.ToString("0.0", CultureInfo.InvariantCulture);
            return text + (Math.Abs(r - 1) < 1e-9 ? " CAJA" : " CAJAS");
        }
    }
}
