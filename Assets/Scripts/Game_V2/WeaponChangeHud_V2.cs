using System.Collections;

using iStick2War;

using TMPro;

using UnityEngine;

using UnityEngine.UI;



namespace iStick2War_V2

{

    /*

     * WeaponChangeHud_V2 - centered weapon-switch toast (WeaponChangeImage + WeaponChangeText).

     * Scene object WeaponChange is optional; runtime overlay is created when missing.

     * Hidden until the hero switches weapons in combat.

     *

     * NAVIGATION: HeroController_V2.HandleWeaponSwitchInput, WeaponHudPreviewCatalog_V2.cs

     */

    [DefaultExecutionOrder(-300)]

    public sealed class WeaponChangeHud_V2 : MonoBehaviour

    {

        private const string DefaultRootObjectName = "WeaponChange";

        private const string DefaultContentObjectName = "WeaponChangeContent";

        private const string DefaultImageObjectName = "WeaponChangeImage";

        private const string DefaultTextObjectName = "WeaponChangeText";



        private static WeaponChangeHud_V2 s_instance;



        [SerializeField] private Image _weaponChangeImage;

        [SerializeField] private TMP_Text _weaponChangeText;

        [SerializeField] private RectTransform _hudRect;

        [SerializeField] private GameObject _contentRoot;

        [SerializeField] private GameObject _hudRoot;

        [SerializeField] private string _rootObjectName = DefaultRootObjectName;

        [SerializeField] private string _weaponChangeImageObjectName = DefaultImageObjectName;

        [SerializeField] private string _weaponChangeTextObjectName = DefaultTextObjectName;

        [SerializeField] private bool _preserveImageAspect = true;

        [SerializeField] private float _largeWeaponPreviewImageScale = 1.35f;

        [SerializeField] private float _previewMaxWidth = 220f;

        [SerializeField] private float _colt45PreviewScale = 0.5f;

        [SerializeField] private float _imageTextGap = 6f;

        [SerializeField] private float _weaponChangeTextFontSize = 34f;

        [SerializeField] private float _autoHideSeconds = 1.5f;

        [SerializeField] private int _canvasSortingOrder = 450;



        private Canvas _weaponChangeCanvas;

        private bool _didResolveUi;

        private bool _didCacheImageBaseSize;

        private Vector2 _imageBaseSize = new Vector2(128f, 128f);

        private Coroutine _autoHideRoutine;



        public static void ShowWeaponSwitch(HeroWeaponDefinition_V2 weaponDefinition)

        {

            EnsureInitializedFromScene(hideAfterSetup: false);

            s_instance?.ShowWeaponSwitchInternal(weaponDefinition);

        }



        public static void RefreshForGameplay()

        {

            EnsureInitializedFromScene(hideAfterSetup: false);

            s_instance?.EnsureCanvasReady();

        }



        public static void Hide()

        {

            if (s_instance == null)

            {

                return;

            }



            s_instance.HideInternal();

        }



        public static void EnsureInitializedFromScene(bool hideAfterSetup = true)

        {

            if (s_instance != null)

            {

                s_instance.ResolveUiIfNeeded();

                s_instance.EnsureCanvasReady();

                if (hideAfterSetup)

                {

                    s_instance.HideInternal();

                }



                return;

            }



            s_instance = FindAnyObjectByType<WeaponChangeHud_V2>(FindObjectsInactive.Include);

            if (s_instance != null)

            {

                s_instance.ResolveUiIfNeeded();

                s_instance.EnsureCanvasReady();

                if (hideAfterSetup)

                {

                    s_instance.HideInternal();

                }



                return;

            }



            GameObject root = FindSceneObjectByName(DefaultRootObjectName);

            if (root == null)

            {

                Image sceneImage = FindSceneImageByName(DefaultImageObjectName);

                if (sceneImage != null)

                {

                    Canvas canvas = sceneImage.GetComponentInParent<Canvas>();

                    root = canvas != null ? canvas.gameObject : sceneImage.gameObject;

                }

            }



            if (root == null)

            {

                s_instance = CreateRuntimeInstance();

            }

            else

            {

                s_instance = root.GetComponent<WeaponChangeHud_V2>();

                if (s_instance == null)

                {

                    s_instance = root.AddComponent<WeaponChangeHud_V2>();

                }

            }



            s_instance.ResolveUiIfNeeded();

            s_instance.EnsureCanvasReady();

            if (hideAfterSetup)

            {

                s_instance.HideInternal();

            }

        }



