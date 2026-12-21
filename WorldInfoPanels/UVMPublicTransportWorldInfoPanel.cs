using ColossalFramework;
using ColossalFramework.Globalization;
using ColossalFramework.Plugins;
using ColossalFramework.UI;
using Commons.Extensions;
using Commons.Extensions.UI;
using Commons.Utils;
using TransportLinesManager.Data.Tsd;
using TransportLinesManager.Data.DataContainers;
using TransportLinesManager.Utils;
using TransportLinesManager.WorldInfoPanels.Tabs;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static Commons.Extensions.Patcher;
using TransportLinesManager.Data.Extensions;
using TransportLinesManager.WorldInfoPanels.Components.TLMVehicleSelector;

namespace TransportLinesManager.WorldInfoPanels
{
    public class UVMPublicTransportWorldInfoPanel : Patcher, IPatcher
    {
        internal static UVMPublicTransportWorldInfoPanelObject m_obj;
        private static bool m_dirty;
        private static Type m_dirtySource;
        private static readonly Action<ushort, bool> _schoolLineChangedHandler = OnSchoolLineChanged;

        public void Awake()
        {
            m_obj = new UVMPublicTransportWorldInfoPanelObject();

            TransportManager.instance.eventLineColorChanged += (x) =>
            {
                if (GetLineID(out ushort lineId, out bool fromBuilding) && x == lineId && !fromBuilding)
                {
                    MarkDirty(null);
                }
            };
            TransportManager.instance.eventLineNameChanged += (x) =>
            {
                if (GetLineID(out ushort lineId, out bool fromBuilding) && x == lineId && !fromBuilding)
                {
                    m_obj.m_nameField.text = Singleton<TransportManager>.instance.GetLineName(x);
                }
            };
        }

        public static bool CheckEnabled() => PluginManager.instance.FindPluginInfo(typeof(TransportLinesManagerMod).Assembly)?.isEnabled ?? false;

        public static void OverrideStart(PublicTransportWorldInfoPanel __instance)
        {
            m_obj.origInstance = __instance;
            __instance.component.width = 800;

            BindComponents(__instance);
            CreateDragHandle(__instance);

            SetNameFieldProperties();

            MonoUtils.CreateTabsComponent(out m_obj.m_lineConfigTabs, out _, __instance.transform, "LineConfig", new Vector4(15, 45, 365, 30), new Vector4(15, 80, 380, 445));

            m_obj.m_childControls.Add("Default", TabCommons.CreateTabLocalized<UVMMainWIPTab>(m_obj.m_lineConfigTabs, "ThumbStatistics", "TLM_WIP_STATS_TAB", "Default", false));
            m_obj.m_childControls.Add("DefaultRegional", TabCommons.CreateTabLocalized<TLMRegionalMainTab>(m_obj.m_lineConfigTabs, "ThumbStatistics", "TLM_WIP_REGIONAL_TAB", "DefaultRegional", false));
            m_obj.m_childControls.Add("Reports", TabCommons.CreateTabLocalized<TLMReportsTab>(m_obj.m_lineConfigTabs, "IconMessage", "TLM_WIP_REPORT_TAB", "Reports", false));
            m_obj.m_childControls.Add("Budget", TabCommons.CreateTabLocalized<UVMBudgetConfigTab>(m_obj.m_lineConfigTabs, "InfoPanelIconCurrency", "TLM_WIP_BUDGET_CONFIGURATION_TAB", "Budget", false));
            m_obj.m_childControls.Add("Ticket", TabCommons.CreateTabLocalized<TLMTicketConfigTab>(m_obj.m_lineConfigTabs, "FootballTicketIcon", "TLM_WIP_TICKET_CONFIGURATION_TAB", "Ticket", false));
            m_obj.m_childControls.Add("AssetSelection", TabCommons.CreateTabLocalized<TLMAssetSelectorTab>(m_obj.m_lineConfigTabs, "IconPolicyFreePublicTransport", "TLM_WIP_ASSET_SELECTION_TAB", "AssetSelection", false));
            m_obj.m_childControls.Add("DepotSelection", TabCommons.CreateTabLocalized<TLMDepotSelectorTab>(m_obj.m_lineConfigTabs, "UIFilterBigBuildings", "TLM_WIP_DEPOT_SELECTION_TAB", "DepotSelection", false));
            m_obj.m_childControls.Add("PrefixConfig", TabCommons.CreateTabLocalized<TLMPrefixOptionsTab>(m_obj.m_lineConfigTabs, "InfoIconLevel", "TLM_WIP_PREFIX_CONFIG_TAB", "PrefixConfig", false));

            m_obj.m_childControls.Add("StopsPanel", __instance.Find<UIPanel>("StopsPanel").parent.gameObject.AddComponent<UVMTransportLineLinearMap>());
            DestroyNotUsed(__instance);

            m_obj.m_specificConfig = UIHelperExtension.AddCheckboxLocale(__instance.component, "TLM_USE_SPECIFIC_CONFIG", false, (x) =>
            {
                if (GetLineID(out ushort lineId, out bool fromBuilding))
                {
                    if (!fromBuilding)
                    {
                        TLMTransportLineExtension.Instance.SetUseCustomConfig(lineId, x);
                        MarkDirty(typeof(UVMPublicTransportWorldInfoPanel));
                    }
                }
            });
            m_obj.m_specificConfig.relativePosition = new Vector3(10, 530);
            m_obj.m_specificConfig.isInteractive = false;
            MonoUtils.LimitWidthAndBox(m_obj.m_specificConfig.label, 400);
        }

