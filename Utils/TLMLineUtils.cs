using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ColossalFramework;
using ColossalFramework.Globalization;
using ColossalFramework.UI;
using Commons.Utils;
using Commons.Utils.UtilitiesClasses;
using TransportLinesManager.Cache.BuildingData;
using TransportLinesManager.Data.Base;
using TransportLinesManager.Data.Base.ConfigurationContainers;
using TransportLinesManager.Data.Base.ConfigurationContainers.OutsideConnections;
using TransportLinesManager.Data.DataContainers;
using TransportLinesManager.Data.Extensions;
using TransportLinesManager.Data.Tsd;
using TransportLinesManager.Interfaces;
using TransportLinesManager.WorldInfoPanels;
using UnityEngine;
using static TransportLinesManager.Data.Extensions.ExtensionStaticExtensionMethods;
using static TransportLinesManager.ModShared.TLMFacade;

namespace TransportLinesManager.Utils
{
    internal class TLMLineUtils
    {
        public static readonly NamingMode[] m_numberedNamingTypes =
        [
            NamingMode. LatinLowerNumber ,
            NamingMode. LatinUpperNumber ,
            NamingMode. GreekLowerNumber,
            NamingMode. GreekUpperNumber,
            NamingMode. CyrillicLowerNumber,
            NamingMode. CyrillicUpperUpper
        ];

        public static readonly TransferManager.TransferReason[] defaultAllowedVehicleTypes = [
            TransferManager.TransferReason.Blimp ,
            TransferManager.TransferReason.CableCar ,
            TransferManager.TransferReason.Ferry ,
            TransferManager.TransferReason.MetroTrain ,
            TransferManager.TransferReason.Monorail ,
            TransferManager.TransferReason.PassengerTrain ,
            TransferManager.TransferReason.PassengerPlane ,
            TransferManager.TransferReason.PassengerShip ,
            TransferManager.TransferReason.Tram ,
            TransferManager.TransferReason.Bus
        ];

        public static event Action<ushort, int> EventAssetUsedCountChanged;

        private static int colorChangeCooldown = 0;

        private static readonly Dictionary<ushort, Color> colorChangeTarget = [];

        private static readonly TransportInfo.TransportType[] m_roadTransportTypes = [TransportInfo.TransportType.Bus, TransportInfo.TransportType.Tram, TransportInfo.TransportType.Trolleybus];

        private static readonly Dictionary<ushort, Dictionary<int, Dictionary<string, int>>> m_runtimeUsedCountByLine = [];

        public static readonly Dictionary<ushort, int> m_lastUsedCountSlotByLine = [];

        private static readonly Dictionary<ushort, int> m_dirtyUsedCountSlotByLine = [];

        public static void GetQuantityPassengerWaiting(ushort currentStop, out int residents, out int tourists, out int timeTilBored)
        {
            var residentsIn = 0;
            var touristsIn = 0;
            var timeTilBoredIn = 255;
            var cm = CitizenManager.instance;
            DoWithEachPassengerWaiting(currentStop, (citizen) =>
            {
                if ((cm.m_citizens.m_buffer[citizen].m_flags & Citizen.Flags.Tourist) != Citizen.Flags.None)
                {
                    touristsIn++;
                }
                else
                {
                    residentsIn++;
                }
                timeTilBoredIn = Math.Min(255 - cm.m_instances.m_buffer[citizen].m_waitCounter, timeTilBoredIn);
            });

            residents = residentsIn;
            tourists = touristsIn;
            timeTilBored = timeTilBoredIn;
        }

        public static void DoWithEachPassengerWaiting(ushort currentStop, Action<ushort> actionToDo)
        {
            ushort nextStop = TransportLine.GetNextStop(currentStop);
            CitizenManager cm = Singleton<CitizenManager>.instance;
            NetManager nm = Singleton<NetManager>.instance;
            Vector3 position = nm.m_nodes.m_buffer[currentStop].m_position;
            Vector3 position2 = nm.m_nodes.m_buffer[nextStop].m_position;
            nm.m_nodes.m_buffer[currentStop].m_maxWaitTime = 0;
            int minX = Mathf.Max((int)((position.x - 72) / 8f + 1080f), 0);
            int minZ = Mathf.Max((int)((position.z - 72) / 8f + 1080f), 0);
            int maxX = Mathf.Min((int)((position.x + 72) / 8f + 1080f), 2159);
            int maxZ = Mathf.Min((int)((position.z + 72) / 8f + 1080f), 2159);
            int zIterator = minZ;
            while (zIterator <= maxZ)
            {
                int xIterator = minX;
                while (xIterator <= maxX)
                {
                    ushort citizenIterator = cm.m_citizenGrid[(zIterator * 2160) + xIterator];
                    int loopCounter = 0;
                    while (citizenIterator != 0)
                    {
                        ushort nextGridInstance = cm.m_instances.m_buffer[citizenIterator].m_nextGridInstance;
                        if ((cm.m_instances.m_buffer[citizenIterator].m_flags & CitizenInstance.Flags.WaitingTransport) != CitizenInstance.Flags.None)
                        {
                            Vector3 a = cm.m_instances.m_buffer[citizenIterator].m_targetPos;
                            float distance = Vector3.SqrMagnitude(a - position);
                            if (distance < 8196f)
                            {
                                CitizenInfo info = cm.m_instances.m_buffer[citizenIterator].Info;
                                if (info.m_citizenAI.TransportArriveAtSource(citizenIterator, ref cm.m_instances.m_buffer[citizenIterator], position, position2))
                                {
                                    actionToDo(citizenIterator);
                                }
                            }
                        }
                        citizenIterator = nextGridInstance;
                        if (++loopCounter > 65536)
                        {
                            CODebugBase<LogChannel>.Error(LogChannel.Core, "Invalid list detected!\n" + Environment.StackTrace);
                            break;
                        }
                    }
                    xIterator++;
                }
                zIterator++;
            }
        }

