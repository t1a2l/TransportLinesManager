using ColossalFramework;
using ColossalFramework.UI;
using Commons.Extensions;
using Commons.Extensions.UI;
using Commons.Utils;
using TransportLinesManager.Data.Tsd;
using TransportLinesManager.Data.DataContainers;
using TransportLinesManager.Utils;
using TransportLinesManager.WorldInfoPanels.NearLines;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace TransportLinesManager.UI
{
    internal class TLMLineCreationToolbox : UICustomControl
    {
        #region Line Draw Button Click Impl

        public static void OnButtonClickedPre(ref TransportInfo __state) => __state = ToolManager.instance.m_properties?.CurrentTool is TransportTool tt ? tt.m_prefab : null;

        public static void OnButtonClickedPos(ref TransportInfo __state)
        {
            TransportInfo newPrefab = ToolManager.instance.m_properties?.CurrentTool is TransportTool tt ? tt.m_prefab : null;
            if (newPrefab != null)
            {
                TLMController.Instance.LineCreationToolbox.SetCurrentContext(newPrefab);
            }
            if (newPrefab != null && __state != newPrefab)
            {
                TLMController.Instance.LineCreationToolbox.SyncForm();
            }
        }
        #endregion

        private static readonly FieldInfo tt_nextLineNum = typeof(TransportManager).GetField("m_lineNumber", Patcher.allFlags);
        private static readonly SavedBool m_showLineCreationToolBox = new("TLM_showLineToolbox", Settings.gameSettingsFile, true);

        public TransportInfo.TransportType CurrentType => ResolveCurrentPrefab()?.m_transportType ?? TransportInfo.TransportType.Bus;

        private UIHelperExtension uiHelper;

        private UIPanel m_bg;
        private TLMLineItemButtonControl m_toolboxToggleButton;
        private UIDropDown linePrefixDropDown;
        private UITextField lineNumberTxtBox;
        private UIPanel mainContainer;
        private UIPanel contentContainer;
        private UICheckBox prefixIncrementChk;

        private TransportInfo lastPrefab;

        private TransportTool TransportTool => ToolManager.instance.m_properties?.CurrentTool as TransportTool;

        private bool alreadySyncing = false;

        private ushort NextLineNumber
        {
            get => tt_nextLineNum != null
                    ? ((ushort[])tt_nextLineNum.GetValue(Singleton<TransportManager>.instance))[(int)CurrentType]
                    : (ushort)0;
            set
            {
                if (tt_nextLineNum != null)
                {
                    ushort[] arr = ((ushort[])tt_nextLineNum.GetValue(Singleton<TransportManager>.instance));
                    arr[(int)CurrentType] = value;
                    tt_nextLineNum.SetValue(Singleton<TransportManager>.instance, arr);
                }
            }
        }

        public void SetVisible(bool value) => m_bg.isVisible = value;

        internal void Awake()
        {
            PublicTransportInfoViewPanel parent = GetComponent<PublicTransportInfoViewPanel>();
            MonoUtils.CreateUIElement(out m_bg, parent.GetComponentInChildren<UISlicedSprite>().transform);
            m_bg.name = "TLMLineCreationToolboxBG";
            m_bg.height = 0;
            m_bg.width = 0;
            m_bg.relativePosition = new Vector3(0, 0);
            m_bg.isInteractive = false;

            TLMLineItemButtonControl.EnsureTemplate();
            var toggleButton = m_bg.AttachUIComponent(UITemplateManager.GetAsGameObject(TLMLineItemButtonControl.LINE_ITEM_TEMPLATE)) as UIButton;
            toggleButton.relativePosition = new Vector3(parent.component.width - 40, 2);
            toggleButton.zOrder = 11;

            m_toolboxToggleButton = toggleButton.GetComponent<TLMLineItemButtonControl>();
            m_toolboxToggleButton.name = "TLMLineCreationToolboxToggle";
            m_toolboxToggleButton.Resize(36);
            m_toolboxToggleButton.OverrideClickEvent((x, y) =>
            {
               m_showLineCreationToolBox.value = !m_showLineCreationToolBox;
               UpdateToolBoxVisibility();
            });

            MonoUtils.CreateUIElement(out mainContainer, m_bg.transform);
            mainContainer.name = "TLMLineCreationToolbox";
            mainContainer.height = 130;
            mainContainer.width = 180;
            mainContainer.backgroundSprite = "MenuPanel2";
            mainContainer.relativePosition = new Vector3(parent.component.width, 0);

            MonoUtils.CreateUIElement(out UILabel title, mainContainer.transform);
            title.autoSize = false;
            title.width = mainContainer.width;
            title.height = 30;
            title.color = new Color(1, 0, 0, 1);
            title.pivot = UIPivotPoint.MiddleLeft;
            title.textAlignment = UIHorizontalAlignment.Center;
            title.verticalAlignment = UIVerticalAlignment.Middle;
            title.name = "Title";
            title.relativePosition = new Vector3(0, 5);
            title.localeID = "TLM_PREFIX_SELECTOR_WIN_TITLE";

            MonoUtils.CreateUIElement(out contentContainer, mainContainer.transform);
            contentContainer.relativePosition = new Vector3(2f, 32f);
            contentContainer.name = "TLMLineCreationToolboxContent";
            contentContainer.size = new Vector3(mainContainer.width - 4, mainContainer.height - 34);

            uiHelper = new UIHelperExtension(contentContainer);

            var lpddgo = Instantiate(UITemplateManager.GetAsGameObject(UIHelperExtension.kDropdownTemplate).GetComponent<UIPanel>().Find<UIDropDown>("Dropdown").gameObject, contentContainer.transform);
            linePrefixDropDown = lpddgo.GetComponent<UIDropDown>();
            linePrefixDropDown.isLocalized = false;
            linePrefixDropDown.autoSize = false;
            linePrefixDropDown.horizontalAlignment = UIHorizontalAlignment.Center;
            linePrefixDropDown.text = "";
            linePrefixDropDown.width = 75;
            linePrefixDropDown.height = 30;
            linePrefixDropDown.name = "LinePrefixDropDown";
            linePrefixDropDown.textScale = 1.6f;
            linePrefixDropDown.itemHeight = 35;
            linePrefixDropDown.itemPadding = new RectOffset(2, 2, 2, 2);
            linePrefixDropDown.textFieldPadding = new RectOffset(2, 2, 2, 2);
            linePrefixDropDown.eventSelectedIndexChanged += SetNextLinePrefix;
            linePrefixDropDown.relativePosition = new Vector3(5f, 13f);
            linePrefixDropDown.normalBgSprite = "OptionsDropboxListbox";
            linePrefixDropDown.horizontalAlignment = UIHorizontalAlignment.Center;

            MonoUtils.CreateUIElement(out lineNumberTxtBox, contentContainer.transform);
            lineNumberTxtBox.autoSize = false;
            lineNumberTxtBox.horizontalAlignment = UIHorizontalAlignment.Center;
            lineNumberTxtBox.text = "";
            lineNumberTxtBox.width = 90;
            lineNumberTxtBox.height = 30;
            lineNumberTxtBox.name = "LineNumberLabel";
            lineNumberTxtBox.normalBgSprite = "EmptySprite";
            lineNumberTxtBox.textScale = 1.6f;
            lineNumberTxtBox.padding = new RectOffset(0, 0, 0, 0);
            lineNumberTxtBox.color = new Color(0, 0, 0, 1);
            MonoUtils.UiTextFieldDefaults(lineNumberTxtBox);
            lineNumberTxtBox.numericalOnly = true;
            lineNumberTxtBox.maxLength = 4;
            lineNumberTxtBox.eventLostFocus += SetNextLineNumber;
            lineNumberTxtBox.zOrder = 10;
            lineNumberTxtBox.text = "0";
            lineNumberTxtBox.relativePosition = new Vector3(85f, 13f);

            prefixIncrementChk = uiHelper.AddCheckboxLocale("TLM_AUTOINCREMENT_PREFIX", false, delegate (bool value)
            {
                 if (!alreadySyncing && TryGetCurrentTsd(out var tsd))
                 {
                    tsd.GetConfig().IncrementPrefixOnNewLine = value;
                 }
            });

            prefixIncrementChk.relativePosition = new Vector3(5f, 50f);

            UpdateToolBoxVisibility();
            SetVisible(false);
        }

        private void UpdateToolBoxVisibility()
        {
            mainContainer.isVisible = m_showLineCreationToolBox;
            if (m_showLineCreationToolBox)
            {
                m_toolboxToggleButton?.GetComponent<UIButton>().Focus();
            }
            else
            {
                m_toolboxToggleButton?.GetComponent<UIButton>().Unfocus();
            }
        }

        private TransportInfo ResolveCurrentPrefab()
        {
            if (TransportTool?.m_prefab != null)
            {
                lastPrefab = TransportTool.m_prefab;
            }
            return lastPrefab;
        }

        private TransportSystemDefinition ResolveCurrentTsd()
        {
            var prefab = ResolveCurrentPrefab();
            return prefab != null ? TransportSystemDefinition.FromLocal(prefab) : null;
        }

        private bool TryGetCurrentTsd(out TransportSystemDefinition tsd)
        {
            tsd = ResolveCurrentTsd();
            if (tsd == null)
            {
                LogUtils.DoLog("No transport context available for toolbox");
                return false;
            }
            return true;
        }

        public void SetCurrentContext(TransportSystemDefinition tsd)
        {
            lastPrefab = tsd?.GetTransportInfoLocal();
        }

        public void SetCurrentContext(TransportInfo prefab)
        {
            if (prefab != null)
            {
                lastPrefab = prefab;
            }
        }

        private void SetNextLinePrefix(UIComponent component, int value) => SaveLineNumber();

        private void SetNextLineNumber(UIComponent component, UIFocusEventParameter eventParam) => SaveLineNumber();

        private void SaveLineNumber()
        {
            if (alreadySyncing || !TryGetCurrentTsd(out var tsd))
            {
                return;
            }

            string value = "0" + lineNumberTxtBox.text;
            int valPrefixo = linePrefixDropDown.selectedIndex;

            TLMLineUtils.GetNamingRulesFromTSD(out NamingMode prefixo, out _, out _, out _, out _, out _, tsd);

            ushort num = ushort.Parse(value);
            if (prefixo != NamingMode.None)
            {
                num = (ushort)((valPrefixo * 1000) + (num % 1000));
            }

            NextLineNumber = (ushort)(num - 1);
            IncrementNumber();
        }

        public int GetCurrentPrefix() => ((NextLineNumber + 1) & 0xFFFF) / 1000;

        public void IncrementNumber(TransportSystemDefinition tsd)
        {
            if (tsd == null)
            {
                LogUtils.DoLog("tsd is null");
                return;
            }

            SetCurrentContext(tsd);

            int num = NextLineNumber;
            bool prefixIncrementVal = tsd.GetConfig().IncrementPrefixOnNewLine;
            bool hasPrefix = TLMPrefixesUtils.HasPrefix(tsd.GetTransportInfoLocal());

            //TLMUtils.doLog("prefixIncrement = " + prefixIncrementVal + "| num = " + num);
            int guard = 0;
            while (((num + 1) & 0xFFFF) == 0 || TLMLineUtils.IsLineNumberAlredyInUse((num + 1) & 0xFFFF, tsd, 0))
            {
                if (!hasPrefix || !prefixIncrementVal)
                {
                    num++;
                }
                else
                {
                    // next prefix; line numbers stop at 65535, so prefix 65 wraps back to 0
                    num++;
                    num /= 1000;
                    num++;
                    num %= 66;
                    num *= 1000;
                    num--;
                }
                if (++guard > 0x10000)
                {
                    LogUtils.DoErrorLog("IncrementNumber: no free line number found for {0}", tsd);
                    break;
                }
            }

            NextLineNumber = (ushort)num;
            StartCoroutine(SyncFormAsync());
        }

        public void IncrementNumber()
        {
            if (TryGetCurrentTsd(out var tsd))
            {
                IncrementNumber(tsd);
            }
        }

        public void SyncForm() => StartCoroutine(SyncFormAsync());

        public void SyncForm(TransportSystemDefinition tsd)
        {
            SetCurrentContext(tsd);
            StartCoroutine(SyncFormAsync());
        }

        private IEnumerator SyncFormAsync()
        {
            if (alreadySyncing)
            {
                yield break;
            }

            alreadySyncing = true;
            yield return 0;

            if (!TryGetCurrentTsd(out var tsd))
            {
                alreadySyncing = false;
                yield break;
            }

            var config = tsd.GetConfig();
            bool hasPrefix = TLMPrefixesUtils.HasPrefix(tsd.GetTransportInfoLocal());

            if (hasPrefix)
            {
                linePrefixDropDown.isVisible = true;
                linePrefixDropDown.items = [.. TLMPrefixesUtils.GetPrefixesOptions(tsd, false)];
                linePrefixDropDown.selectedIndex = GetCurrentPrefix();
                lineNumberTxtBox.text = GetCurrentNumber().ToString();
                lineNumberTxtBox.width = 90;
                lineNumberTxtBox.relativePosition = new Vector3(85f, 13);
                lineNumberTxtBox.maxLength = 3;
                prefixIncrementChk.isChecked = config.IncrementPrefixOnNewLine;
                prefixIncrementChk.isVisible = true;
            }
            else
            {
                linePrefixDropDown.isVisible = false;
                lineNumberTxtBox.text = GetCurrentNumber().ToString();
                lineNumberTxtBox.width = 170;
                lineNumberTxtBox.relativePosition = new Vector3(5f, 13f);
                lineNumberTxtBox.maxLength = 4;
                prefixIncrementChk.isVisible = false;
            }

            alreadySyncing = false;
            m_isDirty = true;
        }

        public void Update()
        {
            if (m_toolboxToggleButton.GetComponent<UIButton>().isVisible)
            {
                if (lastPrefab != TransportTool.m_prefab)
                {
                    lastPrefab = TransportTool.m_prefab;
                    StartCoroutine(SyncFormAsync());
                }
                else if (m_isDirty)
                {
                    StartCoroutine(UpdateUI(true));
                }
            }
        }

        private bool m_isDirty;

        public void MarkDirty() => m_isDirty = true;

        private IEnumerator UpdateUI(bool syncFromInput = false)
        {
            yield return 0;
            if (!m_isDirty)
            {
                yield break;
            }

            var tsd = TransportSystemDefinition.FromLocal(TransportTool.m_prefab);
            TLMLineUtils.GetNamingRulesFromTSD(out NamingMode prefixo, out Separator sep, out NamingMode sufixo, out NamingMode nonPrefix, out bool zeros, out bool invertPrefixSuffix, tsd);

            if (syncFromInput)
            {
                string value = "0" + lineNumberTxtBox.text;
                int valPrefixo = linePrefixDropDown.selectedIndex;

                ushort num = ushort.Parse(value);
                if (prefixo != NamingMode.None)
                {
                    num = (ushort)((valPrefixo * 1000) + (num % 1000));
                }
                if (NextLineNumber + 1 != num)
                {
                    NextLineNumber = (ushort)(num - 1);
                }
            }


            Color color = TLMBaseConfigXML.Instance.UseAutoColor
                ? TLMPrefixesUtils.CalculateAutoColor((ushort)(NextLineNumber + 1), tsd, true)
                : tsd.Color;
            lineNumberTxtBox.color = color;
            m_toolboxToggleButton.SetFixed(ResourceLoader.GetDefaultSpriteNameFor(TLMPrefixesUtils.GetLineIcon((ushort)(NextLineNumber + 1), tsd), true), TLMPrefixesUtils.GetString(prefixo, sep, sufixo, nonPrefix, (NextLineNumber + 1) & 0xFFFF, zeros, invertPrefixSuffix), color);
            m_isDirty = false;
        }

        public int GetCurrentNumber()
        {
            int nextNumber = (NextLineNumber + 1) & 0xFFFF;

            if (!TryGetCurrentTsd(out var tsd))
            {
                return nextNumber;
            }

            return TLMPrefixesUtils.HasPrefix(tsd.GetTransportInfoLocal()) ? nextNumber % 1000 : nextNumber;
        }

    }
}