        private static void BindComponents(PublicTransportWorldInfoPanel __instance)
        {
            //PARENT
            m_obj.m_nameField = __instance.Find<UITextField>("LineName");
            m_obj.m_vehicleType = __instance.Find<UISprite>("VehicleType");
            m_obj.m_vehicleType.size = new Vector2(32, 22);
            m_obj.m_deleteButton = __instance.Find<UIButton>("DeleteLine");
        }

        #region Panel position
        // Vanilla pins the panel to the line every frame (WorldInfoPanel.UpdatePosition), which undoes any drag.
        // Keep the pinning, and remember how far the player dragged the panel from its pinned spot.
        private static Vector3 m_dragOffset;
        private static Vector3 m_positionBeforeUpdate;
        private static bool m_dragging;

        // Drag by the header strip. Sent to back so the name field and buttons still get their clicks.
        private static void CreateDragHandle(PublicTransportWorldInfoPanel __instance)
        {
            UIComponent panel = __instance.component;
            UIDragHandle dragHandle = MonoUtils.CreateDragHandle(panel, panel, 40);
            dragHandle.SendToBack();
            dragHandle.eventMouseDown += (c, p) => m_dragging = true;
            dragHandle.eventMouseUp += (c, p) => m_dragging = false;
            panel.eventVisibilityChanged += (c, visible) =>
            {
                if (c == panel && visible)
                {
                    m_dragOffset = Vector3.zero;
                    m_dragging = false;
                }
            };
        }

        public static bool IsOwnPanel(WorldInfoPanel panel) => m_obj?.origInstance != null && ReferenceEquals(panel, m_obj.origInstance);

        public static void BeforeUpdatePosition() => m_positionBeforeUpdate = m_obj.origInstance.component.relativePosition;

        public static void AfterUpdatePosition()
        {
            UIComponent panel = m_obj.origInstance.component;
            Vector3 pinned = panel.relativePosition;
            if (m_dragging)
            {
                m_dragOffset = m_positionBeforeUpdate - pinned;
            }
            if (m_dragOffset == Vector3.zero)
            {
                return;
            }
            Vector2 screen = panel.parent != null ? panel.parent.size : panel.GetUIView().GetScreenResolution();
            Vector3 position = pinned + m_dragOffset;
            position.x = Mathf.Clamp(position.x, 0, Mathf.Max(0, screen.x - panel.width));
            position.y = Mathf.Clamp(position.y, 0, Mathf.Max(0, screen.y - panel.height));
            panel.relativePosition = position;
        }
        #endregion