        private void Awake()

        {

            if (s_instance != null && s_instance != this)

            {

                HideInternal();

                return;

            }



            s_instance = this;

            ResolveUiIfNeeded();

            EnsureCanvasReady();

            HideInternal();

        }



        private void Start()

        {

            EnsureCanvasReady();

            HideInternal();

        }



        private void OnEnable()

        {

            EnsureCanvasReady();

        }



        private void OnDestroy()

        {

            if (s_instance == this)

            {

                s_instance = null;

            }

        }



        private void ShowWeaponSwitchInternal(HeroWeaponDefinition_V2 weaponDefinition)

        {

            ResolveUiIfNeeded();

            if (weaponDefinition == null || _weaponChangeImage == null || _weaponChangeText == null)

            {

                HideInternal();

                return;

            }



            if (_autoHideRoutine != null)

            {

                StopCoroutine(_autoHideRoutine);

                _autoHideRoutine = null;

            }



            EnsureCanvasReady();

            SetHudVisible(true);

            SetText(ResolveWeaponLabel(weaponDefinition));

            ApplyPreviewSprite(WeaponHudPreviewCatalog_V2.Resolve(weaponDefinition), weaponDefinition);

            Canvas.ForceUpdateCanvases();

            ApplyWeaponChangeLayout();



            if (_autoHideSeconds > 0f)

            {

                _autoHideRoutine = StartCoroutine(AutoHideAfterDelay(_autoHideSeconds));

            }

        }



        private static string ResolveWeaponLabel(HeroWeaponDefinition_V2 weaponDefinition)

        {

            if (weaponDefinition == null)

            {

                return string.Empty;

            }



            if (!string.IsNullOrWhiteSpace(weaponDefinition.DisplayName))

            {

                return weaponDefinition.DisplayName;

            }



            return weaponDefinition.WeaponType.ToString();

        }



        private IEnumerator AutoHideAfterDelay(float seconds)

        {

            yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, seconds));

            HideInternal();

