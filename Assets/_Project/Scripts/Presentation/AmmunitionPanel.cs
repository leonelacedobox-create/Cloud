using System;
using System.Collections.Generic;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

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

    /// <summary>
    /// Panel "MUNICIÓN DEL SECTOR" de la pestaña FRENTE (0.0.45): munición a mano de las escuadras por
    /// calibre, gasto de 24 h frente al previsto, existencias del depósito del puesto y días de fuego,
    /// origen de la reposición y totales de campaña del municionamiento.
    /// </summary>
    public sealed class AmmunitionPanel
    {
        private readonly List<AmmoCaliberRow> _rows = new List<AmmoCaliberRow>();
        private readonly List<AmmoCaliber> _used = new List<AmmoCaliber>();
        private readonly TextComposer _text = new TextComposer(192);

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

        internal string Shape() => Visible ? "A" + _rows.Count : "-";

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.86).</summary>
        internal TextComposer AddShape(TextComposer into) => Visible ? into.Add('A').Add(_rows.Count) : into.Add('-');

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
            // 0.0.86: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            if (posted == 0) StatusText = "SIN ESCUADRAS EN POSICIÓN";
            else
            {
                t.Begin().Add(posted - scarce - dry).Add(" DE ").Add(posted).Add(posted == 1 ? " ESCUADRA" : " ESCUADRAS").Add(" CON MUNICIÓN NORMAL");
                if (scarce > 0) t.Add(" · ").Add(scarce).Add(scarce == 1 ? " ESCASA" : " ESCASAS");
                if (dry > 0) t.Add(" · ").Add(dry).Add(" SIN MUNICIÓN");
                StatusText = t.Text(StatusText);
            }

            SourceText = depots ? SourceDepot : SourceHighCommand;
            Alert = dry > 0;
            while (_rows.Count < _used.Count) _rows.Add(new AmmoCaliberRow());
            while (_rows.Count > _used.Count) _rows.RemoveAt(_rows.Count - 1);
            for (int i = 0; i < _used.Count; i++)
            {
                AmmoCaliberRow row = _rows[i];
                Bind(t, row, state, _used[i], s, depots ? supply : null);
                if (row.Alert) Alert = true;
            }

            long fired = 0, drawn = 0, highCommand = 0;
            for (int i = 0; i < state.Calibers.Count; i++)
            {
                drawn += state.Calibers[i].Drawn;
                highCommand += state.Calibers[i].HighCommand;
                fired += state.Calibers[i].FiredIn(s);
            }

            AmmunitionState.AddNum(t.Begin().Add("DESDE EL ENLACE: "), state.TotalResupplies).Add(" REPOSICIONES · ");
            AmmunitionState.AddNum(t, drawn).Add(" CAJAS DE LOS DEPÓSITOS · ");
            AmmunitionState.AddNum(t, highCommand).Add(" DEL ALTO MANDO · ").Add(state.TotalScarce).Add(" VECES MUNICIÓN ESCASA · ").Add(state.TotalDry).Add(" ESCUADRAS SIN MUNICIÓN (")
                .Add(state.TotalSilenced).Add(" SIN FUEGO) · ");
            TotalsText = AmmunitionState.AddNum(t, fired).Add(" DISPAROS EN ").Add(s.Callsign).Text(TotalsText);
        }

        private static readonly string SourceDepot = "REPOSICIÓN CADA " + AmmunitionState.ResupplyMinutes + " MIN POR CAJAS ENTERAS DEL DEPÓSITO DEL PUESTO DEL SECTOR";
        private static readonly string SourceHighCommand = "REPOSICIÓN CADA " + AmmunitionState.ResupplyMinutes
            + " MIN POR CAJAS ENTERAS QUE ENTREGA EL ALTO MANDO (SIN SOSTENIMIENTO DE LOS PUESTOS)";

        private void Use(AmmoCaliber c)
        {
            if (c != null && !_used.Contains(c)) _used.Add(c);
        }

        private static void Bind(TextComposer t, AmmoCaliberRow row, AmmunitionState state, AmmoCaliber c, FrontSector s, ISectorSupply supply)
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
            AmmunitionState.AddNum(t.Begin().Add("A MANO "), hand).Add(" · DOTACIÓN ");
            PerimeterState.AddPercent(AmmunitionState.AddNum(t, load).Add(" ("), row.Share).Add(") · ").Add(squads).Add(squads == 1 ? " ESCUADRA" : " ESCUADRAS");
            row.HandText = t.Text(row.HandText);
            double last = state.FiredLastDay(s, c);
            double planned = state.PlannedPerDay(s, c);
            AddBoxes(AmmunitionState.AddNum(t.Begin().Add("GASTO 24 H "), last).Add(" ("), last / def.RoundsPerBox).Add(')');
            if (planned > 0) AmmunitionState.AddNum(t.Add(" · PREVISTO "), planned).Add("/DÍA");
            row.FireText = t.Text(row.FireText);
            bool depotShort = false, low = false;
            if (supply != null)
            {
                Stockpile depot = supply.DepotOf(s.Sector);
                double boxes = depot != null ? depot.Get(def.BoxItem) : 0;
                double perDay = state.PerDayOf(s.Sector, def.BoxItem);
                double days = perDay > 1e-9 ? boxes / perDay : double.PositiveInfinity;
                depotShort = boxes < 1;
                low = days < 1;
                AddBoxes(t.Begin().Add("DEPÓSITO DEL PUESTO "), boxes);
                if (!double.IsInfinity(days)) t.Add(" · ").Add(days, "0.0").Add(" DÍAS AL GASTO");
                row.DepotText = t.Text(row.DepotText);
            }
            else
            {
                row.DepotText = "REPONE EL ALTO MANDO";
            }

            row.Alert = dry || (depotShort && squads > 0);
            row.Warning = !row.Alert && (scarce || low);
        }

        private static TextComposer AddBoxes(TextComposer into, double n)
        {
            double r = Math.Round(n, 1);
            if (Math.Abs(r - Math.Round(r)) < 1e-9) AmmunitionState.AddNum(into, r);
            else into.Add(r, "0.0");
            return into.Add(Math.Abs(r - 1) < 1e-9 ? " CAJA" : " CAJAS");
        }
    }
}