        public static string GetLineName(ushort lineId, bool regional)
        {
            if (!regional)
            {
                return TransportManager.instance.GetLineName(lineId);
            }
            else
            {
                var lineObj = TransportLinesManagerMod.Controller.BuildingLines[lineId];
                if (lineObj == null)
                {
                    return "";
                }
                return string.Format(Locale.Get("TLM_OUTSIDECONNECTION_TARGETCITYTEMPLATE"), TLMStationUtils.GetStationName(lineObj.DstStop, lineId, lineObj.Info.m_class.m_subService, true));
            }
        }

        public static int GetStopLine(ushort stopId, out bool isBuilding)
        {
            var lineId = NetManager.instance.m_nodes.m_buffer[stopId].m_transportLine;
            if (lineId > 0)
            {
                isBuilding = false;
                return lineId;
            }
            else if (TLMController.Instance.BuildingLines[stopId] is InnerBuildingLine ibl && ibl.LineDataObject != null)
            {
                isBuilding = true;
                return (int)ibl.Id;
            }
            else if (TLMController.Instance.BuildingLines[NetManager.instance.m_segments.m_buffer[NetManager.instance.m_nodes.m_buffer[stopId].GetSegment(0)].GetOtherNode(stopId)] is InnerBuildingLine ibl2 && ibl2.LineDataObject != null)
            {
                isBuilding = true;
                return (int)ibl2.Id;
            }
            else
            {
                isBuilding = false;
                return 0;
            }
        }
        
        public static float GetEffectiveBudget(ushort transportLine) => GetEffectiveBudgetInt(transportLine) / 100f;

        public static int GetEffectiveBudgetInt(ushort transportLine)
        {
            ref TransportLine tl = ref Singleton<TransportManager>.instance.m_lines.m_buffer[transportLine];
            TransportInfo info = tl.Info;
            Tuple<float, int, int, float, bool> lineBudget = GetBudgetMultiplierLineWithIndexes(transportLine);
            int budgetClass = lineBudget.Fifth ? 100 : Singleton<EconomyManager>.instance.GetBudget(info.m_class);

            var result = (int)(budgetClass * lineBudget.First);
            var lineCfg = TLMTransportLineExtension.Instance.SafeGet(transportLine);
            if (result == 0 != lineCfg.IsZeroed)
            {
                lineCfg.IsZeroed = result == 0;
                if (lineCfg.IsZeroed)
                {
                    SimulationManager.instance.StartCoroutine(MakePassengersBored(transportLine, SimulationManager.instance.m_referenceFrameIndex));
                }
            }
            return result;
        }

        public static IBasicExtensionStorage GetEffectiveConfigForLine(ushort lineId)
        {
            if (TLMTransportLineExtension.Instance.IsUsingCustomConfig(lineId))
            {
                return TLMTransportLineExtension.Instance.SafeGet(lineId);
            }
            else
            {
                var tsd = TransportSystemDefinition.FromLineId(lineId, false);
                return (tsd.GetTransportExtension() as ISafeGettable<TLMPrefixConfiguration>).SafeGet(TLMPrefixesUtils.GetPrefix(lineId));
            }
        }
        
        public static IBasicExtension GetEffectiveExtensionForLine(ushort lineId, TransportSystemDefinition tsd = null)
        {
            if (lineId == 0 && tsd is null)
            {
                throw new Exception("Line 0 is undefined! Cannot get extension.");
            }
            return lineId > 0 && TLMTransportLineExtension.Instance.IsUsingCustomConfig(lineId)
                ? TLMTransportLineExtension.Instance
                : (IBasicExtension)(tsd ?? TransportSystemDefinition.FromLineId(lineId, false)).GetTransportExtension();
        }

        public static float ReferenceTimer => (TransportLinesManagerMod.UseGameClockAsReferenceIfNoDayNight && !Singleton<SimulationManager>.instance.m_enableDayNight) ? (float)Singleton<SimulationManager>.instance.m_currentGameTime.TimeOfDay.TotalHours % 24 : Singleton<SimulationManager>.instance.m_currentDayTimeHour;

        public static Tuple<float, int, int, float, bool> GetBudgetMultiplierLineWithIndexes(ushort lineId)
        {
            IBasicExtension ext = GetEffectiveExtensionForLine(lineId);
            IBasicExtensionStorage currentConfig = GetEffectiveConfigForLine(lineId);
            TimeableList<BudgetEntryXml> budgetConfig = ext.GetActiveBudgetEntries(lineId);

            if (budgetConfig.Count == 0)
            {
                ext.SetActiveBudgetMultiplierForLine(lineId, Singleton<TransportManager>.instance.m_lines.m_buffer[lineId].m_budget, 0);
            }

            var currentBudget = budgetConfig.GetAtHour(ReferenceTimer);

            return Tuple.New(
                Mathf.Lerp(currentBudget.First.First.Value, currentBudget.Second.First.Value, currentBudget.Third) / 100f,
                currentBudget.First.Second,
                currentBudget.Second.Second,
                currentBudget.Third,
                currentConfig is TLMTransportLineConfiguration);
        }

        public static string GetLineStringId(ushort lineIdx, bool fromBuilding)
        {
            if (fromBuilding)
            {
                return TLMController.Instance.BuildingLines[lineIdx] is InnerBuildingLine ibl
                    ? ibl.LineDataObject is OutsideConnectionLineInfo ocli
                        ? ocli.Identifier
                        : ibl.Id?.ToString() ?? ""
                    : "";
            }
            else
            {
                if (lineIdx == 0)
                {
                    return "";
                }

                if (TLMTransportLineExtension.Instance.SafeGet(lineIdx).CustomCode is string customId && !customId.IsNullOrWhiteSpace())
                {
                    return customId;
                }
                GetLineNamingParameters(lineIdx, fromBuilding, out NamingMode prefix, out Separator s, out NamingMode suffix, out NamingMode nonPrefix, out bool zeros, out bool invertPrefixSuffix);
                return TLMPrefixesUtils.GetString(prefix, s, suffix, nonPrefix, Singleton<TransportManager>.instance.m_lines.m_buffer[lineIdx].m_lineNumber, zeros, invertPrefixSuffix);
            }
        }

