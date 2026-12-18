using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ColossalFramework;
using ColossalFramework.Plugins;
using ColossalFramework.UI;
using Commons.Interfaces;
using Commons.Interfaces.Warehouse;
using Commons.Utils;
using Commons.Utils.StructExtensions;
using Commons.Utils.UtilitiesClasses;
using ICities;
using TransportLinesManager.Cache.BuildingData;
using TransportLinesManager.Data.Base;
using TransportLinesManager.Data.DataContainers;
using TransportLinesManager.Data.Extensions;
using TransportLinesManager.Data.Tsd;
using TransportLinesManager.ModShared;
using TransportLinesManager.Overrides;
using TransportLinesManager.UI;
using TransportLinesManager.Utils;
using TransportLinesManager.WorldInfoPanels;
using TransportLinesManager.WorldInfoPanels.NearLines;
using TransportLinesManager.WorldInfoPanels.PlatformEditor;
using TransportLinesManager.WorldInfoPanels.Tabs;
using UnityEngine;

namespace TransportLinesManager
{
    public class TLMController : BaseController<TransportLinesManagerMod, TLMController>
    {
        internal static TLMController Instance => TransportLinesManagerMod.Controller;

        public bool initializedWIP = false;

        public static readonly string FOLDER_NAME = "TransportLinesManager";
        public static readonly string FOLDER_PATH = FileUtils.BASE_FOLDER_PATH + FOLDER_NAME;
        public const string PALETTE_SUBFOLDER_NAME = "ColorPalettes";
        public const string EXPORTED_MAPS_SUBFOLDER_NAME = "ExportedMaps";
        public const ulong REALTIME_MOD_ID = 3059406297;
        public const ulong SCHOOLBUSES_MOD_ID = 3736948306;
        public const ulong IPT2_MOD_ID = 928128676;
        public const ulong IPT2_ESSENTIALS_MOD_ID = 3714961481;
        public const ulong IPT3_MOD_ID = 3690061052;
        public const ulong IPT4_MOD_ID = 3773802930;
        public const ulong RETURN_VEHICLE_MOD_ID = 2101977903UL;
        public const ulong TRANSIT_VEHICLE_SPAWN_DELAY_MOD_ID = 2654110611L;

        public static readonly Color[] COLOR_ORDER =
        [
            Color.red,
            Color.Lerp(Color.red, Color.yellow,0.5f),
            Color.yellow,
            Color.green,
            Color.cyan,
            Color.blue,
            Color.Lerp(Color.blue, Color.magenta,0.5f),
            Color.magenta,
            Color.white,
            Color.black,
            Color.Lerp( Color.red, Color.black,0.5f),
            Color.Lerp( Color.Lerp(Color.red, Color.yellow,0.5f), Color.black,0.5f),
            Color.Lerp( Color.yellow, Color.black,0.5f),
            Color.Lerp( Color.green, Color.black,0.5f),
            Color.Lerp( Color.cyan, Color.black,0.5f),
            Color.Lerp( Color.blue, Color.black,0.5f),
            Color.Lerp( Color.Lerp(Color.blue, Color.magenta,0.5f), Color.black,0.5f),
            Color.Lerp( Color.magenta, Color.black,0.5f),
            Color.Lerp( Color.white, Color.black,0.25f),
            Color.Lerp( Color.white, Color.black,0.75f)
        ];

        private bool m_dirtyRegionalLines;
        private bool? m_isRealTimeEnabled = null;
        private bool? m_isSchoolBusesEnabled = null;
        private bool? m_isTransitVehicleSpawnDelayEnabled = null;
        private static readonly string GlobalBaseConfigFileName = "TLM_GlobalData.xml";

        private const int DATA_VERSION_14_6 = 1461;
        private const int DATA_VERSION_14_7 = 1470;

        private bool m_saveMigrationCompleted;

        public BuildingTransportLinesCache BuildingLines { get; private set; }

        public ushort CurrentSelectedId { get; private set; }

        public static string GlobalBaseConfigPath { get; } = Path.Combine(FOLDER_PATH, GlobalBaseConfigFileName);

        public static string PalettesFolder { get; } = FOLDER_PATH + Path.DirectorySeparatorChar + PALETTE_SUBFOLDER_NAME;

        public static string ExportedMapsFolder { get; } = FOLDER_PATH + Path.DirectorySeparatorChar + EXPORTED_MAPS_SUBFOLDER_NAME;

        public TLMFacade SharedInstance { get; internal set; }

