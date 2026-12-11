using iStick2War;
using UnityEngine;

namespace iStick2War_V2
{
    /*
     * WeaponHudPreviewCatalog_V2 — fallback weapon icons for WeaponChangeHud_V2 (e.g. Colt 45, not sold in shop).
     * Loaded from Resources/iStick2War/WeaponHudPreviewCatalog_V2.asset; shop previews take priority when present.
     */
    [CreateAssetMenu(
        fileName = "WeaponHudPreviewCatalog_V2",
        menuName = "iStick2War/UI/Weapon HUD Preview Catalog V2")]
    public sealed class WeaponHudPreviewCatalog_V2 : ScriptableObject
    {
        [System.Serializable]
        private struct Entry
        {
            public WeaponType weaponType;
            public Sprite sprite;
        }

        [SerializeField] private Entry[] _entries;

        private static WeaponHudPreviewCatalog_V2 s_loadedCatalog;

        public static Sprite Resolve(HeroWeaponDefinition_V2 weaponDefinition)
        {
            if (weaponDefinition == null)
            {
                return null;
            }

            if (weaponDefinition.UiPreviewSprite != null)
            {
                return weaponDefinition.UiPreviewSprite;
            }

            ShopPanel_V2 shopPanel = Object.FindAnyObjectByType<ShopPanel_V2>(FindObjectsInactive.Include);
            if (shopPanel != null &&
                shopPanel.TryResolveWeaponPreviewSprite(weaponDefinition, out Sprite shopSprite))
            {
                return shopSprite;
            }

            EnsureLoaded();
            if (s_loadedCatalog != null &&
                s_loadedCatalog.TryGetSprite(weaponDefinition.WeaponType, out Sprite catalogSprite))
            {
                return catalogSprite;
            }

            return null;
        }

        private static void EnsureLoaded()
        {
            if (s_loadedCatalog != null)
            {
                return;
            }

            s_loadedCatalog = Resources.Load<WeaponHudPreviewCatalog_V2>("iStick2War/WeaponHudPreviewCatalog_V2");
        }

        private bool TryGetSprite(WeaponType weaponType, out Sprite sprite)
        {
            if (_entries != null)
            {
                for (int i = 0; i < _entries.Length; i++)
                {
                    Entry entry = _entries[i];
                    if (entry.weaponType == weaponType && entry.sprite != null)
                    {
                        sprite = entry.sprite;
                        return true;
                    }
                }
            }

            sprite = null;
            return false;
        }
    }
}
