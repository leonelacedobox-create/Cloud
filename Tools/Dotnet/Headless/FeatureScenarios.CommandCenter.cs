using System.Diagnostics;
using System.Linq;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.6: el Puesto de Mando alimentado por la simulación real. Se emula el bucle de la
        /// vista (refresco rápido por cuadro, lento a 10 Hz), se mide su coste y se vuelca
        /// una captura de texto del panel.
        /// </summary>
        private static void CommandCenter(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions());
            var model = new CommandCenterModel();
            EconomyState eco = game.Context.Services.Get<EconomyState>();

            // 3 min reales a x4 y 60 cuadros/s: 720 s de simulación = 12 h de campaña.
            const int Frames = 180 * 60;
            var fast = new Stopwatch();
            var slow = new Stopwatch();
            int slowCalls = 0;
            int radioRebuilds = 0;
            int lastRevision = model.Radio.Revision;
            game.SetSpeed(SimSpeed.X4);
            for (int frame = 0; frame < Frames; frame++)
            {
                game.Update(1.0 / 60.0);
                fast.Start();
                model.RefreshFast(game);
                fast.Stop();
                if (model.Radio.Revision != lastRevision)
                {
                    radioRebuilds++;
                    lastRevision = model.Radio.Revision;
                }

                if (frame % 6 == 0)
                {
                    slow.Start();
                    model.RefreshSlow(game, saves, null);
                    slow.Stop();
                    slowCalls++;
                }

                if (frame == Frames / 2)
                {
                    // A mitad de guardia llega material: la barra debe reflejarlo en ámbar.
                    eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Scrap), 420);
                }
            }

            double fastUs = fast.Elapsed.TotalMilliseconds * 1000.0 / Frames;
            double slowUs = slow.Elapsed.TotalMilliseconds * 1000.0 / slowCalls;
            Line(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "VISTA: {0} CUADROS, REFRESCO RÁPIDO {1:0.0} µS/CUADRO, LENTO {2:0.0} µS/LLAMADA ({3} LLAMADAS), CONSOLA RECONSTRUIDA {4} VECES",
                Frames, fastUs, slowUs, slowCalls, radioRebuilds));

            model.Tabs.Select(CommandTab.Archive);
            model.RefreshSlow(game, saves, null);
            model.Tabs.Select(CommandTab.Command);
            model.RefreshSlow(game, saves, null);
            foreach (string line in Capture(model)) Line(line);

            ResourceChip scrap = model.TopBar.Chips.FirstOrDefault(c => c.ItemKey == ItemKeys.Scrap);
            report.Check("Puesto de mando: 8 indicadores de recursos (raciones desde 0.0.56)", model.TopBar.Chips.Count == 8);
            report.Check("Puesto de mando: chatarra 420/500 en aviso ámbar", scrap != null && scrap.State == FillState.Warning);
            report.Check("Puesto de mando: reloj D+0 18:00 tras 3 min reales a x4", model.Clock.TimeText == "D+0 18:00" && model.Clock.Speed == SimSpeed.X4);
            report.Check("Puesto de mando: consola reconstruida solo con partes nuevos", radioRebuilds > 0 && radioRebuilds < Frames / 100);
            report.Check("Puesto de mando: autorización de obras visible y concedida", model.Command.Unlocks.Any(u => u.Id == "unl.storage.works" && u.Granted));
            report.Check("Puesto de mando: refresco de vista < 50 µS/cuadro de media", fastUs + slowUs / 6 < 50);
            report.Check("Puesto de mando: archivo disponible", model.Archive.CanSave && model.Archive.Rows.Count >= 8);
            game.Dispose();
        }

        private static string[] Capture(CommandCenterModel model)
        {
            var sb = new StringBuilder();
            sb.Append("┌ ").Append(GameVersion.Label).Append(" · ").Append(model.Clock.TimeText).Append(" · ")
              .Append(model.Clock.PhaseText).Append(" · ").Append(model.Clock.StatusText).Append('\n');
            sb.Append("│ ");
            foreach (ResourceChip c in model.TopBar.Chips)
            {
                sb.Append('[').Append(c.Abbreviation).Append(' ').Append(c.AmountText);
                if (!c.Unbounded) sb.Append('/').Append(c.CapacityText);
                if (c.State == FillState.Warning) sb.Append(" ▲");
                if (c.State == FillState.Full) sb.Append(" ■");
                sb.Append("] ");
            }

            sb.Append('\n').Append("│ PESTAÑAS: ");
            foreach (TabInfo t in model.Tabs.Tabs)
            {
                sb.Append(t.Hotkey).Append(' ').Append(t.Label).Append(t.Available ? (model.Tabs.Selected == t.Tab ? "* " : " ") : "(—) ");
            }

            sb.Append('\n').Append("│ ").Append(model.Command.SituationText).Append('\n');
            foreach (UnlockRow u in model.Command.Unlocks)
            {
                sb.Append("│  AUT ").Append(u.Name).Append(": ").Append(u.ConditionText).Append('\n');
            }

            foreach (UpgradeRow r in model.Command.Upgrades)
            {
                sb.Append("│  OBRA ").Append(r.Name).Append(' ').Append(r.LevelText).Append(" · ").Append(r.StatusText).Append('\n');
            }

            int from = System.Math.Max(0, model.Radio.Lines.Count - 5);
            for (int i = from; i < model.Radio.Lines.Count; i++)
            {
                sb.Append("│ ▸ ").Append(model.Radio.Lines[i].Text).Append('\n');
            }

            sb.Append('└');
            return sb.ToString().Split('\n');
        }
    }
}