            _autoHideRoutine = null;

        }



        private void HideInternal()

        {

            if (_autoHideRoutine != null)

            {

                StopCoroutine(_autoHideRoutine);

                _autoHideRoutine = null;

            }



            SetText(string.Empty);

            ApplyPreviewSprite(null, null);

            SetHudVisible(false);

        }



        private void ApplyWeaponChangeLayout()

        {

            if (_hudRect != null && !IsCanvasRect(_hudRect))

            {

                ApplyScreenCenterAnchors(_hudRect);

                _hudRect.anchoredPosition = Vector2.zero;

            }



            if (_weaponChangeImage == null && _weaponChangeText == null)

            {

                return;

            }



            if (_weaponChangeText != null && _weaponChangeTextFontSize > 0f)

            {

                _weaponChangeText.enableAutoSizing = false;

                _weaponChangeText.fontSize = _weaponChangeTextFontSize;

                _weaponChangeText.alignment = TextAlignmentOptions.Center;

                _weaponChangeText.rectTransform.sizeDelta = new Vector2(_previewMaxWidth, _weaponChangeTextFontSize * 1.35f);

            }



            if (_weaponChangeText != null)

            {

                _weaponChangeText.ForceMeshUpdate();

            }



            float imageHeight = _weaponChangeImage != null

                ? _weaponChangeImage.rectTransform.sizeDelta.y

                : 0f;

            float textHeight = _weaponChangeText != null

                ? _weaponChangeText.preferredHeight

                : 0f;

            float gap = Mathf.Max(0f, _imageTextGap);

            float stackHeight = imageHeight + gap + textHeight;



            if (_weaponChangeImage != null)

            {

                RectTransform imageRect = _weaponChangeImage.rectTransform;

                ApplyScreenCenterAnchors(imageRect);

                float imageY = stackHeight * 0.5f - imageHeight * 0.5f;

                imageRect.anchoredPosition = new Vector2(0f, imageY);

            }



            if (_weaponChangeText != null)

            {

                RectTransform textRect = _weaponChangeText.rectTransform;

                ApplyScreenCenterAnchors(textRect);

                float textY = -stackHeight * 0.5f + textHeight * 0.5f;

                textRect.anchoredPosition = new Vector2(0f, textY);

            }

        }



        private static void ApplyScreenCenterAnchors(RectTransform rect)

        {

            if (rect == null)

            {

                return;

            }



            rect.anchorMin = new Vector2(0.5f, 0.5f);

            rect.anchorMax = new Vector2(0.5f, 0.5f);

            rect.pivot = new Vector2(0.5f, 0.5f);

        }



        private static bool IsCanvasRect(RectTransform rect)

        {

            return rect != null && rect.GetComponent<Canvas>() != null;

        }



        private void ResolveUiIfNeeded()

        {

            if (_didResolveUi &&

                _weaponChangeImage != null &&

                _weaponChangeText != null &&

                _weaponChangeCanvas != null)

            {

                return;

            }



            _didResolveUi = false;



            if (_hudRoot == null && !string.IsNullOrWhiteSpace(_rootObjectName))

            {

                _hudRoot = gameObject.name == _rootObjectName

                    ? gameObject

                    : FindSceneObjectByName(_rootObjectName);

            }



            if (_hudRoot == null)

            {

                _hudRoot = gameObject;

            }



            if (_weaponChangeImage == null && !string.IsNullOrWhiteSpace(_weaponChangeImageObjectName))

            {

                _weaponChangeImage = FindUiComponentInChildren<Image>(_weaponChangeImageObjectName);

                if (_weaponChangeImage == null)

                {

                    _weaponChangeImage = FindSceneImageByName(_weaponChangeImageObjectName);

                }

            }



            if (_weaponChangeText == null && !string.IsNullOrWhiteSpace(_weaponChangeTextObjectName))

            {

                _weaponChangeText = FindUiComponentInChildren<TMP_Text>(_weaponChangeTextObjectName);

                if (_weaponChangeText == null)

                {

                    _weaponChangeText = FindSceneTextByName(_weaponChangeTextObjectName);

                }

            }



            EnsureRuntimeUiIfMissing();



            if (_contentRoot == null &&

                _weaponChangeImage != null &&

                _weaponChangeText != null &&

                _weaponChangeImage.transform.parent == _weaponChangeText.transform.parent &&

                _weaponChangeImage.transform.parent != null &&

                _weaponChangeImage.transform.parent.GetComponent<Canvas>() == null)

            {

                _contentRoot = _weaponChangeImage.transform.parent.gameObject;

            }



            if (_hudRect == null)

            {

                if (_contentRoot != null)

                {

                    _hudRect = _contentRoot.GetComponent<RectTransform>();

                }

                else if (_weaponChangeImage != null && _weaponChangeText != null &&

                    _weaponChangeImage.transform.parent == _weaponChangeText.transform.parent &&

                    _weaponChangeImage.transform.parent is RectTransform sharedParent &&

                    sharedParent.GetComponent<Canvas>() == null)

                {

                    _hudRect = sharedParent;

                }

                else if (_weaponChangeImage != null)

                {

                    _hudRect = _weaponChangeImage.rectTransform;

                }

                else if (_weaponChangeText != null)

                {

                    _hudRect = _weaponChangeText.rectTransform;

                }

                else if (_hudRoot != null)

                {

                    _hudRect = _hudRoot.GetComponent<RectTransform>();

                }

            }



            _weaponChangeCanvas = ResolveWeaponChangeCanvas();

            _didResolveUi = _weaponChangeCanvas != null &&

                             _weaponChangeImage != null &&

                             _weaponChangeText != null;

        }



        private void EnsureRuntimeUiIfMissing()

        {

            if (_hudRoot == null)

            {

                _hudRoot = gameObject;

            }



            Canvas canvas = ResolveWeaponChangeCanvas();

            if (canvas == null)

            {

                canvas = _hudRoot.GetComponent<Canvas>();

                if (canvas == null)

                {

                    canvas = _hudRoot.AddComponent<Canvas>();

                }



                if (_hudRoot.GetComponent<CanvasScaler>() == null)

                {

                    _hudRoot.AddComponent<CanvasScaler>();

                }



                if (_hudRoot.GetComponent<GraphicRaycaster>() == null)

                {

                    _hudRoot.AddComponent<GraphicRaycaster>();

                }

            }



            _weaponChangeCanvas = canvas;



            if (_contentRoot == null)

            {

                Transform contentTransform = _hudRoot.transform.Find(DefaultContentObjectName);

                if (contentTransform == null)

                {

                    GameObject contentGo = new GameObject(DefaultContentObjectName, typeof(RectTransform));

                    contentGo.transform.SetParent(_hudRoot.transform, false);

                    StretchFull(contentGo.GetComponent<RectTransform>());

                    _contentRoot = contentGo;

                }

                else

                {

                    _contentRoot = contentTransform.gameObject;

                }

            }



            Transform contentParent = _contentRoot.transform;



            if (_weaponChangeImage == null)

            {

                Transform imageTransform = contentParent.Find(_weaponChangeImageObjectName);

                if (imageTransform != null)

                {

                    _weaponChangeImage = imageTransform.GetComponent<Image>();

                }



                if (_weaponChangeImage == null)

                {

                    GameObject imageGo = new GameObject(_weaponChangeImageObjectName, typeof(RectTransform), typeof(Image));

                    imageGo.transform.SetParent(contentParent, false);

                    _weaponChangeImage = imageGo.GetComponent<Image>();

                    _weaponChangeImage.raycastTarget = false;

                }

            }



            if (_weaponChangeText == null)

            {

                Transform textTransform = contentParent.Find(_weaponChangeTextObjectName);

                if (textTransform != null)

                {

                    _weaponChangeText = textTransform.GetComponent<TMP_Text>();

                }



                if (_weaponChangeText == null)

                {

                    GameObject textGo = new GameObject(_weaponChangeTextObjectName, typeof(RectTransform), typeof(TextMeshProUGUI));

                    textGo.transform.SetParent(contentParent, false);

                    TMP_Text text = textGo.GetComponent<TextMeshProUGUI>();

                    TMP_FontAsset font = ResolveHudTmpFont();

                    if (font != null)

                    {

                        text.font = font;

                    }



                    text.raycastTarget = false;

                    text.alignment = TextAlignmentOptions.Center;

                    text.color = Color.white;

                    _weaponChangeText = text;

                }

            }



            if (_hudRect == null && _contentRoot != null)

            {

                _hudRect = _contentRoot.GetComponent<RectTransform>();

            }

        }



        private static WeaponChangeHud_V2 CreateRuntimeInstance()

        {

            GameObject root = new GameObject(

                DefaultRootObjectName,

                typeof(RectTransform),

                typeof(Canvas),

                typeof(CanvasScaler),

                typeof(GraphicRaycaster));

            StretchFull(root.GetComponent<RectTransform>());



            GameObject contentGo = new GameObject(DefaultContentObjectName, typeof(RectTransform));

            contentGo.transform.SetParent(root.transform, false);

            StretchFull(contentGo.GetComponent<RectTransform>());



            GameObject imageGo = new GameObject(DefaultImageObjectName, typeof(RectTransform), typeof(Image));

            imageGo.transform.SetParent(contentGo.transform, false);

            Image image = imageGo.GetComponent<Image>();

            image.raycastTarget = false;



            GameObject textGo = new GameObject(DefaultTextObjectName, typeof(RectTransform), typeof(TextMeshProUGUI));

            textGo.transform.SetParent(contentGo.transform, false);

            TextMeshProUGUI text = textGo.GetComponent<TextMeshProUGUI>();

            TMP_FontAsset font = ResolveHudTmpFont();

            if (font != null)

            {

                text.font = font;

            }



            text.raycastTarget = false;

            text.alignment = TextAlignmentOptions.Center;

            text.color = Color.white;



            return root.AddComponent<WeaponChangeHud_V2>();

        }



        private static TMP_FontAsset ResolveHudTmpFont()

        {

            TMP_Text reference = FindAnyObjectByType<TMP_Text>(FindObjectsInactive.Include);

            return reference != null ? reference.font : null;

        }



        private Canvas ResolveWeaponChangeCanvas()

        {

            Canvas canvas = GetComponent<Canvas>();

            if (canvas != null)

            {

                return canvas;

            }



            if (_hudRoot != null)

            {

                canvas = _hudRoot.GetComponent<Canvas>();

                if (canvas != null)

                {

                    return canvas;

                }



                canvas = _hudRoot.GetComponentInChildren<Canvas>(true);

                if (canvas != null)

                {

                    return canvas;

                }

            }



            return GetComponentInChildren<Canvas>(true);

        }



        private void EnsureCanvasReady()

        {

            ResolveUiIfNeeded();

            if (_hudRoot != null)

            {

                _hudRoot.SetActive(true);

            }



            gameObject.SetActive(true);

            enabled = true;

            DetachToSceneRootIfNeeded();



            Canvas canvas = _weaponChangeCanvas != null ? _weaponChangeCanvas : ResolveWeaponChangeCanvas();

            if (canvas == null)

            {

                return;

            }



            _weaponChangeCanvas = canvas;

            RectTransform canvasRect = canvas.transform as RectTransform;

            if (canvasRect == null)

            {

                return;

            }



            if (canvasRect.localScale.sqrMagnitude < 0.001f)

            {

                canvasRect.localScale = Vector3.one;

            }



            StretchFull(canvasRect);

            canvas.enabled = true;

            canvas.overrideSorting = true;

            canvas.sortingOrder = Mathf.Max(canvas.sortingOrder, _canvasSortingOrder);

            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            canvas.worldCamera = null;



            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();

            if (scaler == null)

            {

                scaler = canvas.gameObject.AddComponent<CanvasScaler>();

            }



            SyncCanvasScalerFromGameplayHud(scaler);

            if (canvas.GetComponent<GraphicRaycaster>() == null)

            {

                canvas.gameObject.AddComponent<GraphicRaycaster>();

            }

        }



        // Same pattern as HUD-Sprites-Canvas: reparent the whole WeaponChange root so HUD-Canvas hide/scale cannot suppress it.

        private void DetachToSceneRootIfNeeded()

        {

            Transform host = _hudRoot != null ? _hudRoot.transform : transform;

            if (host.parent != null)

            {

                host.SetParent(null, false);

            }

        }



        private static void SyncCanvasScalerFromGameplayHud(CanvasScaler targetScaler)

        {

            if (targetScaler == null)

            {

                return;

            }



            Transform hudCanvas = FindSceneTransformByName("HUD-Canvas");

            CanvasScaler sourceScaler = hudCanvas != null ? hudCanvas.GetComponent<CanvasScaler>() : null;

            if (sourceScaler != null)

            {

                targetScaler.uiScaleMode = sourceScaler.uiScaleMode;

                targetScaler.referenceResolution = sourceScaler.referenceResolution;

                targetScaler.screenMatchMode = sourceScaler.screenMatchMode;

                targetScaler.matchWidthOrHeight = sourceScaler.matchWidthOrHeight;

                return;

            }



            targetScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;

            targetScaler.referenceResolution = new Vector2(1920f, 1080f);

            targetScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

            targetScaler.matchWidthOrHeight = 0.5f;

        }



        private static Transform FindSceneTransformByName(string exactName)

        {

            Transform[] transforms = FindObjectsByType<Transform>(FindObjectsInactive.Include);

            for (int i = 0; i < transforms.Length; i++)

            {

                Transform candidate = transforms[i];

                if (candidate != null && candidate.name.Equals(exactName, System.StringComparison.Ordinal))

                {

                    return candidate;

                }

            }



            return null;

        }



        private static void StretchFull(RectTransform rect)

        {

            rect.anchorMin = Vector2.zero;

            rect.anchorMax = Vector2.one;

            rect.pivot = new Vector2(0.5f, 0.5f);

            rect.anchoredPosition = Vector2.zero;

            rect.sizeDelta = Vector2.zero;

            if (rect.localScale.sqrMagnitude < 0.001f)

            {

                rect.localScale = Vector3.one;

            }

        }



        private T FindUiComponentInChildren<T>(string objectName) where T : Component

        {

            Transform searchRoot = _hudRoot != null ? _hudRoot.transform : transform;

            Transform[] transforms = searchRoot.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < transforms.Length; i++)

            {

                Transform candidate = transforms[i];

                if (candidate == null || candidate.name != objectName)

                {

                    continue;

                }



                T component = candidate.GetComponent<T>();

                if (component != null)

                {

                    return component;

                }

            }



            return null;

        }



        private static GameObject FindSceneObjectByName(string objectName)

        {

            Transform[] transforms = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            for (int i = 0; i < transforms.Length; i++)

            {

                Transform candidate = transforms[i];

                if (candidate != null && candidate.name == objectName)

                {

                    return candidate.gameObject;

                }

            }



            return null;

        }



        private static Image FindSceneImageByName(string objectName)

        {

            Image[] images = FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            for (int i = 0; i < images.Length; i++)

            {

                Image image = images[i];

                if (image != null && image.name == objectName)

                {

                    return image;

                }

            }



            return null;

        }



        private static TMP_Text FindSceneTextByName(string objectName)

        {

            TMP_Text[] texts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            for (int i = 0; i < texts.Length; i++)

            {

                TMP_Text text = texts[i];

                if (text != null && text.name == objectName)

                {

                    return text;

                }

            }



            return null;

        }



        private void ApplyPreviewSprite(Sprite sprite, HeroWeaponDefinition_V2 weaponDefinition)

        {

            if (_weaponChangeImage == null)

            {

                return;

            }



            CacheImageBaseSizeIfNeeded();

            if (sprite == null)

            {

                _weaponChangeImage.enabled = false;

                _weaponChangeImage.sprite = null;

                return;

            }



            float scale = ResolvePreviewImageScale(sprite, weaponDefinition);

            _weaponChangeImage.rectTransform.sizeDelta = ComputePreviewSize(sprite, scale);

            _weaponChangeImage.sprite = sprite;

            _weaponChangeImage.preserveAspect = _preserveImageAspect;

            _weaponChangeImage.color = Color.white;

            _weaponChangeImage.enabled = true;

            _weaponChangeImage.gameObject.SetActive(true);

        }



        private Vector2 ComputePreviewSize(Sprite sprite, float scale)

        {

            if (sprite == null)

            {

                return _imageBaseSize;

            }



            float spriteWidth = Mathf.Max(1f, sprite.rect.width);

            float spriteHeight = Mathf.Max(1f, sprite.rect.height);

            float targetWidth = Mathf.Max(16f, _previewMaxWidth * Mathf.Max(0.05f, scale));

            float aspect = spriteHeight / spriteWidth;

            return new Vector2(targetWidth, targetWidth * aspect);

        }



        private float ResolvePreviewImageScale(Sprite sprite, HeroWeaponDefinition_V2 weaponDefinition)

        {

            float scale = 1f;

            if (sprite != null &&

                _largeWeaponPreviewImageScale > 1f &&

                sprite.rect.width > sprite.rect.height * 1.15f)

            {

                scale = _largeWeaponPreviewImageScale;

            }



            if (weaponDefinition != null && weaponDefinition.WeaponType == WeaponType.Colt45)

            {

                return Mathf.Clamp(_colt45PreviewScale, 0.1f, 1f);

            }



            return scale;

        }



        private void CacheImageBaseSizeIfNeeded()

        {

            if (_didCacheImageBaseSize || _weaponChangeImage == null)

            {

                return;

            }



            Vector2 size = _weaponChangeImage.rectTransform.sizeDelta;

            if (size.x > 0f && size.y > 0f)

            {

                _imageBaseSize = size;

            }



            _didCacheImageBaseSize = true;

        }



        private void SetText(string value)

        {

            if (_weaponChangeText != null)

            {

                _weaponChangeText.text = value ?? string.Empty;

            }

        }



        private void SetHudVisible(bool visible)

        {

            EnsureCanvasReady();



            if (_contentRoot != null)

            {

                _contentRoot.SetActive(true);

            }



            if (_weaponChangeImage != null)

            {

                EnsureParentChainActive(_weaponChangeImage.transform);

                _weaponChangeImage.enabled = visible;

                _weaponChangeImage.gameObject.SetActive(visible);

            }



            if (_weaponChangeText != null)

            {

                EnsureParentChainActive(_weaponChangeText.transform);

                _weaponChangeText.enabled = visible;

                _weaponChangeText.gameObject.SetActive(visible);

            }

        }



        private static void EnsureParentChainActive(Transform leaf)

        {

            Transform walk = leaf;

            while (walk != null)

            {

                if (!walk.gameObject.activeSelf)

                {

                    walk.gameObject.SetActive(true);

                }



                if (walk.GetComponent<Canvas>() != null)

                {

                    break;

                }



                walk = walk.parent;

            }

        }

    }

}


