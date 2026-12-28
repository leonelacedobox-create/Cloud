using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de assessment.json y tension.json (0.0.55): los cuatro escalones de la valoración, uno por
    /// clase, el primero desde 0 y con umbrales y precedencias que suben; los cinco factores de tensión, uno
    /// por magnitud, con un peso por paso, sin negativos, que no bajan al agravarse la magnitud y que, todos
    /// en su peor paso, no pasan de 100.
    /// </summary>
    internal static class OperationsValidator
    {
        public static void Validate(CatalogReader r, List<FrontAssessmentDefinition> levels, List<TensionFactorDefinition> factors)
        {
            if (levels.Count > 0)
            {
                var byLevel = new FrontAssessmentDefinition[4];
                foreach (FrontAssessmentDefinition d in levels)
                {
                    int i = (int)d.Level;
                    if (i < 0 || i >= byLevel.Length) continue;
                    if (byLevel[i] != null) r.Error("assessment.json [" + d.Id + "]: escalón repetido " + d.Level + ".");
                    byLevel[i] = d;
                }

                bool complete = true;
                for (int i = 0; i < byLevel.Length; i++)
                {
                    if (byLevel[i] != null) continue;
                    r.Error("assessment.json: falta el escalón " + (FrontAssessment)i + ".");
                    complete = false;
                }

                if (complete)
                {
                    if (byLevel[0].From != 0) r.Error("assessment.json [" + byLevel[0].Id + "]: el escalón más bajo rige desde el índice 0.");
                    for (int i = 1; i < byLevel.Length; i++)
                    {
                        if (byLevel[i].From <= byLevel[i - 1].From) r.Error("assessment.json [" + byLevel[i].Id + "]: el índice tiene que quedar por encima del de " + byLevel[i - 1].Name + ".");
                        if (byLevel[i].Precedence < byLevel[i - 1].Precedence) r.Error("assessment.json [" + byLevel[i].Id + "]: la precedencia no puede bajar al agravarse la valoración.");
                    }
                }
            }

            if (factors.Count > 0)
            {
                var byFactor = new TensionFactorDefinition[5];
                foreach (TensionFactorDefinition f in factors)
                {
                    int i = (int)f.Factor;
                    if (i < 0 || i >= byFactor.Length) continue;
                    if (byFactor[i] != null) r.Error("tension.json [" + f.Id + "]: factor repetido " + f.Factor + ".");
                    byFactor[i] = f;
                    int steps = TensionFactorDefinition.StepsOf(f.Factor);
                    if (f.Weights.Length != steps)
                    {
                        r.Error("tension.json [" + f.Id + "]: el factor " + f.Factor + " lleva " + steps + " pesos, uno por paso.");
                        continue;
                    }

                    for (int k = 0; k < f.Weights.Length; k++)
                    {
                        if (f.Weights[k] < 0) r.Error("tension.json [" + f.Id + "]: peso negativo en el paso " + k + ".");
                        if (k > 0 && f.Weights[k] < f.Weights[k - 1]) r.Error("tension.json [" + f.Id + "]: los pesos no pueden bajar al agravarse la magnitud.");
                    }

                    if (f.Weights[0] != 0) r.Error("tension.json [" + f.Id + "]: el paso más leve no suma tensión.");
                }

                int worst = 0;
                bool complete = true;
                for (int i = 0; i < byFactor.Length; i++)
                {
                    if (byFactor[i] == null)
                    {
                        r.Error("tension.json: falta el factor " + (TensionFactor)i + ".");
                        complete = false;
                        continue;
                    }

                    if (byFactor[i].Weights.Length > 0) worst += byFactor[i].Weights[byFactor[i].Weights.Length - 1];
                }

                if (complete && worst > 100) r.Error("tension.json: con todos los factores en su peor paso la tensión suma " + worst + "; no puede pasar de 100 (el sector caído).");
            }
        }
    }
}