        private static void DestroyNotUsed(PublicTransportWorldInfoPanel __instance)
        {
            FakeDestroy<UIComponent>(__instance, ("ActivityPanel"));
            FakeDestroy<UIButton>(__instance, ("VehicleSelector"));
            FakeDestroy<UILabel>(__instance, ("LabelPassengers"));

            FakeDestroy<UISlider>(__instance, ("SliderModifyVehicleCount"));
            FakeDestroy<UILabel>(__instance, ("VehicleCountPercent"));
            FakeDestroy<UILabel>(__instance, ("VehicleAmount"));
            FakeDestroy<UIPanel>(__instance, ("PanelVehicleCount"));

            FakeDestroy<UISlider>(__instance, ("SliderTicketPrice"));
            FakeDestroy<UILabel>(__instance, ("LabelTicketPrice"));
            FakeDestroy<UIPanel>(__instance, ("TicketPriceSection"));
        }
        
        public static void FakeDestroy<T>(PublicTransportWorldInfoPanel parent, string name) where T : UIComponent
        {
            var comp = parent.Find<T>(name);
            if (comp)
            {
                comp.isVisible = false;
                comp.isEnabled = false;
                comp.isInteractive = false;
            }
            else
            {
                LogUtils.DoWarnLog($"The component {name} doesn't exists in the PublicTransportWorldInfoPanel!");
            }
        }

        public static void FakeDestroy(UIComponent comp)
        {
            if (comp)
            {
                comp.isVisible = false;
                comp.isEnabled = false;
                comp.isInteractive = false;
            }
            else
            {
                LogUtils.DoWarnLog($"The component sent doesn't exists in the PublicTransportWorldInfoPanel! Stacktrace: {Environment.StackTrace}");
            }
        }

        private static void SetNameFieldProperties()
        {
            if (m_obj.m_nameField != null)
            {
                m_obj.m_nameField.maxLength = 100;
                m_obj.m_nameField.eventTextSubmitted += OnRename;
            }
        }

        public static bool OnSetTarget()
        {
            GetLineID(out ushort lineID, out bool fromBuilding);
            if (fromBuilding)
            {
                var lineObj = TransportLinesManagerMod.Controller.BuildingLines[lineID];
                if (lineObj == null)
                {
                    return false;
                }
                m_obj.m_nameField.text = TLMLineUtils.GetLineName(lineID, fromBuilding);
                m_obj.m_nameField.Disable();
                m_obj.m_specificConfig.isVisible = false;
                m_obj.m_deleteButton.isVisible = false;
            }
            else
            {
                if (lineID >= TransportManager.MAX_LINE_COUNT)
                {
                    throw new Exception($"INVALID LINE SET AS TARGET: {lineID}");
                }
                if (lineID != 0)
                {
                    m_obj.m_nameField.text = TLMLineUtils.GetLineName(lineID, fromBuilding);
                    m_obj.m_nameField.Enable();
                    m_obj.m_specificConfig.isVisible = TransportSystemDefinition.FromLineId(lineID, fromBuilding).HasVehicles();
                    m_obj.m_specificConfig.isChecked = TLMTransportLineExtension.Instance.IsUsingCustomConfig(lineID);
                    m_obj.m_cachedLength = Singleton<TransportManager>.instance.m_lines.m_buffer[lineID].m_totalLength;
                    m_obj.m_deleteButton.isVisible = true;
                    LinePanelManager.TargetChanged();
                }
                else
                {
                    m_obj.m_nameField.text = string.Format(Locale.Get("TLM_OUTSIDECONNECTION_LISTNAMETEMPLATE"), GetCurrentTSD().GetTransportName());
                    m_obj.m_nameField.Disable();
                    m_obj.m_specificConfig.isVisible = false;
                    m_obj.m_deleteButton.isVisible = false;
                }
            }

            foreach (KeyValuePair<string, IUVMPTWIPChild> tab in m_obj.m_childControls)
            {
                if (tab.Value.MayBeVisible())
                {
                    m_obj.m_lineConfigTabs.ShowTab(tab.Key);
                    tab.Value.OnSetTarget(m_dirtySource);
                }
                else
                {
                    m_obj.m_lineConfigTabs.HideTab(tab.Key);
                    tab.Value.Hide();
                }
            }
            m_dirty = false;
            m_dirtySource = null;

            if (m_obj.m_lineConfigTabs.selectedIndex == -1 || !(m_obj.m_lineConfigTabs.tabPages.components[m_obj.m_lineConfigTabs.selectedIndex].GetComponent<IUVMPTWIPChild>()?.MayBeVisible() ?? false))
            {
                for (int i = 0; i < m_obj.m_lineConfigTabs.tabCount; i++)
                {
                    if (m_obj.m_lineConfigTabs.tabPages.components[i].GetComponent<IUVMPTWIPChild>()?.MayBeVisible() ?? false)
                    {
                        m_obj.m_lineConfigTabs.selectedIndex = i;
                        break;
                    }
                }
            }

            return false;
        }