        internal TLMLineCreationToolbox LineCreationToolbox => PublicTransportInfoViewPanelOverrides.Toolbox;

        internal IBridgeADR ConnectorADR { get; private set; }

        internal IBridgeWTS ConnectorWTS { get; private set; }

        public static bool IsRealTimeEnabled
        {
            get
            {
                if (Instance?.m_isRealTimeEnabled == null)
                {
                    VerifyIfRealTimeIsEnabled();
                }
                return Instance?.m_isRealTimeEnabled == true;
            }
        }

        public static bool IsSchoolBusesEnabled
        {
            get
            {
                if (Instance?.m_isSchoolBusesEnabled == null)
                {
                    VerifyIfSchoolBusesIsEnabled();
                }
                return Instance?.m_isSchoolBusesEnabled == true;
            }
        }

        public static bool IsTransitVehicleSpawnDelayEnabled
        {
            get
            {
                if (Instance?.m_isTransitVehicleSpawnDelayEnabled == null)
                {
                    VerifyIfTransitVehicleSpawnDelayIsEnabled();
                }
                return Instance?.m_isTransitVehicleSpawnDelayEnabled == true;
            }
        }

        public void Awake()
        {
            DataContainer.OnDataLoaded += OnTlmSaveDataLoaded;

            if (DataContainer.HasLoadedData)
            {
                OnTlmSaveDataLoaded();
            }

            SharedInstance = gameObject.AddComponent<TLMFacade>();
            ConnectorADR = PluginUtils.GetImplementationTypeForMod<BridgeADRFallback, IBridgeADR>(gameObject, "Addresses", "2.99.99.0", "TransportLinesManager.ModShared.BridgeADR");
            ConnectorWTS = PluginUtils.GetImplementationTypeForMod<BridgeWTSFallback, IBridgeWTS>(gameObject, "WriteTheSigns", "0.3.0.0", "TransportLinesManager.ModShared.BridgeWTS");
        }

        private void OnDestroy()
        {
            DataContainer.OnDataLoaded -= OnTlmSaveDataLoaded;
        }

        protected override void StartActions()
        {
            BuildingLines = gameObject.AddComponent<BuildingTransportLinesCache>();
            gameObject.AddComponent<SpawnDelayTicker>();

            TLMTransportTypeDataContainer.Instance.RefreshCapacities();
            StartCoroutine(VehicleUtils.UpdateCapacityUnits());
            InitWipSidePanels();

            m_dirtyRegionalLines = true;
        }

        public void Update()
        {
            if (m_dirtyRegionalLines)
            {
                foreach (var item in TLMBuildingDataContainer.Instance.GetAvailableEntries())
                {
                    if (item.TlmManagedRegionalLines)
                    {
                        TransportLinesManagerMod.Controller.BuildingLines.SafeGet((ushort)(item.Id ?? 0));
                        // Fix wait position and gate of regional platform nodes (also for older saves).
                        ushort stationId = (ushort)(item.Id ?? 0);
                        var platforms = item.PlatformMappings.Values.ToList();
                        SimulationManager.instance.AddAction(() =>
                        {
                            foreach (var platform in platforms)
                            {
                                platform.FixConnectionNodes(stationId);
                            }
                        });
                        if (TLMFacade.Instance != null)
                        {
                            foreach (var plats in item.PlatformMappings.Values)
                            {
                                foreach (var regLine in plats.TargetOutsideConnections)
                                {
                                    TLMFacade.Instance.OnRegionalLineParameterChanged(regLine.Value.m_nodeStation);
                                }
                            }
                        }
                    }
                }
                m_dirtyRegionalLines = false;
            }
        }

        public static void VerifyIfRealTimeIsEnabled()
        {
            Instance?.m_isRealTimeEnabled = VerifyWorkshopModEnabled(REALTIME_MOD_ID) || VerifyLocalModActive("Real Time");
        }

        public static void VerifyIfSchoolBusesIsEnabled()
        {
            Instance?.m_isSchoolBusesEnabled = VerifyWorkshopModEnabled(SCHOOLBUSES_MOD_ID);
        }

        public static void VerifyIfTransitVehicleSpawnDelayIsEnabled()
        {
            Instance?.m_isTransitVehicleSpawnDelayEnabled = VerifyWorkshopModEnabled(TRANSIT_VEHICLE_SPAWN_DELAY_MOD_ID);
        }

