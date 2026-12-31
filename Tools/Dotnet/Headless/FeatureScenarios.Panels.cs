using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Presentation;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private sealed class PanelProbe
        {
            public string Name;
            public Action Refresh;
            public Func<bool> Visible;

            /// <summary>Puede estar oculto aunque se pidan todos visibles: depende de lo que la partida tenga autorizado.</summary>
            public bool MayHide;
        }

        /// <summary>
        /// Paneles con puerta de refresco (0.0.81): en la partida dada, sin ciclo ni orden de por medio, refrescar un
        /// panel ya compuesto no asigna memoria ni altera la partida. Con <paramref name="all"/>, cada panel debe estar
        /// visible, salvo el que dependa de una autorización (las líneas, el salvamento, parte de la logística, la red
        /// eléctrica, la recogida de vainas y el muelle); si no, el oculto se anota y no cuenta.
        /// </summary>
        private static void PanelRefreshCheck(Report report, GameManager game, string where, bool all)
        {
            var model = new CommandCenterModel();
            var panels = new List<PanelProbe>
            {
                // Como la pestaña: el refresco y las formas que leen las vistas del monitor y de operaciones.
                new PanelProbe { Name = "FRENTE", Refresh = () => { model.Front.Refresh(game); model.Front.Monitor.Shape(); model.Front.Operations.Shape(); }, Visible = () => model.Front.Visible },
                new PanelProbe { Name = "PERSONAL", Refresh = () => { model.Personnel.Refresh(game); model.Personnel.Shape(); model.Personnel.Morale.Shape(); }, Visible = () => model.Personnel.Visible && model.Personnel.Morale.Visible },
                new PanelProbe { Name = "CUADRO", Refresh = () => { model.Cadre.Refresh(game); model.Cadre.Shape(); }, Visible = () => model.Cadre.Visible },
                new PanelProbe
                {
                    Name = "MANDO",
                    Refresh = () =>
                    {
                        model.Command.Refresh(game);
                        model.Dashboard.Refresh(game);
                        model.Executive.Refresh(game);
                        model.Incidents.Refresh(game);
                        model.Staff.Refresh(game);
                    },
                    Visible = () => model.Executive.Visible && model.Incidents.Visible && model.Staff.Visible,
                },
                new PanelProbe { Name = "PLANO", Refresh = () => model.Map.Refresh(game), Visible = () => model.Map.Visible },
                new PanelProbe { Name = "LÍNEAS", Refresh = () => model.Lines.Refresh(game), Visible = () => model.Lines.Visible, MayHide = true },
                new PanelProbe { Name = "ÓRDENES", Refresh = () => model.Orders.Refresh(game), Visible = () => model.Orders.Visible },
                new PanelProbe { Name = "OBRAS", Refresh = () => model.Works.Refresh(game), Visible = () => model.Works.Visible },
                new PanelProbe { Name = "SALVAMENTO", Refresh = () => model.Salvage.Refresh(game), Visible = () => model.Salvage.Visible, MayHide = true },
                new PanelProbe { Name = "HONORES", Refresh = () => model.Honours.Refresh(game), Visible = () => model.Honours.Visible },
                new PanelProbe { Name = "PRESTIGIO", Refresh = () => model.Prestige.Refresh(game), Visible = () => model.Prestige.Available },
                new PanelProbe { Name = "CONTRATOS", Refresh = () => model.Contracts.Refresh(game), Visible = () => model.Contracts.Visible },
                new PanelProbe
                {
                    // Pestaña de industria: puestos manuales, planificador y almacenes.
                    Name = "INDUSTRIA",
                    Refresh = () =>
                    {
                        model.Industry.Refresh(game);
                        model.Planner.Refresh(game);
                        model.Warehouses.Refresh(game);
                    },
                    Visible = () => true,
                },
                new PanelProbe
                {
                    // Red eléctrica, recogida de vainas y muelle: dependen de su autorización.
                    Name = "RED Y MUELLE",
                    Refresh = () =>
                    {
                        model.Power.Refresh(game);
                        model.Recycling.Refresh(game);
                        model.Dock.Refresh(game);
                    },
                    Visible = () => model.Power.Visible && model.Recycling.Visible && model.Dock.Visible,
                    MayHide = true,
                },
                new PanelProbe { Name = "RELOJ", Refresh = () => model.Clock.Refresh(game), Visible = () => true },
                new PanelProbe
                {
                    // Investigación y doctrina: las vistas piden la forma en cada refresco.
                    Name = "DOCTRINA",
                    Refresh = () =>
                    {
                        model.Research.Refresh(game);
                        model.Research.Shape();
                        model.Doctrine.Refresh(game);
                        model.Doctrine.Shape();
                        model.Tree.Refresh(game);
                        model.Tree.Shape();
                        model.Board.Refresh(game);
                        model.Board.Shape();
                    },
                    Visible = () => model.Research.Visible && model.Doctrine.Visible && model.Tree.Visible && model.Board.Visible,
                },
                new PanelProbe
                {
                    // El resto de la pestaña de logística; el puente aéreo, los depósitos y la radio dependen de su autorización.
                    Name = "LOGÍSTICA",
                    Refresh = () =>
                    {
                        model.Chain.Refresh(game);
                        model.Routes.Refresh(game);
                        model.Fleet.Refresh(game);
                        model.Convoys.Refresh(game);
                        model.Depots.Refresh(game);
                        model.Air.Refresh(game);
                        model.Repair.Refresh(game);
                        model.TransitRadio.Refresh(game);
                    },
                    Visible = () => model.Chain.Visible && model.Routes.Visible && model.Fleet.Visible && model.Convoys.Visible && model.Depots.Visible
                        && model.Air.Visible && model.Repair.Visible && model.TransitRadio.Visible,
                    MayHide = true,
                },
            };

            const int measured = 20;
            ulong hash = game.ComputeStateHash();
            var text = new StringBuilder();
            bool clean = true;
            foreach (PanelProbe p in panels)
            {
                p.Refresh();
                p.Refresh();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < measured; i++) p.Refresh();
                double bytes = (double)(GC.GetAllocatedBytesForCurrentThread() - before) / measured;
                bool visible = p.Visible();
                clean &= (visible || !all || p.MayHide) && bytes == 0;
                if (text.Length > 0) text.Append(" · ");
                text.Append(p.Name).Append(' ').Append(bytes.ToString("0.#", CultureInfo.InvariantCulture)).Append(" B").Append(visible ? string.Empty : " (OCULTO)");
            }

            bool readOnly = game.ComputeStateHash() == hash;
            Line("REFRESCO DE LOS PANELES SIN CAMBIOS (" + where + "): " + text);
            report.Check("PANELES (" + where + "): refrescar sin cambios un panel ya compuesto no asigna memoria ni altera la partida", clean && readOnly);
        }
    }
}
