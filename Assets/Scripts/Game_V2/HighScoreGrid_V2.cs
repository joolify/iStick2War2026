using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace iStick2War_V2
{
    /*
     * HighScoreGrid_V2 - fills HighScoreGrid with "<date> <score>" rows from survival history.
     * cs_regular SDF renders "-" as a hero sprite; hyphens use <font="LiberationSans SDF"> via rich text.
     *
     * NAVIGATION: HighScorePanel_V2.cs, SurvivalHighScoreService_V2.cs
     */
    [DisallowMultipleComponent]
    [AddComponentMenu("iStick2War/High Score Grid V2")]
    public sealed class HighScoreGrid_V2 : MonoBehaviour
    {
        private const string GridObjectName = "HighScoreGrid";
        private const string RowNamePrefix = "HighScoreRow_";
        private const string PrimaryFontAssetName = "cs_regular SDF";
        private const string HyphenFontAssetName = "LiberationSans SDF";
        private const string HyphenFontResourcesPath = "Fonts & Materials/LiberationSans SDF";

        [SerializeField] private TMP_FontAsset _primaryFont;
        [SerializeField] private TMP_FontAsset _hyphenFont;
        [SerializeField] private float _rowHeight = 32f;
        [SerializeField] private float _rowSpacing = 12f;
        [SerializeField] private float _fontSize = 28f;
        [SerializeField] private string _emptyGridText = "No high scores yet.";
        [SerializeField] private string _rowFormat = "{0}  {1}";
        [SerializeField] private string _scoreFormat = "Wave {0} · {1} kills";

        private Color _resolvedColor = Color.black;
        private bool _didResolveTypography;
        private string _hyphenRichTextToken;

        public static void RefreshUnderPanel(Transform highScorePanelRoot)
        {
            if (highScorePanelRoot == null)
            {
                return;
            }

            RectTransform grid = FindChildRect(highScorePanelRoot, GridObjectName);
            if (grid == null)
            {
                return;
            }

            HighScoreGrid_V2 presenter = grid.GetComponent<HighScoreGrid_V2>();
            if (presenter == null)
            {
                presenter = grid.gameObject.AddComponent<HighScoreGrid_V2>();
            }

            presenter.Refresh();
        }

        public void Refresh()
        {
            EnsureLayoutGroup();
            ResolveTypographyIfNeeded();
            ClearGeneratedRows();

            SurvivalHighScoreEntry_V2[] entries = SurvivalHighScoreService_V2.GetHistoryEntriesNewestFirst();
            if (entries == null || entries.Length == 0)
            {
                CreateRow(ApplyHyphenFontTags(_emptyGridText));
                return;
            }

            for (int i = 0; i < entries.Length; i++)
            {
                CreateRow(ApplyHyphenFontTags(FormatEntryLine(entries[i])));
            }
        }

        private string FormatEntryLine(SurvivalHighScoreEntry_V2 entry)
        {
            string score = string.Format(_scoreFormat, entry.wave, entry.kills);
            return string.Format(_rowFormat, entry.recordedAt, score);
        }

        private void EnsureLayoutGroup()
        {
            VerticalLayoutGroup layout = GetComponent<VerticalLayoutGroup>();
            if (layout == null)
            {
                layout = gameObject.AddComponent<VerticalLayoutGroup>();
            }

            layout.enabled = true;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.spacing = _rowSpacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
        }

        private void ClearGeneratedRows()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child != null && child.name.StartsWith(RowNamePrefix, System.StringComparison.Ordinal))
                {
                    Destroy(child.gameObject);
                }
            }
        }

        private void CreateRow(string line)
        {
            GameObject rowGo = new GameObject(RowNamePrefix + transform.childCount, typeof(RectTransform));
            rowGo.transform.SetParent(transform, false);

            RectTransform rowRect = rowGo.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(1f, 1f);
            rowRect.pivot = new Vector2(0f, 1f);
            rowRect.sizeDelta = new Vector2(0f, _rowHeight);

            LayoutElement layoutElement = rowGo.AddComponent<LayoutElement>();
            layoutElement.minHeight = _rowHeight;
            layoutElement.preferredHeight = _rowHeight;

            TextMeshProUGUI text = rowGo.AddComponent<TextMeshProUGUI>();
            text.richText = true;
            text.text = line ?? string.Empty;
            text.fontSize = _fontSize;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            text.spriteAsset = null;
            if (_primaryFont != null)
            {
                text.font = _primaryFont;
            }

            text.color = _resolvedColor;
        }

        private string ApplyHyphenFontTags(string value)
        {
            if (string.IsNullOrEmpty(value) || string.IsNullOrEmpty(_hyphenRichTextToken))
            {
                return value;
            }

            if (value.IndexOf('-') < 0)
            {
                return value;
            }

            return value.Replace("-", _hyphenRichTextToken);
        }

        private void ResolveTypographyIfNeeded()
        {
            if (_didResolveTypography)
            {
                return;
            }

            if (_primaryFont == null)
            {
                _primaryFont = FindFontAssetByName(PrimaryFontAssetName);
            }

            if (_hyphenFont == null)
            {
                _hyphenFont = Resources.Load<TMP_FontAsset>(HyphenFontResourcesPath);
                if (_hyphenFont == null)
                {
                    _hyphenFont = FindFontAssetByName(HyphenFontAssetName);
                }
            }

            TMP_Text reference = GetComponentInParent<TMP_Text>(true);
            if (reference == null)
            {
                reference = FindAnyObjectByType<TMP_Text>(FindObjectsInactive.Include);
            }

            if (_primaryFont == null && reference != null)
            {
                _primaryFont = reference.font;
            }

            if (reference != null)
            {
                _resolvedColor = reference.color;
            }

            BuildHyphenRichTextToken();
            _didResolveTypography = true;
        }

        private void BuildHyphenRichTextToken()
        {
            if (_hyphenFont == null)
            {
                _hyphenRichTextToken = null;
                return;
            }

            // TMP rich text uses font= (not face=). Material name matches the font asset name here.
            _hyphenRichTextToken =
                $"<font=\"{_hyphenFont.name}\" material=\"{_hyphenFont.name}\">-</font>";
        }

        private static TMP_FontAsset FindFontAssetByName(string fontAssetName)
        {
            if (string.IsNullOrWhiteSpace(fontAssetName))
            {
                return null;
            }

            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < fonts.Length; i++)
            {
                TMP_FontAsset font = fonts[i];
                if (font != null && font.name.Equals(fontAssetName, System.StringComparison.Ordinal))
                {
                    return font;
                }
            }

            return null;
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
    }
}