        public static Color AutoColor(ushort i, bool ignoreRandomIfSet = true, bool ignoreAnyIfSet = false)
        {
            ref TransportLine t = ref TransportManager.instance.m_lines.m_buffer[i];
            try
            {
                var tsd = TransportSystemDefinition.GetDefinitionForLine(i, false);
                if (tsd == default || (((t.m_flags & TransportLine.Flags.CustomColor) > 0) && ignoreAnyIfSet))
                {
                    return Color.clear;
                }
                Color c = TLMPrefixesUtils.CalculateAutoColor(t.m_lineNumber, tsd, ((t.m_flags & TransportLine.Flags.CustomColor) > 0) && ignoreRandomIfSet, true);
                if (c.a == 1)
                {
                    Instance.StartCoroutine(TLMLineUtils.RunColorChange(Instance, i, c));
                }
                else
                {
                    c = Singleton<TransportManager>.instance.m_lines.m_buffer[i].m_color;
                }
                LogUtils.DoLog("Colocada a cor #{0} na linha {1} ({3} {2})", c.ToRGB(), i, t.m_lineNumber, t.Info.m_transportType);
                return c;
            }
            catch (Exception e)
            {
                LogUtils.DoErrorLog("ERRO!!!!! " + e.Message);
                TLMBaseConfigXML.Instance.UseAutoColor = false;
                return Color.clear;
            }
        }

        public static void AutoName(ushort m_LineID) => TLMLineUtils.SetLineName(m_LineID, TLMLineUtils.CalculateAutoName(m_LineID, false, out _));

        public static void ApplySchoolBusPresetToNewLine(ushort lineId, ushort schoolBuildingId, TransportSystemDefinition tsd)
        {
            if (lineId == 0 || tsd == null)
            {
                return;
            }

            var lineExt = TLMTransportLineExtension.Instance;
            lineExt.SetUseCustomConfig(lineId, true);

            TLMLineUtils.SetLineName(lineId, "School Bus Line");
            TLMLineUtils.SetLineColor(UVMPublicTransportWorldInfoPanel.m_obj.origInstance, lineId, Color.yellow);

            if (IsRealTimeEnabled)
            {
                RealTimeUtils.GetSchoolOperationHours(out float schoolStartHour, out float schoolEndHour);

                int start_pickup = Mathf.Clamp(Mathf.FloorToInt(schoolStartHour - 2f), 0, 23);
                int end_pickup = Mathf.Clamp(Mathf.FloorToInt(schoolStartHour + 1f), 0, 23);

                int start_dropoff = Mathf.Clamp(Mathf.FloorToInt(schoolEndHour - 1f), 0, 23);
                int end_dropoff = Mathf.Clamp(Mathf.CeilToInt(schoolEndHour + 2f), 0, 23);

                var budget = new TimeableList<BudgetEntryXml>
                {
                    new() { HourOfDay = start_pickup, Value = 100 },
                    new() { HourOfDay = end_pickup, Value = 0 },
                    new() { HourOfDay = start_dropoff, Value = 100 },
                    new() { HourOfDay = end_dropoff, Value = 0 }
                };

                var ticketPrice = new TimeableList<TicketPriceEntryXml>
                {
                    new() { HourOfDay = start_pickup, Value = 0 },
                    new() { HourOfDay = end_pickup, Value = 0 },
                    new() { HourOfDay = start_dropoff, Value = 0 },
                    new() { HourOfDay = end_dropoff, Value = 0 }
                };

                lineExt.SetAllBudgetMultipliersForLine(lineId, UVMBudgetConfigTab.Instance.CurrentProfileTarget, budget);
                lineExt.SetAllTicketPricesForLine(lineId, TLMTicketConfigTab.Instance.CurrentProfileTarget, ticketPrice);
            }
            else
            {
                var budget = new TimeableList<BudgetEntryXml>
                {
                    new() { HourOfDay = 0, Value = 100 }
                };

                var ticketPrice = new TimeableList<TicketPriceEntryXml>
                {
                    new() { HourOfDay = 0, Value = 0 }
                };

                lineExt.SetAllBudgetMultipliersForLine(lineId, UVMBudgetConfigTab.Instance.CurrentProfileTarget, budget);
                lineExt.SetAllTicketPricesForLine(lineId, TLMTicketConfigTab.Instance.CurrentProfileTarget, ticketPrice);
            }

            lineExt.SetAssetTransportListForLine(lineId, []);

            var asset = new TransportAsset
            {
                name = "School Bus 01",
                capacity = 30,
                count = [],
                spawn_percent = []
            };

            var budgetEntries = TLMLineUtils.GetEffectiveExtensionForLine(lineId).GetActiveBudgetEntries(lineId);

            for (int i = 0; i < budgetEntries.Count; i++)
            {
                string key = i.ToString();
                asset.count[key] = new CountEntry { TotalCount = 0 };
                asset.spawn_percent[key] = new SpawnPercentEntry { Value = 100 };
            }

            lineExt.SetAssetTransportListForLine(lineId, [asset]);
            lineExt.AddDepotForLine(lineId, schoolBuildingId);
        }

