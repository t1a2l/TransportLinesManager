using System.Collections.Generic;
using System.Linq;
using Commons.Utils.UtilitiesClasses;
using TransportLinesManager.Data.Base;
using TransportLinesManager.Data.Base.ConfigurationContainers.OutsideConnections;
using TransportLinesManager.Data.DataContainers;
using TransportLinesManager.Data.Tsd;
using TransportLinesManager.Interfaces;
using TransportLinesManager.ModShared;
using TransportLinesManager.Utils;
using TransportLinesManager.WorldInfoPanels.Tabs;
using UnityEngine;

namespace TransportLinesManager.Data.Extensions
{
    public static class ExtensionStaticExtensionMethods
    {
        #region Weekend Profile

        public enum ProfileTarget
        {
            Weekday,
            Weekend
        }

        public static bool IsWeekendProfileActive(IWeekendProfileStorage cfg)
        {
            if (cfg is null || !TLMController.IsRealTimeEnabled)
            {
                return false;
            }

            if (!cfg.UseSeparateWeekendProfile)
            {
                return false;
            }

            return RealTimeUtils.IsWeekend();
        }

        #endregion

        #region Assets List

        public static List<TransportAsset> GetAssetTransportListForLine<T>(this T it, ushort lineId) where T : IAssetSelectorExtension => it.SafeGet(it.LineToIndex(lineId)).AssetTransportList;

        public static void SetAssetTransportListForLine<T>(this T it, ushort lineId, List<TransportAsset> list) where T : IAssetSelectorExtension => it.SafeGet(it.LineToIndex(lineId)).AssetTransportList = [.. list];

        public static List<string> GetAssetListForLine<T>(this T it, ushort lineId) where T : IAssetSelectorExtension => it.SafeGet(it.LineToIndex(lineId)).AssetList;

        public static void SetAssetListForLine<T>(this T it, ushort lineId, List<string> list) where T : IAssetSelectorExtension => it.SafeGet(it.LineToIndex(lineId)).AssetList = [.. list];

        public static void AddAssetToLine<T>(this T it, ushort lineId, string assetId, string capacity, string weight, ProfileTarget profileTarget) where T : IAssetSelectorExtension
        {
            List<TransportAsset> list = it.GetAssetTransportListForLine(lineId);
            var budgetEntries = TLMLineUtils.GetEffectiveExtensionForLine(lineId).GetBudgetsMultiplierForLine(lineId, profileTarget);
            var ext = TLMTransportLineExtension.Instance;

            bool isCustomConfig = ext.IsUsingCustomConfig(lineId);
            bool isAbsolute = isCustomConfig && ext.IsDisplayAbsoluteValues(lineId);

            if (list.Any(item => item.name == assetId))
            {
                return;
            }

            var item = new TransportAsset
            {
                name = assetId,
                capacity = int.Parse(capacity),
                count = [],
                spawn_percent = []
            };

            if (lineId != 0)
            {    
                for (int i = 0; i < budgetEntries.Count; i++)
                {
                    var count = new CountEntry
                    {
                        TotalCount = 0
                    };
                    item.count.Add(i.ToString(), count);

                    var spawnPercent = new SpawnPercentEntry
                    {
                        Value = 100
                    };
                    item.spawn_percent.Add(i.ToString(), spawnPercent);
                }
                var index = TLMAssetSelectorTab.GetBudgetSelectedIndex();
                if (index == -1)
                {
                    var hourIndex = budgetEntries.GetAtHourExact(TLMLineUtils.ReferenceTimer).Second;
                    index = hourIndex != -1 ? hourIndex : 0;
                }
                if (isAbsolute)
                {
                    var totalCount = 0;
                    for (int i = 0; i < list.Count; i++)
                    {
                        totalCount += list[i].count[index.ToString()].TotalCount;
                    }
                    var newCount = int.Parse(weight);
                    // check if the new total is more then allowed if so make it zero
                    if (totalCount + newCount > budgetEntries[index].Value)
                    {
                        newCount = 0;
                    }
                    var item_count = item.count[index.ToString()];
                    item_count.TotalCount = newCount;
                    item.count[index.ToString()] = item_count;
                }
                else
                {
                    int parsedWeight = int.Parse(weight);
                    item.spawn_percent[index.ToString()].Value = parsedWeight > 0 ? parsedWeight : 100;
                }
            }
            list.Add(item);
            SetAssetTransportListForLine(it, lineId, list);
            TLMCountModeUtils.RebalanceAbsoluteCountsForLine(lineId, profileTarget);
        }