        public static void UpdateBindings()
        {
            if (GetLineID(out ushort lineID, out bool fromBuilding))
            {
                if (!fromBuilding)
                {
                    if (lineID < TransportManager.MAX_LINE_COUNT)
                    {
                        if (m_obj.m_cachedLength != Singleton<TransportManager>.instance.m_lines.m_buffer[lineID].m_totalLength || m_dirty)
                        {
                            OnSetTarget();
                        }
                        m_obj.m_vehicleType.spriteName = GetVehicleTypeIcon();

                        foreach (KeyValuePair<string, IUVMPTWIPChild> tab in m_obj.m_childControls)
                        {
                            if (tab.Value.MayBeVisible())
                            {
                                tab.Value.UpdateBindings();
                            }
                        }
                    }
                    else
                    {
                        throw new Exception("INVALID LINE TO UPDATE: " + lineID);
                    }
                }
                else
                {
                    if (m_dirty)
                    {
                        OnSetTarget();
                    }
                    m_obj.m_vehicleType.spriteName = GetVehicleTypeIcon();
                    foreach (KeyValuePair<string, IUVMPTWIPChild> tab in m_obj.m_childControls)
                    {
                        if (tab.Value.MayBeVisible())
                        {
                            tab.Value.UpdateBindings();
                        }
                    }
                }
            }
        }

        public static void MarkDirty(Type source) => SimulationManager.instance.StartCoroutine(MarkDirtyAsync(source));

        private static IEnumerator MarkDirtyAsync(Type source)
        {
            yield return 0;
            m_dirty = true;
            m_dirtySource = source;
            yield break;
        }

        private static void OnRename(UIComponent comp, string text)
        {
            GetLineID(out ushort lineId, out bool fromBuilding);
            if (fromBuilding)
            {
                return;
            }
            if (lineId > 0)
            {
                m_obj.origInstance.StartCoroutine(TLMController.Instance.RenameCoroutine(lineId, text));
            }
        }

        internal static UVMPublicTransportWorldInfoPanelObject.LineType GetLineType(ushort lineID, bool fromBuilding)
        {
            if (!fromBuilding)
            {
                string name = Singleton<TransportManager>.instance.m_lines.m_buffer[lineID].Info.name;
                if (name != null)
                {
                    if (name == "Sightseeing Bus")
                    {
                        return UVMPublicTransportWorldInfoPanelObject.LineType.TouristBus;
                    }
                    if (name == "Pedestrian")
                    {
                        return UVMPublicTransportWorldInfoPanelObject.LineType.WalkingTour;
                    }
                }
            }
            return UVMPublicTransportWorldInfoPanelObject.LineType.Default;
        }

        public static void OnBudgetClicked()
        {
            if (ToolsModifierControl.IsUnlocked(UnlockManager.Feature.Economy))
            {
                ToolsModifierControl.mainToolbar.ShowEconomyPanel(1);
                WorldInfoPanel.Hide<PublicTransportWorldInfoPanel>();
            }
        }

        private static void OnLineNameChanged(ushort id)
        {
            GetLineID(out ushort lineId, out bool fromBuilding);
            if (fromBuilding)
            {
                return;
            }
            if (lineId > 0 && id == lineId)
            {
                m_obj.m_nameField.text = Singleton<TransportManager>.instance.GetLineName(id);
            }
        }

        private static void OnSchoolLineChanged(ushort lineId, bool isSchoolLine)
        {
            var schoolBuildingId = SchoolBusUtils.GetSchoolBuilding(lineId);
            var tsd = TransportSystemDefinition.FromLineId(lineId, false);
            if (isSchoolLine)
            {
                TLMController.ApplySchoolBusPresetToNewLine(lineId, schoolBuildingId, tsd);
            }
            else
            {
                var cfg = TLMLineUtils.GetEffectiveExtensionForLine(lineId, tsd);
                if(cfg != null)
                {
                    cfg.RemoveAllDepotsForLine(lineId);
                    TLMDepotSelectorTab.Instance.UpdateDepotList(cfg);
                }
            }
        }


