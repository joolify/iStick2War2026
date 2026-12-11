using UnityEngine;
using UnityEngine.UI;

namespace iStick2War_V2
{
    /*
     * PhoneWeaponArrowsCanvasLayout_V2 - left-middle vertical weapon switch buttons for mobile.
     * Expects PhoneWeaponArrowsCanvas with UpArrowButton (previous) and DownArrowButton (next).
     * Direct touch/mouse on button rects when EventSystem input is misconfigured on device builds.
     *
     * NAVIGATION: MobileGameplayTouchInput_V2.cs, HeroInput_V2.cs
     */
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    [ExecuteAlways]
    public sealed class PhoneWeaponArrowsCanvasLayout_V2 : MonoBehaviour
    {
        private const string CanvasObjectName = "PhoneWeaponArrowsCanvas";
        private const string UpArrowButtonName = "UpArrowButton";
        private const string DownArrowButtonName = "DownArrowButton";
        private const string LegacyLeftArrowButtonName = "LeftArrowButton";
        private const string LegacyRightArrowButtonName = "RightArrowButton";

        [SerializeField] private float _leftPadding = 48f;
        [SerializeField] private float _buttonSize = 112f;
        [SerializeField] private float _buttonSpacing = 16f;
        // Keep visible on desktop so arrow buttons can be clicked in Play Mode (mouse = touch on UI).
        [SerializeField] private bool _showOnDesktopForTesting = true;

        private static PhoneWeaponArrowsCanvasLayout_V2 s_activeLayout;

        private bool _wired;
        private Hero_V2 _hero;
        private int _lastVisibleWeaponCount = -1;
        private RectTransform _upArrowButtonRect;
        private RectTransform _downArrowButtonRect;

        private void Awake()
        {
            ApplyIfNeeded();
        }

        private void OnEnable()
        {
            s_activeLayout = this;
            ApplyIfNeeded();
        }

        private void OnDisable()
        {
            if (s_activeLayout == this)
            {
                s_activeLayout = null;
            }
        }

        public static bool IsScreenPointOverWeaponSwitchButton(Vector2 screenPoint)
        {
            return s_activeLayout != null && s_activeLayout.ContainsWeaponSwitchButton(screenPoint);
        }

        private bool ContainsWeaponSwitchButton(Vector2 screenPoint)
        {
            CacheButtonRectsIfNeeded();
            return ContainsScreenPoint(_upArrowButtonRect, screenPoint) ||
                   ContainsScreenPoint(_downArrowButtonRect, screenPoint);
        }

        private void CacheButtonRectsIfNeeded()
        {
            if (_upArrowButtonRect != null && _downArrowButtonRect != null)
            {
                return;
            }

            Transform safeArea = transform.Find("SafeAreaRoot");
            if (safeArea == null)
            {
                return;
            }

            _upArrowButtonRect = FindButtonRect(safeArea, UpArrowButtonName);
            _downArrowButtonRect = FindButtonRect(safeArea, DownArrowButtonName);
        }

        private static bool ContainsScreenPoint(RectTransform buttonRect, Vector2 screenPoint)
        {
            if (buttonRect == null || !buttonRect.gameObject.activeInHierarchy)
            {
                return false;
            }

            return RectTransformUtility.RectangleContainsScreenPoint(
                buttonRect,
                screenPoint,
                ResolveEventCamera(buttonRect));
        }

        private void NotifyCombatTouchConsumedByWeaponUi()
        {
            MobileGameplayTouchInput_V2 touch = MobileGameplayTouchInput_V2.Instance;
            if (touch == null)
            {
                return;
            }

            touch.ClearCombatTouchAfterUiTap();
        }

        public void ApplyIfNeeded()
        {
            bool shouldShow = ShouldShowCanvas();
            gameObject.SetActive(shouldShow);
            if (!shouldShow)
            {
                return;
            }

            MobileGameplayTouchInput_V2.EnsureInstance();
            EnsureCanvasReady();
            HideLegacyHorizontalArrowButtons();
            LayoutButtons();
            WireButtonsIfNeeded();
            RefreshWeaponSwitchButtonVisibility();
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || !ShouldShowCanvas())
            {
                return;
            }

            RefreshWeaponSwitchButtonVisibility();
        }