        public static void AddDefaultToNewBudgetEntry<T>(this T it, ushort lineId, ProfileTarget profileTarget) where T : IAssetSelectorExtension
        {
            List<TransportAsset> list = it.GetAssetTransportListForLine(lineId);

            var budgetEntries = TLMLineUtils.GetEffectiveExtensionForLine(lineId).GetBudgetsMultiplierForLine(lineId, profileTarget);

            int newIndex = budgetEntries.Count - 1;

            // Copy counts and weights from the slot that covered the new entry's hour before it
            // was added, so a new time slot doesn't drop a count mode line to 0 vehicles.
            int sourceIndex = -1;
            if (newIndex > 0)
            {
                int newHour = budgetEntries[newIndex].HourOfDay ?? 0;
                int bestBefore = -1, bestHourBefore = -1, latest = -1, latestHour = -1;
                for (int i = 0; i < newIndex; i++)
                {
                    int hour = budgetEntries[i].HourOfDay ?? 0;
                    if (hour <= newHour && hour > bestHourBefore)
                    {
                        bestHourBefore = hour;
                        bestBefore = i;
                    }
                    if (hour > latestHour)
                    {
                        latestHour = hour;
                        latest = i;
                    }
                }
                // No slot starts before the new hour: the last slot of the day wraps around midnight.
                sourceIndex = bestBefore >= 0 ? bestBefore : latest;
            }

            string sourceKey = sourceIndex.ToString();
            string newKey = newIndex.ToString();
            for (int i = 0; i < list.Count; i++)
            {
                var asset = list[i];
                asset.count ??= [];
                asset.spawn_percent ??= [];

                int totalCount = sourceIndex >= 0 && asset.count.TryGetValue(sourceKey, out var sourceCount) && sourceCount != null ? sourceCount.TotalCount : 0;
                int percent = sourceIndex >= 0 && asset.spawn_percent.TryGetValue(sourceKey, out var sourcePercent) && sourcePercent != null ? sourcePercent.Value : 100;

                asset.count[newKey] = new CountEntry
                {
                    TotalCount = totalCount
                };
                asset.spawn_percent[newKey] = new SpawnPercentEntry
                {
                    Value = percent
                };
                list[i] = asset; // struct re-assign
            }
            SetAssetTransportListForLine(it, lineId, list);
            TLMCountModeUtils.RebalanceAbsoluteCountsForLine(lineId, profileTarget);
        }

        public static void RemoveBudgetEntryByIndex<T>(this T it, ushort lineId, int indexToRemove)  where T : IAssetSelectorExtension
        {
            List<TransportAsset> list = it.GetAssetTransportListForLine(lineId);
            for (int i = 0; i < list.Count; i++)
            {
                // Remove the specific index
                list[i].count.Remove(indexToRemove.ToString());
                list[i].spawn_percent.Remove(indexToRemove.ToString());

                var newCount = new SimpleXmlDictionary<string, CountEntry>();
                var newPercent = new SimpleXmlDictionary<string, SpawnPercentEntry>();
                foreach (var kvp in list[i].count)
                {
                    newCount[kvp.Key.CompareTo(indexToRemove.ToString()) > 0 ? (int.Parse(kvp.Key) - 1).ToString() : kvp.Key] = kvp.Value;
                } 
                foreach (var kvp in list[i].spawn_percent)
                { 
                    newPercent[kvp.Key.CompareTo(indexToRemove.ToString()) > 0 ? (int.Parse(kvp.Key) - 1).ToString() : kvp.Key] = kvp.Value; 
                }
                var item = list[i];
                item.count = newCount;
                item.spawn_percent = newPercent;
                list[i] = item;
                it.SetAssetTransportListForLine(lineId, list);
            }
            SetAssetTransportListForLine(it, lineId, list);
        }