        public static void RepositionSidePanel(UIComponent parent, UIPanel parent2)
        {
            if (parent2 == null || parent == null) return;
            parent2.relativePosition = new Vector3(parent.width + 15f, 50f);
        }

        public static bool UpdateRegionalLinesFromBuilding(ushort buildingId)
        {
            if (BuildingManager.instance.m_buildings.m_buffer[buildingId].Info.m_buildingAI is TransportStationAI)
            {
                TransportLinesManagerMod.Controller.m_dirtyRegionalLines = true;
                return true;
            }
            return false;
        }

        public static bool UpdateRegionalLinesFromNode(ushort nodeId)
        {
            if (NetManager.instance.m_nodes.m_buffer[nodeId].Info.m_netAI is TransportLineAI && NetManager.instance.m_nodes.m_buffer[nodeId].m_transportLine == 0)
            {
                TransportLinesManagerMod.Controller.m_dirtyRegionalLines = true;
                return true;
            }
            return false;
        }

        public void SetCurrentSelectedId(ushort line) => CurrentSelectedId = line;

        public void OpenTLMPanel() => TransportLinesManagerMod.Instance.OpenPanelAtModTab();

        public void CloseTLMPanel() => TransportLinesManagerMod.Instance.ClosePanel();

        public IEnumerator RenameCoroutine(ushort id, string newName)
        {
            if (Singleton<SimulationManager>.exists)
            {
                AsyncTask<bool> task = Singleton<SimulationManager>.instance.AddAction(Singleton<TransportManager>.instance.SetLineName(id, newName));
                yield return task.WaitTaskCompleted(this);
                UVMPublicTransportWorldInfoPanel.GetLineID(out ushort lineId, out bool fromBuilding);
                if (id > 0 && lineId == id && !fromBuilding)
                {
                    UVMPublicTransportWorldInfoPanel.m_obj.m_nameField.text = Singleton<TransportManager>.instance.GetLineName(id);
                }
            }
            yield break;
        }

        // Saves from before 14.6 can hold the selected vehicles only as names (AssetsList).
        // Copy them into AssetTransportList so MigrateOldVehicleCountData can fill the slots.
        public static void MigrateLegacyAssetLists()
        {
            int migrated = 0;

            foreach (var lineCfg in TLMTransportLineExtension.Instance.Configurations.Values)
            {
                migrated += MigrateLegacyAssetList(lineCfg);
            }

            foreach (var tsd in TransportSystemDefinition.TransportInfoDict.Keys)
            {
                if (tsd.GetTransportExtension() is Data.Base.ConfigurationContainers.TLMTransportTypeConfigurations typeCfg)
                {
                    foreach (var prefixCfg in typeCfg.Configurations.Values)
                    {
                        migrated += MigrateLegacyAssetList(prefixCfg);
                    }
                }
            }

            LogUtils.DoWarnLog($"MigrateLegacyAssetLists: {migrated} vehicle selections restored");
        }

        private static int MigrateLegacyAssetList(Interfaces.IAssetSelectorStorage storage)
        {
            if (storage == null)
            {
                return 0;
            }

            // entries read from an older format can come back without a name: they can't spawn anything
            storage.AssetTransportList ??= [];
            storage.AssetTransportList.RemoveAll(a => string.IsNullOrEmpty(a.name));

            if (storage.AssetList == null || storage.AssetList.Count == 0)
            {
                return 0;
            }

            if (storage.AssetTransportList.Count > 0)
            {
                return 0;
            }

            int count = 0;
            foreach (string assetName in storage.AssetList)
            {
                VehicleInfo info = PrefabCollection<VehicleInfo>.FindLoaded(assetName ?? "");
                if (info == null || storage.AssetTransportList.Any(a => a.name == assetName))
                {
                    continue;
                }

                storage.AssetTransportList.Add(new TransportAsset
                {
                    name = assetName,
                    capacity = VehicleUtils.GetCapacity(info),
                    count = [],
                    spawn_percent = []
                });
                count++;
            }
            return count;
        }