        public static void GetLineNamingParameters(ushort lineIdx, bool regional, out NamingMode prefix, out Separator s, out NamingMode suffix, out NamingMode nonPrefix, out bool zeros, out bool invertPrefixSuffix) => GetLineNamingParameters(lineIdx, regional, out prefix, out s, out suffix, out nonPrefix, out zeros, out invertPrefixSuffix, out _);

        public static TransportSystemDefinition GetLineNamingParameters(ushort lineIdx, bool regional, out NamingMode prefix, out Separator s, out NamingMode suffix, out NamingMode nonPrefix, out bool zeros, out bool invertPrefixSuffix, out string icon)
        {
            if (lineIdx == 0)
            {
                suffix = default;
                s = default;
                prefix = default;
                nonPrefix = default;
                zeros = false;
                invertPrefixSuffix = false;
                icon = "";
                return null;
            }
            var tsd = TransportSystemDefinition.GetDefinitionForLine(lineIdx, regional);
            if (tsd != default && !regional)
            {
                GetNamingRulesFromTSD(out prefix, out s, out suffix, out nonPrefix, out zeros, out invertPrefixSuffix, tsd);
            }
            else
            {
                suffix = default;
                s = default;
                prefix = default;
                nonPrefix = default;
                zeros = false;
                invertPrefixSuffix = false;
            }
            icon = GetIconForLine(lineIdx, regional);
            return tsd;
        }

        public static bool IsLineNumberAlredyInUse(int numLinha, TransportSystemDefinition tsdOr, int exclude)
        {
            numLinha &= 0xFFFF;
            if (numLinha == 0)
            {
                return true;
            }

            for (ushort i = 1; i < Singleton<TransportManager>.instance.m_lines.m_buffer.Length; i++)
            {
                if ((Singleton<TransportManager>.instance.m_lines.m_buffer[i].m_flags & TransportLine.Flags.Complete) == TransportLine.Flags.None)
                {
                    continue;
                }
                ushort lnum = Singleton<TransportManager>.instance.m_lines.m_buffer[i].m_lineNumber;
                var tsd = TransportSystemDefinition.GetDefinitionForLine(i, false);
                if (tsd != default && i != exclude && tsd == tsdOr && lnum == numLinha)
                {
                    return true;
                }
            }
            return false;
        }
        
        public static void GetNamingRulesFromTSD(out NamingMode prefix, out Separator s, out NamingMode suffix, out NamingMode nonPrefix, out bool zeros, out bool invertPrefixSuffix, TransportSystemDefinition tsd)

        {
            if (tsd == TransportSystemDefinition.EVAC_BUS)
            {
                suffix = NamingMode.Number;
                s = Separator.Hyphen;
                prefix = NamingMode.Roman;
                nonPrefix = NamingMode.Number;
                zeros = false;
                invertPrefixSuffix = false;
            }
            else
            {
                var config = tsd.GetConfig();
                suffix = config.Suffix;
                s = config.Separator;
                prefix = config.Prefix;
                nonPrefix = config.NonPrefixedNaming;
                zeros = config.UseLeadingZeros;
                invertPrefixSuffix = config.InvertPrefixSuffix;
            }
        }

        public static string GetIconForLine(ushort lineIdx, bool regional, bool noBorder = true) => regional
                ? ResourceLoader.GetDefaultSpriteNameFor(TLMController.Instance.BuildingLines[lineIdx]?.LineDataObject?.LineBgSprite ?? TransportSystemDefinition.GetDefinitionForLine(lineIdx, regional)?.DefaultIcon ?? Commons.UI.SpriteNames.LineIconSpriteNames.NULL, noBorder)
                : ResourceLoader.GetDefaultSpriteNameFor(TLMPrefixesUtils.GetLineIcon(TransportManager.instance.m_lines.m_buffer[lineIdx].m_lineNumber, TransportSystemDefinition.GetDefinitionForLine(lineIdx, regional)), noBorder);

        public static Color GetLineColor(ushort lineIdx, bool regional) => regional
                ? TLMController.Instance.BuildingLines[lineIdx]?.LineDataObject?.LineColor ?? Color.clear
                : TransportManager.instance.GetLineColor(lineIdx);

        public static bool GetNearLines(Vector3 pos, float maxDistance, ref List<ushort> linesFound)
        {
            float extendedMaxDistance = maxDistance * 1.3f;
            int num = Mathf.Max((int)(((pos.x - extendedMaxDistance) / 64f) + 135f), 0);
            int num2 = Mathf.Max((int)(((pos.z - extendedMaxDistance) / 64f) + 135f), 0);
            int num3 = Mathf.Min((int)(((pos.x + extendedMaxDistance) / 64f) + 135f), 269);
            int num4 = Mathf.Min((int)(((pos.z + extendedMaxDistance) / 64f) + 135f), 269);
            bool noneFound = true;
            NetManager nm = Singleton<NetManager>.instance;
            TransportManager tm = Singleton<TransportManager>.instance;
            for (int i = num2; i <= num4; i++)
            {
                for (int j = num; j <= num3; j++)
                {
                    ushort num6 = nm.m_nodeGrid[(i * 270) + j];
                    int num7 = 0;
                    while (num6 != 0)
                    {
                        NetInfo info = nm.m_nodes.m_buffer[num6].Info;
                        if ((info.m_class.m_service == ItemClass.Service.PublicTransport))
                        {
                            ushort transportLine = nm.m_nodes.m_buffer[num6].m_transportLine;
                            var tsd = TransportSystemDefinition.GetDefinitionForLine(transportLine == 0 ? num6 : transportLine, transportLine == 0);
                            if (transportLine != 0 && tsd != default && tsd.GetConfig().ShowInLinearMap)
                            {
                                TransportInfo info2 = tm.m_lines.m_buffer[transportLine].Info;
                                if (!linesFound.Contains(transportLine) && (tm.m_lines.m_buffer[transportLine].m_flags & TransportLine.Flags.Temporary) == TransportLine.Flags.None)
                                {
                                    float num8 = Vector3.SqrMagnitude(pos - nm.m_nodes.m_buffer[num6].m_position);
                                    if (num8 < maxDistance * maxDistance || (info2.m_transportType == TransportInfo.TransportType.Ship && num8 < extendedMaxDistance * extendedMaxDistance))
                                    {
                                        linesFound.Add(transportLine);
                                        GetNearLines(nm.m_nodes.m_buffer[num6].m_position, maxDistance, ref linesFound);
                                        noneFound = false;
                                    }
                                }
                            }
                        }

                        num6 = nm.m_nodes.m_buffer[num6].m_nextGridNode;
                        if (++num7 >= 32768)
                        {
                            CODebugBase<LogChannel>.Error(LogChannel.Core, "Invalid list detected!\n" + Environment.StackTrace);
                            break;
                        }
                    }
                }
            }
            return noneFound;
        }

