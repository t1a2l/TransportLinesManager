using ColossalFramework;
using Commons.Utils;
using TransportLinesManager.Data.Tsd;
using TransportLinesManager.Data.Extensions;
using TransportLinesManager.Interfaces;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using TransportLinesManager.Data.DataContainers;

namespace TransportLinesManager.Utils
{
    public class TLMVehicleUtils
    {

        private static int GetTotalUnitGroups(uint unitID)
        {
            int num = 0;
            while (unitID != 0u)
            {
                CitizenUnit citizenUnit = Singleton<CitizenManager>.instance.m_units.m_buffer[(int)((UIntPtr)unitID)];
                unitID = citizenUnit.m_nextUnit;
                num++;
            }
            return num;
        }

        public static IEnumerator UpdateCapacityUnitsFromTSD()
        {
            int count = 0;
            Array16<Vehicle> vehicles = Singleton<VehicleManager>.instance.m_vehicles;
            int i = 0;
            TransportSystemDefinition tsd;
            ITLMTransportTypeExtension ext;
            while (i < (long)((ulong)vehicles.m_size))
            {
                if ((vehicles.m_buffer[i].m_flags & Vehicle.Flags.Spawned) == Vehicle.Flags.Spawned && (tsd = TransportSystemDefinition.From(vehicles.m_buffer[i].Info)) != default && (ext = tsd.GetTransportExtension()).IsCustomCapacity(vehicles.m_buffer[i].Info.name))
                {
                    int capacity = ext.GetCustomCapacity(vehicles.m_buffer[i].Info.name);
                    if (capacity != -1)
                    {
                        CitizenUnit[] units = Singleton<CitizenManager>.instance.m_units.m_buffer;
                        uint unit = vehicles.m_buffer[i].m_citizenUnits;
                        int currentUnitCount = GetTotalUnitGroups(unit);
                        int newUnitCount = Mathf.CeilToInt(capacity / 5f);
                        if (newUnitCount < currentUnitCount)
                        {
                            uint j = unit;
                            for (int k = 1; k < newUnitCount; k++)
                            {
                                j = units[(int)((UIntPtr)j)].m_nextUnit;
                            }
                            Singleton<CitizenManager>.instance.ReleaseUnits(units[(int)((UIntPtr)j)].m_nextUnit);
                            units[(int)((UIntPtr)j)].m_nextUnit = 0u;
                            count++;
                        }
                        else if (newUnitCount > currentUnitCount)
                        {
                            uint l = unit;
                            while (units[(int)((UIntPtr)l)].m_nextUnit != 0u)
                            {
                                l = units[(int)((UIntPtr)l)].m_nextUnit;
                            }
                            int newCapacity = capacity - currentUnitCount * 5;
                            if (!Singleton<CitizenManager>.instance.CreateUnits(out units[l].m_nextUnit, ref Singleton<SimulationManager>.instance.m_randomizer, 0, (ushort)i, 0, 0, 0, newCapacity, 0))
                            {
                                LogUtils.DoErrorLog("FAILED CREATING UNITS!!!!");
                            }
                            count++;
                        }
                    }
                }
                if (i % 256 == 255)
                {
                    yield return i % 256;
                }
                i++;
            }
            yield break;
        }

        internal static ushort GetVehicleLine(ushort vehicleId, out bool regional)
        {
            ref Vehicle[] buffer7 = ref VehicleManager.instance.m_vehicles.m_buffer;
            ref Vehicle veh = ref buffer7[buffer7[vehicleId].GetFirstVehicle(vehicleId)];
            if (veh.m_transportLine != 0)
            {
                regional = false;
                return veh.m_transportLine;
            }
            else if (TransportSystemDefinition.From(veh.Info)?.LevelIntercity != null)
            {
                regional = veh.m_custom != 0;
                return veh.m_custom;
            }
            else
            {
                regional = false;
                return 0;
            }
        }

        public static void RemoveAllUnwantedVehicles()
        {
            for (ushort lineId = 1; lineId < Singleton<TransportManager>.instance.m_lines.m_size; lineId++)
            {
                RemoveUnwantedVehicles(lineId);
            }
        }

        // Safe to call from the UI thread: the removal runs on the simulation thread.
        public static void QueueRemoveUnwantedVehicles(ushort lineId)
        {
            if (lineId == 0)
            {
                return;
            }
            Singleton<SimulationManager>.instance.AddAction(() => RemoveUnwantedVehicles(lineId));
        }

        public static void QueueRemoveAllUnwantedVehicles() => Singleton<SimulationManager>.instance.AddAction(RemoveAllUnwantedVehicles);

        public static void RemoveUnwantedVehicles(ushort lineId)
        {
            VehicleManager vm = Singleton<VehicleManager>.instance;
            if ((Singleton<TransportManager>.instance.m_lines.m_buffer[lineId].m_flags & TransportLine.Flags.Created) == TransportLine.Flags.None)
            {
                return;
            }

            IBasicExtension extension = TLMLineUtils.GetEffectiveExtensionForLine(lineId);
            ref TransportLine tl = ref Singleton<TransportManager>.instance.m_lines.m_buffer[lineId];
            List<TransportAsset> modelList = extension.GetAssetTransportListForLine(lineId);

            if (TransportLinesManagerMod.DebugMode)
            {
                LogUtils.DoLog("removeAllUnwantedVehicles: models found: {0}", modelList == null ? "?!?" : modelList.Count.ToString());
            }

            if (modelList == null || modelList.Count == 0)
            {
                return;
            }

            var vehiclesToRemove = new Dictionary<ushort, VehicleInfo>();
            for (int i = 0; i < tl.CountVehicles(lineId); i++)
            {
                ushort vehicle = tl.GetVehicle(i);
                if (vehicle != 0)
                {
                    VehicleInfo info2 = vm.m_vehicles.m_buffer[vehicle].Info;
                    if (info2 != null && !modelList.Any(item => item.name == info2.name))
                    {
                        vehiclesToRemove[vehicle] = info2;
                    }
                }
            }
            foreach (KeyValuePair<ushort, VehicleInfo> item in vehiclesToRemove)
            {
                VehicleInfo info = null;
                if (item.Value.m_vehicleAI is BusAI && !TLMBaseConfigXML.Instance.BusLinesUseSoftDespawn)
                {
                    info = extension.GetAModel(lineId);
                }
                if (info != null)
                {
                    VehicleUtils.ReplaceVehicleModel(item.Key, info);
                    extension.EditVehicleUsedCount(lineId, info.name, "Add");
                }
                else
                {
                    DoSoftDespawn(item.Key, ref vm.m_vehicles.m_buffer[item.Key]);
                }
            }
        }

        public static void DoSoftDespawn(ushort vehicleID, ref Vehicle vehicleData)
        {
            var targetBuilding = vehicleData.m_targetBuilding;
            TransportManager.instance.m_lines.m_buffer[vehicleData.m_transportLine].RemoveVehicle(vehicleID, ref vehicleData);
            vehicleData.m_transportLine = 0;
            vehicleData.m_targetBuilding = targetBuilding;
        }
    }

}
