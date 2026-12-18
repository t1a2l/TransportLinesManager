using ColossalFramework.UI;
using Commons.Utils;
using Commons.Utils.UtilitiesClasses;
using TransportLinesManager.Data.Base;
using TransportLinesManager.Data.DataContainers;
using TransportLinesManager.Utils;
using TransportLinesManager.WorldInfoPanels.Components;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using TransportLinesManager.Interfaces;
using TransportLinesManager.Data.Extensions;
using static TransportLinesManager.Data.Extensions.ExtensionStaticExtensionMethods;
using ColossalFramework.Globalization;
using Commons.Extensions.UI;

namespace TransportLinesManager.WorldInfoPanels.Tabs
{
    public class UVMBudgetConfigTab : TLMBaseTimedConfigTab<UVMBudgetConfigTab, UVMBudgetTimeChart, UVMBudgetEditorLine, BudgetEntryXml>
    {
        private UICheckBox m_showAbsoluteCheckbox;

        private UICheckBox m_autoAdjustAbsoluteCounts;

        private UIPanel m_budgetProfilePanel;

        private UILabel m_budgetProfileLabel;

        private UIDropDown m_budgetProfileDropdown;

        private bool m_isLoading;

        private bool m_editingWeekendBudget;

        public override string GetTitleLocale() => "TLM_PER_HOUR_BUDGET_TITLE";

        public override string GetValueColumnLocale() => "TLM_BUDGET";

        public override string GetComponentName() => "UVMBudgetConfigTabLabel";

        public override float GetMaxSliderValue() => 500;

        public ProfileTarget CurrentProfileTarget => m_editingWeekendBudget ? ProfileTarget.Weekend : ProfileTarget.Weekday;

        public override void ExtraAwake()
        {
            m_showAbsoluteCheckbox = m_uiHelper.AddCheckboxLocale("TLM_SHOW_ABSOLUTE_VALUE", false, OnAbsoluteCheckboxChanged);
            m_showAbsoluteCheckbox.name = "ShowAbsoluteCheckbox";
            MonoUtils.LimitWidthAndBox(m_showAbsoluteCheckbox.label, 370f);
            m_showAbsoluteCheckbox.width = 370f;
            m_showAbsoluteCheckbox.label.width = 370f;

            m_autoAdjustAbsoluteCounts = m_uiHelper.AddCheckboxLocale("TLM_AUTO_ADJUST_ABSOLUTE_COUNTS", false, OnAutoAdjustAbsoluteCountsChanged);
            m_autoAdjustAbsoluteCounts.name = "AutoAdjustAbsoluteCounts";
            MonoUtils.LimitWidthAndBox(m_autoAdjustAbsoluteCounts.label, 370f);
            m_autoAdjustAbsoluteCounts.tooltip = Locale.Get("TLM_AUTO_ADJUST_ABSOLUTE_COUNTS_TOOLTIP");
            m_autoAdjustAbsoluteCounts.width = 370f;
            m_autoAdjustAbsoluteCounts.label.width = 370f;

            CreateWeekendBudgetControls(this.component);
        }

        public override void ExtraOnSetTarget(ushort lineID)
        {
            m_isLoading = true;  // prevent eventCheckChanged from firing

            var lineExt = TLMTransportLineExtension.Instance;

            bool hasCustomConfig = lineExt.IsUsingCustomConfig(lineID);
            bool isAbsolute = hasCustomConfig && lineExt.IsDisplayAbsoluteValues(lineID);

            m_showAbsoluteCheckbox?.isVisible = hasCustomConfig;
            m_showAbsoluteCheckbox?.isChecked = isAbsolute;

            m_autoAdjustAbsoluteCounts.isVisible = isAbsolute;
            m_autoAdjustAbsoluteCounts.isChecked = isAbsolute && lineExt.IsAutoAdjustAbsoluteCountsEnabled(lineID);

            m_budgetProfileLabel?.relativePosition = new Vector3(0f, 10f);
            m_budgetProfileDropdown?.relativePosition = new Vector3(90f, 10f);

            m_isLoading = false;

            UpdateWeekendBudgetUIState();
        }

        internal override List<Color> ColorOrder { get; } =
        [
            Color.red,
            Color.Lerp(Color.red,Color.yellow,0.5f),
            Color.yellow,
            Color.green,
            Color.cyan,
            Color.Lerp(Color.blue,Color.cyan,0.5f),
            Color.blue,
            Color.Lerp(Color.blue,Color.magenta,0.5f),
            Color.magenta,
            Color.Lerp(Color.red,Color.magenta,0.5f),
        ];

        public static bool IsAbsoluteValue() => Instance.m_showAbsoluteCheckbox.isChecked;