        public static bool GetNearStopPoints(Vector3 pos, float maxDistance, ref Dictionary<ushort, Vector3> stopsFound, ItemClass.SubService[] subservicesAllowed = null, int maxDepht = 4, int depth = 0)
        {
            if (depth >= maxDepht)
            {
                return false;
            }

            subservicesAllowed ??= [ItemClass.SubService.PublicTransportTrain, ItemClass.SubService.PublicTransportMetro];
            int num = Mathf.Max((int)(((pos.x - maxDistance) / 64f) + 135f), 0);
            int num2 = Mathf.Max((int)(((pos.z - maxDistance) / 64f) + 135f), 0);
            int num3 = Mathf.Min((int)(((pos.x + maxDistance) / 64f) + 135f), 269);
            int num4 = Mathf.Min((int)(((pos.z + maxDistance) / 64f) + 135f), 269);
            bool noneFound = true;
            NetManager nm = Singleton<NetManager>.instance;
            for (int i = num2; i <= num4; i++)
            {
                for (int j = num; j <= num3; j++)
                {
                    ushort stopId = nm.m_nodeGrid[(i * 270) + j];
                    int num7 = 0;
                    while (stopId != 0)
                    {
                        NetInfo info = nm.m_nodes.m_buffer[stopId].Info;

                        if ((info.m_class.m_service == ItemClass.Service.PublicTransport) && subservicesAllowed.Contains(info.m_class.m_subService))
                        {
                            ushort transportLine = nm.m_nodes.m_buffer[stopId].m_transportLine;
                            if (transportLine != 0)
                            {
                                if (!stopsFound.Keys.Contains(stopId))
                                {
                                    float num8 = Vector3.SqrMagnitude(pos - nm.m_nodes.m_buffer[stopId].m_position);
                                    if (num8 < maxDistance * maxDistance)
                                    {
                                        stopsFound[stopId] = nm.m_nodes.m_buffer[stopId].m_position;
                                        GetNearStopPoints(nm.m_nodes.m_buffer[stopId].m_position, maxDistance, ref stopsFound, subservicesAllowed, maxDepht, depth + 1);
                                        noneFound = false;
                                    }
                                }
                            }
                        }

                        stopId = nm.m_nodes.m_buffer[stopId].m_nextGridNode;
                        if (++num7 >= 32768)
                        {
                            CODebugBase<LogChannel>.Error(LogChannel.Core, "Invalid list detected!\n" + Environment.StackTrace);
                            break;
                        }
                    }
                }
            }
            return noneFound;
        }

        public static Dictionary<string, Tuple<ushort, bool>> SortLines(List<Tuple<ushort, bool>> intersections)
        {
            var otherLinesIntersections = new Dictionary<string, Tuple<ushort, bool>>();
            foreach (var s in intersections)
            {
                var sortString = GetLineSortString(s.First, s.Second);
                if (sortString != null)
                {
                    otherLinesIntersections.Add(sortString, s);
                }
            }
            return otherLinesIntersections;
        }

        public static string GetLineSortString(ushort s, bool regional)
        {
            var tsd = s == 0 ? default : TransportSystemDefinition.GetDefinitionForLine(s, regional);
            if (tsd == default)
            {
                return null;
            }
            string transportTypeLetter =
              tsd == TransportSystemDefinition.PLANE ? "A"
            : tsd == TransportSystemDefinition.SHIP ? "B"
            : tsd == TransportSystemDefinition.BLIMP ? "C"
            : tsd == TransportSystemDefinition.HELICOPTER ? "D"
            : tsd == TransportSystemDefinition.TRAIN ? "E"
            : tsd == TransportSystemDefinition.FERRY ? "F"
            : tsd == TransportSystemDefinition.MONORAIL ? "G"
            : tsd == TransportSystemDefinition.METRO ? "H"
            : tsd == TransportSystemDefinition.CABLE_CAR ? "I"
            : tsd == TransportSystemDefinition.TROLLEY ? "J"
            : tsd == TransportSystemDefinition.TRAM ? "K"
            : tsd == TransportSystemDefinition.BUS ? "L"
            : tsd == TransportSystemDefinition.TOUR_BUS ? "M"
            : tsd == TransportSystemDefinition.TOUR_PED ? "N"
            : "";
            return transportTypeLetter + GetLineStringId(s, regional);
        }

        public static void SetLineNumberCircleOnRef(ushort lineID, bool regionalLine, UITextComponent reference, float ratio = 1f)
        {
            GetLineNumberCircleOnRefParams(lineID, regionalLine, ratio, out string text, out Color textColor, out float textScale, out Vector3 relativePosition);
            reference.text = text;
            reference.textScale = textScale;
            reference.relativePosition = relativePosition;
            reference.textColor = textColor;
            reference.useOutline = true;
            reference.outlineColor = Color.black;
        }