        public static void RemoveAssetFromLine<T>(this T it, ushort lineId, string assetId) where T : IAssetSelectorExtension
        {
            if (string.IsNullOrEmpty(assetId)) return; // guard against null loop
            List<TransportAsset> list = it.GetAssetTransportListForLine(lineId);
            if (!list.Any(item => item.name == assetId))
            {
                return;
            }
            list.RemoveAll(x => x.name == assetId);
            SetAssetTransportListForLine(it, lineId, list);

            TLMCountModeUtils.RebalanceAbsoluteCountsForLine(lineId, ProfileTarget.Weekday);
            IBasicExtensionStorage currentConfig = TLMLineUtils.GetEffectiveConfigForLine(lineId);
            if (currentConfig != null && currentConfig.UseSeparateWeekendProfile)
            {
                TLMCountModeUtils.RebalanceAbsoluteCountsForLine(lineId, ProfileTarget.Weekend);
            }
        }

        public static void UseDefaultAssetsAtLine<T>(this T it, ushort lineId) where T : IAssetSelectorExtension => it.GetAssetListForLine(lineId).Clear();

        public static List<TransportAsset> GetAssetTransportList(this OutsideConnectionLineInfo connection)
        {
            return connection?.AssetTransportList?.ToList() ?? [];
        }

        public static void SetAssetTransportList(this OutsideConnectionLineInfo connection, List<TransportAsset> assets)
        {
            if (connection == null)
            {
                return;
            }

            connection.AssetTransportList = [.. assets ?? []];
        }

        #endregion

        #region Name

        public static string GetName<T>(this T it, uint prefix) where T : INameableExtension => it.SafeGet(prefix).Name;

        public static void SetName<T>(this T it, uint prefix, string name) where T : INameableExtension => it.SafeGet(prefix).Name = name;

        #endregion

        #region Budget Multiplier

        public static TimeableList<BudgetEntryXml> GetBudgetsMultiplierForLine<T>(this T it, ushort lineId, ProfileTarget profileTarget) where T : IBudgetableExtension
        {
            var budgetStorage = it.SafeGet(it.LineToIndex(lineId));

            if (profileTarget == ProfileTarget.Weekend && budgetStorage.UseSeparateWeekendProfile)
            {
                return budgetStorage.WeekendBudgetEntries ?? [];
            }

            return budgetStorage.BudgetEntries;
        }

        public static uint GetBudgetMultiplierForHourForLine<T>(this T it, ushort lineId, float hour, ProfileTarget profileTarget) where T : IBudgetableExtension
        {
            TimeableList<BudgetEntryXml> budget = it.GetBudgetsMultiplierForLine(lineId, profileTarget);
            Tuple<Tuple<BudgetEntryXml, int>, Tuple<BudgetEntryXml, int>, float> currentBudget = budget.GetAtHour(hour);
            return (uint)Mathf.Lerp(currentBudget.First.First.Value, currentBudget.Second.First.Value, currentBudget.Third);
        }

        public static void SetBudgetMultiplierForLine<T>(this T it, ushort lineId, uint multiplier, int hour, ProfileTarget profileTarget) where T : IBudgetableExtension => it.GetBudgetsMultiplierForLine(lineId, profileTarget).Add(new BudgetEntryXml()
        {
            Value = multiplier,
            HourOfDay = hour
        });

        public static void RemoveBudgetMultiplierForLine<T>(this T it, ushort lineId, int hour, ProfileTarget profileTarget) where T : IBudgetableExtension => it.GetBudgetsMultiplierForLine(lineId, profileTarget).RemoveAtHour(hour);

        public static void RemoveAllBudgetMultipliersForLine<T>(this T it, ushort lineId, ProfileTarget profileTarget) where T : IBudgetableExtension
        {
            var budgetStorage = it.SafeGet(it.LineToIndex(lineId));

            if (profileTarget == ProfileTarget.Weekend && budgetStorage.UseSeparateWeekendProfile)
            {
                budgetStorage.WeekendBudgetEntries =
                [
                    new() { HourOfDay = 0, Value = 100 }
                ];
            }
            else
            {
                budgetStorage.BudgetEntries =
                [
                    new() { HourOfDay = 0, Value = 100 }
                ];
            }
        }