        protected override TimeableList<BudgetEntryXml> Config
        {
            get
            {
                if (!TryGetCurrentLineConfig(out ushort _, out IBudgetStorage cfg))
                {
                    return null;
                }

                return CurrentProfileTarget == ProfileTarget.Weekend && cfg.UseSeparateWeekendProfile ? (cfg.WeekendBudgetEntries ?? []) : cfg.BudgetEntries;
            }
        }

        protected override BudgetEntryXml DefaultEntry(ushort lineId)
        {
            // find first hour not already used
            var usedHours = new HashSet<int>(Config.Select(x => x.HourOfDay ?? -1));
            int availableHour = Enumerable.Range(0, 24).FirstOrDefault(h => !usedHours.Contains(h));

            return new()
            {
                HourOfDay = availableHour >= 0 ? availableHour : 0,
                Value = 100
            };
        }

        public override string GetTemplateName() => UVMBudgetEditorLine.BUDGET_LINE_TEMPLATE;

        public override void EnsureTemplate() => UVMBudgetEditorLine.EnsureTemplate();

        public void UpdateWeekendBudgetUIState()
        {
            bool enabled = false;

            if (TryGetCurrentLineConfig(out ushort _, out IBudgetStorage cfg))
            {
                enabled = cfg?.UseSeparateWeekendProfile == true;
            }

            m_budgetProfilePanel?.isVisible = enabled;
            m_budgetProfileLabel?.isVisible = enabled;
            m_budgetProfileDropdown?.isVisible = enabled;

            m_budgetProfileLabel?.relativePosition = new Vector3(0f, 10f);
            m_budgetProfileDropdown?.relativePosition = new Vector3(90f, 10f);

            RefreshProfileTexts(m_budgetProfileLabel, m_budgetProfileDropdown);

            // a line without a weekend profile must not keep editing the weekend list of the previous line
            if (!enabled && m_editingWeekendBudget)
            {
                m_editingWeekendBudget = false;
                if (m_budgetProfileDropdown != null && m_budgetProfileDropdown.selectedIndex != 0)
                {
                    m_budgetProfileDropdown.selectedIndex = 0;
                }
                else
                {
                    RebuildList();
                }
            }
        }

        // Locale isn't ready when the tab is created, so the dropdown texts are set again here
        internal static void RefreshProfileTexts(UILabel label, UIDropDown dropdown)
        {
            label?.text = Locale.Get("TLM_PROFILE");
            if (dropdown != null)
            {
                string weekday = Locale.Get("TLM_PROFILE_WEEKDAY");
                string weekend = Locale.Get("TLM_PROFILE_WEEKEND");
                if (dropdown.items == null || dropdown.items.Length != 2 || dropdown.items[0] != weekday || dropdown.items[1] != weekend)
                {
                    int selected = dropdown.selectedIndex;
                    dropdown.items = [weekday, weekend];
                    dropdown.selectedIndex = selected < 0 ? 0 : selected;
                }
            }
        }

        public TimeableList<BudgetEntryXml> CloneBudgetEntries(TimeableList<BudgetEntryXml> src)
        {
            var result = new TimeableList<BudgetEntryXml>();

            if (src == null || src.Count == 0)
            {
                result.Add(new BudgetEntryXml
                {
                    HourOfDay = 0,
                    Value = 100
                });
                return result;
            }

            for (int i = 0; i < src.Count; i++)
            {
                result.Add(new BudgetEntryXml
                {
                    HourOfDay = src[i].HourOfDay,
                    Value = src[i].Value
                });
            }

            return result;
        }