        public static string[] GetAllStopsFromLine(ushort lineID, bool fromBuilding)
        {
            if (lineID > 0 || fromBuilding)
            {
                int stopsCount;
                ItemClass.SubService ss;
                Func<int, ushort> getStop;
                if (fromBuilding)
                {
                    var cacheInfo = TransportLinesManagerMod.Controller.BuildingLines[lineID];
                    stopsCount = cacheInfo.CountStops();
                    ss = cacheInfo.Info.m_class.m_subService;
                    getStop = cacheInfo.GetStop;
                }
                else
                {
                    ref TransportLine t = ref TransportManager.instance.m_lines.m_buffer[lineID];
                    stopsCount = t.CountStops(lineID);
                    ss = TransportSystemDefinition.GetDefinitionForLine(lineID, fromBuilding).SubService;
                    getStop = t.GetStop;
                }
                string[] result = new string[stopsCount];
                for (int i = 0; i < stopsCount; i++)
                {
                    ushort stationId = getStop(i);
                    result[i] = TLMStationUtils.GetFullStationName(stationId, lineID, ss, fromBuilding);
                }
                return result;
            }
            return null;
        }

        public static void SetLineColor(MonoBehaviour parent, ushort lineId, Color color) => parent.StartCoroutine(ChangeColorCoroutine(parent, lineId, color));

        public static IEnumerator RunColorChange(MonoBehaviour comp, ushort id, Color targetColor)
        {
            if (Singleton<SimulationManager>.exists)
            {
                AsyncTask<bool> task = Singleton<SimulationManager>.instance.AddAction(Singleton<TransportManager>.instance.SetLineColor(id, targetColor));
                yield return task.WaitTaskCompleted(comp);
                if (id > 0 && UVMPublicTransportWorldInfoPanel.GetLineID(out ushort lineId, out bool fromBuilding) && lineId == id && !fromBuilding)
                {
                    UVMPublicTransportWorldInfoPanel.ForceReload();
                }
            }
        }

        public static AsyncTask<bool> SetLineName(ushort lineIdx, string name) => Singleton<SimulationManager>.instance.AddAction(TransportManager.instance.SetLineName(lineIdx, name));

        public static bool IsRoadLine(ushort lineId, bool regional) => regional
            ? NetManager.instance.m_nodes.m_buffer[lineId].Info.m_netAI is TransportLineAI { m_vehicleType: VehicleInfo.VehicleType.Car }
            : m_roadTransportTypes.Contains(TransportManager.instance.m_lines.m_buffer[lineId].Info.m_transportType);

