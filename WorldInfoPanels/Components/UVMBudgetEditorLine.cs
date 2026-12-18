using System.Collections.Generic;
using TransportLinesManager.Data.Base;
using TransportLinesManager.Data.Extensions;
using TransportLinesManager.Utils;
using TransportLinesManager.WorldInfoPanels.Tabs;
using UnityEngine;

namespace TransportLinesManager.WorldInfoPanels.Components
{
    public class UVMBudgetEditorLine : TLMBaseSliderEditorLine<UVMBudgetEditorLine, BudgetEntryXml>
    {
        public const string BUDGET_LINE_TEMPLATE = "TLM_BudgetLineTemplate";

        protected override void ExtraOnFillData(ref TransportLine t)
        {
            float stepsize = UVMBudgetConfigTab.IsAbsoluteValue() ? TLMLineUtils.CalculateBudgetForEachVehicle(t.Info, t.m_totalLength) * 100f : 5f;
            // never clamp a stored budget: on short lines one vehicle can be several hundred percent
            m_valueSlider.maxValue = Mathf.Max(UVMBudgetConfigTab.IsAbsoluteValue() ? stepsize * 50 : 500f, Entry.Value);
            m_valueSlider.stepSize = stepsize;
            m_valueSlider.value = Entry.Value;
        }

        public static void EnsureTemplate() => EnsureTemplate(BUDGET_LINE_TEMPLATE);
        
        public override string GetValueFormat(ref TransportLine t)
        {
            string text = $"{(UVMBudgetConfigTab.IsAbsoluteValue() ? TLMLineUtils.ProjectTargetVehicleCount(t.Info, t.m_totalLength, Entry.Value / 100f) : (int)Entry.Value)}";
            return UVMBudgetConfigTab.IsAbsoluteValue() ? $"<sprite IconPolicyFreePublicTransport>x{text}" : text + "%";
        }

        public override uint GetValueAsInt(ref TransportLine t) => UVMBudgetConfigTab.IsAbsoluteValue() ? (uint)TLMLineUtils.ProjectTargetVehicleCount(t.Info, t.m_totalLength, Entry.Value / 100f) : Entry.Value;
        
        public override void SetValueFromTyping(ref TransportLine t, uint value)
        {
            if (UVMBudgetConfigTab.IsAbsoluteValue())
            {
                SetValue(value * TLMLineUtils.CalculateBudgetForEachVehicle(t.Info, t.m_totalLength) * 100);
            }
            else
            {
                SetValue(value);
            }
        }

        protected override IEnumerable<BudgetEntryXml> GetEntriesForDuplicateCheck(ushort lineId)
        {
            return TLMLineUtils.GetEffectiveExtensionForLine(lineId).GetBudgetsMultiplierForLine(lineId, TLMTicketConfigTab.Instance.CurrentProfileTarget);
        }
    }

}