        public static void MigrateOldVehicleCountData()
        {
            LogUtils.DoLog($"MigrateOldVehicleCountData");

            var vm = VehicleManager.instance;
            var tm = TransportManager.instance;
            var lineExt = TLMTransportLineExtension.Instance;

            for (ushort lineId = 1; lineId < tm.m_lines.m_size; lineId++)
            {
                ref var line = ref tm.m_lines.m_buffer[lineId];
                if ((line.m_flags & TransportLine.Flags.Created) == 0)
                {
                    continue;
                }

                var currentConfig = TLMLineUtils.GetEffectiveConfigForLine(lineId);

                if (currentConfig.AssetTransportList == null || currentConfig.AssetTransportList.Count == 0)
                {
                    continue;
                }

                bool needsMigration = currentConfig.AssetTransportList.Any(a => a.count == null || a.count.Count == 0 || a.spawn_percent == null || a.spawn_percent.Count == 0);

                if (!needsMigration)
                {
                    continue;
                }

                var budgetEntries = TLMLineUtils.GetEffectiveExtensionForLine(lineId).GetActiveBudgetEntries(lineId);

                int budgetCount = budgetEntries?.Count > 0 ? budgetEntries.Count : 1;                   
                bool isCountBased = lineExt.IsUsingCustomConfig(lineId) && lineExt.IsDisplayAbsoluteValues(lineId);

                // For count-based: count actual vehicles on the line per asset name
                Dictionary<string, int> vehicleCountPerAsset = null;
                if (isCountBased)
                {
                    vehicleCountPerAsset = [];

                    ref TransportLine tl = ref tm.m_lines.m_buffer[lineId];
                    int vehicleCount = tl.CountVehicles(lineId);
                    for (int v = 0; v < vehicleCount; v++)
                    {
                        ushort vehicleId = tl.GetVehicle(v);
                        if (vehicleId == 0)
                        {
                            continue;
                        }

                        var info = vm.m_vehicles.m_buffer[vehicleId].Info;
                        if (info == null)
                        {
                            continue;
                        }

                        string assetName = info.name;
                        vehicleCountPerAsset.TryGetValue(assetName, out int current);
                        vehicleCountPerAsset[assetName] = current + 1;
                    }
                }

                for (int i = 0; i < currentConfig.AssetTransportList.Count; i++)
                {       
                    var asset = currentConfig.AssetTransportList[i];
                    asset.count ??= [];
                    asset.spawn_percent ??= [];

                    for (int idx = 0; idx < budgetCount; idx++)
                    {
                        string key = idx.ToString();

                        if (!asset.spawn_percent.ContainsKey(key))
                        { 
                            asset.spawn_percent[key] = new SpawnPercentEntry { Value = 100 }; 
                        }

                        if (!asset.count.ContainsKey(key))
                        {
                            int totalCount = 0;
                            if (isCountBased && vehicleCountPerAsset != null)
                            {
                                vehicleCountPerAsset.TryGetValue(asset.name, out totalCount);
                            }

                            asset.count[key] = new CountEntry
                            {
                                TotalCount = totalCount
                            };
                        }
                    }

                    currentConfig.AssetTransportList[i] = asset; // struct re-assign
                }

                var currentSlot = budgetEntries.GetAtHourExact(TLMLineUtils.ReferenceTimer).Second;
                TLMLineUtils.EnsureUsedCountSlotSynchronized(lineId, currentSlot);
            }
        }

        public static void MigrateLegacyDefaultTicketPrice()
        {
            var cfg = TLMBaseConfigXML.CurrentContextConfig;
            if (cfg == null)
            {
                return;
            }

            foreach (var tsd in TransportSystemDefinition.TransportInfoDict.Keys)
            {
                var transportCfg = cfg.GetTransportData(tsd);
                if (transportCfg.DefaultTicketPrice == 0)
                {
                    transportCfg.DefaultTicketPrice = -1;
                }
            }
        }

        public static void MigrateWeekendProfileVisibilitySetting()
        {
            var globalConfig = TLMBaseConfigXML.CurrentContextConfig;

            if (globalConfig.AllowRealTimeWeekendProfile) return;

            var transportManager = TransportManager.instance;

            for (ushort lineId = 1; lineId < transportManager.m_lines.m_size; lineId++)
            {
                ref TransportLine line = ref transportManager.m_lines.m_buffer[lineId];

                if ((line.m_flags & TransportLine.Flags.Created) == 0)
                    continue;

                var config = TLMLineUtils.GetEffectiveConfigForLine(lineId);

                if (config?.UseSeparateWeekendProfile != true)
                    continue;

                globalConfig.AllowRealTimeWeekendProfile = true;

                LogUtils.DoLog("Enabled Real Time weekend-profile UI because line {0} already uses a separate weekend profile.", lineId);

                break;
            }
        }