        public static string CalculateAutoName(ushort lineIdx, bool regionalLine, out List<DestinationPoco> stationDestinations)
        {
            stationDestinations = [];

            ushort startStop;
            ushort nextStop;
            bool allowPrefixInStations;
            bool allowTerminals;
            ItemClass.SubService subservice;

            if (!regionalLine)
            {
                ref TransportLine tl = ref Singleton<TransportManager>.instance.m_lines.m_buffer[lineIdx];
                if ((tl.m_flags & TransportLine.Flags.Complete) == TransportLine.Flags.None)
                {
                    return null;
                }
                startStop = tl.m_stops;
                nextStop = tl.m_stops;
                allowPrefixInStations = m_roadTransportTypes.Contains(tl.Info.m_transportType);
                allowTerminals = TransportSystemDefinition.FromLineId(lineIdx, regionalLine).CanHaveTerminals();
                subservice = tl.Info.m_class.m_subService;
            }
            else
            {
                var tl = TransportLinesManagerMod.Controller.BuildingLines[lineIdx];
                startStop = tl.SrcStop;
                nextStop = tl.SrcStop;
                allowPrefixInStations = m_roadTransportTypes.Contains(tl.Info.m_transportType);
                allowTerminals = TransportSystemDefinition.FromLineId(lineIdx, regionalLine)?.CanHaveTerminals() ?? false;
                subservice = tl.Info.m_class.m_subService;
            }

            var stations = new List<Tuple<NamingType, string, ushort, bool>>();
            do
            {
                ref NetNode stopNode = ref NetManager.instance.m_nodes.m_buffer[nextStop];
                string stationName = TLMStationUtils.GetStationName(nextStop, lineIdx, subservice, out ItemClass.Service serviceFound, out ItemClass.SubService subserviceFound, out string prefixFound, out ushort buildingId, out NamingType namingType, regionalLine, excludeCargo: true, useRestrictionForAreas: true, useRoadMainNameOnAddress: true);
                var tuple = Tuple.New(namingType, allowPrefixInStations ? $"{prefixFound?.Trim()} {stationName?.Trim()}".Trim() : stationName.Trim(), nextStop, allowTerminals && (TLMStopDataContainer.Instance.SafeGet(nextStop).IsTerminal || nextStop == startStop));
                stations.Add(tuple);
                nextStop = TransportLine.GetNextStop(nextStop);
            } while (nextStop != startStop && nextStop != 0);
            string prefix = "";
            if (TLMBaseConfigXML.Instance.AddLineCodeInAutoname)
            {
                prefix = $"[{GetLineStringId(lineIdx, regionalLine)}] ";
            }
            var hasAnyTerminals = allowTerminals && stations.Where(x => x.Fourth).Count() > 1;
            if (hasAnyTerminals)
            {
                stations = [.. stations.Select((x) => x.Fourth ? Tuple.New(NamingType.TERMINAL, x.Second, x.Third, x.Fourth) : x)];
                stationDestinations = [.. stations.Where(x => x.Fourth).Select(x => new DestinationPoco { stopId = x.Third, stopName = x.Second })];
            }
            LogUtils.DoLog($"stations => [{string.Join(" ; ", [.. stations.Select(x => $"{x.First}|{x.Second}")])}]");
            string startStationStr, endStationStr;
            if (stations.Count % 2 == 0 && stations.Count > 2)
            {
                LogUtils.DoLog($"Try Simmetric");
                int middle = -1;
                for (int i = 1; i <= stations.Count / 2; i++)
                {
                    if (stations[i - 1].First == stations[i + 1].First && stations[i - 1].Second == stations[i + 1].Second)
                    {
                        middle = i;
                        break;
                    }
                }
                LogUtils.DoLog($"middle => {middle}");
                if (middle != -1)
                {
                    bool simmetric = true;
                    middle += stations.Count;
                    for (int i = 1; i < stations.Count / 2; i++)
                    {
                        Tuple<NamingType, string> A = stations[(middle + i) % stations.Count];
                        Tuple<NamingType, string> B = stations[(middle - i) % stations.Count];
                        if (A.First != B.First || A.Second != B.Second)
                        {
                            simmetric = false;
                            break;
                        }
                    }
                    if (simmetric)
                    {
                        startStationStr = stations[middle % stations.Count].Second;
                        endStationStr = stations[(middle + (stations.Count / 2)) % stations.Count].Second;
                        if (!hasAnyTerminals)
                        {
                            stationDestinations.Add(new DestinationPoco { stopId = stations[middle % stations.Count].Third, stopName = startStationStr });
                            stationDestinations.Add(new DestinationPoco { stopId = stations[(middle + (stations.Count / 2)) % stations.Count].Third, stopName = endStationStr });
                        }


                        if (startStationStr == endStationStr)
                        {
                            startStationStr = (TLMBaseConfigXML.Instance.CircularIfSingleDistrictLine ? "Circular " : "") + startStationStr;
                            endStationStr = startStationStr;
                            return $"{prefix}{startStationStr}";
                        }
                        else
                        {
                            return $"{prefix}{startStationStr} - {endStationStr}";
                        }
                    }
                }
            }
            var idxStations = stations.Select((x, y) => Tuple.New(y, x.First, x.Second, x.Third)).OrderBy(x => x.Second.GetNamePrecedenceRate()).ToList();

            int targetStart = 0;
            int mostRelevantEndIdx = -1;
            int j = 0;
            int maxDistanceEnd = (int)((idxStations.Count / 8f) + 0.5f);
            LogUtils.DoLog("idxStations");
            do
            {
                Tuple<int, NamingType, string> peerCandidate = idxStations.Where(x => x.Third != idxStations[j].Third && Math.Abs((x.First < idxStations[j].First ? x.First + idxStations.Count : x.First) - (idxStations.Count / 2) - idxStations[j].First) <= maxDistanceEnd).OrderBy(x => x.Second.GetNamePrecedenceRate()).FirstOrDefault();
                if (peerCandidate != null && (mostRelevantEndIdx == -1 || stations[mostRelevantEndIdx].First.GetNamePrecedenceRate() > peerCandidate.Second.GetNamePrecedenceRate()))
                {
                    targetStart = j;
                    mostRelevantEndIdx = peerCandidate.First;
                }
                j++;
            } while (j < idxStations.Count && idxStations[j].Second.GetNamePrecedenceRate() == idxStations[0].Second.GetNamePrecedenceRate());

            if (mostRelevantEndIdx >= 0)
            {
                startStationStr = idxStations[targetStart].Third;
                endStationStr = stations[mostRelevantEndIdx].Second;
                if (!hasAnyTerminals)
                {
                    stationDestinations.Add(new DestinationPoco { stopId = idxStations[targetStart].Fourth, stopName = startStationStr });
                    stationDestinations.Add(new DestinationPoco { stopId = stations[mostRelevantEndIdx].Third, stopName = endStationStr });
                }
                if (startStationStr == endStationStr)
                {
                    startStationStr = (TLMBaseConfigXML.Instance.CircularIfSingleDistrictLine ? "Circular " : "") + startStationStr;
                    endStationStr = startStationStr;
                    return $"{prefix}{startStationStr}";
                }
                else
                {
                    return $"{prefix}{startStationStr} - {endStationStr}";
                }
            }
            else
            {
                startStationStr = (TLMBaseConfigXML.Instance.CircularIfSingleDistrictLine ? "Circular " : "") + idxStations[0].Third;
                if (!hasAnyTerminals)
                {
                    stationDestinations.Add(new DestinationPoco { stopId = idxStations[0].Fourth, stopName = startStationStr });
                }
                return prefix + startStationStr;
            }

        }

        public static Tuple<string, Color, string> GetIconStringParameters(ushort lineId, bool regionalLine) => Tuple.New(GetIconForLine(lineId, regionalLine), GetLineColor(lineId, regionalLine), GetLineStringId(lineId, regionalLine));

        public static int ProjectTargetVehicleCount(TransportInfo info, float lineLength, float budget) => Mathf.CeilToInt(budget * lineLength / info.m_defaultVehicleDistance);
        
        public static float CalculateBudgetForEachVehicle(TransportInfo info, float lineLength) => info.m_defaultVehicleDistance / lineLength;

        public static Tuple<TicketPriceEntryXml, int> GetTicketPriceForLine(TransportSystemDefinition tsd, ushort lineId, ProfileTarget profileTarget) => GetTicketPriceForLine(tsd, lineId, profileTarget, ReferenceTimer);

        public static Tuple<TicketPriceEntryXml, int> GetTicketPriceForLine(TransportSystemDefinition tsd, ushort lineId, ProfileTarget profileTarget, float hour)
        {
            IBasicExtension ext = GetEffectiveExtensionForLine(lineId, tsd);
            TimeableList<TicketPriceEntryXml> ticketPriceConfig = ext.GetActiveTicketPriceEntries(lineId);
            
            int defaultPrice = tsd.GetConfig().DefaultTicketPrice;
            uint price = defaultPrice >= 0 ? (uint)defaultPrice : GetDefaultTicketPrice(lineId);

            if (ticketPriceConfig.Count == 0)
            {
                ext.SetActiveTicketPriceForLine(lineId, price, 0);
            }
           
            return ext.GetTicketPriceForHourForLine(lineId, hour, profileTarget);
        }