        internal static bool GetLineID(out ushort lineId, out bool fromBuilding)
        {
            if (m_obj.CurrentInstanceID.Type == (InstanceType)TLMInstanceType.TransportSystemDefinition)
            {
                fromBuilding = false;
                lineId = 0;
                return true;
            }
            if (m_obj.CurrentInstanceID.Type == (InstanceType)TLMInstanceType.BuildingLines)
            {
                fromBuilding = true;
                lineId = (ushort)(m_obj.CurrentInstanceID.Index);
                return true;
            }
            fromBuilding = false;
            if (m_obj.CurrentInstanceID.Type == InstanceType.TransportLine)
            {
                lineId = m_obj.CurrentInstanceID.TransportLine;
                return true;
            }
            if (m_obj.CurrentInstanceID.Type == InstanceType.Vehicle)
            {
                ushort firstVehicle = Singleton<VehicleManager>.instance.m_vehicles.m_buffer[m_obj.CurrentInstanceID.Vehicle].GetFirstVehicle(m_obj.CurrentInstanceID.Vehicle);
                if (firstVehicle != 0)
                {
                    lineId = Singleton<VehicleManager>.instance.m_vehicles.m_buffer[firstVehicle].m_transportLine;
                    return true;
                }
            }
            fromBuilding = false;
            lineId = 0xFFFF;
            return false;
        }

        internal static TransportSystemDefinition GetCurrentTSD()  
        {
            if (!GetLineID(out ushort lineId, out bool fromBuilding) && (lineId > 0 || fromBuilding)) return null;
            if (lineId > 0 || fromBuilding) return TransportSystemDefinition.FromLineId(lineId, fromBuilding);
            if (m_obj.CurrentInstanceID.Type == (InstanceType)TLMInstanceType.TransportSystemDefinition) return TransportSystemDefinition.FromIndex(m_obj.CurrentInstanceID.Index);
            return null;
        }

        internal static void ForceReload() => OnSetTarget();

        public static string GetVehicleTypeIcon() => GetCurrentTSD()?.GetTransportTypeIcon();

        public static void OnEnableOverride()
        {
            Singleton<TransportManager>.instance.eventLineNameChanged += OnLineNameChanged;
            foreach (KeyValuePair<string, IUVMPTWIPChild> tab in m_obj.m_childControls)
            {
                tab.Value.OnEnable();
            }
            SchoolBusUtils.RegisterSchoolLineChanged(_schoolLineChangedHandler);
        }

        public static void OnDisableOverride()
        {
            Singleton<TransportManager>.instance.eventLineNameChanged -= OnLineNameChanged;
            foreach (KeyValuePair<string, IUVMPTWIPChild> tab in m_obj.m_childControls)
            {
                tab.Value.OnDisable();
            }
            SchoolBusUtils.UnregisterSchoolLineChanged(_schoolLineChangedHandler);
        }

        public static void PreOnGotFocus()
		{
            foreach (KeyValuePair<string, IUVMPTWIPChild> tab in m_obj.m_childControls)
            {
                tab.Value.OnGotFocus();
            }
		}

        public class UVMPublicTransportWorldInfoPanelObject
        {
            public readonly Dictionary<string, IUVMPTWIPChild> m_childControls = [];

            internal PublicTransportWorldInfoPanel origInstance = null;

            private readonly Func<PublicTransportWorldInfoPanel, InstanceID> m_getterInstanceId = ReflectionUtils.GetGetFieldDelegate<PublicTransportWorldInfoPanel, InstanceID>("m_InstanceID", typeof(PublicTransportWorldInfoPanel));
            internal InstanceID CurrentInstanceID => origInstance is null ? (default) : m_getterInstanceId(origInstance);

            internal UITextField m_nameField;

            internal UISprite m_vehicleType;

            internal UICheckBox m_specificConfig;

            internal UIButton m_deleteButton;

            internal float m_cachedLength;

            internal enum LineType
            {
                Default,
                TouristBus,
                WalkingTour
            }

            internal UITabstrip m_lineConfigTabs;
        }


    }
}
