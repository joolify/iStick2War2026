using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace iStick2War_V2
{
    /*
     * SettingsGridLayout_V2 - mobile settings grid (2 columns, touch-friendly cells).
     * Uses GridLayoutGroup on mobile; labels sit above controls (no localScale on rows -
     * scaling the row also scaled left-offset labels and caused column overlap).
     *
     * NAVIGATION: MainMenu_V2.OpenSettingsPanelNow, SettingsPanelLayout_V2.cs
     */
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-235)]
    public sealed class SettingsGridLayout_V2 : MonoBehaviour
    {
        private const string SettingsGridObjectName = "SettingsGrid";
        private const string GoBackButtonObjectName = "Settings_Btn_GoBack";
        private const float MobileLabelLeftOffsetThreshold = -60f;

        private struct RectSnapshot
        {
            public Vector2 AnchorMin;
            public Vector2 AnchorMax;
            public Vector2 Pivot;
            public Vector2 AnchoredPosition;
            public Vector2 SizeDelta;
            public Vector3 LocalScale;
        }

        [SerializeField] private float _mobileTypographyScale = 1.85f;
        [SerializeField] private int _mobileColumnCount = 2;
        [SerializeField] private float _gridInsetLeft = 36f;
        [SerializeField] private float _gridInsetRight = 36f;
        [SerializeField] private float _gridInsetTop = 72f;
        [SerializeField] private float _gridInsetBottom = 108f;
        [SerializeField] private float _columnSpacing = 20f;
        [SerializeField] private float _rowSpacing = 14f;
        [SerializeField] private float _mobileCellHeight = 104f;
        [SerializeField] private float _goBackWidth = 220f;
        [SerializeField] private float _goBackHeight = 70f;
        [SerializeField] private float _goBackPaddingLeft = 48f;
        [SerializeField] private float _goBackPaddingBottom = 36f;

        private readonly Dictionary<int, RectSnapshot> _controlSnapshots = new Dictionary<int, RectSnapshot>();
        private readonly Dictionary<int, RectSnapshot> _interiorSnapshots = new Dictionary<int, RectSnapshot>();
        private RectSnapshot? _gridSnapshot;
        private RectSnapshot? _goBackSnapshot;
        private GridLayoutGroup _gridLayoutGroup;
        private VerticalLayoutGroup _verticalLayoutGroup;
        private bool _didCacheSnapshots;
        private Vector2Int _lastAppliedScreenSize;

        public static void EnsureApplied(GameObject settingsPanelRoot)
        {
            if (settingsPanelRoot == null)
            {
                return;
            }

            RectTransform grid = FindChildRect(settingsPanelRoot.transform, SettingsGridObjectName);
            if (grid == null)
            {
                return;
            }

            SettingsGridLayout_V2 layout = grid.GetComponent<SettingsGridLayout_V2>();
            if (layout == null)
            {
                layout = grid.gameObject.AddComponent<SettingsGridLayout_V2>();
            }

            layout.ApplyIfNeeded();
            layout.ApplyGoBackIfNeeded(settingsPanelRoot.transform);
        }

        private void OnEnable()
        {
            ApplyIfNeeded();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            Vector2Int screenSize = new Vector2Int(Screen.width, Screen.height);
            if (screenSize == _lastAppliedScreenSize)
            {
                return;
            }

            ApplyIfNeeded();
        }

        public void ApplyIfNeeded()
        {
            CacheSnapshotsIfNeeded();
            EnsureLayoutComponents();

            if (GamePlatform_V2.UseMobileGameplayRules)
            {
                ApplyMobileGridLayout();
            }
            else
            {
                RestoreDesktopGridLayout();
            }

            _lastAppliedScreenSize = new Vector2Int(Screen.width, Screen.height);
        }

        public void ApplyGoBackIfNeeded(Transform settingsPanelRoot)
        {
            RectTransform goBack = FindChildRect(settingsPanelRoot, GoBackButtonObjectName);
            if (goBack == null)
            {
                return;
            }

            if (!_goBackSnapshot.HasValue)
            {
                _goBackSnapshot = CaptureRect(goBack);
            }

            if (GamePlatform_V2.UseMobileGameplayRules)
            {
                ApplyMobileGoBackLayout(goBack);
            }
            else
            {
                RestoreSnapshot(goBack, _goBackSnapshot);
                ResetTypographyScale(goBack);
            }
        }

        private void EnsureLayoutComponents()
        {
            _gridLayoutGroup = GetComponent<GridLayoutGroup>();
            if (_gridLayoutGroup == null)
            {
                _gridLayoutGroup = gameObject.AddComponent<GridLayoutGroup>();
            }

            _verticalLayoutGroup = GetComponent<VerticalLayoutGroup>();
        }

        private void CacheSnapshotsIfNeeded()
        {
            if (_didCacheSnapshots)
            {
                return;
            }

            RectTransform gridRect = transform as RectTransform;
            if (gridRect != null)
            {
                _gridSnapshot = CaptureRect(gridRect);
            }

            for (int i = 0; i < transform.childCount; i++)
            {
                if (transform.GetChild(i) is RectTransform childRect)
                {
                    _controlSnapshots[childRect.GetInstanceID()] = CaptureRect(childRect);
                    CacheInteriorSnapshots(childRect);
                }
            }

            _didCacheSnapshots = true;
        }

        private void CacheInteriorSnapshots(RectTransform control)
        {
            for (int i = 0; i < control.childCount; i++)
            {
                if (control.GetChild(i) is RectTransform childRect)
                {
                    int id = childRect.GetInstanceID();
                    if (!_interiorSnapshots.ContainsKey(id))
                    {
                        _interiorSnapshots[id] = CaptureRect(childRect);
                    }
                }
            }
        }

        private void ApplyMobileGridLayout()
        {
            RectTransform gridRect = transform as RectTransform;
            if (gridRect == null)
            {
                return;
            }

            List<RectTransform> controls = CollectControlRows();
            if (controls.Count == 0)
            {
                return;
            }

            if (_verticalLayoutGroup != null)
            {
                _verticalLayoutGroup.enabled = false;
            }

            StretchGridToParent(gridRect);
            Canvas.ForceUpdateCanvases();

            int columns = Mathf.Max(1, _mobileColumnCount);
            float gridWidth = Mathf.Max(320f, gridRect.rect.width);
            float horizontalPadding = _gridInsetLeft + _gridInsetRight;
            float cellWidth = (gridWidth - horizontalPadding - (_columnSpacing * (columns - 1))) / columns;
            cellWidth = Mathf.Max(140f, cellWidth);

            _gridLayoutGroup.enabled = true;
            _gridLayoutGroup.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _gridLayoutGroup.constraintCount = columns;
            _gridLayoutGroup.startCorner = GridLayoutGroup.Corner.UpperLeft;
            _gridLayoutGroup.startAxis = GridLayoutGroup.Axis.Horizontal;
            _gridLayoutGroup.childAlignment = TextAnchor.UpperLeft;
            _gridLayoutGroup.padding = new RectOffset(
                Mathf.RoundToInt(_gridInsetLeft),
                Mathf.RoundToInt(_gridInsetRight),
                Mathf.RoundToInt(_gridInsetTop),
                Mathf.RoundToInt(_gridInsetBottom));
            _gridLayoutGroup.spacing = new Vector2(_columnSpacing, _rowSpacing);
            _gridLayoutGroup.cellSize = new Vector2(cellWidth, _mobileCellHeight);

            float typographyScale = Mathf.Max(1f, _mobileTypographyScale);
            for (int i = 0; i < controls.Count; i++)
            {
                RectTransform control = controls[i];
                control.localScale = Vector3.one;
                ApplyMobileControlInteriorLayout(control);
                ScaleControlTypography(control, typographyScale);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(gridRect);
        }

        private void StretchGridToParent(RectTransform gridRect)
        {
            gridRect.anchorMin = Vector2.zero;
            gridRect.anchorMax = Vector2.one;
            gridRect.pivot = new Vector2(0.5f, 0.5f);
            gridRect.anchoredPosition = Vector2.zero;
            gridRect.sizeDelta = Vector2.zero;
            gridRect.localScale = Vector3.one;
        }

        private void ApplyMobileControlInteriorLayout(RectTransform control)
        {
            if (control == null)
            {
                return;
            }

            CacheInteriorSnapshots(control);

            if (TryGetSettingLabelRect(control, out RectTransform labelRect))
            {
                labelRect.anchorMin = new Vector2(0f, 1f);
                labelRect.anchorMax = new Vector2(1f, 1f);
                labelRect.pivot = new Vector2(0f, 1f);
                labelRect.anchoredPosition = Vector2.zero;
                labelRect.sizeDelta = new Vector2(0f, 34f);
                labelRect.localScale = Vector3.one;
            }

            if (control.GetComponent<Slider>() != null)
            {
                LayoutSliderChildren(control);
                return;
            }

            if (control.GetComponent<Toggle>() != null)
            {
                LayoutToggleChildren(control);
                return;
            }

            if (control.GetComponent<TMP_Dropdown>() != null || control.GetComponent<Dropdown>() != null)
            {
                LayoutDropdownChildren(control);
            }
        }

        private static void LayoutSliderChildren(RectTransform control)
        {
            for (int i = 0; i < control.childCount; i++)
            {
                if (control.GetChild(i) is not RectTransform child)
                {
                    continue;
                }

                if (child.GetComponent<TMP_Text>() != null)
                {
                    continue;
                }

                child.anchorMin = new Vector2(0.04f, 0f);
                child.anchorMax = new Vector2(0.96f, 0.48f);
                child.pivot = new Vector2(0.5f, 0.5f);
                child.anchoredPosition = new Vector2(0f, 10f);
                child.sizeDelta = Vector2.zero;
                child.localScale = Vector3.one;
            }
        }

        private static void LayoutToggleChildren(RectTransform control)
        {
            for (int i = 0; i < control.childCount; i++)
            {
                if (control.GetChild(i) is not RectTransform child)
                {
                    continue;
                }

                if (child.GetComponent<TMP_Text>() != null)
                {
                    continue;
                }

                child.anchorMin = new Vector2(0f, 0f);
                child.anchorMax = new Vector2(0f, 0f);
                child.pivot = new Vector2(0f, 0f);
                child.anchoredPosition = new Vector2(6f, 10f);
                child.sizeDelta = new Vector2(34f, 34f);
                child.localScale = Vector3.one;
            }
        }

        private static void LayoutDropdownChildren(RectTransform control)
        {
            for (int i = 0; i < control.childCount; i++)
            {
                if (control.GetChild(i) is not RectTransform child)
                {
                    continue;
                }

                if (child.name.Equals("Template", System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (child.GetComponent<TMP_Text>() != null)
                {
                    continue;
                }

                child.anchorMin = new Vector2(0f, 0f);
                child.anchorMax = new Vector2(1f, 0.52f);
                child.pivot = new Vector2(0.5f, 0f);
                child.anchoredPosition = new Vector2(0f, 8f);
                child.sizeDelta = Vector2.zero;
                child.localScale = Vector3.one;
            }
        }

        private void RestoreDesktopGridLayout()
        {
            if (_gridLayoutGroup != null)
            {
                _gridLayoutGroup.enabled = false;
            }

            if (_verticalLayoutGroup != null)
            {
                _verticalLayoutGroup.enabled = false;
            }

            RestoreSnapshot(transform as RectTransform, _gridSnapshot);

            for (int i = 0; i < transform.childCount; i++)
            {
                if (transform.GetChild(i) is RectTransform childRect)
                {
                    if (_controlSnapshots.TryGetValue(childRect.GetInstanceID(), out RectSnapshot snapshot))
                    {
                        RestoreSnapshot(childRect, snapshot);
                    }

                    RestoreInteriorSnapshots(childRect);
                    ResetTypographyScale(childRect);
                }
            }
        }

        private void RestoreInteriorSnapshots(RectTransform control)
        {
            for (int i = 0; i < control.childCount; i++)
            {
                if (control.GetChild(i) is RectTransform childRect &&
                    _interiorSnapshots.TryGetValue(childRect.GetInstanceID(), out RectSnapshot snapshot))
                {
                    RestoreSnapshot(childRect, snapshot);
                }
            }
        }

        private void ApplyMobileGoBackLayout(RectTransform goBackRect)
        {
            float scale = Mathf.Max(1f, _mobileTypographyScale);
            float width = _goBackWidth * scale;
            float height = _goBackHeight * scale;

            goBackRect.anchorMin = Vector2.zero;
            goBackRect.anchorMax = Vector2.zero;
            goBackRect.pivot = new Vector2(0.5f, 0.5f);
            goBackRect.sizeDelta = new Vector2(width, height);
            goBackRect.anchoredPosition = new Vector2(
                _goBackPaddingLeft + (width * 0.5f),
                _goBackPaddingBottom + (height * 0.5f));
            goBackRect.localScale = Vector3.one;
            ScaleControlTypography(goBackRect, scale);
        }

        private List<RectTransform> CollectControlRows()
        {
            var rows = new List<RectTransform>(transform.childCount);
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child is RectTransform rect && child.gameObject.activeInHierarchy)
                {
                    rows.Add(rect);
                }
            }

            return rows;
        }

        private static bool TryGetSettingLabelRect(RectTransform control, out RectTransform labelRect)
        {
            labelRect = null;
            if (control == null)
            {
                return false;
            }

            for (int i = 0; i < control.childCount; i++)
            {
                if (control.GetChild(i) is not RectTransform child)
                {
                    continue;
                }

                if (child.GetComponent<TMP_Text>() == null)
                {
                    continue;
                }

                if (child.anchoredPosition.x <= MobileLabelLeftOffsetThreshold)
                {
                    labelRect = child;
                    return true;
                }
            }

            return false;
        }

        private static void ScaleControlTypography(RectTransform root, float scale)
        {
            if (root == null || scale <= 1.001f)
            {
                return;
            }

            TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (text == null)
                {
                    continue;
                }

                TypographyScaler scaler = text.GetComponent<TypographyScaler>();
                if (scaler == null)
                {
                    scaler = text.gameObject.AddComponent<TypographyScaler>();
                }

                scaler.ApplyScale(scale);
            }
        }

        private static void ResetTypographyScale(RectTransform root)
        {
            if (root == null)
            {
                return;
            }

            TypographyScaler[] scalers = root.GetComponentsInChildren<TypographyScaler>(true);
            for (int i = 0; i < scalers.Length; i++)
            {
                TypographyScaler scaler = scalers[i];
                if (scaler != null)
                {
                    scaler.Restore();
                }
            }
        }

        private static RectSnapshot CaptureRect(RectTransform rect)
        {
            return new RectSnapshot
            {
                AnchorMin = rect.anchorMin,
                AnchorMax = rect.anchorMax,
                Pivot = rect.pivot,
                AnchoredPosition = rect.anchoredPosition,
                SizeDelta = rect.sizeDelta,
                LocalScale = rect.localScale,
            };
        }

        private static void RestoreSnapshot(RectTransform rect, RectSnapshot? snapshot)
        {
            if (rect == null || !snapshot.HasValue)
            {
                return;
            }

            RectSnapshot value = snapshot.Value;
            rect.anchorMin = value.AnchorMin;
            rect.anchorMax = value.AnchorMax;
            rect.pivot = value.Pivot;
            rect.anchoredPosition = value.AnchoredPosition;
            rect.sizeDelta = value.SizeDelta;
            rect.localScale = value.LocalScale;
        }

        private static RectTransform FindChildRect(Transform root, string objectName)
        {
            if (root == null || string.IsNullOrWhiteSpace(objectName))
            {
                return null;
            }

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform candidate = transforms[i];
                if (candidate != null &&
                    candidate.name.Equals(objectName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return candidate as RectTransform;
                }
            }

            return null;
        }

        // Stores base font size so mobile scale can be applied and restored without drift.
        private sealed class TypographyScaler : MonoBehaviour
        {
            private float _baseFontSize;
            private bool _didCaptureBase;

            public void ApplyScale(float scale)
            {
                TMP_Text text = GetComponent<TMP_Text>();
                if (text == null)
                {
                    return;
                }

                if (!_didCaptureBase)
                {
                    _baseFontSize = text.fontSize;
                    _didCaptureBase = true;
                }

                text.fontSize = _baseFontSize * scale;
            }

            public void Restore()
            {
                TMP_Text text = GetComponent<TMP_Text>();
                if (text == null || !_didCaptureBase)
                {
                    return;
                }

                text.fontSize = _baseFontSize;
            }
        }
    }
}
