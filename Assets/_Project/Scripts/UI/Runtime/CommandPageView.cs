using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using Retaguardia.Progression.Upgrades;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Pestaña MANDO: situación, panel de producción, autorizaciones con avance, plan de apertura y obras de ingenieros.</summary>
    internal sealed class CommandPageView
    {
        private readonly CommandPanelModel _model;
        private readonly HintLine _hints;
        private readonly Action<string> _purchase;
        private readonly Label _situation;
        private readonly VisualElement _unlockList;
        private readonly ScrollView _upgradeList;
        private readonly Label _upgradeEmpty;
        private readonly List<UnlockRowView> _unlockRows = new List<UnlockRowView>();
        private readonly List<UpgradeRowView> _upgradeRows = new List<UpgradeRowView>();

        private readonly DashboardView _dashboard;

        private readonly ExecutivePanelView _executive;

        private readonly IncidentPanelView _incidents;

        private readonly HqStaffPanelView _staff;

        private readonly OpeningPanelView _opening;

        public CommandPageView(CommandPanelModel model, HintLine hints, Action<string> purchase, DashboardView dashboard, ExecutivePanelView executive = null,
            IncidentPanelView incidents = null, HqStaffPanelView staff = null, OpeningPanelView opening = null)
        {
            _staff = staff;
            _opening = opening;
            _executive = executive;
            _incidents = incidents;
            _model = model;
            _dashboard = dashboard;
            _hints = hints;
            _purchase = purchase;
            Root = Ui.Box("page-columns");

            VisualElement left = Ui.Box("column");
            VisualElement body;
            left.Add(Ui.Panel("SITUACIÓN", out body));
            _situation = Ui.Text(string.Empty, "cc-wrap");
            body.Add(_situation);
            left.Add(dashboard.Root);
            if (staff != null) left.Add(staff.Root);
            left.Add(Ui.Panel("AUTORIZACIONES DEL ALTO MANDO", out _unlockList, "panel--grow"));
            Root.Add(left);

            VisualElement right = Ui.Box("column");
            if (opening != null) right.Add(opening.Root);
            if (incidents != null) right.Add(incidents.Root);
            if (executive != null) right.Add(executive.Root);
            VisualElement upgrades = Ui.Panel("OBRAS DE INGENIEROS", out body, "panel--grow");
            _upgradeEmpty = Ui.Text("SIN OBRAS AUTORIZADAS. EL ALTO MANDO HABILITA LAS OBRAS AL CUMPLIRSE LOS HITOS DE LA IZQUIERDA.", "cc-dim", "cc-wrap");
            body.Add(_upgradeEmpty);
            _upgradeList = Ui.Scroll("list");
            body.Add(_upgradeList);
            body.AddToClassList("panel--grow");
            right.Add(upgrades);
            Root.Add(right);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Ui.SetText(_situation, _model.SituationText);
            _dashboard.Refresh();
            _incidents?.Refresh();
            _executive?.Refresh();
            _staff?.Refresh();
            _opening?.Refresh();

            IReadOnlyList<UnlockRow> unlocks = _model.Unlocks;
            while (_unlockRows.Count < unlocks.Count)
            {
                var row = new UnlockRowView();
                _unlockRows.Add(row);
                _unlockList.Add(row.Root);
            }

            for (int i = 0; i < _unlockRows.Count; i++)
            {
                bool visible = i < unlocks.Count;
                _unlockRows[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _unlockRows[i].Bind(unlocks[i]);
            }

            IReadOnlyList<UpgradeRow> upgrades = _model.Upgrades;
            while (_upgradeRows.Count < upgrades.Count)
            {
                int index = _upgradeRows.Count;
                var row = new UpgradeRowView(() => index < _model.Upgrades.Count ? _model.Upgrades[index].Id : null, _purchase);
                _upgradeRows.Add(row);
                _upgradeList.Add(row.Root);
                _hints.Attach(row.Root, () => index < _model.Upgrades.Count ? _model.Upgrades[index].Description : string.Empty);
            }

            for (int i = 0; i < _upgradeRows.Count; i++)
            {
                bool visible = i < upgrades.Count;
                _upgradeRows[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _upgradeRows[i].Bind(upgrades[i]);
            }

            _upgradeEmpty.style.display = upgrades.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private sealed class UnlockRowView
        {
            private readonly Label _name;
            private readonly Label _condition;
            private readonly VisualElement _progress;
            private readonly VisualElement _fill;

            public UnlockRowView()
            {
                Root = Ui.Box("row");
                VisualElement main = Ui.Box("row__main");
                _name = Ui.Text(string.Empty, "row__name");
                _condition = Ui.Text(string.Empty, "row__meta");
                _progress = Ui.Box("progress");
                _fill = Ui.Box("progress__fill");
                _progress.Add(_fill);
                main.Add(_name);
                main.Add(_condition);
                main.Add(_progress);
                Root.Add(main);
            }

            public VisualElement Root { get; }

            public void Bind(UnlockRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_condition, row.ConditionText);
                Ui.SetWidthPercent(_fill, row.Progress);
                Ui.Toggle(_progress, "progress--done", row.Granted);
                Ui.Toggle(Root, "row--done", row.Granted);
            }
        }

        private sealed class UpgradeRowView
        {
            private readonly Label _name;
            private readonly Label _meta;
            private readonly Label _cost;
            private readonly Label _status;
            private readonly Button _button;

            public UpgradeRowView(Func<string> id, Action<string> purchase)
            {
                Root = Ui.Box("row");
                VisualElement main = Ui.Box("row__main");
                _name = Ui.Text(string.Empty, "row__name");
                _meta = Ui.Text(string.Empty, "row__meta");
                _cost = Ui.Text(string.Empty, "row__meta");
                main.Add(_name);
                main.Add(_meta);
                main.Add(_cost);
                Root.Add(main);
                _status = Ui.Text(string.Empty, "row__status");
                Root.Add(_status);
                _button = Ui.Command("AUTORIZAR OBRA", () =>
                {
                    string target = id();
                    if (target != null) purchase(target);
                }, "cc-button--primary");
                Root.Add(_button);
            }

            public VisualElement Root { get; }

            public void Bind(UpgradeRow row)
            {
                Ui.SetText(_name, row.Name + " · " + row.LevelText);
                Ui.SetText(_meta, row.CategoryText + " · " + row.EffectText);
                Ui.SetText(_cost, "COSTE: " + row.CostText);
                Ui.SetText(_status, row.StatusText);
                _button.SetEnabled(row.CanPurchase);
                Ui.Toggle(Root, "row--ok", row.Status == PurchaseStatus.Available);
                Ui.Toggle(Root, "row--blocked", row.Status != PurchaseStatus.Available && row.Status != PurchaseStatus.MaxLevel);
                Ui.Toggle(Root, "row--done", row.Status == PurchaseStatus.MaxLevel);
            }
        }
    }
}