        private void Update()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || !ShouldShowCanvas())
            {
                return;
            }

            TryHandleDirectWeaponSwitchPointer();
        }

        private bool ShouldShowCanvas()
        {
            return GamePlatform_V2.ShouldShowPhoneWeaponArrows || _showOnDesktopForTesting;
        }

        private void EnsureCanvasReady()
        {
            RectTransform canvasRect = transform as RectTransform;
            if (canvasRect == null)
            {
                return;
            }

            if (canvasRect.localScale.sqrMagnitude < 0.001f)
            {
                canvasRect.localScale = Vector3.one;
            }

            Canvas canvas = GetComponent<Canvas>();
            if (canvas != null)
            {
                GameplayHudLayoutUtility_V2.EnsureCanvasReceivesInput(canvas);
                if (canvas.sortingOrder < 250)
                {
                    canvas.sortingOrder = 250;
                }
            }

            StretchFull(canvasRect);
            EnsureSafeAreaRoot();
        }

        private void EnsureSafeAreaRoot()
        {
            Transform existing = transform.Find("SafeAreaRoot");
            RectTransform safeArea = existing as RectTransform;
            if (safeArea == null)
            {
                GameObject safeAreaGo = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(SafeAreaFitter));
                safeArea = safeAreaGo.GetComponent<RectTransform>();
                safeArea.SetParent(transform, false);
            }

            StretchFull(safeArea);
            ReparentButtonIfNeeded(transform, safeArea, UpArrowButtonName);
            ReparentButtonIfNeeded(transform, safeArea, DownArrowButtonName);
        }

        private void HideLegacyHorizontalArrowButtons()
        {
            Transform safeArea = transform.Find("SafeAreaRoot");
            Transform searchRoot = safeArea != null ? safeArea : transform;
            SetButtonActive(searchRoot, LegacyLeftArrowButtonName, false);
            SetButtonActive(searchRoot, LegacyRightArrowButtonName, false);
        }

        private void LayoutButtons()
        {
            Transform safeArea = transform.Find("SafeAreaRoot");
            if (safeArea == null)
            {
                return;
            }

            RectTransform up = FindButtonRect(safeArea, UpArrowButtonName);
            RectTransform down = FindButtonRect(safeArea, DownArrowButtonName);
            if (up == null || down == null)
            {
                return;
            }

            float half = _buttonSize * 0.5f;
            float x = _leftPadding + half;
            float columnHalfHeight = _buttonSize + _buttonSpacing * 0.5f;

            ApplyLeftMiddleButtonLayout(up, x, columnHalfHeight, _buttonSize);
            ApplyLeftMiddleButtonLayout(down, x, -columnHalfHeight, _buttonSize);
            _upArrowButtonRect = up;
            _downArrowButtonRect = down;
        }

        private void RefreshWeaponSwitchButtonVisibility()
        {
            Transform safeArea = transform.Find("SafeAreaRoot");
            if (safeArea == null)
            {
                return;
            }

            ResolveHero();
            int weaponCount = _hero != null ? _hero.GetUnlockedWeaponCount() : 0;
            if (weaponCount == _lastVisibleWeaponCount)
            {
                return;
            }

            _lastVisibleWeaponCount = weaponCount;
            bool showButtons = weaponCount > 1;
            SetButtonActive(safeArea, UpArrowButtonName, showButtons);
            SetButtonActive(safeArea, DownArrowButtonName, showButtons);
        }

        private void ResolveHero()
        {
            if (_hero != null)
            {
                return;
            }

            _hero = FindAnyObjectByType<Hero_V2>(FindObjectsInactive.Exclude);
        }

        private static void SetButtonActive(Transform root, string buttonName, bool active)
        {
            RectTransform buttonRect = FindButtonRect(root, buttonName);
            if (buttonRect == null)
            {
                return;
            }

            if (buttonRect.gameObject.activeSelf != active)
            {
                buttonRect.gameObject.SetActive(active);
            }
        }

        private void WireButtonsIfNeeded()
        {
            if (_wired)
            {
                return;
            }

            Transform safeArea = transform.Find("SafeAreaRoot");
            if (safeArea == null)
            {
                return;
            }

            WireButton(safeArea, UpArrowButtonName, OnPreviousWeaponButtonClicked);
            WireButton(safeArea, DownArrowButtonName, OnNextWeaponButtonClicked);
            _wired = true;
        }

        private void OnPreviousWeaponButtonClicked()
        {
            NotifyCombatTouchConsumedByWeaponUi();
            ResolveHero();
            if (_hero != null)
            {
                _hero.RequestSwitchPreviousWeaponFromUi();
                return;
            }

            MobileGameplayTouchInput_V2.EnsureInstance();
            MobileGameplayTouchInput_V2.Instance?.QueueSwitchPreviousWeapon();
        }

        private void OnNextWeaponButtonClicked()
        {
            NotifyCombatTouchConsumedByWeaponUi();
            ResolveHero();
            if (_hero != null)
            {
                _hero.RequestSwitchNextWeaponFromUi();
                return;
            }

            MobileGameplayTouchInput_V2.EnsureInstance();
            MobileGameplayTouchInput_V2.Instance?.QueueSwitchNextWeapon();
        }

        private void TryHandleDirectWeaponSwitchPointer()
        {
            if (_upArrowButtonRect == null || _downArrowButtonRect == null)
            {
                Transform safeArea = transform.Find("SafeAreaRoot");
                if (safeArea != null)
                {
                    _upArrowButtonRect = FindButtonRect(safeArea, UpArrowButtonName);
                    _downArrowButtonRect = FindButtonRect(safeArea, DownArrowButtonName);
                }
            }

            if (TryHandleDirectPointerOnButton(_upArrowButtonRect, OnPreviousWeaponButtonClicked))
            {
                return;
            }

            TryHandleDirectPointerOnButton(_downArrowButtonRect, OnNextWeaponButtonClicked);
        }

        private static bool TryHandleDirectPointerOnButton(RectTransform buttonRect, UnityEngine.Events.UnityAction onClicked)
        {
            if (buttonRect == null || !buttonRect.gameObject.activeInHierarchy)
            {
                return false;
            }

            Camera eventCamera = ResolveEventCamera(buttonRect);

            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Ended)
                {
                    continue;
                }

                if (!RectTransformUtility.RectangleContainsScreenPoint(buttonRect, touch.position, eventCamera))
                {
                    continue;
                }

                onClicked?.Invoke();
                return true;
            }

            if (Input.touchCount == 0 &&
                Input.GetMouseButtonUp(0) &&
                RectTransformUtility.RectangleContainsScreenPoint(buttonRect, Input.mousePosition, eventCamera))
            {
                onClicked?.Invoke();
                return true;
            }

            return false;
        }

        private static Camera ResolveEventCamera(RectTransform buttonRect)
        {
            Canvas canvas = buttonRect != null ? buttonRect.GetComponentInParent<Canvas>() : null;
            if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                return null;
            }

            return canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
        }

        private static void WireButton(Transform root, string buttonName, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform buttonRect = FindButtonRect(root, buttonName);
            if (buttonRect == null)
            {
                return;
            }

            Button button = buttonRect.GetComponent<Button>();
            if (button == null)
            {
                button = buttonRect.gameObject.AddComponent<Button>();
            }

            button.onClick.RemoveListener(onClick);
            button.onClick.AddListener(onClick);
        }

        private static void ReparentButtonIfNeeded(Transform canvasRoot, RectTransform safeArea, string buttonName)
        {
            RectTransform buttonRect = FindButtonRect(canvasRoot, buttonName);
            if (buttonRect == null)
            {
                return;
            }

            if (buttonRect.parent != safeArea)
            {
                buttonRect.SetParent(safeArea, false);
            }
        }

        private static RectTransform FindButtonRect(Transform root, string objectName)
        {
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

        private static void ApplyLeftMiddleButtonLayout(
            RectTransform buttonRect,
            float xFromLeftEdge,
            float yOffsetFromVerticalCenter,
            float buttonSize)
        {
            buttonRect.anchorMin = new Vector2(0f, 0.5f);
            buttonRect.anchorMax = new Vector2(0f, 0.5f);
            buttonRect.pivot = new Vector2(0.5f, 0.5f);
            buttonRect.sizeDelta = new Vector2(buttonSize, buttonSize);
            buttonRect.anchoredPosition = new Vector2(xFromLeftEdge, yOffsetFromVerticalCenter);
            buttonRect.localScale = Vector3.one;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            rect.localScale = Vector3.one;
        }

        public static PhoneWeaponArrowsCanvasLayout_V2 EnsureFromScene()
        {
            Transform canvas = FindCanvasTransform();
            if (canvas == null)
            {
                return null;
            }

            PhoneWeaponArrowsCanvasLayout_V2 layout = canvas.GetComponent<PhoneWeaponArrowsCanvasLayout_V2>();
            if (layout == null)
            {
                layout = canvas.gameObject.AddComponent<PhoneWeaponArrowsCanvasLayout_V2>();
            }

            layout.ApplyIfNeeded();
            return layout;
        }

        private static Transform FindCanvasTransform()
        {
            Transform[] transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform candidate = transforms[i];
                if (candidate != null &&
                    candidate.name.Equals(CanvasObjectName, System.StringComparison.Ordinal))
                {
                    return candidate;
                }
            }

            return null;
        }
    }
}