        private void CreateWeekendBudgetControls(UIComponent parent)
        {
            MonoUtils.CreateUIElement(out m_budgetProfilePanel, parent.transform);
            m_budgetProfilePanel.name = "BudgetProfilePanel";
            m_budgetProfilePanel.width = 370f;
            m_budgetProfilePanel.height = 34f;
            m_budgetProfilePanel.autoLayout = false;

            MonoUtils.CreateUIElement(out m_budgetProfileLabel, m_budgetProfilePanel.transform);
            m_budgetProfileLabel.name = "BudgetProfileLabel";
            m_budgetProfileLabel.text = Locale.Get("TLM_PROFILE");
            m_budgetProfileLabel.textScale = 0.9f;
            m_budgetProfileLabel.autoSize = false;
            m_budgetProfileLabel.width = 90f;
            m_budgetProfileLabel.height = 24f;
            m_budgetProfileLabel.relativePosition = new Vector3(0f, 10f);
            m_budgetProfileLabel.verticalAlignment = UIVerticalAlignment.Middle;

            var ddGo = Instantiate(UITemplateManager.GetAsGameObject(UIHelperExtension.kDropdownTemplate).GetComponent<UIPanel>().Find<UIDropDown>("Dropdown").gameObject, m_budgetProfilePanel.transform);

            m_budgetProfileDropdown = ddGo.GetComponent<UIDropDown>();
            m_budgetProfileDropdown.name = "BudgetProfileDropdown";
            m_budgetProfileDropdown.width = 140f;
            m_budgetProfileDropdown.height = 24f;
            m_budgetProfileDropdown.textScale = 0.85f;
            m_budgetProfileDropdown.itemHeight = 24;
            m_budgetProfileDropdown.textFieldPadding = new RectOffset(6, 6, 4, 4);
            m_budgetProfileDropdown.itemPadding = new RectOffset(6, 6, 2, 2);
            m_budgetProfileDropdown.normalBgSprite = "OptionsDropboxListbox";
            m_budgetProfileDropdown.items =
            [
                Locale.Get("TLM_PROFILE_WEEKDAY"),
                Locale.Get("TLM_PROFILE_WEEKEND")
            ];
            m_budgetProfileDropdown.selectedIndex = 0;
            m_budgetProfileDropdown.relativePosition = new Vector3(90f, 10f);
            m_budgetProfileDropdown.forceZOrder = 999999999;
            m_budgetProfileDropdown.listPosition = UIDropDown.PopupListPosition.Automatic;
            m_budgetProfileDropdown.eventSelectedIndexChanged += OnBudgetProfileChanged;

            UpdateWeekendBudgetUIState();
        }

        private void OnBudgetProfileChanged(UIComponent component, int value)
        {
            m_editingWeekendBudget = value == 1;
            ReloadBudgetListFromCurrentProfile();
            UpdateWeekendBudgetUIState();
        }

        private void ReloadBudgetListFromCurrentProfile()
        {
            RebuildList();
        }

        private bool TryGetCurrentLineConfig(out ushort lineId, out IBudgetStorage cfg)
        {
            cfg = null;
            if (!UVMPublicTransportWorldInfoPanel.GetLineID(out lineId, out bool fromBuilding) || fromBuilding)
            {
                return false;
            }

            cfg = TLMLineUtils.GetEffectiveConfigForLine(lineId);
            return cfg != null;
        }

        private void OnAbsoluteCheckboxChanged(bool value)
        {
            if (m_isLoading) return;

            if (!UVMPublicTransportWorldInfoPanel.GetLineID(out ushort lineId, out bool fromBuilding) || fromBuilding)
            {
                return;
            }

            var lineExt = TLMTransportLineExtension.Instance;

            lineExt.SetDisplayAbsoluteValues(lineId, value);

            IBasicExtension ext = TLMLineUtils.GetEffectiveExtensionForLine(lineId);
            List<TransportAsset> assets = ext.GetAssetTransportListForLine(lineId);

            var budgetEntries = ext.GetActiveBudgetEntries(lineId);

            var line = TransportManager.instance.m_lines.m_buffer[lineId];

            if(line.Info == null)
            {
                return;
            }

            for (int i = 0; i < budgetEntries.Count; i++)
            {
                string key = i.ToString();
                float pct = budgetEntries[i].Value / 100f;
                int budget = TLMLineUtils.ProjectTargetVehicleCount(line.Info, line.m_totalLength, pct);

                if (value) // percent → count
                {
                    TLMCountModeUtils.ConvertPercentToCount(assets, key, budget);
                }
                else // count → percent
                {
                    TLMCountModeUtils.ConvertCountToPercent(assets, key, budget);
                }
            }

            m_autoAdjustAbsoluteCounts?.isVisible = value;

            if (value)
            {
                m_autoAdjustAbsoluteCounts.isChecked = lineExt.IsAutoAdjustAbsoluteCountsEnabled(lineId);
            }

            ext.SetAssetTransportListForLine(lineId, assets);
            RebuildList();
            TLMAssetSelectorTab.MarkDirty();
        }

        private void OnAutoAdjustAbsoluteCountsChanged(bool value)
        {
            if (m_isLoading) return;

            if (!UVMPublicTransportWorldInfoPanel.GetLineID(out ushort lineId, out bool fromBuilding) || fromBuilding)
            {
                return;
            }

            var lineExt = TLMTransportLineExtension.Instance;

            lineExt.SetAutoAdjustAbsoluteCounts(lineId, value);

            if (value)
            {
                TLMCountModeUtils.RebalanceAbsoluteCountsForLine(lineId, ProfileTarget.Weekday);

                // Initialize weekend too if the line has a separate profile.
                var config = TLMLineUtils.GetEffectiveConfigForLine(lineId);

                if (config.UseSeparateWeekendProfile)
                {
                    TLMCountModeUtils.RebalanceAbsoluteCountsForLine(lineId, ProfileTarget.Weekend);
                }
            }

            RebuildList();
            TLMAssetSelectorTab.MarkDirty();
        }
    }
}