        private static bool VerifyWorkshopModEnabled(ulong modId)
        {
            PluginManager.PluginInfo pluginInfo = Singleton<PluginManager>.instance.GetPluginsInfo().FirstOrDefault(pi => pi.publishedFileID.AsUInt64 == modId);
            return !(pluginInfo == null || !pluginInfo.isEnabled);
        }

        private static bool VerifyLocalModActive(string modNamePart)
        {
            try
            {
                var plugins = PluginManager.instance.GetPluginsInfo();
                return (from plugin in plugins.Where(p => p.isEnabled)
                        select plugin.GetInstances<IUserMod>()
                    into instances
                        where instances.Any()
                        select instances[0].Name
                    into name
                        where name != null && name.Contains(modNamePart)
                        select name).Any();
            }
            catch (Exception e)
            {
                LogUtils.DoErrorLog($"Failed to detect if mod with name containing {modNamePart} is active");
                LogUtils.DoErrorLog(e.ToString());
                return false;
            }
        }

        private static void InitWipSidePanels()
        {
            BuildingWorldInfoPanel[] panelList = UIView.GetAView().GetComponentsInChildren<BuildingWorldInfoPanel>();
            LogUtils.DoLog("WIP LIST: [{0}]", string.Join(", ", [.. panelList.Select(x => x.name)]));
            TLMLineItemButtonControl.EnsureTemplate();
            foreach (BuildingWorldInfoPanel wip in panelList)
            {
                LogUtils.DoLog("LOADING WIP HOOK FOR: {0}", wip.name);
                UIComponent parent = wip.GetComponent<UIComponent>();
                if (parent is null)
                {
                    continue;
                }
                MonoUtils.CreateUIElement(out UIPanel parent2, parent.transform, "TLMSidePanels", new Vector4(parent.width + 15, 50, 300, 0));
                parent2.autoLayout = true;
                parent2.autoLayoutPadding.bottom = 5;
                parent2.autoFitChildrenVertically = true;
                parent2.autoLayoutDirection = LayoutDirection.Vertical;
                var isGrow = wip is ZonedBuildingWorldInfoPanel;
                var controller = TLMNearLinesController.InitPanelNearLinesOnWorldInfoPanel(parent2);
                parent.eventVisibilityChanged += (x, y) => controller?.EventWIPChanged(isGrow);
                parent.eventPositionChanged += (x, y) => controller?.EventWIPChanged(isGrow);
                parent.eventSizeChanged += (x, y) => controller?.EventWIPChanged(isGrow);
                parent.eventPositionChanged += (x, y) => RepositionSidePanel(parent, parent2);
                parent.eventSizeChanged += (x, y) => RepositionSidePanel(parent, parent2);
                if (wip is CityServiceWorldInfoPanel)
                {
                    var controllerP = TLMRegionalPlatformSelection.Init(parent2);
                    parent.eventVisibilityChanged += (x, y) => controllerP?.EventWIPChanged();
                    parent.eventPositionChanged += (x, y) => controllerP?.EventWIPChanged();
                    parent.eventSizeChanged += (x, y) => controllerP?.EventWIPChanged();
                    NetManagerOverrides.EventNodeChanged += (x) =>
                    {
                        controllerP?.EventWIPChanged();
                        controller?.EventWIPChanged(isGrow);
                    };
                }

            }

        }

        private void OnTlmSaveDataLoaded()
        {
            if (m_saveMigrationCompleted) return;

            m_saveMigrationCompleted = true;

            MigrateCurrentSaveData();
        }

        private static void MigrateCurrentSaveData()
        {
            var metadata = TLMSaveMetadata.Instance;

            Debug.Log("TLM version: " + metadata.DataVersion.ToString());

            if (metadata.DataVersion < DATA_VERSION_14_6)
            {
                MigrateLegacyAssetLists();
                MigrateOldVehicleCountData();
                MigrateLegacyDefaultTicketPrice();

                metadata.DataVersion = DATA_VERSION_14_6;
            }

            if (metadata.DataVersion < DATA_VERSION_14_7)
            {
                MigrateWeekendProfileVisibilitySetting();

                metadata.DataVersion = DATA_VERSION_14_7;
            }
        }
    }
}