        public static uint GetDefaultTicketPrice(uint lineId = 0)
        {
            var tsd = TransportSystemDefinition.FromLineId((ushort)lineId, false);
            return tsd.SubService switch
            {
                ItemClass.SubService.PublicTransportBus => 100,
                ItemClass.SubService.PublicTransportMetro => 200,
                ItemClass.SubService.PublicTransportTrain => 200,
                ItemClass.SubService.PublicTransportMonorail => 200,
                ItemClass.SubService.PublicTransportCableCar => 120,
                ItemClass.SubService.PublicTransportTram => 800,
                ItemClass.SubService.PublicTransportTaxi => 1000,

                ItemClass.SubService.PublicTransportPlane =>
                    tsd.VehicleType == VehicleInfo.VehicleType.Blimp ? 115u : 1000u,

                ItemClass.SubService.PublicTransportShip =>
                    tsd.VehicleType == VehicleInfo.VehicleType.Ferry ? 100u : 500u,

                ItemClass.SubService.PublicTransportTours =>
                    tsd.VehicleType == VehicleInfo.VehicleType.Car ? 3000u : 0u,

                _ => 100
            };
        }

        public static int GetRuntimeUsedCount(ushort lineId, int slotIndex, string assetName)
        {
            if (lineId == 0 || slotIndex < 0 || string.IsNullOrEmpty(assetName))
            {
                return 0;
            }

            if (!m_runtimeUsedCountByLine.TryGetValue(lineId, out var lineSlots))
            {
                return 0;
            }

            if (!lineSlots.TryGetValue(slotIndex, out var slotAssets))
            {
                return 0;
            }

            return slotAssets.TryGetValue(assetName, out int usedCount) ? usedCount : 0;
        }

        public static void SetRuntimeUsedCount(ushort lineId, int slotIndex, string assetName, int value)
        {
            if (lineId == 0 || slotIndex < 0 || string.IsNullOrEmpty(assetName))
            {
                return;
            }

            var slotAssets = EnsureRuntimeUsedCountSlot(lineId, slotIndex);
            slotAssets[assetName] = Mathf.Max(0, value);
        }

        public static void ChangeRuntimeUsedCount(ushort lineId, int slotIndex, string assetName, int delta)
        {
            if (lineId == 0 || slotIndex < 0 || string.IsNullOrEmpty(assetName) || delta == 0)
            {
                return;
            }

            var slotAssets = EnsureRuntimeUsedCountSlot(lineId, slotIndex);
            slotAssets.TryGetValue(assetName, out int currentValue);
            slotAssets[assetName] = Mathf.Max(0, currentValue + delta);
        }

        public static void ClearRuntimeUsedCountForSlot(ushort lineId, int slotIndex)
        {
            if (lineId == 0 || slotIndex < 0)
            {
                return;
            }

            if (m_runtimeUsedCountByLine.TryGetValue(lineId, out var lineSlots))
            {
                lineSlots.Remove(slotIndex);
                if (lineSlots.Count == 0)
                {
                    m_runtimeUsedCountByLine.Remove(lineId);
                }
            }
        }

        public static void ClearRuntimeUsedCountForLine(ushort lineId)
        {
            if (lineId == 0)
            {
                return;
            }

            m_runtimeUsedCountByLine.Remove(lineId);
            m_lastUsedCountSlotByLine.Remove(lineId);
            m_dirtyUsedCountSlotByLine.Remove(lineId);
        }

        public static void EnsureUsedCountSlotSynchronized(ushort lineId, int currentSlot)
        {
            if (lineId == 0 || currentSlot < 0)
            {
                return;
            }

            bool slotChanged = !m_lastUsedCountSlotByLine.TryGetValue(lineId, out int lastSlot) || lastSlot != currentSlot;

            bool isDirty = m_dirtyUsedCountSlotByLine.TryGetValue(lineId, out int dirtySlot) && dirtySlot == currentSlot;

            if (!slotChanged && !isDirty)
            {
                return;
            }

            RebuildUsedCountForCurrentSlot(lineId, currentSlot);

            m_lastUsedCountSlotByLine[lineId] = currentSlot;

            if (isDirty)
            {
                m_dirtyUsedCountSlotByLine.Remove(lineId); 
            }
        }

        public static void NotifyAssetUsedCountChanged(ushort lineId, int slotIndex)
        {
            EventAssetUsedCountChanged?.Invoke(lineId, slotIndex);
        }

        public static void MarkUsedCountSlotDirty(ushort lineId, int slotIndex)
        {
            if (lineId == 0 || slotIndex < 0) return;

            m_dirtyUsedCountSlotByLine[lineId] = slotIndex;
            EventAssetUsedCountChanged?.Invoke(lineId, slotIndex);
        }

        private static Dictionary<string, int> EnsureRuntimeUsedCountSlot(ushort lineId, int slotIndex)
        {
            if (!m_runtimeUsedCountByLine.TryGetValue(lineId, out var lineSlots))
            {
                lineSlots = [];
                m_runtimeUsedCountByLine[lineId] = lineSlots;
            }

            if (!lineSlots.TryGetValue(slotIndex, out var slotAssets))
            {
                slotAssets = [];
                lineSlots[slotIndex] = slotAssets;
            }

            return slotAssets;
        }

        private static IEnumerator ChangeColorCoroutine(MonoBehaviour comp, ushort id, Color newColor)
        {
            colorChangeTarget[id] = newColor;
            if (colorChangeCooldown > 0)
            {
                yield break;
            }
            colorChangeCooldown = 3;
            var targetColor = colorChangeTarget[id];
            do
            {
                colorChangeCooldown--;
                yield return 0;
                if (targetColor != colorChangeTarget[id])
                {
                    colorChangeCooldown = 3;
                    targetColor = colorChangeTarget[id];
                }
            } while (colorChangeCooldown > 0);

            yield return RunColorChange(comp, id, targetColor);
            yield break;
        }

