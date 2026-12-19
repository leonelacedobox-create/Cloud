using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;

namespace Retaguardia.Industry.Diagnostics
{
    /// <summary>
    /// Ejecuta la recomendación vigente del diagnóstico para una línea (0.0.24): rehace el
    /// análisis con el estado del ciclo y da la orden correspondiente (ampliación, obra,
    /// utillaje, puesta en marcha, tope, mantenimiento o prioridad eléctrica) con sus reglas,
    /// costes y partes de siempre.
    /// </summary>
    public sealed class ApplyRemedyCommand : ISimCommand
    {
        /// <param name="issuer">Indicativo de quien da la orden (null: el mando a través de la OFICINA TÉCNICA).</param>
        public ApplyRemedyCommand(string lineKey, string issuer = null)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            Issuer = issuer;
        }

        public string LineKey { get; }

        /// <summary>Indicativo de quien da la orden (0.0.25: la DIRECCIÓN DE PRODUCCIÓN por delegación).</summary>
        public string Issuer { get; }

        public string Name => "ORDEN DERIVADA DEL DIAGNÓSTICO";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        /// <summary>Recomendación que se intentó ejecutar.</summary>
        public RemedyKind Remedy { get; private set; }

        /// <summary>Máquinas instaladas (ampliación).</summary>
        public int Installed { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DiagnosticsState state;
            LineState lines;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out lines))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            // Cadencias del ciclo vigente: el análisis no depende de cuándo se dé la orden.
            IReadOnlyList<ProductionLine> list = lines.Lines;
            for (int i = 0; i < list.Count; i++) LineOperations.RefreshFactors(list[i], context);
            DiagnosisEngine.Analyze(state, context);
            LineDiagnosis d = state.Find(LineKey);
            if (d == null)
            {
                Status = LineOrderStatus.Invalid;
                context.Log.Routine(LogChannel.Industry, DiagnosticsState.Callsign, "ORDEN DEL DIAGNÓSTICO DENEGADA: LÍNEA DESCONOCIDA " + LineKey.ToUpperInvariant());
                return;
            }

            var catalog = context.Services.Get<EconomyState>().Catalog;
            Remedy = d.Remedy;
            string text = DiagnosisText.Remedy(d, catalog);
            if (!d.Executable)
            {
                Status = LineOrderStatus.NoChange;
                context.Log.Routine(LogChannel.Industry, DiagnosticsState.Callsign, d.Line.Callsign + ": SIN ORDEN EJECUTABLE. " + text);
                return;
            }

            context.Log.Routine(LogChannel.Industry, Issuer ?? DiagnosticsState.Callsign, d.Line.Callsign + (Issuer != null ? ": ORDEN POR DELEGACIÓN DEL MANDO: " : ": SE EJECUTA LA RECOMENDACIÓN DEL DIAGNÓSTICO: ") + text);
            switch (d.Remedy)
            {
                case RemedyKind.Expand:
                {
                    int wanted = (int)d.RemedyAmount;
                    LineOrderStatus last = LineOrderStatus.NoChange;
                    for (int k = 0; k < wanted; k++)
                    {
                        var expand = new ExpandLineCommand(d.RemedyLine.Key);
                        expand.Execute(context, tick);
                        last = expand.Status;
                        if (last != LineOrderStatus.Done) break;
                        Installed++;
                    }

                    Status = Installed > 0 ? LineOrderStatus.Done : last;
                    break;
                }

                case RemedyKind.Build:
                {
                    var build = new BuildLineCommand(d.RemedyType.Id, d.RemedyRecipe != null ? d.RemedyRecipe.Id : null);
                    build.Execute(context, tick);
                    Status = build.Status;
                    break;
                }

                case RemedyKind.Retool:
                {
                    var retool = new RetoolLineCommand(d.RemedyLine.Key, d.RemedyRecipe.Id);
                    retool.Execute(context, tick);
                    Status = retool.Status;
                    break;
                }

                case RemedyKind.Start:
                {
                    var start = new ToggleLineCommand(d.RemedyLine.Key, true);
                    start.Execute(context, tick);
                    Status = start.Status;
                    break;
                }

                case RemedyKind.RaiseTarget:
                {
                    var raise = new SetLineTargetCommand(d.RemedyLine.Key, d.RemedyAmount);
                    raise.Execute(context, tick);
                    Status = raise.Status;
                    break;
                }

                case RemedyKind.Maintain:
                {
                    var maintain = new MaintainLineCommand(d.RemedyLine.Key);
                    maintain.Execute(context, tick);
                    Status = maintain.Status;
                    break;
                }

                case RemedyKind.Priority:
                {
                    var priority = new SetLinePriorityCommand(d.RemedyLine.Key, PowerPriority.High);
                    priority.Execute(context, tick);
                    Status = priority.Status;
                    break;
                }

                case RemedyKind.Generator:
                {
                    var generator = new BuildGeneratorCommand(d.RemedyGenerator.Id);
                    generator.Execute(context, tick);
                    Status = generator.Status;
                    break;
                }

                case RemedyKind.StorageWork:
                {
                    IUpgradeWorks works;
                    if (d.RemedyUpgrade == null || !context.Services.TryGet(out works))
                    {
                        Status = LineOrderStatus.Invalid;
                        break;
                    }

                    WorksOrderResult result = works.Order(context, tick, d.RemedyUpgrade.Id);
                    Status = result == WorksOrderResult.Done ? LineOrderStatus.Done
                        : result == WorksOrderResult.InsufficientResources ? LineOrderStatus.InsufficientResources : LineOrderStatus.Invalid;
                    break;
                }

                case RemedyKind.FillPriority:
                {
                    EconomyState economy = context.Services.Get<EconomyState>();
                    var fill = new SetFillPriorityCommand(economy.Base.LocationId, economy.Catalog.KeyOf(d.RootItem), FillPriority.High);
                    fill.Execute(context, tick);
                    Status = fill.Succeeded ? LineOrderStatus.Done : LineOrderStatus.Invalid;
                    break;
                }
            }

            if (Status == LineOrderStatus.Done)
            {
                state.Remedies++;
                context.Counters.Increment(ProductionCounters.DiagnosisRemedies);
            }

            DiagnosisEngine.Analyze(state, context);
        }
    }
}