        public static void SetAllBudgetMultipliersForLine<T>(this T it, ushort lineId, ProfileTarget profileTarget, TimeableList<BudgetEntryXml> newValue) where T : IBudgetableExtension
        {
            var budgetStorage = it.SafeGet(it.LineToIndex(lineId));

            if (profileTarget == ProfileTarget.Weekend && budgetStorage.UseSeparateWeekendProfile)
            {
                budgetStorage.WeekendBudgetEntries = newValue;
            }
            else
            {
                budgetStorage.BudgetEntries = newValue;
            }
        }

        public static void SetActiveBudgetMultiplierForLine<T>(this T it, ushort lineId, uint multiplier, int hour) where T : IBudgetableExtension
        {
            var budgetStorage = it.SafeGet(it.LineToIndex(lineId));
            bool useWeekend = IsWeekendProfileActive(budgetStorage);

            TimeableList<BudgetEntryXml> targetList;
            if (useWeekend)
            {
                targetList = budgetStorage.WeekendBudgetEntries ??= [];
            }
            else
            {
                targetList = budgetStorage.BudgetEntries;
            }

            targetList.Add(new BudgetEntryXml
            {
                HourOfDay = hour,
                Value = multiplier
            });
        }

        public static TimeableList<BudgetEntryXml> GetActiveBudgetEntries<T>(this T it, ushort lineId) where T : IBudgetableExtension
        {
            var budgetStorage = it.SafeGet(it.LineToIndex(lineId));
            bool useWeekend = IsWeekendProfileActive(budgetStorage);
            return useWeekend ? (budgetStorage.WeekendBudgetEntries ?? []) : budgetStorage.BudgetEntries;
        }

        #endregion

        #region Ticket Price

        public static TimeableList<TicketPriceEntryXml> GetTicketPricesForLine<T>(this T it, ushort lineId, ProfileTarget profileTarget) where T : ITicketPriceExtension
        {
            var ticketPriceStorage = it.SafeGet(it.LineToIndex(lineId));

            if (profileTarget == ProfileTarget.Weekend && ticketPriceStorage.UseSeparateWeekendProfile)
            {
                return ticketPriceStorage.WeekendTicketPriceEntries ?? [];
            }

            return ticketPriceStorage.TicketPriceEntries;
        }

        public static Tuple<TicketPriceEntryXml, int> GetTicketPriceForHourForLine<T>(this T it, ushort lineId, float hour, ProfileTarget profileTarget) where T : ITicketPriceExtension
        {
            TimeableList<TicketPriceEntryXml> ticketPrices = it.GetTicketPricesForLine(lineId, profileTarget);
            return ticketPrices.GetAtHourExact(hour);
        }

        public static void SetTicketPriceForLine<T>(this T it, ushort lineId, uint price, int hour, ProfileTarget profileTarget) where T : ITicketPriceExtension => it.GetTicketPricesForLine(lineId, profileTarget).Add(new TicketPriceEntryXml()
        {
            Value = price,
            HourOfDay = hour
        });
        
        public static void RemoveTicketPriceForLine<T>(this T it, ushort lineId, int hour, ProfileTarget profileTarget) where T : ITicketPriceExtension => it.GetTicketPricesForLine(lineId, profileTarget).RemoveAtHour(hour);
        
        public static void RemoveAllTicketPricesForLine<T>(this T it, ushort lineId, ProfileTarget profileTarget) where T : ITicketPriceExtension
        {
            var ticketPriceStorage = it.SafeGet(it.LineToIndex(lineId));

            if (profileTarget == ProfileTarget.Weekend && ticketPriceStorage.UseSeparateWeekendProfile)
            {
                ticketPriceStorage.WeekendTicketPriceEntries =
                [
                    new() { HourOfDay = 0, Value = TLMLineUtils.GetDefaultTicketPrice(lineId) }
                ];
            }
            else
            {
                ticketPriceStorage.TicketPriceEntries =
                [
                    new() { HourOfDay = 0, Value = TLMLineUtils.GetDefaultTicketPrice(lineId) }
                ];
            }
        }

