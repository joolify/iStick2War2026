using iStick2War;
using Spine.Unity;
using UnityEngine;

namespace iStick2War_V2
{
    /*
 * HeroWeaponDefinition_V2 (Authoring / tuning asset)
 *
 * PURPOSE:
 * ScriptableObject “recipe” for one hero weapon: identity, hit-scan / projectile tuning, damage
 * vs infantry vs aircraft, and Spine AnimationReferenceAssets for HeroView_V2.
 *
 * ---------------------------------------------------------
 * RESPONSIBILITIES:
 *
 * - Serialize designer-tunable numbers (fire rate, range, ammo, reload, optional projectile prefab)
 * - Expose read-only properties with safe clamps (Mathf.Max, Clamp) for runtime consumers
 *
 * ---------------------------------------------------------
 * ❌ MUST NOT DO:
 *
 * - Hold runtime-only state (magazine count lives on HeroWeaponRuntimeState_V2)
 * - Execute shooting, reload timers, or pooling
 *
 * ---------------------------------------------------------
 * DESIGN PRINCIPLE:
 *
 * Data-only asset loaded by HeroWeaponSystem_V2 / inventory; safe to duplicate per weapon type
 * and tweak in the Unity Inspector without touching gameplay code.
 */
    [CreateAssetMenu(
        fileName = "HeroWeaponDefinition_V2",
        menuName = "iStick2War/Hero V2/Weapon Definition")]
    public sealed class HeroWeaponDefinition_V2 : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private WeaponType _weaponType = WeaponType.Thompson;
        [SerializeField] private string _displayName = "Thompson";

        [Header("Combat")]
        [SerializeField] private int _maxAmmo = 30;
        [SerializeField] private float _fireRate = 0.1f;
        [SerializeField] private float _reloadDuration = 0.5f;
        [SerializeField] private float _baseDamage = 30f;
        [Tooltip("Damage to aircraft (helicopter). Below zero = use BaseDamage.")]
        [SerializeField] private float _damageVsAircraft = -1f;
        [SerializeField] private float _range = 100f;
        [SerializeField] private int _maxReserveAmmo = 90;
        [Tooltip("Rounds in magazine when the weapon enters the loadout. 0 = buy ammo in shop.")]
        [SerializeField] private int _startingMagazineAmmo = 0;
        [Tooltip("Reserve rounds when the weapon enters the loadout. 0 = buy ammo in shop.")]
        [SerializeField] private int _startingReserveAmmo = 0;
        [SerializeField] private bool _debugDrawShotRay = true;

        [Header("Projectile (optional)")]
        [SerializeField] private bool _useProjectile = false;
        [SerializeField] private GameObject _projectilePrefab;
        [SerializeField] private float _projectileSpeed = 14f;
        [SerializeField] private float _projectileLifetime = 5f;

        [Header("Presentation")]
        [Tooltip("Optional HUD icon for weapon-switch toast and other UI (e.g. Colt 45, not in shop).")]
        [SerializeField] private Sprite _uiPreviewSprite;
        [SerializeField] private AnimationReferenceAsset _idleAnimation;
        [SerializeField] private AnimationReferenceAsset _aimAnimation;
        [SerializeField] private AnimationReferenceAsset _shootAnimation;
        [SerializeField] private AnimationReferenceAsset _runAnimation;
        [SerializeField] private AnimationReferenceAsset _jumpAnimation;
        [SerializeField] private AnimationReferenceAsset _reloadAnimation;
        [SerializeField] private AnimationReferenceAsset _dryFireAnimation;

        public WeaponType WeaponType => _weaponType;
        public string DisplayName => _displayName;
        public int MaxAmmo => Mathf.Max(1, _maxAmmo);
        public float FireRate => Mathf.Max(0.01f, _fireRate);
        public float ReloadDuration => Mathf.Max(0.01f, _reloadDuration);
        public float BaseDamage => Mathf.Max(0f, _baseDamage);
        /// <summary>Damage applied to aircraft (AircraftHealth_V2). If unset on asset (negative), uses BaseDamage.</summary>
        public float DamageVsAircraft => _damageVsAircraft < 0f ? BaseDamage : Mathf.Max(0f, _damageVsAircraft);
        public float Range => Mathf.Max(1f, _range);
        public int MaxReserveAmmo => Mathf.Max(0, _maxReserveAmmo);
        public int StartingMagazineAmmo => Mathf.Clamp(_startingMagazineAmmo, 0, MaxAmmo);
        public int StartingReserveAmmo => Mathf.Clamp(_startingReserveAmmo, 0, MaxReserveAmmo);
        public bool DebugDrawShotRay => _debugDrawShotRay;
        public bool UseProjectile => _useProjectile;
        public GameObject ProjectilePrefab => _projectilePrefab;
        public float ProjectileSpeed => Mathf.Max(0.1f, _projectileSpeed);
        public float ProjectileLifetime => Mathf.Max(0.1f, _projectileLifetime);
        public Sprite UiPreviewSprite => _uiPreviewSprite;
        public AnimationReferenceAsset IdleAnimation => _idleAnimation;
        public AnimationReferenceAsset AimAnimation => _aimAnimation;
        public AnimationReferenceAsset ShootAnimation => _shootAnimation;
        public AnimationReferenceAsset RunAnimation => _runAnimation;
        public AnimationReferenceAsset JumpAnimation => _jumpAnimation;
        public AnimationReferenceAsset ReloadAnimation => _reloadAnimation;
        public AnimationReferenceAsset DryFireAnimation => _dryFireAnimation;
    }
}