        private static void RebuildUsedCountForCurrentSlot(ushort lineId, int slotIndex)
        {
            if (lineId == 0 || slotIndex < 0)
            {
                return;
            }

            List<TransportAsset> assetTransportList = GetEffectiveExtensionForLine(lineId).GetAssetTransportListForLine(lineId);
            if (assetTransportList == null || assetTransportList.Count == 0)
            {
                ClearRuntimeUsedCountForSlot(lineId, slotIndex);
                NotifyAssetUsedCountChanged(lineId, slotIndex);
                return;
            }

            var tm = TransportManager.instance;
            var vm = VehicleManager.instance;
            ref TransportLine tl = ref tm.m_lines.m_buffer[lineId];

            Dictionary<string, int> vehicleCountPerAsset = [];

            ushort vehicleId = tl.m_vehicles;
            int safety = 0;

            while (vehicleId != 0)
            {
                ref Vehicle vehicle = ref vm.m_vehicles.m_buffer[vehicleId];

                VehicleInfo info = vehicle.Info;
                if (info != null && !string.IsNullOrEmpty(info.name))
                {
                    vehicleCountPerAsset.TryGetValue(info.name, out int count);
                    vehicleCountPerAsset[info.name] = count + 1;
                }

                vehicleId = vehicle.m_nextLineVehicle;

                if (++safety >= vm.m_vehicles.m_size)
                {
                    LogUtils.DoErrorLog("Invalid line vehicle list while rebuilding used counts for line {0}.", lineId);
                    break;
                }
            }

            int countedVehicles = vehicleCountPerAsset.Values.Sum();

            int gameVehicleCount = tl.CountVehicles(lineId);

            string models_list_str = "";
            string space = ", ";
            int j = 0;

            foreach(var item in vehicleCountPerAsset)
            {
                if(j == vehicleCountPerAsset.Count - 1)
                {
                    space = "";
                }

                models_list_str += item.Key + "=" + item.Value.ToString() + space;
                j++;
            }

            LogUtils.DoLog("Used-count rebuild: line=" + lineId + ", slot=" + slotIndex + ", game=" + gameVehicleCount + ", counted=" + countedVehicles + ", models=" + models_list_str);

            var slotAssets = EnsureRuntimeUsedCountSlot(lineId, slotIndex);
            slotAssets.Clear();

            for (int i = 0; i < assetTransportList.Count; i++)
            {
                TransportAsset asset = assetTransportList[i];
                slotAssets[asset.name] = vehicleCountPerAsset.TryGetValue(asset.name, out int used) ? used : 0;
            }

            NotifyAssetUsedCountChanged(lineId, slotIndex);
        }

        private static IEnumerator MakePassengersBored(ushort transportLine, uint simulationFrameStart)
        {
            int citizensCount = 0;
            do
            {
                do
                {
                    yield return 0;
                } while (SimulationManager.instance.m_referenceFrameIndex - simulationFrameStart < 5);
                if (!TLMTransportLineExtension.Instance.SafeGet(transportLine).IsZeroed)
                {
                    yield break;
                }
                ushort firstStop = Singleton<TransportManager>.instance.m_lines.m_buffer[transportLine].m_stops;
                ushort stop = firstStop;
                citizensCount = 0;
                int stopCounter = 0;
                // An incomplete line is not a loop: its last stop has no next stop (0),
                // so stop at 0 instead of waiting to get back to the first stop.
                while (stop != 0)
                {
                    var citizensToBored = new List<ushort>();
                    DoWithEachPassengerWaiting(stop, (citizenId) => citizensToBored.Add(citizenId));
                    foreach (var citizenId in citizensToBored)
                    {
                        CitizenManager.instance.m_instances.m_buffer[citizenId].m_waitCounter = byte.MaxValue;
                    }
                    citizensCount += citizensToBored.Count;
                    stop = TransportLine.GetNextStop(stop);
                    if (stop == firstStop || ++stopCounter >= 32768)
                    {
                        break;
                    }
                }
                simulationFrameStart = SimulationManager.instance.m_referenceFrameIndex;
            } while (citizensCount > 0 || !TLMTransportLineExtension.Instance.SafeGet(transportLine).IsZeroed);
        }

        private static void GetLineNumberCircleOnRefParams(ushort lineID, bool regionalLine, float ratio, out string text, out Color textColor, out float textScale, out Vector3 relativePosition)
        {
            if (lineID == 0)
            {
                text = "";
                textColor = default;
                textScale = 0;
                relativePosition = default;
                return;
            }
            text = GetLineStringId(lineID, regionalLine).Trim();
            string[] textParts = text.Split(['\n']);
            int lenght = textParts.Max(x => x.Length);
            if (lenght >= 9 && textParts.Length == 1)
            {
                text = text.Replace("·", "\n").Replace(".", "\n").Replace("-", "\n").Replace("/", "\n").Replace(" ", "\n");
                textParts = text.Split(['\n']);
                lenght = textParts.Max(x => x.Length);
            }
            if (lenght >= 8)
            {
                textScale = 0.4f * ratio;
                relativePosition = new Vector3(0f, 0.125f);
            }
            else if (lenght >= 6)
            {
                textScale = 0.666f * ratio;
                relativePosition = new Vector3(0f, 0.5f);
            }
            else if (lenght >= 4)
            {
                textScale = 1f * ratio;
                relativePosition = new Vector3(0f, 1f);
            }
            else if (lenght == 3 || textParts.Length > 1)
            {
                textScale = 1.25f * ratio;
                relativePosition = new Vector3(0f, 1.5f);
            }
            else if (lenght == 2)
            {
                textScale = 1.75f * ratio;
                relativePosition = new Vector3(-0.5f, 0.5f);
            }
            else
            {
                textScale = 2.3f * ratio;
                relativePosition = new Vector3(-0.5f, 0f);
            }
            textColor = TLMTransportLineExtension.Instance.IsUsingCustomConfig(lineID) ? Color.yellow : Color.white;
        }
    }

}