        public static void SetAllTicketPricesForLine<T>(this T it, ushort lineId, ProfileTarget profileTarget, TimeableList<TicketPriceEntryXml> newPrices) where T : ITicketPriceExtension
        {
            var ticketPriceStorage = it.SafeGet(it.LineToIndex(lineId));

            if (profileTarget == ProfileTarget.Weekend && ticketPriceStorage.UseSeparateWeekendProfile)
            {
                ticketPriceStorage.WeekendTicketPriceEntries = newPrices;
            }
            else
            {
                ticketPriceStorage.TicketPriceEntries = newPrices;
            }
        }

        public static void SetActiveTicketPriceForLine<T>(this T it, ushort lineId, uint price, int hour) where T : ITicketPriceExtension
        {
            var ticketPriceStorage = it.SafeGet(it.LineToIndex(lineId));
            bool useWeekend = IsWeekendProfileActive(ticketPriceStorage);

            TimeableList<TicketPriceEntryXml> targetList;
            if (useWeekend)
            {
                targetList = ticketPriceStorage.WeekendTicketPriceEntries ??= [];
            }
            else
            {
                targetList = ticketPriceStorage.TicketPriceEntries;
            }

            targetList.Add(new TicketPriceEntryXml
            {
                HourOfDay = hour,
                Value = price
            });
        }

        public static TimeableList<TicketPriceEntryXml> GetActiveTicketPriceEntries<T>(this T it, ushort lineId) where T : ITicketPriceExtension
        {
            var ticketPriceStorage = it.SafeGet(it.LineToIndex(lineId));
            bool useWeekend = IsWeekendProfileActive(ticketPriceStorage);
            return useWeekend ? (ticketPriceStorage.WeekendTicketPriceEntries ?? []) : ticketPriceStorage.TicketPriceEntries;
        }

        #endregion

        #region Color

        public static Color GetColor<T>(this T it, uint prefix) where T : IColorSelectableExtension => it.SafeGet(prefix).Color;

        public static void SetColor<T>(this T it, uint prefix, Color value) where T : IColorSelectableExtension
        {
            if (value.a < 1)
            {
                it.CleanColor(prefix);
            }
            else
            {
                it.SafeGet(prefix).Color = value;
            }
            TLMFacade.Instance?.OnLineSymbolParameterChanged();
        }

        public static void CleanColor<T>(this T it, uint prefix) where T : IColorSelectableExtension => it.SafeGet(prefix).Color = default;

        #endregion

        #region Depot

        private static IDepotSelectionStorage EnsureCreationDepotConfig<T>(T it, uint idx) where T : IDepotSelectableExtension
        {
            IDepotSelectionStorage config = it.SafeGet(idx);
            config.DepotsAllowed ??= [];
            return config;
        }

        public static void AddDepotForLine<T>(this T it, ushort lineId, ushort buildingID) where T : IDepotSelectableExtension => EnsureCreationDepotConfig(it, it.LineToIndex(lineId)).DepotsAllowed.Add(buildingID);

        public static void RemoveDepotForLine<T>(this T it, ushort lineId, ushort buildingID) where T : IDepotSelectableExtension => EnsureCreationDepotConfig(it, it.LineToIndex(lineId)).DepotsAllowed.Remove(buildingID);

        public static void RemoveAllDepotsForLine<T>(this T it, ushort lineId) where T : IDepotSelectableExtension => EnsureCreationDepotConfig(it, it.LineToIndex(lineId)).DepotsAllowed.Clear();

        public static void AddAllDepots<T>(this T it, uint idx) where T : IDepotSelectableExtension => it.SafeGet(idx).DepotsAllowed = null;
        
        public static List<ushort> GetAllowedDepots<T>(this T it, TransportSystemDefinition tsd, ushort lineId) where T : IDepotSelectableExtension
        {
            IDepotSelectionStorage data = it.SafeGet(it.LineToIndex(lineId));
            if(TLMController.IsSchoolBusesEnabled)
            {
                var buildingId = SchoolBusUtils.GetSchoolBuilding(lineId);
                if (buildingId != 0)
                {
                    return [buildingId];
                }
            }
            List<ushort> saida = TLMDepotUtils.GetAllDepotsFromCity(tsd);
            if (data.DepotsAllowed == null)
            {
                return saida;
            }
            else
            {
                return [.. data.DepotsAllowed];
            }
        }

        #endregion

    }
}
