using Assets.Scripts.Components;
using iStick2War;
using Spine;
using Spine.Unity;
using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace iStick2War_V2
{
    /*
 * ParatrooperView_V2 (Visual & presentation layer)
 *
 * PURPOSE:
 * Spine + VFX + audio hooks for the paratrooper: plays tracks from StickmanBodyState, hit reactions,
 * gibs, death visuals, and subscribes to damage / state events. Does not own HP, AI, or weapon hit tests.
 *
 * ---------------------------------------------------------
 * TYPICAL WIRING
 *
 * - ParatrooperStateMachine_V2.OnStateChanged → clip selection
 * - ParatrooperDamageReceiver_V2 / root events → hit blood, severed parts, death presentation
 *
 * ---------------------------------------------------------
 * ❌ MUST NOT
 *
 * - Apply final damage or change ParatrooperModel_V2 health
 * - Replace ParatrooperSpineEventForwarder_V2 for gameplay-timed Spine events (forwarder → Controller)
 *
 * ---------------------------------------------------------
 * UNITY EXECUTION
 *
 * DefaultExecutionOrder(1000): runs after default Spine so late visual passes see the current pose.
 */
[DefaultExecutionOrder(1000)]
public class ParatrooperView_V2 : MonoBehaviour
{
    private static readonly string[] DefaultGibBoneNames =
    {
        "foot-back",
        "foot-front",
        "gunBone",
        "leg-upper-back",
        "leg-lower-back",
        "leg-upper-front",
        "leg-lower-front",
        "arm-upper-back",
        "arm-lower-back",
        "arm-upper-front",
        "arm-lower-front",
        "chest",
        "head"
    };

    [System.Serializable]
    private class GibPartPrefabEntry
    {
        public string Label;
        public string BoneName;
        public GameObject Prefab;
        public Vector3 LocalOffset = Vector3.zero;
        public float Scale = 1f;
    }

    [Serializable]
    private class SeveredPartEntry
    {
        public BodyPartType BodyPart;
        public string BoneName;
        public GameObject Prefab;
        public List<string> SlotsToHide = new List<string>();
        public Vector3 LocalOffset = Vector3.zero;
        public float Scale = 1f;
    }

    [Serializable]
    private class SeveredPartDropPrefab
    {
        public GameObject Prefab;
        public int Count = 2;
    }

    private static readonly string[] ParachuteKeywords = { "parach", "chute", "canopy", "glide" };
    // Legacy ParatrooperView incremented per spawn so overlapping gliders did not z-fight on the same sorting order.
    private static int s_paratrooperMeshSortingCounter = 1;
    private SkeletonAnimation _skeletonAnimation;
    private ParticleSystem hitEffect;
    private StickmanBodyState _lastStateBeforeChange;
    private bool _deathAnimationLocked;
    private bool _suppressParachuteVisuals;
    private bool _suppressParachuteVisualsForGroundSpawn;
    private bool _groundDeathParachuteLogPrinted;
    private bool _isExploded;
    private Spine.Animation _cachedBurnRunAnimation;
    private Spine.Animation _cachedBurnDeathAnimation;
    private Spine.Animation _cachedBurnGlideAnimation;
    private Spine.Animation _cachedBurnGlideDeathAnimation;

    //Add animation mapping (cleaner than switch)
    private Dictionary<StickmanBodyState, string> animationMap;

    private ParatrooperStateMachine_V2 _stateMachine;
    private ParatrooperModel_V2 _model;
    private ParatrooperController_V2 _controller;
    public Bone _crossHairBone;
    public Bone _aimPointBone;

    [SpineBone(dataField: "_skeletonAnimation")] public string aimPointBoneName = "mp40-aim";
    [SpineBone(dataField: "_skeletonAnimation")] public string crossHairBoneName = "crosshair";
    // mp40_idle still keys aim-weapon-ik on; mix must be forced off after hero death stand-down.
    private const string WeaponAimIkConstraintName = "aim-weapon-ik";
    private const string TorsoAimIkConstraintName = "aim-torso-ik";

    [Header("Animations")]
    public AnimationReferenceAsset _deployAnim;
    public AnimationReferenceAsset _glideAnim;
    public AnimationReferenceAsset _runAnim;
    public AnimationReferenceAsset _landAnim;
    public AnimationReferenceAsset _grenadeAnim;
    public AnimationReferenceAsset _glideDeathAnim;
    public AnimationReferenceAsset _fallDownAnim;
    public AnimationReferenceAsset _landFallDownBackAnim;
    public AnimationReferenceAsset _landFallDownBack2Anim;
    public AnimationReferenceAsset _landFallDownBack3Anim;

    public AnimationReferenceAsset _idleMP40Anim;
    public AnimationReferenceAsset _shootingMP40Anim;
    [Tooltip("Ground electrocute (e.g. Hero Tesla).")]
    public AnimationReferenceAsset electrocutedAnim;
    [Tooltip("Airborne electrocute while gliding / deploying (e.g. Hero Tesla).")]
    public AnimationReferenceAsset glideElectrocuted;
    [Tooltip("Spine slot used by E/electrocuted and E/glide_electrocuted (e.g. Infantry: skeleton-electro). Cleared when leaving those states.")]
    [SerializeField] private string _teslaElectrocuteSlotName = "skeleton-electro";
    [Tooltip("If lethal Tesla electrocute clip never ends (e.g. looped in Spine), death starts after this many seconds.")]
    [SerializeField] private float _teslaElectrocuteDeathFallbackSeconds = 3f;
    [Header("Flamethrower burn animations")]
    public AnimationReferenceAsset _fireRunAnim;
    public AnimationReferenceAsset _fireRunDeathAnim;
    public AnimationReferenceAsset _glideFireAnim;
    public AnimationReferenceAsset _glideFireDeathAnim;
    [Header("Flamethrower burn VFX")]
    [SerializeField] private GameObject _burnFirePrefab;
    [SerializeField] private Vector3 _burnFireLocalOffset = new Vector3(0f, 0.45f, 0f);
    [SerializeField] private bool _debugBurnVfxLogs = false;
    [SerializeField] private bool _debugAnimationLogs = false;
    [SerializeField] private bool _debugParachuteLogs = false;
    [Header("Explosive Death")]
    [SerializeField] private float _gibForce = 9.5f;
    [SerializeField] private float _gibTorque = 220f;
    [SerializeField] private float _gibLifetime = 4f;
    [SerializeField] [Range(0f, 1f)] private float _gibForceMultiplier = 0.25f;
    [SerializeField] private List<GibPartPrefabEntry> _gibPartPrefabs = new List<GibPartPrefabEntry>();
    [SerializeField] private bool _debugGibLogs = true;
    [SerializeField] private string _gibSortingLayerName = "Default";
    [SerializeField] private int _gibSortingOrder = 6000;
    [SerializeField] private float _gibWorldZ = 0f;
    [SerializeField] private string _gibPhysicsLayerName = "";
    [Header("Body part severing")]
    [SerializeField] private List<SeveredPartEntry> _severedPartEntries = new List<SeveredPartEntry>();
    // Physics gib bundle when an arm (upper/lower) is severed.
    [SerializeField] private List<SeveredPartDropPrefab> _armSeverDropPrefabs = new List<SeveredPartDropPrefab>();
    // Physics gib bundle when a leg (upper/lower/foot) is severed.
    [SerializeField] private List<SeveredPartDropPrefab> _legSeverDropPrefabs = new List<SeveredPartDropPrefab>();
    [SerializeField] private float _severedPartLifetime = 5f;
    [SerializeField] private float _severedPartForce = 6.5f;
    [SerializeField] private float _severedPartTorque = 160f;
    [SerializeField] private bool _debugSeverLogs = false;
    [Header("Blood hit VFX (optional)")]
    [Tooltip("Assign a small particle or sprite burst prefab. Leave empty to disable.")]
    [SerializeField] private GameObject _bloodHitPrefab;
    [SerializeField] private float _bloodHitReferenceDamage = 28f;
    [Tooltip("Move splat opposite bullet travel (toward hero) to correct Spine vs hitbox depth.")]
    [SerializeField] private float _bloodHitTowardShooterMeters = 0.022f;
    [Header("Helmet")]
    [SerializeField] private string _helmetSlotName = "helmet";
    [SerializeField] private string _helmetAttachmentName = "naziHelmet";
    [Header("Ground loot drops")]
    [SerializeField] private GameObject _mp40DropPrefab;
    [SerializeField] private GameObject _naziHelmetDropPrefab;
    [SerializeField] private string _gunDropBoneName = "gunBone";
    [SerializeField] private string _headDropBoneName = "head";
    [SerializeField] private string _gunSlotName = "gunSlot";
    [SerializeField] private float _groundLootDropForce = 4.5f;
    [SerializeField] private float _groundLootDropTorque = 120f;
    // Vertical offset when snapping mp40 onto Ground / LandingPoint so overlap separation does not pop it upward.
    [SerializeField] private float _groundLootSpawnClearance = 0.05f;
    [SerializeField] private float _groundLootLifetime = 30f;
    [SerializeField] private string _lootSortingLayerName = "Paratrooper";
    [SerializeField] private int _lootSortingOrder = 120;
    // Physics layer for dropped props; keep off Enemy so living units do not shove loot around.
    [SerializeField] private string _lootPhysicsLayerName = "EnemyLoot";
    [SerializeField] private LayerMask _lootRigidbodyExcludeLayers;
    // When zero, loot only collides with Ground / LandingPoint (never mp40 vs naziHelmet or paratroopers).
    [SerializeField] private LayerMask _lootRigidbodyIncludeLayers;
    [SerializeField] private bool _debugLootDropLogs = false;
    private ParatrooperDamageReceiver_V2 _damageReceiver;
    private GameObject _activeBurnFireVfx;
    private bool _mp40LootDropped;
    private bool _helmetLootDropped;
    private const string DefaultBurnFirePrefabPath = "Assets/Prefabs/Paratrooper/Paratrooper_Fire Variant.prefab";
    private const string DefaultMp40DropPrefabPath = "Assets/Prefabs/Paratrooper/mp40.prefab";
    private const string DefaultNaziHelmetDropPrefabPath = "Assets/Prefabs/Paratrooper/naziHelmet.prefab";
    private static PhysicsMaterial2D s_lootNoBounceMaterial;
    private static bool s_lootLayerCollisionsConfigured;

    private readonly HashSet<BodyPartType> _alreadySeveredParts = new HashSet<BodyPartType>();
    // Stable variant selections so we can re-apply hiding/showing in LateUpdate without flicker.
    private string _torsoShootChoice;
    private string _legUpperShootChoice;
    private string _legLowerShootChoice;
    private string _armUpperShootChoice;

    private float _hidePlaceholderDebugLogWindowStartRealtime = -1f;
    private int _hidePlaceholderDebugLogsInWindow;
    private float _mp40CombatAimResumeUntilUnscaledTime = -1f;

    public void Initialize(
        ParatrooperStateMachine_V2 stateMachine,
        ParatrooperModel_V2 model,
        ParatrooperController_V2 controller,
        ParatrooperDamageReceiver_V2 damageReceiver)
    {
        _skeletonAnimation = GetComponent<SkeletonAnimation>();

        _stateMachine = stateMachine;
        _model = model;
        _controller = controller;

        EnsureDamagePresentationSubscribed(damageReceiver);
        EnsureLootPrefabsResolved();

        _stateMachine.OnStateChanged += HandleStateChanged;
        ResolveAimBones();
        ApplyHelmetAttachment();
    }

    private void ApplyHelmetAttachment()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_helmetSlotName))
        {
            return;
        }

        if (_alreadySeveredParts.Contains(BodyPartType.Head))
        {
            _skeletonAnimation.Skeleton.SetAttachment(_helmetSlotName, null);
            return;
        }

        if (string.IsNullOrWhiteSpace(_helmetAttachmentName))
        {
            return;
        }

        _skeletonAnimation.Skeleton.SetAttachment(_helmetSlotName, _helmetAttachmentName);
    }

    /// <summary>
    /// Pool-safe: re-subscribe after <see cref="Paratrooper.PrepareForSpawn"/> so hits always reach VFX.
    /// </summary>
    public void EnsureDamagePresentationSubscribed(ParatrooperDamageReceiver_V2 damageReceiver)
    {
        if (_damageReceiver != null)
        {
            _damageReceiver.OnDamagePresentation -= HandleDamagePresentation;
        }

        _damageReceiver = damageReceiver;
        if (_damageReceiver != null)
        {
            _damageReceiver.OnDamagePresentation += HandleDamagePresentation;
        }
    }

    private void HandleDamagePresentation(DamageInfo info, float finalDamage)
    {
        if (info.BodyPart == BodyPartType.Head &&
            !info.IsExplosive &&
            info.SourceWeapon != WeaponType.Tesla &&
            info.SourceWeapon != WeaponType.Flamethrower)
        {
            TryDropHelmetLoot(info.HitPoint);
        }

        if (_bloodHitPrefab == null)
        {
            return;
        }

        if (info.SourceWeapon == WeaponType.Tesla || info.SourceWeapon == WeaponType.Flamethrower)
        {
            return;
        }

        BloodHitVfx_V2.Spawn(
            _bloodHitPrefab,
            info.HitPoint,
            info.ShotDirection,
            finalDamage,
            _bloodHitReferenceDamage,
            0f,
            _bloodHitTowardShooterMeters);
    }

    // Infantry setup keys a huge crosshair attachment for aim IK; the bone stays active but the mesh must stay hidden
    // (legacy BaseView clears it in Awake). SetToSetupPose / pooled reuse otherwise shows a blue square behind the unit.
    private void ClearCrosshairSkeletonSlot()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        string slotName = string.IsNullOrWhiteSpace(crossHairBoneName) ? "crosshair" : crossHairBoneName;
        _skeletonAnimation.Skeleton.SetAttachment(slotName, null);
    }

    // Electrocute timelines set skeleton-electro; other clips often do not key that slot, so the attachment can stick
    // until we reset the slot to setup (matches legacy ParatrooperView clear).
    private void ClearTeslaElectrocuteSkeletonSlot()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_teslaElectrocuteSlotName))
        {
            return;
        }

        Slot slot = _skeletonAnimation.Skeleton.FindSlot(_teslaElectrocuteSlotName);
        if (slot == null)
        {
            return;
        }

        slot.SetToSetupPose();
    }

    /// <summary>
    /// <c>E/electrocuted</c> / <c>E/glide_electrocuted</c> key many body slots to empty attachments; most other clips do not
    /// restore them, so the mesh stays hidden until we reset slots to setup and re-apply the active <see cref="AnimationState"/>.
    /// </summary>
    private void RestoreSkeletonAfterTeslaElectrocuteClip()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null || _skeletonAnimation.AnimationState == null)
        {
            return;
        }

        _skeletonAnimation.Skeleton.SetSlotsToSetupPose();
        _skeletonAnimation.AnimationState.Update(0f);
        _skeletonAnimation.AnimationState.Apply(_skeletonAnimation.Skeleton);
        _skeletonAnimation.LateUpdate();
        ClearCrosshairSkeletonSlot();
        ApplyHelmetAttachment();
    }

    private void OnDestroy()
    {
        CancelInvoke(nameof(ResolvePendingTeslaElectrocuteDeathTimeout));
        if (_stateMachine != null)
            _stateMachine.OnStateChanged -= HandleStateChanged;
        if (_damageReceiver != null)
            _damageReceiver.OnDamagePresentation -= HandleDamagePresentation;
    }

    private void HandleStateChanged(StickmanBodyState from, StickmanBodyState to)
    {
        _lastStateBeforeChange = from;
        // View subscribes before Paratrooper; a Die transition may be corrected to GlideDie in the same event.
        // If we play ground death here first, we hide the parachute and show the wrong clip. Always use glide
        // death visuals when dying from parachute deploy/glide.
        if (to == StickmanBodyState.Die &&
            (from == StickmanBodyState.Glide ||
             from == StickmanBodyState.Deploy ||
             from == StickmanBodyState.GlideElectrocuted))
        {
            PlayAnimation(StickmanBodyState.GlideDie);
            return;
        }

        PlayAnimation(to);
    }

    void Start()
    {
        CheckAnimationNames();
        ResolveAimBones();
    }
    
    /// <summary>
    /// Pool-safe reset so a reused instance cannot keep death/explosion visual state from a previous life.
    /// </summary>
    public void ResetVisualStateForSpawn()
    {
        CancelInvoke(nameof(ResolvePendingTeslaElectrocuteDeathTimeout));
        StopBurnVfx();
        _isExploded = false;
        _deathAnimationLocked = false;
        _suppressParachuteVisuals = false;
        _suppressParachuteVisualsForGroundSpawn = false;
        _groundDeathParachuteLogPrinted = false;
        _lastStateBeforeChange = StickmanBodyState.Idle;
        _alreadySeveredParts.Clear();
        _mp40LootDropped = false;
        _helmetLootDropped = false;
        EnsureLootPrefabsResolved();

        if (_skeletonAnimation == null)
        {
            _skeletonAnimation = GetComponent<SkeletonAnimation>();
        }

        if (_skeletonAnimation != null)
        {
            _skeletonAnimation.enabled = true;
            if (_skeletonAnimation.Skeleton != null)
            {
                _skeletonAnimation.Skeleton.SetToSetupPose();
            }
            if (_skeletonAnimation.AnimationState != null)
            {
                _skeletonAnimation.AnimationState.ClearTracks();
                _skeletonAnimation.AnimationState.SetEmptyAnimation(0, 0f);
                _skeletonAnimation.AnimationState.SetEmptyAnimation(1, 0f);
            }
            _skeletonAnimation.Update(0f);
            _skeletonAnimation.LateUpdate();
            ClearTeslaElectrocuteSkeletonSlot();
            ClearCrosshairSkeletonSlot();
            ApplyHelmetAttachment();

            SkeletonRenderer renderer = _skeletonAnimation.GetComponent<SkeletonRenderer>();
            if (renderer != null)
            {
                renderer.enabled = true;
            }
        }

        // Explosion path may have disabled all child renderers; re-enable for pooled reuse.
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                renderers[i].enabled = true;
            }
        }

        // Explosion/ragdoll paths may have disabled body-part scripts + their colliders.
        // Re-enable them for pooled reuse so the paratrooper can move/land and be hittable again.
        ParatrooperBodyPart_V2[] parts = GetComponentsInChildren<ParatrooperBodyPart_V2>(true);
        for (int i = 0; i < parts.Length; i++)
        {
            ParatrooperBodyPart_V2 part = parts[i];
            if (part == null)
            {
                continue;
            }

            part.enabled = true;

            Collider2D[] colliders = part.GetComponents<Collider2D>();
            for (int c = 0; c < colliders.Length; c++)
            {
                if (colliders[c] != null)
                {
                    colliders[c].enabled = true;
                }
            }
        }

        ApplyUniqueSpineMeshSortingOrderForSpawn();
        ResolveAimBones();
    }

    // Each pooled spawn gets a distinct MeshRenderer.sortingOrder so stacked parachutes do not flicker.
    private void ApplyUniqueSpineMeshSortingOrderForSpawn()
    {
        MeshRenderer meshRenderer = ResolveSpineMeshRenderer();
        if (meshRenderer == null)
        {
            return;
        }

        s_paratrooperMeshSortingCounter++;
        if (s_paratrooperMeshSortingCounter >= 30000)
        {
            s_paratrooperMeshSortingCounter = 1;
        }

        meshRenderer.sortingOrder = s_paratrooperMeshSortingCounter;
    }

    private MeshRenderer ResolveSpineMeshRenderer()
    {
        if (_skeletonAnimation == null)
        {
            _skeletonAnimation = GetComponent<SkeletonAnimation>();
        }

        if (_skeletonAnimation != null)
        {
            MeshRenderer onSkeleton = _skeletonAnimation.GetComponent<MeshRenderer>();
            if (onSkeleton != null)
            {
                return onSkeleton;
            }
        }

        return GetComponentInChildren<MeshRenderer>(true);
    }

    public void HandleBodyPartSevered(BodyPartType bodyPart, Vector2 hitPoint, float severity)
    {
        if (_alreadySeveredParts.Contains(bodyPart))
        {
            return;
        }

        SeveredPartEntry entry = FindSeveredPartEntry(bodyPart);
        string boneName = entry != null && !string.IsNullOrWhiteSpace(entry.BoneName)
            ? entry.BoneName
            : ResolveDefaultBoneForBodyPart(bodyPart);

        if (string.IsNullOrWhiteSpace(boneName) || _skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        Bone bone = _skeletonAnimation.Skeleton.FindBone(boneName);
        if (bone == null)
        {
            return;
        }

        _alreadySeveredParts.Add(bodyPart);
        HideSeveredSlots(entry);
        UpdateSkinPlaceholdersAfterSever(bodyPart);
        if (bodyPart == BodyPartType.Head)
        {
            ApplyHelmetAttachment();
            TryDropHelmetLoot(hitPoint);
        }

        if (IsArmSeverDropBodyPart(bodyPart))
        {
            SpawnSeveredPartBundle(_armSeverDropPrefabs, entry, bone, hitPoint, severity);
        }
        else if (IsLegSeverDropBodyPart(bodyPart))
        {
            SpawnSeveredPartBundle(_legSeverDropPrefabs, entry, bone, hitPoint, severity);
        }
        else
        {
            SpawnSeveredPartVisual(entry, bone, hitPoint, severity);
        }
    }

    private static Spine.Animation AnimationFromRef(AnimationReferenceAsset reference)
    {
        return reference != null ? reference.Animation : null;
    }

    private Spine.Animation FindSkeletonAnimation(string animationName)
    {
        if (_skeletonAnimation == null || string.IsNullOrEmpty(animationName))
        {
            return null;
        }

        SkeletonData data = _skeletonAnimation.Skeleton?.Data;
        if (data == null && _skeletonAnimation.skeletonDataAsset != null)
        {
            data = _skeletonAnimation.skeletonDataAsset.GetSkeletonData(false);
        }

        return data?.FindAnimation(animationName);
    }

    private void CheckAnimationNames()
    {
        if (!_deployAnim.name.Equals("E_deploy")) Debug.LogError(nameof(_deployAnim) + " has wrong animation");
        if (!_glideAnim.name.Equals("E_glide")) Debug.LogError(nameof(_glideAnim) + " has wrong animation");
        if (!_landAnim.name.Equals("E_land")) Debug.LogError(nameof(_landAnim) + " has wrong animation");
        if (!_glideDeathAnim.name.Equals("E_glide_death")) Debug.LogError(nameof(_glideDeathAnim) + " has wrong animation");
        if (_fallDownAnim != null && !_fallDownAnim.name.Equals("E_fall_down"))
        {
            Debug.LogError(nameof(_fallDownAnim) + " has wrong animation");
        }
        if (_idleMP40Anim != null && !_idleMP40Anim.name.Equals("E_mp40_idle"))
        {
            Debug.LogError(nameof(_idleMP40Anim) + " has wrong animation");
        }

        if (_shootingMP40Anim != null && !_shootingMP40Anim.name.Equals("E_mp40_shoot"))
        {
            Debug.LogError(nameof(_shootingMP40Anim) + " has wrong animation");
        }
        if (_landFallDownBackAnim == null) Debug.LogError(nameof(_landFallDownBackAnim) + " is missing.");
        if (_landFallDownBack2Anim == null) Debug.LogError(nameof(_landFallDownBack2Anim) + " is missing.");
        if (_landFallDownBack3Anim == null) Debug.LogError(nameof(_landFallDownBack3Anim) + " is missing.");
    }

    private void ApplyParachuteVisibilityForState(
        StickmanBodyState state,
        bool landAfterAirborneDeath,
        bool isDeathState)
    {
        if (_suppressParachuteVisualsForGroundSpawn)
        {
            return;
        }

        if (landAfterAirborneDeath || isDeathState)
        {
            return;
        }

        if (IsAirborneParachuteBodyState(state))
        {
            _suppressParachuteVisuals = false;
            RestoreParachuteSlotVisibilityForAirborneDeathLand();
            return;
        }

        // E/land keys collapsing chute frames; hide again once ground combat starts (grenade / shoot / run).
        if (state == StickmanBodyState.Land)
        {
            _suppressParachuteVisuals = false;
            return;
        }

        _suppressParachuteVisuals = true;
        HideParachuteVisualsForGroundDeath();
    }

    private static bool IsAirborneParachuteBodyState(StickmanBodyState state)
    {
        return state == StickmanBodyState.Deploy ||
               state == StickmanBodyState.Glide ||
               state == StickmanBodyState.GlideElectrocuted;
    }

    /// <summary>
    /// Plays the appropriate animation for the given state.
    /// </summary>
    public void PlayAnimation(StickmanBodyState state)
    {
        if (_isExploded)
        {
            return;
        }

        LogAnimation("PlayAnimation() - State: " + state);
        Spine.Animation nextAnimation = null;
        int trackIndex = 0;
        bool loop = false;
        bool isDeathState = state == StickmanBodyState.Die || state == StickmanBodyState.GlideDie;
        bool landAfterAirborneDeath =
            state == StickmanBodyState.Land &&
            (_lastStateBeforeChange == StickmanBodyState.GlideDie ||
             (_model != null && _model.pendingAirborneDeathLandImpactClip));

        ApplyParachuteVisibilityForState(state, landAfterAirborneDeath, isDeathState);

        if (_deathAnimationLocked && !isDeathState)
        {
            if (!landAfterAirborneDeath)
            {
                LogAnimation($"[ParatrooperView_V2] Ignored animation state {state} because death animation is locked.");
                return;
            }

            _deathAnimationLocked = false;
        }

        // Map state → animation

        switch (state)
        {
            case StickmanBodyState.Deploy:
                nextAnimation = _deployAnim;
                loop = false;
                trackIndex = 1;
                break;
            case StickmanBodyState.Glide:
                nextAnimation = (_model != null && _model.isBurning && _model.burnFromAirborneFlamethrower)
                    ? GetBurnGlideAnimation()
                    : _glideAnim;
                loop = true;
                trackIndex = 1;
                break;
            case StickmanBodyState.Die:
                if (_model != null && _model.suppressDieAnimationFromAirborneImpact)
                {
                    _model.suppressDieAnimationFromAirborneImpact = false;
                    _model.pendingAirborneDeathLandImpactClip = false;
                    LogAnimation("[ParatrooperView_V2] Die skipped (airborne impact already on Land).");
                    return;
                }

                nextAnimation = (_model != null && _model.isBurning)
                    ? GetBurnDeathAnimation()
                    : ResolveFallDownSpineAnimation();
                loop = false;
                trackIndex = 0;
                break;
            case StickmanBodyState.GlideDie:
                if (_model != null && _model.isBurning && _model.burnFromAirborneFlamethrower)
                {
                    nextAnimation = GetBurnGlideDeathAnimation();
                    loop = false;
                    trackIndex = 0;
                    break;
                }

                // Airborne death: E/glide_death first, then glide fall loop until Land plays land_fall_down_back*.
                nextAnimation = ResolveGlideDeathSpineAnimation();
                loop = false;
                trackIndex = 0;
                break;
            case StickmanBodyState.Land:
                ResolveLandClip(landAfterAirborneDeath, out nextAnimation, out trackIndex);
                loop = false;
                break;
            case StickmanBodyState.Idle:
                nextAnimation = ResolveMp40IdleSpineAnimation();
                loop = true;
                trackIndex = 1;
                break;
            case StickmanBodyState.Shoot:
                nextAnimation = _shootingMP40Anim != null
                    ? _shootingMP40Anim.Animation
                    : ResolveMp40IdleSpineAnimation();
                loop = true;
                trackIndex = 1;
                break;
            case StickmanBodyState.Grenade:
                if (_grenadeAnim != null)
                {
                    nextAnimation = _grenadeAnim;
                    loop = false;
                    trackIndex = 0;
                }
                else
                {
                    // Never fall back to MP40 clip in grenade state; keep a looped non-shooting animation so the
                    // character never appears frozen while grenade config is missing.
                    nextAnimation = _glideAnim;
                    loop = true;
                    trackIndex = 1;
                    Debug.LogWarning("[ParatrooperView_V2] Grenade state requested but _grenadeAnim is not assigned. Falling back to looped Glide clip to avoid MP40/static pose.");
                }
                break;
            case StickmanBodyState.Run:
                nextAnimation = (_model != null && _model.isBurning)
                    ? GetBurnRunAnimation()
                    : (_runAnim != null ? _runAnim : _glideAnim);
                loop = true;
                trackIndex = 1;
                break;
            case StickmanBodyState.Electrocuted:
                nextAnimation = AnimationFromRef(electrocutedAnim)
                    ?? FindSkeletonAnimation("E/electrocuted")
                    ?? AnimationFromRef(_shootingMP40Anim)
                    ?? AnimationFromRef(_glideAnim);
                loop = !(_model != null && _model.pendingDieAfterElectrocuteAnim);
                trackIndex = 0;
                break;
            case StickmanBodyState.GlideElectrocuted:
                nextAnimation = AnimationFromRef(glideElectrocuted)
                    ?? FindSkeletonAnimation("E/glide_electrocuted")
                    ?? AnimationFromRef(electrocutedAnim)
                    ?? FindSkeletonAnimation("E/electrocuted")
                    ?? AnimationFromRef(_glideAnim);
                loop = !(_model != null && _model.pendingDieAfterElectrocuteAnim);
                trackIndex = 1;
                break;
        }

        if (_skeletonAnimation == null || _skeletonAnimation.AnimationState == null)
        {
            Debug.LogWarning("[ParatrooperView_V2] PlayAnimation skipped: SkeletonAnimation is not ready.");
            return;
        }

        if (nextAnimation == null)
        {
            if ((state == StickmanBodyState.Electrocuted || state == StickmanBodyState.GlideElectrocuted) &&
                _model != null &&
                _model.pendingDieAfterElectrocuteAnim)
            {
                Debug.LogWarning(
                    "[ParatrooperView_V2] Lethal Tesla electrocute has no resolvable clip; completing death immediately.");
                RequestCompletePendingElectrocuteDeath();
            }
            else
            {
                Debug.LogWarning($"[ParatrooperView_V2] PlayAnimation skipped: no animation mapped for state {state}.");
            }

            return;
        }

        if (isDeathState)
        {
            CancelInvoke(nameof(ResolvePendingTeslaElectrocuteDeathTimeout));
            // Death must own the full pose and must not be mixed with prior layers.
            _deathAnimationLocked = true;
            _skeletonAnimation.AnimationState.ClearTracks();
            _skeletonAnimation.AnimationState.SetEmptyAnimation(1, 0f);
        }
        else if (state == StickmanBodyState.Land && trackIndex == 0)
        {
            _skeletonAnimation.AnimationState.ClearTracks();
        }
        else
        {
            // Deploy/Glide run on track 1, but stale full-body clips on track 0 can visually override them.
            // Always clear track 0 for air states so pooled reuse cannot keep death/impact pose.
            if (state == StickmanBodyState.Deploy || state == StickmanBodyState.Glide || state == StickmanBodyState.GlideElectrocuted)
            {
                _skeletonAnimation.AnimationState.ClearTrack(0);
            }

            // Land may have left a hold pose on track 0; combat states use track 1 and must not mix with it.
            if (state == StickmanBodyState.Grenade)
            {
                // E/grenade on track 0 keys gunBone ~-90°; stop MP40 shoot IK on track 1 so it does not fight the throw.
                _skeletonAnimation.AnimationState.SetEmptyAnimation(1, 0f);
                SetWeaponAimIkMix(0f);
            }

            if (state == StickmanBodyState.Shoot &&
                (_lastStateBeforeChange == StickmanBodyState.Run ||
                 _lastStateBeforeChange == StickmanBodyState.Grenade))
            {
                // Run / grenade clips leave stale gunBone and wrist keys; shoot loop + IK need a clean base pose.
                _skeletonAnimation.Skeleton.SetBonesToSetupPose();
                if (_lastStateBeforeChange == StickmanBodyState.Run)
                {
                    _skeletonAnimation.AnimationState.ClearTracks();
                }
            }

            if (state == StickmanBodyState.Idle || state == StickmanBodyState.Shoot)
            {
                _skeletonAnimation.AnimationState.ClearTrack(0);
                SetWeaponAimIkMix(1f);
            }

            if (state == StickmanBodyState.Electrocuted)
            {
                _skeletonAnimation.AnimationState.ClearTrack(1);
            }

            // Clear previous entry on this track to avoid stale blends.
            _skeletonAnimation.AnimationState.ClearTrack(trackIndex);
        }

        var trackEntry = _skeletonAnimation.AnimationState.SetAnimation(trackIndex, nextAnimation, loop);
        if (trackEntry != null)
        {
            trackEntry.MixDuration = 0f;
            if (state == StickmanBodyState.Land && trackIndex == 0)
            {
                trackEntry.TrackTime = 0f;
            }
            else if (state == StickmanBodyState.Shoot &&
                     (_lastStateBeforeChange == StickmanBodyState.Grenade ||
                      _lastStateBeforeChange == StickmanBodyState.Run))
            {
                // Grenade / ground-run may leave stale pose data; always restart the loop from t=0 when resuming fire.
                trackEntry.TrackTime = 0f;
                if (_lastStateBeforeChange == StickmanBodyState.Grenade)
                {
                    FinalizeMp40AimAfterGrenadeResume();
                }
            }
            else if (state == StickmanBodyState.GlideDie &&
                     !(_model != null && _model.isBurning && _model.burnFromAirborneFlamethrower))
            {
                trackEntry.Complete -= OnGlideDeathClipComplete;
                trackEntry.Complete += OnGlideDeathClipComplete;
            }

            if ((state == StickmanBodyState.Electrocuted || state == StickmanBodyState.GlideElectrocuted) &&
                _model != null &&
                _model.pendingDieAfterElectrocuteAnim)
            {
                // Lethal path must not loop (e.g. fallback uses E_glide); otherwise Complete never runs and death never starts.
                trackEntry.Loop = false;
                trackEntry.Complete -= OnPendingTeslaElectrocuteDeathTrackComplete;
                trackEntry.Complete += OnPendingTeslaElectrocuteDeathTrackComplete;
                CancelInvoke(nameof(ResolvePendingTeslaElectrocuteDeathTimeout));
                Invoke(
                    nameof(ResolvePendingTeslaElectrocuteDeathTimeout),
                    Mathf.Max(0.35f, _teslaElectrocuteDeathFallbackSeconds));
            }
        }
        else if ((state == StickmanBodyState.Electrocuted || state == StickmanBodyState.GlideElectrocuted) &&
                 _model != null &&
                 _model.pendingDieAfterElectrocuteAnim)
        {
            Debug.LogWarning(
                "[ParatrooperView_V2] SetAnimation returned null for Tesla electrocute; completing death via fallback.");
            RequestCompletePendingElectrocuteDeath();
        }
        if (isDeathState)
        {
            ForceApplyAnimationFirstFrame(nextAnimation);
            if (state == StickmanBodyState.Die)
            {
                _suppressParachuteVisuals = true;
                HideParachuteVisualsForGroundDeath();
                TryDropMp40OnGroundDeath();
                _skeletonAnimation.LateUpdate();
            }
        }
        else if (landAfterAirborneDeath)
        {
            _deathAnimationLocked = true;
            ForceApplyAnimationFirstFrame(nextAnimation);
            // E/land_fall_down_back* keys parachute slot + parachuteBone; do not use ground-death parachute hide here.
            RestoreParachuteSlotVisibilityForAirborneDeathLand();
            _skeletonAnimation.LateUpdate();
            // Frame 0 still holds gunBone high (glide pose); drop after LateUpdate so ground snap uses grounded RB column.
            TryDropMp40OnGroundDeath();
            if (trackEntry != null && _controller != null)
            {
                trackEntry.Complete -= OnGlideDieGroundImpactLandClipComplete;
                trackEntry.Complete += OnGlideDieGroundImpactLandClipComplete;
            }
        }

        bool leftTeslaElectrocuteClip =
            (_lastStateBeforeChange == StickmanBodyState.Electrocuted ||
             _lastStateBeforeChange == StickmanBodyState.GlideElectrocuted) &&
            state != StickmanBodyState.Electrocuted &&
            state != StickmanBodyState.GlideElectrocuted;

        if (leftTeslaElectrocuteClip)
        {
            RestoreSkeletonAfterTeslaElectrocuteClip();
        }

        if (state != StickmanBodyState.Electrocuted && state != StickmanBodyState.GlideElectrocuted)
        {
            ClearTeslaElectrocuteSkeletonSlot();
        }

        ClearCrosshairSkeletonSlot();

        UpdateBodyPartHitboxFollowerMode(state);

        LogAnimation($"[ParatrooperView_V2] SetAnimation track={trackIndex}, state={state}, clip={nextAnimation.Name}, loop={loop}");
        LogActiveTracks($"after SetAnimation ({state})");
    }

    // Frozen bbox is correct for Shoot + IK; Grenade/Run need live Spine bbox sync so hero rays hit the visible pose.
    private void UpdateBodyPartHitboxFollowerMode(StickmanBodyState state)
    {
        if (_skeletonAnimation == null)
        {
            return;
        }

        bool liveHitboxes =
            state == StickmanBodyState.Grenade ||
            state == StickmanBodyState.Run ||
            state == StickmanBodyState.Land;

        if (liveHitboxes)
        {
            _skeletonAnimation.LateUpdate();
        }

        Paratrooper root = GetComponentInParent<Paratrooper>();
        root?.SetBodyPartBoundingBoxFollowersLive(liveHitboxes);
    }

    // Full-body land on track 0; after GlideDie death, random E/land_fall_down_back* impact (not E/land).
    private void ResolveLandClip(bool afterGlideDieDeath, out Spine.Animation anim, out int landTrackIndex)
    {
        if (afterGlideDieDeath)
        {
            anim = ResolveRandomAirborneDeathLandImpactAnimation();
            landTrackIndex = 0;
            if (anim == null)
            {
                Debug.LogError(
                    "[ParatrooperView_V2] Airborne death impact: no E/land_fall_down_back* animation resolved. Falling back to glide.");
                anim = _glideAnim != null ? _glideAnim.Animation : null;
                landTrackIndex = 1;
            }

            return;
        }

        if (_landAnim != null && _landAnim.Animation != null)
        {
            anim = _landAnim.Animation;
            landTrackIndex = 0;
            return;
        }

        if (_landAnim != null)
        {
            Debug.LogError(
                "[ParatrooperView_V2] _landAnim did not resolve to a Spine.Animation (check ReferenceAsset skeleton + animation name, e.g. E/land). Falling back to glide.");
        }

        anim = _glideAnim;
        landTrackIndex = 1;
    }

    // After the one-shot glide_death clip, loop glide until the corpse hits ground (Land -> land_fall_down_back*).
    private void OnGlideDeathClipComplete(TrackEntry trackEntry)
    {
        if (trackEntry != null)
        {
            trackEntry.Complete -= OnGlideDeathClipComplete;
        }

        if (_stateMachine == null || _stateMachine.CurrentState != StickmanBodyState.GlideDie)
        {
            return;
        }

        if (_model != null && _model.isBurning && _model.burnFromAirborneFlamethrower)
        {
            return;
        }

        if (_skeletonAnimation == null || _skeletonAnimation.AnimationState == null || _glideAnim == null ||
            _glideAnim.Animation == null)
        {
            return;
        }

        TrackEntry glideLoop = _skeletonAnimation.AnimationState.SetAnimation(1, _glideAnim.Animation, true);
        if (glideLoop != null)
        {
            glideLoop.MixDuration = 0f;
        }
    }

    /// <summary>When the impact clip has no land-finished Spine event, forward <see cref="AnimationEventType.LandFinished"/>.</summary>
    private void OnGlideDieGroundImpactLandClipComplete(TrackEntry trackEntry)
    {
        if (trackEntry != null)
        {
            trackEntry.Complete -= OnGlideDieGroundImpactLandClipComplete;
        }

        if (_controller != null)
        {
            _controller.OnAnimationEvent(AnimationEventType.LandFinished);
        }
    }

    private void OnPendingTeslaElectrocuteDeathTrackComplete(TrackEntry trackEntry)
    {
        if (trackEntry != null)
        {
            trackEntry.Complete -= OnPendingTeslaElectrocuteDeathTrackComplete;
        }

        CancelInvoke(nameof(ResolvePendingTeslaElectrocuteDeathTimeout));
        RequestCompletePendingElectrocuteDeath();
    }

    private void ResolvePendingTeslaElectrocuteDeathTimeout()
    {
        RequestCompletePendingElectrocuteDeath();
    }

    private void RequestCompletePendingElectrocuteDeath()
    {
        if (_model == null || !_model.pendingDieAfterElectrocuteAnim)
        {
            return;
        }

        ParatrooperDamageReceiver_V2 receiver = GetComponentInParent<ParatrooperDamageReceiver_V2>();
        if (receiver == null)
        {
            _model.pendingDieAfterElectrocuteAnim = false;
            return;
        }

        receiver.CompletePendingElectrocuteDeath();
    }

    // Force mp40_idle on track 1 (used when hero dies; also when already Idle so clip refreshes).
    public void ApplyHeroDeathMp40IdlePose()
    {
        if (_skeletonAnimation == null || _isExploded || _deathAnimationLocked)
        {
            return;
        }

        Spine.Animation idleAnim = ResolveMp40IdleSpineAnimation();
        if (idleAnim == null)
        {
            return;
        }

        ParatrooperWeaponSystem_V2 weaponSystem = GetComponentInParent<ParatrooperWeaponSystem_V2>();
        weaponSystem?.ResetCombatAimForHeroDeathStandDown();

        _skeletonAnimation.Skeleton.SetBonesToSetupPose();
        _skeletonAnimation.AnimationState.ClearTrack(0);
        _skeletonAnimation.AnimationState.ClearTrack(1);
        TrackEntry entry = _skeletonAnimation.AnimationState.SetAnimation(1, idleAnim, true);
        if (entry != null)
        {
            entry.MixDuration = 0f;
            entry.TrackTime = 0f;
        }

        ClearTeslaElectrocuteSkeletonSlot();
        _skeletonAnimation.AnimationState.Update(0f);
        _skeletonAnimation.AnimationState.Apply(_skeletonAnimation.Skeleton);
        SuppressWeaponAimIkForHeroDeathStandDown();
        _skeletonAnimation.LateUpdate();
    }

    // E/mp40_idle enables aim-weapon-ik; stale crosshair (fallen hero) otherwise pulls the MP40 straight down.
    private void SuppressWeaponAimIkForHeroDeathStandDown()
    {
        SetWeaponAimIkMix(0f);
        ResolveAimBones();
        if (_crossHairBone != null)
        {
            _crossHairBone.SetToSetupPose();
        }
    }

    private void SetWeaponAimIkMix(float mix)
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        IkConstraint weaponIk = _skeletonAnimation.Skeleton.FindIkConstraint(WeaponAimIkConstraintName);
        if (weaponIk != null)
        {
            weaponIk.Mix = mix;
        }

        IkConstraint torsoIk = _skeletonAnimation.Skeleton.FindIkConstraint(TorsoAimIkConstraintName);
        if (torsoIk != null)
        {
            torsoIk.Mix = mix;
        }
    }

    private void FinalizeMp40AimAfterGrenadeResume()
    {
        if (_skeletonAnimation == null)
        {
            return;
        }

        SetWeaponAimIkMix(1f);
        ParatrooperWeaponSystem_V2 weaponSystem = GetComponentInParent<ParatrooperWeaponSystem_V2>();
        weaponSystem?.RefreshCombatAimPresentation();

        _skeletonAnimation.AnimationState.Update(0f);
        _skeletonAnimation.AnimationState.Apply(_skeletonAnimation.Skeleton);
        _skeletonAnimation.LateUpdate();

        _mp40CombatAimResumeUntilUnscaledTime = Time.unscaledTime + 1.25f;
    }

    // Re-apply crosshair + IK for a short window after grenade (Spine may have applied aim-weapon-ik before crosshair moved).
    private void TryRefreshMp40CombatAimAfterGrenade()
    {
        if (_skeletonAnimation == null ||
            _model == null ||
            _model.currentState != StickmanBodyState.Shoot ||
            Time.unscaledTime > _mp40CombatAimResumeUntilUnscaledTime)
        {
            return;
        }

        ParatrooperWeaponSystem_V2 weaponSystem = GetComponentInParent<ParatrooperWeaponSystem_V2>();
        weaponSystem?.RefreshCombatAimPresentation();
        _skeletonAnimation.AnimationState.Apply(_skeletonAnimation.Skeleton);
        _skeletonAnimation.LateUpdate();
    }

    private Spine.Animation ResolveMp40IdleSpineAnimation()
    {
        if (_idleMP40Anim != null && _idleMP40Anim.Animation != null)
        {
            return _idleMP40Anim.Animation;
        }

        Spine.Animation skeletonIdle = FindSkeletonAnimation("E/mp40_idle");
        if (skeletonIdle != null)
        {
            return skeletonIdle;
        }

        if (_shootingMP40Anim != null && _shootingMP40Anim.Animation != null)
        {
            Debug.LogWarning("[ParatrooperView_V2] E/mp40_idle missing; falling back to shoot clip for Idle.");
            return _shootingMP40Anim.Animation;
        }

        return _glideAnim != null ? _glideAnim.Animation : null;
    }

    private Spine.Animation ResolveGlideDeathSpineAnimation()
    {
        if (_glideDeathAnim != null && _glideDeathAnim.Animation != null)
        {
            return _glideDeathAnim.Animation;
        }

        Spine.Animation skeletonGlideDeath = FindSkeletonAnimation("E/glide_death");
        if (skeletonGlideDeath != null)
        {
            return skeletonGlideDeath;
        }

        Debug.LogWarning("[ParatrooperView_V2] E/glide_death missing; falling back to glide loop.");
        return _glideAnim != null ? _glideAnim.Animation : null;
    }

    private Spine.Animation ResolveFallDownSpineAnimation()
    {
        return ResolveRandomGroundFallDownBackAnimation();
    }

    // GlideDie -> Land: pick one of E/land_fall_down_back / back2 / back3 only.
    private Spine.Animation ResolveRandomAirborneDeathLandImpactAnimation()
    {
        var options = new List<Spine.Animation>(3);
        TryAddReferenceAssetFallDownBackOption(_landFallDownBackAnim, nameof(_landFallDownBackAnim), options);
        TryAddReferenceAssetFallDownBackOption(_landFallDownBack2Anim, nameof(_landFallDownBack2Anim), options);
        TryAddReferenceAssetFallDownBackOption(_landFallDownBack3Anim, nameof(_landFallDownBack3Anim), options);

        if (options.Count == 0)
        {
            TryAddSkeletonFallDownBackOption("E/land_fall_down_back", options);
            TryAddSkeletonFallDownBackOption("E/land_fall_down_back2", options);
            TryAddSkeletonFallDownBackOption("E/land_fall_down_back3", options);
        }

        if (options.Count == 0)
        {
            Debug.LogWarning(
                "[ParatrooperView_V2] No E/land_fall_down_back* animation found for airborne death land impact.");
            return null;
        }

        Spine.Animation selected = options[Random.Range(0, options.Count)];
        LogAnimation($"[ParatrooperView_V2] Selected airborne death land impact: {selected.Name}");
        return selected;
    }

    // Ground death on foot: random E/fall_down_back* (falls back to assigned land_fall_down_back* refs / skeleton names).
    private Spine.Animation ResolveRandomGroundFallDownBackAnimation()
    {
        var options = new List<Spine.Animation>(6);
        TryAddSkeletonFallDownBackOption("E/fall_down_back", options);
        TryAddSkeletonFallDownBackOption("E/fall_down_back2", options);
        TryAddSkeletonFallDownBackOption("E/fall_down_back3", options);

        if (options.Count == 0)
        {
            TryAddReferenceAssetFallDownBackOption(_landFallDownBackAnim, nameof(_landFallDownBackAnim), options);
            TryAddReferenceAssetFallDownBackOption(_landFallDownBack2Anim, nameof(_landFallDownBack2Anim), options);
            TryAddReferenceAssetFallDownBackOption(_landFallDownBack3Anim, nameof(_landFallDownBack3Anim), options);
        }

        if (options.Count == 0)
        {
            TryAddSkeletonFallDownBackOption("E/land_fall_down_back", options);
            TryAddSkeletonFallDownBackOption("E/land_fall_down_back2", options);
            TryAddSkeletonFallDownBackOption("E/land_fall_down_back3", options);
        }

        if (options.Count == 0)
        {
            Debug.LogWarning(
                "[ParatrooperView_V2] No E/fall_down_back* animation found. Falling back to glide death.");
            return _glideDeathAnim != null ? _glideDeathAnim.Animation : null;
        }

        Spine.Animation selected = options[Random.Range(0, options.Count)];
        LogAnimation($"[ParatrooperView_V2] Selected ground fall_down_back animation: {selected.Name}");
        return selected;
    }

    private void TryAddSkeletonFallDownBackOption(string animationName, List<Spine.Animation> options)
    {
        if (string.IsNullOrWhiteSpace(animationName) || options == null)
        {
            return;
        }

        Spine.Animation animation = FindSkeletonAnimation(animationName);
        if (animation == null)
        {
            return;
        }

        for (int i = 0; i < options.Count; i++)
        {
            if (options[i] == animation)
            {
                return;
            }
        }

        options.Add(animation);
    }

    private void TryAddReferenceAssetFallDownBackOption(
        AnimationReferenceAsset candidate,
        string slotName,
        List<Spine.Animation> options)
    {
        if (candidate == null || candidate.Animation == null || options == null)
        {
            return;
        }

        bool isGlideDeathReference =
            (_glideDeathAnim != null && candidate == _glideDeathAnim) ||
            candidate.name == "E_glide_death";
        if (isGlideDeathReference)
        {
            Debug.LogWarning(
                $"[ParatrooperView_V2] {slotName} points to glide death ({candidate.name}). " +
                "It will be ignored for ground fall_down_back randomization.");
            return;
        }

        TryAddSkeletonFallDownBackOption(candidate.Animation.Name, options);
    }

    private AnimationReferenceAsset GetRandomGroundDeathAnimation()
    {
        Spine.Animation animation = ResolveRandomGroundFallDownBackAnimation();
        if (animation == null)
        {
            return _glideDeathAnim;
        }

        if (_landFallDownBackAnim != null && _landFallDownBackAnim.Animation == animation)
        {
            return _landFallDownBackAnim;
        }

        if (_landFallDownBack2Anim != null && _landFallDownBack2Anim.Animation == animation)
        {
            return _landFallDownBack2Anim;
        }

        if (_landFallDownBack3Anim != null && _landFallDownBack3Anim.Animation == animation)
        {
            return _landFallDownBack3Anim;
        }

        return _landFallDownBackAnim;
    }

    /// <summary>
    /// Plays hit reaction visuals for a specific body part.
    /// </summary>
    public void PlayHitReaction(BodyPartType part)
    {
        // Trigger particle effects / animation overlays
    }

    private void PlayDeploy_Complete(Spine.TrackEntry trackEntry)
    {
        LogAnimation("PlayDeploy_Complete()");
        PlayGlide();
    }

    public void PlayGlide()
    {
        LogAnimation("PlayGlide()");
        // Play the shoot animation on track 1.
        var track = _skeletonAnimation.AnimationState.SetAnimation(1, _glideAnim, true);
        //track.AttachmentThreshold = 1f;
        track.MixDuration = 0f;
        ClearTeslaElectrocuteSkeletonSlot();
        ClearCrosshairSkeletonSlot();

        //TODO Add sound
    }

    private void LogActiveTracks(string context)
    {
        if (_skeletonAnimation == null || _skeletonAnimation.AnimationState == null)
        {
            return;
        }

        var tracks = _skeletonAnimation.AnimationState.Tracks;
        string track0 = DescribeTrack(tracks, 0);
        string track1 = DescribeTrack(tracks, 1);
        LogAnimation($"[ParatrooperView_V2] Track dump {context}: t0={track0} | t1={track1}");
    }

    private string DescribeTrack(Spine.ExposedList<Spine.TrackEntry> tracks, int index)
    {
        if (tracks == null || index < 0 || index >= tracks.Count)
        {
            return "none";
        }

        var entry = tracks.Items[index];
        if (entry == null || entry.Animation == null)
        {
            return "none";
        }

        return $"{entry.Animation.Name}@{entry.TrackTime:0.00}s(loop={entry.Loop})";
    }

    private void ForceApplyAnimationFirstFrame(Spine.Animation animation)
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null || animation == null)
        {
            return;
        }

        animation.Apply(
            _skeletonAnimation.Skeleton,
            0f,
            0f,
            false,
            null,
            1f,
            Spine.MixBlend.Replace,
            Spine.MixDirection.In);
        _skeletonAnimation.LateUpdate();
    }

    private void HideParachuteVisualsForGroundDeath()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        var slots = _skeletonAnimation.Skeleton.Slots;
        if (slots == null)
        {
            return;
        }

        int hiddenCount = 0;
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots.Items[i];
            if (slot == null)
            {
                continue;
            }

            string slotName = slot.Data != null ? slot.Data.Name : string.Empty;
            string attachmentName = slot.Attachment != null ? slot.Attachment.Name : string.Empty;
            string boneName = slot.Bone != null && slot.Bone.Data != null ? slot.Bone.Data.Name : string.Empty;
            if (!ContainsParachuteKeyword(slotName) &&
                !ContainsParachuteKeyword(attachmentName) &&
                !ContainsParachuteKeyword(boneName))
            {
                continue;
            }

            if (slot.Attachment != null)
            {
                slot.Attachment = null;
            }
            // Also force slot transparent so the parachute cannot reappear if keyed by animation.
            slot.A = 0f;
            hiddenCount++;
        }

        if (hiddenCount > 0)
        {
            if (_debugParachuteLogs && !_groundDeathParachuteLogPrinted)
            {
                Debug.Log($"[ParatrooperView_V2] Ground death: cleared parachute attachments on {hiddenCount} slot(s).");
                _groundDeathParachuteLogPrinted = true;
            }
        }
    }

    // Undo ground-death parachute hide (slot alpha) so land_fall_down_back* can drive parachute attachments.
    private void RestoreParachuteSlotVisibilityForAirborneDeathLand()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        var slots = _skeletonAnimation.Skeleton.Slots;
        if (slots == null)
        {
            return;
        }

        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots.Items[i];
            if (slot == null || slot.Data == null)
            {
                continue;
            }

            if (!ContainsParachuteKeyword(slot.Data.Name))
            {
                continue;
            }

            slot.A = 1f;
        }
    }

    private void LateUpdate()
    {
        if (_isExploded)
        {
            StopBurnVfx();
            return;
        }

        TryRefreshMp40CombatAimAfterGrenade();

        if (_model != null && _model.heroDeathStandDownActive)
        {
            SuppressWeaponAimIkForHeroDeathStandDown();
        }

        SyncBurnVfx();

        if (_model != null && _model.isBurning && _stateMachine != null)
        {
            if (_stateMachine.CurrentState == StickmanBodyState.Run && !_model.burnFromAirborneFlamethrower)
            {
                EnsureBurnRunVisualActive();
            }
            else if (_stateMachine.CurrentState == StickmanBodyState.Glide && _model.burnFromAirborneFlamethrower)
            {
                EnsureBurnGlideVisualActive();
            }
        }

        // Re-apply severing placeholder visibility after Spine animation update, so animations don't re-show hidden body-part slots.
        if (_alreadySeveredParts.Count > 0)
        {
            ApplySeveredBodyPartPlaceholdersFromState();
        }

        if (!_suppressParachuteVisuals && !_suppressParachuteVisualsForGroundSpawn)
        {
            _groundDeathParachuteLogPrinted = false;
            return;
        }

        HideParachuteVisualsForGroundDeath();
    }

    public void SuppressParachuteVisualsForGroundSpawn()
    {
        _suppressParachuteVisualsForGroundSpawn = true;
        _suppressParachuteVisuals = true;
        HideParachuteVisualsForGroundDeath();
    }

    // Called when flamethrower starts a ground burn while state may already be Run (groundtrooper walk-in).
    public void RefreshBurnPresentation()
    {
        if (_model == null || !_model.isBurning || _stateMachine == null)
        {
            return;
        }

        SyncBurnVfx();

        if (_model.burnFromAirborneFlamethrower)
        {
            if (_stateMachine.CurrentState == StickmanBodyState.Glide)
            {
                EnsureBurnGlideVisualActive();
            }

            return;
        }

        if (_stateMachine.CurrentState == StickmanBodyState.Run)
        {
            EnsureBurnRunVisualActive();
        }
    }

    private Spine.Animation GetBurnRunAnimation()
    {
        if (_fireRunAnim != null && _fireRunAnim.Animation != null)
        {
            return _fireRunAnim.Animation;
        }

        if (_cachedBurnRunAnimation != null)
        {
            return _cachedBurnRunAnimation;
        }

        _cachedBurnRunAnimation = FindAnimationByCandidates("fire_run", "E/fire_run", "E_fire_run");

        return _cachedBurnRunAnimation != null ? _cachedBurnRunAnimation : _glideAnim;
    }

    private Spine.Animation GetBurnDeathAnimation()
    {
        if (_fireRunDeathAnim != null && _fireRunDeathAnim.Animation != null)
        {
            return _fireRunDeathAnim.Animation;
        }

        if (_cachedBurnDeathAnimation != null)
        {
            return _cachedBurnDeathAnimation;
        }

        _cachedBurnDeathAnimation = FindAnimationByCandidates("fire_run_death", "E/fire_run_death", "E_fire_run_death");

        return _cachedBurnDeathAnimation != null
            ? _cachedBurnDeathAnimation
            : ResolveRandomGroundFallDownBackAnimation();
    }

    private Spine.Animation GetBurnGlideAnimation()
    {
        if (_glideFireAnim != null && _glideFireAnim.Animation != null)
        {
            return _glideFireAnim.Animation;
        }

        if (_cachedBurnGlideAnimation != null)
        {
            return _cachedBurnGlideAnimation;
        }

        _cachedBurnGlideAnimation = FindAnimationByCandidates("glide_fire", "E/glide_fire", "E_glide_fire");

        return _cachedBurnGlideAnimation != null ? _cachedBurnGlideAnimation : _glideAnim;
    }

    private Spine.Animation GetBurnGlideDeathAnimation()
    {
        if (_glideFireDeathAnim != null && _glideFireDeathAnim.Animation != null)
        {
            return _glideFireDeathAnim.Animation;
        }

        if (_cachedBurnGlideDeathAnimation != null)
        {
            return _cachedBurnGlideDeathAnimation;
        }

        _cachedBurnGlideDeathAnimation = FindAnimationByCandidates("glide_fire_death", "E/glide_fire_death", "E_glide_fire_death");

        return _cachedBurnGlideDeathAnimation != null ? _cachedBurnGlideDeathAnimation : _glideDeathAnim;
    }

    private Spine.Animation FindAnimationByCandidates(params string[] candidateNames)
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null || _skeletonAnimation.Skeleton.Data == null || candidateNames == null)
        {
            return null;
        }

        Spine.Animation matched = null;
        for (int i = 0; i < candidateNames.Length; i++)
        {
            string candidate = candidateNames[i];
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            matched = _skeletonAnimation.Skeleton.Data.FindAnimation(candidate);
            if (matched != null)
            {
                LogAnimation($"[ParatrooperView_V2] Burn animation resolved: '{candidate}' -> '{matched.Name}'.");
                return matched;
            }
        }

        if (_debugAnimationLogs)
        {
            Debug.LogWarning($"[ParatrooperView_V2] Burn animation lookup failed. Tried: {string.Join(", ", candidateNames)}");
        }

        return null;
    }

    private void EnsureBurnRunVisualActive()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.AnimationState == null)
        {
            return;
        }

        Spine.Animation expected = GetBurnRunAnimation();
        if (expected == null)
        {
            return;
        }

        var tracks = _skeletonAnimation.AnimationState.Tracks;
        TrackEntry track1 = (tracks != null && tracks.Count > 1) ? tracks.Items[1] : null;
        bool alreadyPlaying = track1 != null && track1.Animation == expected;
        if (alreadyPlaying)
        {
            return;
        }

        _skeletonAnimation.AnimationState.ClearTrack(0);
        TrackEntry e = _skeletonAnimation.AnimationState.SetAnimation(1, expected, true);
        if (e != null)
        {
            e.MixDuration = 0f;
        }
    }

    private void EnsureBurnGlideVisualActive()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.AnimationState == null)
        {
            return;
        }

        Spine.Animation expected = GetBurnGlideAnimation();
        if (expected == null)
        {
            return;
        }

        var tracks = _skeletonAnimation.AnimationState.Tracks;
        TrackEntry track1 = (tracks != null && tracks.Count > 1) ? tracks.Items[1] : null;
        bool alreadyPlaying = track1 != null && track1.Animation == expected;
        if (alreadyPlaying)
        {
            return;
        }

        _skeletonAnimation.AnimationState.ClearTrack(0);
        TrackEntry e = _skeletonAnimation.AnimationState.SetAnimation(1, expected, true);
        if (e != null)
        {
            e.MixDuration = 0f;
        }
    }

    private static bool ContainsParachuteKeyword(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        string lower = value.ToLowerInvariant();
        for (int i = 0; i < ParachuteKeywords.Length; i++)
        {
            if (lower.Contains(ParachuteKeywords[i]))
            {
                return true;
            }
        }

        return false;
    }

    private void ResolveAimBones()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(aimPointBoneName))
        {
            _aimPointBone = _skeletonAnimation.Skeleton.FindBone(aimPointBoneName);
        }
        if (_aimPointBone == null)
        {
            _aimPointBone = _skeletonAnimation.Skeleton.FindBone("aimpoint");
        }

        if (!string.IsNullOrWhiteSpace(crossHairBoneName))
        {
            _crossHairBone = _skeletonAnimation.Skeleton.FindBone(crossHairBoneName);
        }
        if (_crossHairBone == null)
        {
            _crossHairBone = _skeletonAnimation.Skeleton.FindBone("crosshair");
        }
    }

    private void Reset()
    {
        if (_gibPartPrefabs != null && _gibPartPrefabs.Count > 0)
        {
            return;
        }

        _gibPartPrefabs = new List<GibPartPrefabEntry>(DefaultGibBoneNames.Length);
        for (int i = 0; i < DefaultGibBoneNames.Length; i++)
        {
            _gibPartPrefabs.Add(new GibPartPrefabEntry
            {
                Label = DefaultGibBoneNames[i],
                BoneName = DefaultGibBoneNames[i]
            });
        }
    }

    public bool TryGetAimData(out Vector2 origin, out Vector2 direction)
    {
        origin = default;
        direction = default;

        ResolveAimBones();
        if (_skeletonAnimation == null || _aimPointBone == null)
        {
            return false;
        }

        Vector2 aimPos = _skeletonAnimation.transform.TransformPoint(
            new Vector3(_aimPointBone.WorldX, _aimPointBone.WorldY, 0f));

        Vector2 dir;
        if (_crossHairBone != null)
        {
            Vector2 crossPos = _skeletonAnimation.transform.TransformPoint(
                new Vector3(_crossHairBone.WorldX, _crossHairBone.WorldY, 0f));
            dir = crossPos - aimPos;
            if (dir.sqrMagnitude <= 0.0001f)
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        origin = aimPos;
        direction = dir.normalized;
        return true;
    }

    private void LogAnimation(string message)
    {
        if (_debugAnimationLogs)
        {
            Debug.Log(message);
        }
    }

    private void SyncBurnVfx()
    {
        bool shouldShow = _model != null && _model.isBurning;
        if (!shouldShow)
        {
            StopBurnVfx();
            return;
        }

        EnsureBurnVfx();
    }

    private void EnsureBurnVfx()
    {
        if (_activeBurnFireVfx != null)
        {
            if (_activeBurnFireVfx.transform.parent != transform)
            {
                _activeBurnFireVfx.transform.SetParent(transform, false);
            }

            _activeBurnFireVfx.transform.localPosition = _burnFireLocalOffset;
            _activeBurnFireVfx.transform.localRotation = Quaternion.identity;
            return;
        }

        if (_burnFirePrefab == null)
        {
            if (_debugBurnVfxLogs)
            {
                Debug.LogWarning("[ParatrooperView_V2] Burn VFX prefab is missing. Assign Basic_fire.prefab to _burnFirePrefab.");
            }

            return;
        }

        _activeBurnFireVfx = Instantiate(_burnFirePrefab, transform);
        _activeBurnFireVfx.SetActive(true);
        _activeBurnFireVfx.transform.localPosition = _burnFireLocalOffset;
        _activeBurnFireVfx.transform.localRotation = Quaternion.identity;
        ParticleSystem[] particleSystems = _activeBurnFireVfx.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            ParticleSystem ps = particleSystems[i];
            if (ps == null)
            {
                continue;
            }

            if (!ps.gameObject.activeSelf)
            {
                ps.gameObject.SetActive(true);
            }

            ps.Clear(true);
            ps.Play(true);
        }
        if (_debugBurnVfxLogs)
        {
            Debug.Log($"[ParatrooperView_V2] Burn VFX spawned: {_activeBurnFireVfx.name}");
        }
    }

    private void StopBurnVfx()
    {
        if (_activeBurnFireVfx == null)
        {
            return;
        }

        Destroy(_activeBurnFireVfx);
        _activeBurnFireVfx = null;
    }

    public void ExplodeIntoPieces(Vector2 explosionOrigin, float forceMultiplier)
    {
        if (_isExploded)
        {
            return;
        }

        StopBurnVfx();
        _isExploded = true;
        _deathAnimationLocked = true;
        _suppressParachuteVisuals = true;

        if (_skeletonAnimation != null)
        {
            if (_skeletonAnimation.AnimationState != null)
            {
                _skeletonAnimation.AnimationState.ClearTracks();
            }

            SkeletonRenderer renderer = _skeletonAnimation.GetComponent<SkeletonRenderer>();
            if (renderer != null)
            {
                renderer.enabled = false;
            }

            _skeletonAnimation.enabled = false;
        }

        DisableOriginalCharacterRenderers();

        float launchForce = Mathf.Max(0.1f, _gibForce * Mathf.Max(0.3f, forceMultiplier) * Mathf.Clamp01(_gibForceMultiplier));
        float life = Mathf.Max(0.25f, _gibLifetime);
        bool spawnedVisualGibs = SpawnConfiguredGibPrefabs(explosionOrigin, launchForce, life);

        if (spawnedVisualGibs)
        {
            DisableBodyPartCollidersOnly();
            return;
        }

        // Robust fallback:
        // If no explosion-gib prefabs are configured in _gibPartPrefabs, use the severed-part prefabs
        // (already authored for dismemberment) so ragdoll always shows visible pieces.
        bool spawnedSeveredPrefabs = SpawnSeveredPartPrefabsAsGibs(explosionOrigin, launchForce, life);
        if (spawnedSeveredPrefabs)
        {
            DisableBodyPartCollidersOnly();
            return;
        }

        ParatrooperBodyPart_V2[] parts = GetComponentsInChildren<ParatrooperBodyPart_V2>(true);
        for (int i = 0; i < parts.Length; i++)
        {
            ParatrooperBodyPart_V2 part = parts[i];
            if (part == null)
            {
                continue;
            }

            Transform partTransform = part.transform;
            Vector2 partPosition = partTransform.position;
            Vector2 away = partPosition - explosionOrigin;
            if (away.sqrMagnitude < 0.0001f)
            {
                away = Random.insideUnitCircle;
            }
            away.Normalize();
            away.y = Mathf.Max(0.12f, away.y);

            part.enabled = false;
            partTransform.SetParent(null, true);
            // DisableOriginalCharacterRenderers() ran above, so if we fall back to using
            // ParatrooperBodyPart_V2 as the physics pieces, we must re-enable renderers here.
            ForceGibVisible(part.gameObject);

            Rigidbody2D rb = part.GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = part.gameObject.AddComponent<Rigidbody2D>();
            }

            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.simulated = true;
            rb.gravityScale = 1f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.12f;
            rb.freezeRotation = false;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.AddForce(away * launchForce, ForceMode2D.Impulse);
            rb.AddTorque(Random.Range(-_gibTorque, _gibTorque), ForceMode2D.Impulse);

            Destroy(part.gameObject, life);
        }
    }

    /// <summary>
    /// Ragdoll-style conversion that relies on actual hitbox/collider collisions (bounding boxes)
    /// instead of radial explosion impulses.
    ///
    /// This is intentionally more "physical" than <see cref="ExplodeIntoPieces"/>:
    /// we set each body-part rigidbody velocity from the current paratrooper motion and apply only
    /// tiny random torque. Result: landing impacts + collider geometry drive the spread direction.
    /// </summary>
    public void RagdollIntoPiecesUsingBodyParts(
        Vector2 explosionOrigin,
        Vector2 inheritedLinearVelocity,
        float inheritedAngularVelocity,
        float radialImpulseMultiplier,
        float randomTorqueImpulseMultiplier)
    {
        if (_isExploded)
        {
            return;
        }

        StopBurnVfx();
        _isExploded = true;
        _deathAnimationLocked = true;
        _suppressParachuteVisuals = true;

        // Freeze / hide Spine visuals so only physics pieces are visible.
        if (_skeletonAnimation != null)
        {
            if (_skeletonAnimation.AnimationState != null)
            {
                _skeletonAnimation.AnimationState.ClearTracks();
            }

            SkeletonRenderer renderer = _skeletonAnimation.GetComponent<SkeletonRenderer>();
            if (renderer != null)
            {
                renderer.enabled = false;
            }

            _skeletonAnimation.enabled = false;
        }

        DisableOriginalCharacterRenderers();

        float life = Mathf.Max(0.25f, _gibLifetime);

        ParatrooperBodyPart_V2[] parts = GetComponentsInChildren<ParatrooperBodyPart_V2>(true);
        for (int i = 0; i < parts.Length; i++)
        {
            ParatrooperBodyPart_V2 part = parts[i];
            if (part == null)
            {
                continue;
            }

            Transform partTransform = part.transform;
            Vector2 partPosition = partTransform.position;

            // Avoid initial deep interpenetration explosions by slightly lifting pieces.
            partTransform.position += new Vector3(0f, 0.02f, 0f);

            // BodyPart's MonoBehaviour can be disabled; colliders remain active for physics.
            part.enabled = false;

            // Detach from root so the pieces are fully controlled by their rigidbodies.
            partTransform.SetParent(null, true);

            ForceGibVisible(part.gameObject);

            Rigidbody2D rb = part.GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = part.gameObject.AddComponent<Rigidbody2D>();
            }

            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.simulated = true;
            rb.gravityScale = 1f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.12f;
            rb.freezeRotation = false;

            // Keep the "impact momentum" so which parts hit the ground first
            // (driven by bounding box geometry) controls the spread.
            rb.linearVelocity = inheritedLinearVelocity;
            rb.angularVelocity = inheritedAngularVelocity;

            if (radialImpulseMultiplier > 0.0001f)
            {
                Vector2 away = ((Vector2)partTransform.position - explosionOrigin);
                if (away.sqrMagnitude < 0.0001f)
                {
                    away = Random.insideUnitCircle;
                }
                away.Normalize();
                away.y = Mathf.Max(0.05f, away.y);

                float radialLaunchForce = _gibForce * radialImpulseMultiplier;
                if (radialLaunchForce > 0f)
                {
                    rb.AddForce(away * radialLaunchForce, ForceMode2D.Impulse);
                }
            }

            // Small extra rotation helps break "sticking" without turning it into an explosion.
            float torqueScale = Mathf.Max(0f, randomTorqueImpulseMultiplier);
            if (torqueScale > 0.0001f)
            {
                rb.AddTorque(Random.Range(-_gibTorque, _gibTorque) * torqueScale, ForceMode2D.Impulse);
            }

            // Keep pieces around long enough to see scatter.
            Destroy(part.gameObject, life);
        }
    }

    /// <summary>
    /// Ragdoll conversion that spawns the already-authored severed-part prefabs (visual + collider)
    /// and lets their colliders scatter on impact with the ground.
    ///
    /// Compared to <see cref="RagdollIntoPiecesUsingBodyParts"/>, this avoids using hitbox-only
    /// objects that may not have visible renderers.
    /// </summary>
    public void RagdollScatterUsingSeveredPartPrefabs(
        Vector2 explosionOrigin,
        Vector2 inheritedLinearVelocity,
        float inheritedAngularVelocity,
        float radialImpulseMultiplier,
        float randomTorqueImpulseMultiplier,
        float positionJitterRadius = 0.03f)
    {
        if (_isExploded)
        {
            return;
        }

        float life = Mathf.Max(0.25f, _severedPartLifetime);

        if (_severedPartEntries == null || _severedPartEntries.Count == 0 || _skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            if (_debugGibLogs)
            {
                Debug.LogWarning("[ParatrooperView_V2] RagdollScatterUsingSeveredPartPrefabs: missing severed part entries or skeleton.");
            }
            return;
        }

        bool spawnedAny = false;
        int spawnedCount = 0;

        for (int i = 0; i < _severedPartEntries.Count; i++)
        {
            SeveredPartEntry entry = _severedPartEntries[i];
            if (entry == null || entry.Prefab == null || string.IsNullOrWhiteSpace(entry.BoneName))
            {
                continue;
            }

            Bone bone = _skeletonAnimation.Skeleton.FindBone(entry.BoneName);
            if (bone == null)
            {
                continue;
            }

            Vector3 boneWorld = _skeletonAnimation.transform.TransformPoint(new Vector3(bone.WorldX, bone.WorldY, 0f));
            Vector3 jitter = Random.insideUnitCircle * Mathf.Max(0f, positionJitterRadius);
            Vector3 spawnPos = boneWorld + entry.LocalOffset + jitter;
            spawnPos.z = _gibWorldZ;

            Quaternion rot = Quaternion.Euler(0f, 0f, Random.Range(-180f, 180f));
            GameObject piece = Instantiate(entry.Prefab, spawnPos, rot);

            float scaleMultiplier = entry.Scale > 0.001f ? entry.Scale : 1f;
            piece.transform.localScale *= scaleMultiplier;

            ForceGibVisible(piece);

            Rigidbody2D rb = piece.GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = piece.AddComponent<Rigidbody2D>();
            }

            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.simulated = true;
            rb.gravityScale = 1f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.12f;
            rb.freezeRotation = false;
            rb.linearVelocity = inheritedLinearVelocity;
            rb.angularVelocity = inheritedAngularVelocity;

            // Optional radial impulse (keep 0 to rely on bounding-box impact scatter).
            if (radialImpulseMultiplier > 0.0001f)
            {
                Vector2 away = ((Vector2)spawnPos - explosionOrigin);
                if (away.sqrMagnitude < 0.0001f)
                {
                    away = Random.insideUnitCircle;
                }
                away.Normalize();
                away.y = Mathf.Max(0.05f, away.y);

                float radialLaunchForce = _gibForce * radialImpulseMultiplier;
                rb.AddForce(away * radialLaunchForce, ForceMode2D.Impulse);
            }

            float torqueScale = Mathf.Max(0f, randomTorqueImpulseMultiplier);
            if (torqueScale > 0.0001f)
            {
                rb.AddTorque(Random.Range(-_gibTorque, _gibTorque) * torqueScale, ForceMode2D.Impulse);
            }

            Destroy(piece, life);

            spawnedAny = true;
            spawnedCount++;
        }

        if (!spawnedAny)
        {
            // Nothing spawned -> do not enter ragdoll "exploded" mode and do not hide the original model.
            // Otherwise the paratrooper can look like it "disappears" instantly.
            return;
        }

        if (spawnedCount < 2)
        {
            if (_debugGibLogs)
            {
                Debug.LogWarning(
                    $"[ParatrooperView_V2] RagdollScatter spawned too few pieces (spawned={spawnedCount}). Keeping original visuals to avoid disappearance. Check SeveredPartEntries BoneName/prefab setup.");
            }
            return;
        }

        // Switch to ragdoll visuals.
        StopBurnVfx();
        _isExploded = true;
        _deathAnimationLocked = true;
        _suppressParachuteVisuals = true;

        // Hide Spine visuals.
        if (_skeletonAnimation != null)
        {
            if (_skeletonAnimation.AnimationState != null)
            {
                _skeletonAnimation.AnimationState.ClearTracks();
            }

            SkeletonRenderer renderer = _skeletonAnimation.GetComponent<SkeletonRenderer>();
            if (renderer != null)
            {
                renderer.enabled = false;
            }

            _skeletonAnimation.enabled = false;
        }

        DisableOriginalCharacterRenderers();

        // Prevent the original hitboxes from colliding with the spawned pieces.
        DisableBodyPartCollidersOnly();

        if (_debugGibLogs)
        {
            Debug.Log($"[ParatrooperView_V2] RagdollScatter spawn result: spawned={spawnedCount}, severedEntries={_severedPartEntries.Count}");
        }
    }

    private bool SpawnSeveredPartPrefabsAsGibs(Vector2 explosionOrigin, float launchForce, float life)
    {
        if (_severedPartEntries == null || _severedPartEntries.Count == 0 || _skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return false;
        }

        bool spawnedAny = false;
        int spawnedCount = 0;

        for (int i = 0; i < _severedPartEntries.Count; i++)
        {
            SeveredPartEntry entry = _severedPartEntries[i];
            if (entry == null || entry.Prefab == null || string.IsNullOrWhiteSpace(entry.BoneName))
            {
                continue;
            }

            Bone bone = _skeletonAnimation.Skeleton.FindBone(entry.BoneName);
            if (bone == null)
            {
                continue;
            }

            Vector3 boneWorld = _skeletonAnimation.transform.TransformPoint(new Vector3(bone.WorldX, bone.WorldY, 0f));
            Vector3 spawnPos = boneWorld + entry.LocalOffset;
            spawnPos.z = _gibWorldZ;

            Vector2 away = ((Vector2)spawnPos - explosionOrigin);
            if (away.sqrMagnitude < 0.0001f)
            {
                away = Random.insideUnitCircle;
            }
            away.Normalize();
            away.y = Mathf.Max(0.12f, away.y);

            float angle = Mathf.Atan2(away.y, away.x) * Mathf.Rad2Deg + Random.Range(-20f, 20f);

            GameObject gib = Instantiate(entry.Prefab, spawnPos, Quaternion.Euler(0f, 0f, angle));
            float scaleMultiplier = entry.Scale > 0.001f ? entry.Scale : 1f;
            gib.transform.localScale *= scaleMultiplier;

            ForceGibVisible(gib);

            Rigidbody2D rb = gib.GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = gib.AddComponent<Rigidbody2D>();
            }

            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.simulated = true;
            rb.gravityScale = 1f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.12f;
            rb.freezeRotation = false;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;

            rb.AddForce(away * launchForce, ForceMode2D.Impulse);
            rb.AddTorque(Random.Range(-_gibTorque, _gibTorque), ForceMode2D.Impulse);

            Destroy(gib, life);

            spawnedAny = true;
            spawnedCount++;
        }

        if (_debugGibLogs)
        {
            Debug.Log($"[ParatrooperView_V2] Severed-prefab gib spawn result: spawned={spawnedCount}, configured={_severedPartEntries.Count}");
        }

        return spawnedAny;
    }

    private void OnDisable()
    {
        StopBurnVfx();
    }

    // Ground death: spawn mp40.prefab with physics (once per life).
    public void TryDropMp40OnGroundDeath()
    {
        if (_mp40LootDropped || _isExploded)
        {
            return;
        }

        EnsureLootPrefabsResolved();
        if (!TryResolveLootDropPrefab(ref _mp40DropPrefab, DefaultMp40DropPrefabPath))
        {
            LogLootDropFailure("mp40", DefaultMp40DropPrefabPath);
            return;
        }

        _mp40LootDropped = true;
        HideGunSlotAttachment();
        GameObject drop = SpawnPhysicsLootDrop(
            _mp40DropPrefab,
            _gunDropBoneName,
            transform.position,
            useHitPointAsFallback: false,
            gentleGroundPlacement: true);
        if (_debugLootDropLogs && drop != null)
        {
            Debug.Log($"[ParatrooperView_V2] Loot drop spawned mp40 at {drop.transform.position}.");
        }
    }

    // Head hit or sever: spawn naziHelmet.prefab with physics (once per life).
    public void TryDropHelmetLoot(Vector2 hitPoint)
    {
        if (_helmetLootDropped || _isExploded)
        {
            return;
        }

        EnsureLootPrefabsResolved();
        if (!TryResolveLootDropPrefab(ref _naziHelmetDropPrefab, DefaultNaziHelmetDropPrefabPath))
        {
            LogLootDropFailure("naziHelmet", DefaultNaziHelmetDropPrefabPath);
            return;
        }

        _helmetLootDropped = true;
        ApplyHelmetAttachment();
        GameObject drop = SpawnPhysicsLootDrop(
            _naziHelmetDropPrefab,
            _headDropBoneName,
            hitPoint,
            useHitPointAsFallback: true);
        if (_debugLootDropLogs && drop != null)
        {
            Debug.Log($"[ParatrooperView_V2] Loot drop spawned naziHelmet at {drop.transform.position}.");
        }
    }

    private void HideGunSlotAttachment()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null ||
            string.IsNullOrWhiteSpace(_gunSlotName))
        {
            return;
        }

        _skeletonAnimation.Skeleton.SetAttachment(_gunSlotName, null);
    }

    private GameObject SpawnPhysicsLootDrop(
        GameObject prefab,
        string boneName,
        Vector2 fallbackPosition,
        bool useHitPointAsFallback,
        bool gentleGroundPlacement = false)
    {
        if (prefab == null)
        {
            return null;
        }

        Vector3 spawnPos;
        if (TryGetBoneWorldPosition(boneName, out Vector3 boneWorld))
        {
            spawnPos = boneWorld;
        }
        else if (useHitPointAsFallback)
        {
            spawnPos = fallbackPosition;
        }
        else
        {
            spawnPos = transform.position;
        }

        spawnPos.z = _gibWorldZ;

        if (gentleGroundPlacement)
        {
            TrySnapLootSpawnToGround(ref spawnPos);
        }

        float angle;
        if (gentleGroundPlacement)
        {
            angle = UnityEngine.Random.Range(-28f, 28f);
        }
        else
        {
            Vector2 launchDir = UnityEngine.Random.insideUnitCircle;
            if (launchDir.sqrMagnitude < 0.0001f)
            {
                launchDir = Vector2.up;
            }

            launchDir.Normalize();
            launchDir.y = Mathf.Max(0.12f, launchDir.y);
            angle = Mathf.Atan2(launchDir.y, launchDir.x) * Mathf.Rad2Deg + UnityEngine.Random.Range(-18f, 18f);
        }

        GameObject drop = Instantiate(prefab, spawnPos, Quaternion.Euler(0f, 0f, angle));
        if (drop.transform.localScale.sqrMagnitude <= 0.000001f)
        {
            drop.transform.localScale = Vector3.one;
        }

        ApplyLootDropSpriteFlip(drop);
        ConfigureLootDropVisual(drop);

        Rigidbody2D rb = drop.GetComponent<Rigidbody2D>();
        if (rb == null)
        {
            rb = drop.AddComponent<Rigidbody2D>();
        }

        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.simulated = true;
        rb.gravityScale = 1f;
        rb.linearDamping = 0.45f;
        rb.angularDamping = 0.35f;
        rb.freezeRotation = false;

        if (gentleGroundPlacement)
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
        }
        else
        {
            Rigidbody2D rootRb = GetComponentInParent<Rigidbody2D>();
            if (rootRb != null)
            {
                rb.linearVelocity = rootRb.linearVelocity;
            }

            Vector2 launchDir = UnityEngine.Random.insideUnitCircle;
            if (launchDir.sqrMagnitude < 0.0001f)
            {
                launchDir = Vector2.up;
            }

            launchDir.Normalize();
            launchDir.y = Mathf.Max(0.12f, launchDir.y);
            rb.AddForce(launchDir * _groundLootDropForce, ForceMode2D.Impulse);
            rb.AddTorque(UnityEngine.Random.Range(-_groundLootDropTorque, _groundLootDropTorque), ForceMode2D.Impulse);
        }

        ApplyLootRigidbodyCollisionRules(rb, drop, gentleGroundPlacement);

        if (gentleGroundPlacement)
        {
            rb.position = new Vector2(spawnPos.x, spawnPos.y);
            Physics2D.SyncTransforms();
        }

        if (_groundLootLifetime > 0.01f)
        {
            Destroy(drop, _groundLootLifetime);
        }

        return drop;
    }

    private void ConfigureLootDropVisual(GameObject drop)
    {
        if (drop == null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(_lootPhysicsLayerName))
        {
            int physicsLayer = LayerMask.NameToLayer(_lootPhysicsLayerName);
            if (physicsLayer >= 0)
            {
                SetLayerRecursively(drop, physicsLayer);
            }
        }

        ActivateHierarchy(drop.transform);
        EnsureNonZeroScale(drop.transform);

        int sortingLayerId = SortingLayer.NameToID(_lootSortingLayerName);
        if (sortingLayerId == 0 && _lootSortingLayerName != "Default")
        {
            sortingLayerId = SortingLayer.NameToID("Paratrooper");
        }

        SpriteRenderer[] sprites = drop.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < sprites.Length; i++)
        {
            SpriteRenderer sr = sprites[i];
            if (sr == null)
            {
                continue;
            }

            sr.enabled = true;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = _lootSortingOrder;
            Color c = sr.color;
            c.a = 1f;
            sr.color = c;
        }
    }

    private void ApplyLootRigidbodyCollisionRules(
        Rigidbody2D rb,
        GameObject drop,
        bool gentleGroundPlacement = false)
    {
        if (rb == null || drop == null)
        {
            return;
        }

        EnsureLootLayerCollisionsConfigured();

        LayerMask includeLayers = _lootRigidbodyIncludeLayers;
        if (includeLayers.value == 0)
        {
            includeLayers = BuildDefaultLootRigidbodyIncludeLayers();
        }

        rb.includeLayers = includeLayers;

        LayerMask excludeLayers = _lootRigidbodyExcludeLayers;
        if (excludeLayers.value == 0)
        {
            excludeLayers = BuildDefaultLootRigidbodyExcludeLayers();
        }

        rb.excludeLayers = excludeLayers;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        ApplyLootColliderPhysicsMaterial(drop);

        EnemyLootSettle_V2 settle = drop.GetComponent<EnemyLootSettle_V2>();
        if (settle == null)
        {
            settle = drop.AddComponent<EnemyLootSettle_V2>();
        }

        if (gentleGroundPlacement)
        {
            settle.ConfigureGentleGroundPlacement();
        }

        // Extra safety for the dying unit: loot often spawns overlapping its hitboxes.
        Paratrooper source = GetComponentInParent<Paratrooper>();
        if (source != null)
        {
            IgnoreCollisionsBetween(drop, source.gameObject);
        }
    }

    private bool TrySnapLootSpawnToGround(ref Vector3 spawnPos)
    {
        int groundMask = LayerMask.GetMask("Ground", "LandingPoint");
        if (groundMask == 0)
        {
            return false;
        }

        float probeX = spawnPos.x;
        float skyStartY = spawnPos.y + 0.75f;
        Rigidbody2D rootRb = GetComponentInParent<Rigidbody2D>();
        if (rootRb != null)
        {
            skyStartY = Mathf.Max(skyStartY, rootRb.position.y + 2f);
            // Airborne-death land clip frame 0: skeleton/gunBone can still be high while RB is snapped to floor.
            if (spawnPos.y - rootRb.position.y > 1f)
            {
                probeX = rootRb.position.x;
            }
        }

        const float skyRayLength = 24f;
        RaycastHit2D hit = Physics2D.Raycast(new Vector2(probeX, skyStartY), Vector2.down, skyRayLength, groundMask);
        if (hit.collider == null)
        {
            Vector2 nearOrigin = new Vector2(spawnPos.x, spawnPos.y + 0.35f);
            hit = Physics2D.Raycast(nearOrigin, Vector2.down, 2.5f, groundMask);
            if (hit.collider == null)
            {
                return false;
            }

            probeX = spawnPos.x;
        }

        spawnPos.x = probeX;
        spawnPos.y = hit.point.y + _groundLootSpawnClearance;
        spawnPos.z = _gibWorldZ;
        return true;
    }

    private static LayerMask BuildDefaultLootRigidbodyIncludeLayers()
    {
        int mask = LayerMask.GetMask("Ground", "LandingPoint");
        if (mask != 0)
        {
            return mask;
        }

        mask = 0;
        AddLayerToMask(ref mask, "Ground");
        AddLayerToMask(ref mask, "LandingPoint");
        return mask;
    }

    private static LayerMask BuildDefaultLootRigidbodyExcludeLayers()
    {
        int mask = 0;
        AddLayerToMask(ref mask, "Enemy");
        AddLayerToMask(ref mask, "EnemyBodyPart");
        AddLayerToMask(ref mask, "EnemyDead");
        AddLayerToMask(ref mask, "EnemyLoot");
        AddLayerToMask(ref mask, "Aircraft");
        AddLayerToMask(ref mask, "MechRobot");
        AddLayerToMask(ref mask, "Player");
        return mask;
    }

    private static void EnsureLootLayerCollisionsConfigured()
    {
        if (s_lootLayerCollisionsConfigured)
        {
            return;
        }

        int lootLayer = LayerMask.NameToLayer("EnemyLoot");
        if (lootLayer < 0)
        {
            return;
        }

        IgnoreLayerPair(lootLayer, "Enemy");
        IgnoreLayerPair(lootLayer, "EnemyBodyPart");
        IgnoreLayerPair(lootLayer, "EnemyDead");
        IgnoreLayerPair(lootLayer, "EnemyLoot");
        IgnoreLayerPair(lootLayer, "Aircraft");
        IgnoreLayerPair(lootLayer, "MechRobot");
        IgnoreLayerPair(lootLayer, "Player");
        s_lootLayerCollisionsConfigured = true;
    }

    private static void IgnoreLayerPair(int lootLayer, string otherLayerName)
    {
        int otherLayer = LayerMask.NameToLayer(otherLayerName);
        if (otherLayer >= 0)
        {
            Physics2D.IgnoreLayerCollision(lootLayer, otherLayer, true);
        }
    }

    private static PhysicsMaterial2D ResolveLootNoBounceMaterial()
    {
        if (s_lootNoBounceMaterial == null)
        {
            s_lootNoBounceMaterial = new PhysicsMaterial2D("EnemyLootNoBounce")
            {
                bounciness = 0f,
                friction = 0.85f,
            };
        }

        return s_lootNoBounceMaterial;
    }

    private static void ApplyLootColliderPhysicsMaterial(GameObject drop)
    {
        if (drop == null)
        {
            return;
        }

        PhysicsMaterial2D material = ResolveLootNoBounceMaterial();
        Collider2D[] colliders = drop.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D collider = colliders[i];
            if (collider != null)
            {
                collider.sharedMaterial = material;
            }
        }
    }

    private static void AddLayerToMask(ref int mask, string layerName)
    {
        int layer = LayerMask.NameToLayer(layerName);
        if (layer >= 0)
        {
            mask |= 1 << layer;
        }
    }

    private static void IgnoreCollisionsBetween(GameObject a, GameObject b)
    {
        if (a == null || b == null)
        {
            return;
        }

        Collider2D[] colsA = a.GetComponentsInChildren<Collider2D>(true);
        Collider2D[] colsB = b.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < colsA.Length; i++)
        {
            Collider2D colA = colsA[i];
            if (colA == null)
            {
                continue;
            }

            for (int j = 0; j < colsB.Length; j++)
            {
                Collider2D colB = colsB[j];
                if (colB == null)
                {
                    continue;
                }

                Physics2D.IgnoreCollision(colA, colB, true);
            }
        }
    }

    private void EnsureLootPrefabsResolved()
    {
#if UNITY_EDITOR
        if (_mp40DropPrefab == null)
        {
            _mp40DropPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DefaultMp40DropPrefabPath);
        }

        if (_naziHelmetDropPrefab == null)
        {
            _naziHelmetDropPrefab =
                UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DefaultNaziHelmetDropPrefabPath);
        }
#endif
    }

    private void LogLootDropFailure(string label, string assetPath)
    {
        Debug.LogWarning(
            $"[ParatrooperView_V2] Loot drop skipped ({label}): prefab missing. " +
            $"Assign on PARATROOPER V2 or add asset at '{assetPath}'.");
    }

    private bool TryGetBoneWorldPosition(string boneName, out Vector3 worldPosition)
    {
        worldPosition = default;
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null ||
            string.IsNullOrWhiteSpace(boneName))
        {
            return false;
        }

        Bone bone = _skeletonAnimation.Skeleton.FindBone(boneName);
        if (bone == null)
        {
            return false;
        }

        worldPosition = _skeletonAnimation.transform.TransformPoint(new Vector3(bone.WorldX, bone.WorldY, 0f));
        return true;
    }

    private void ApplyLootDropSpriteFlip(GameObject drop)
    {
        SpriteRenderer sprite = drop.GetComponent<SpriteRenderer>();
        if (sprite == null)
        {
            return;
        }

        bool facingLeft = false;
        if (_skeletonAnimation != null && _skeletonAnimation.Skeleton != null)
        {
            facingLeft = _skeletonAnimation.Skeleton.ScaleX < 0f;
        }
        else
        {
            Transform root = transform;
            while (root.parent != null)
            {
                root = root.parent;
            }

            facingLeft = root.localScale.x < 0f;
        }

        sprite.flipX = facingLeft;
    }

    private bool TryResolveLootDropPrefab(ref GameObject field, string defaultAssetPath)
    {
        if (field != null)
        {
            return true;
        }

#if UNITY_EDITOR
        field = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(defaultAssetPath);
#endif
        return field != null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (_burnFirePrefab == null)
        {
            _burnFirePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DefaultBurnFirePrefabPath);
        }

        if (_mp40DropPrefab == null)
        {
            _mp40DropPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DefaultMp40DropPrefabPath);
        }

        if (_naziHelmetDropPrefab == null)
        {
            _naziHelmetDropPrefab =
                UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DefaultNaziHelmetDropPrefabPath);
        }
    }
#endif

    private bool SpawnConfiguredGibPrefabs(Vector2 explosionOrigin, float launchForce, float life)
    {
        if (_gibPartPrefabs == null || _gibPartPrefabs.Count == 0 || _skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return false;
        }

        bool spawnedAny = false;
        int spawnedCount = 0;
        for (int i = 0; i < _gibPartPrefabs.Count; i++)
        {
            GibPartPrefabEntry entry = _gibPartPrefabs[i];
            if (entry == null || entry.Prefab == null || string.IsNullOrWhiteSpace(entry.BoneName))
            {
                continue;
            }

            Bone bone = _skeletonAnimation.Skeleton.FindBone(entry.BoneName);
            if (bone == null)
            {
                continue;
            }

            Vector3 boneWorld = _skeletonAnimation.transform.TransformPoint(new Vector3(bone.WorldX, bone.WorldY, 0f));
            Vector3 spawnPos = boneWorld + entry.LocalOffset;
            spawnPos.z = _gibWorldZ;
            Vector2 away = ((Vector2)spawnPos - explosionOrigin);
            if (away.sqrMagnitude < 0.0001f)
            {
                away = Random.insideUnitCircle;
            }
            away.Normalize();
            away.y = Mathf.Max(0.12f, away.y);

            float angle = Mathf.Atan2(away.y, away.x) * Mathf.Rad2Deg + Random.Range(-20f, 20f);
            GameObject gib = Instantiate(entry.Prefab, spawnPos, Quaternion.Euler(0f, 0f, angle));
            float scaleMultiplier = entry.Scale > 0.001f ? entry.Scale : 1f;
            if (_debugGibLogs && entry.Scale <= 0.001f)
            {
                Debug.LogWarning($"[ParatrooperView_V2] Gib '{entry.Label}' had Scale={entry.Scale}. Using fallback 1.0 so it remains visible.");
            }
            if (gib.transform.localScale.sqrMagnitude <= 0.000001f)
            {
                gib.transform.localScale = Vector3.one;
            }
            gib.transform.localScale *= scaleMultiplier;
            ForceGibVisible(gib);

            Rigidbody2D rb = gib.GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = gib.AddComponent<Rigidbody2D>();
            }

            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.simulated = true;
            rb.gravityScale = 1f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.12f;
            rb.freezeRotation = false;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.AddForce(away * launchForce, ForceMode2D.Impulse);
            rb.AddTorque(Random.Range(-_gibTorque, _gibTorque), ForceMode2D.Impulse);

            Destroy(gib, life);
            spawnedAny = true;
            spawnedCount++;
        }

        if (_debugGibLogs)
        {
            Debug.Log($"[ParatrooperView_V2] Gib spawn result: spawned={spawnedCount}, configured={_gibPartPrefabs.Count}");
        }

        return spawnedAny;
    }

    private void ForceGibVisible(GameObject gib)
    {
        if (gib == null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(_gibPhysicsLayerName))
        {
            int physicsLayer = LayerMask.NameToLayer(_gibPhysicsLayerName);
            if (physicsLayer >= 0)
            {
                SetLayerRecursively(gib, physicsLayer);
            }
            else if (_debugGibLogs)
            {
                Debug.LogWarning($"[ParatrooperView_V2] Gib physics layer '{_gibPhysicsLayerName}' was not found. Keeping prefab layer.");
            }
        }
        ActivateHierarchy(gib.transform);
        EnsureNonZeroScale(gib.transform);

        int sortingLayerId = SortingLayer.NameToID(_gibSortingLayerName);
        if (sortingLayerId == 0 && _gibSortingLayerName != "Default")
        {
            sortingLayerId = SortingLayer.NameToID("Default");
        }

        Renderer[] renderers = gib.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null)
            {
                continue;
            }

            renderer.enabled = true;
            renderer.sortingLayerID = sortingLayerId;
            renderer.sortingOrder = _gibSortingOrder;

            Material material = renderer.material;
            if (material == null)
            {
                continue;
            }

            if (material.HasProperty("_BaseColor"))
            {
                Color c = material.GetColor("_BaseColor");
                c.a = 1f;
                material.SetColor("_BaseColor", c);
            }
            if (material.HasProperty("_Color"))
            {
                Color c = material.GetColor("_Color");
                c.a = 1f;
                material.SetColor("_Color", c);
            }

            if (material.HasProperty("_BaseMap"))
            {
                material.SetTexture("_BaseMap", material.GetTexture("_BaseMap") ?? Texture2D.whiteTexture);
            }
            if (material.HasProperty("_MainTex"))
            {
                material.SetTexture("_MainTex", material.GetTexture("_MainTex") ?? Texture2D.whiteTexture);
            }
        }

        SpriteRenderer[] sprites = gib.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < sprites.Length; i++)
        {
            SpriteRenderer sr = sprites[i];
            if (sr == null)
            {
                continue;
            }

            sr.enabled = true;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = _gibSortingOrder;
            Color c = sr.color;
            c.a = 1f;
            sr.color = c;
        }
    }

    private static void SetLayerRecursively(GameObject root, int layer)
    {
        if (root == null || layer < 0)
        {
            return;
        }

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null)
            {
                all[i].gameObject.layer = layer;
            }
        }
    }

    private static void ActivateHierarchy(Transform root)
    {
        if (root == null)
        {
            return;
        }

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && !all[i].gameObject.activeSelf)
            {
                all[i].gameObject.SetActive(true);
            }
        }
    }

    private static void EnsureNonZeroScale(Transform root)
    {
        if (root == null)
        {
            return;
        }

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == null)
            {
                continue;
            }

            Vector3 s = t.localScale;
            if (Mathf.Abs(s.x) <= 0.0001f) s.x = 1f;
            if (Mathf.Abs(s.y) <= 0.0001f) s.y = 1f;
            if (Mathf.Abs(s.z) <= 0.0001f) s.z = 1f;
            t.localScale = s;
        }
    }

    private void DisableOriginalCharacterRenderers()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null)
            {
                continue;
            }

            // Do not touch already spawned detached gibs (they are no longer children).
            renderer.enabled = false;
        }
    }

    private void DisableBodyPartCollidersOnly()
    {
        ParatrooperBodyPart_V2[] parts = GetComponentsInChildren<ParatrooperBodyPart_V2>(true);
        for (int i = 0; i < parts.Length; i++)
        {
            ParatrooperBodyPart_V2 part = parts[i];
            if (part == null)
            {
                continue;
            }

            part.enabled = false;
            Collider2D[] colliders = part.GetComponents<Collider2D>();
            for (int c = 0; c < colliders.Length; c++)
            {
                if (colliders[c] != null)
                {
                    colliders[c].enabled = false;
                }
            }
        }
    }

    private SeveredPartEntry FindSeveredPartEntry(BodyPartType bodyPart)
    {
        if (_severedPartEntries == null)
        {
            return null;
        }

        for (int i = 0; i < _severedPartEntries.Count; i++)
        {
            SeveredPartEntry candidate = _severedPartEntries[i];
            if (candidate != null && candidate.BodyPart == bodyPart)
            {
                return candidate;
            }
        }

        return null;
    }

    private static string ResolveDefaultBoneForBodyPart(BodyPartType bodyPart)
    {
        switch (bodyPart)
        {
            case BodyPartType.Head: return "head";
            case BodyPartType.ArmUpperFront: return "arm-upper-front";
            case BodyPartType.ArmUpperBack: return "arm-upper-back";
            case BodyPartType.ArmLowerFront: return "arm-lower-front";
            case BodyPartType.ArmLowerBack: return "arm-lower-back";
            case BodyPartType.LegUpperFront: return "leg-upper-front";
            case BodyPartType.LegUpperBack: return "leg-upper-back";
            case BodyPartType.LegLowerFront: return "leg-lower-front";
            case BodyPartType.LegLowerBack: return "leg-lower-back";
            case BodyPartType.FootFront: return "foot-front";
            case BodyPartType.FootBack: return "foot-back";
            case BodyPartType.Torso: return "chest";
            default: return string.Empty;
        }
    }

    private void HideSeveredSlots(SeveredPartEntry entry)
    {
        if (entry == null || entry.SlotsToHide == null || _skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        for (int i = 0; i < entry.SlotsToHide.Count; i++)
        {
            string slotName = entry.SlotsToHide[i];
            if (string.IsNullOrWhiteSpace(slotName))
            {
                continue;
            }

            Slot slot = _skeletonAnimation.Skeleton.FindSlot(slotName);
            if (slot != null)
            {
                slot.Attachment = null;
                slot.A = 0f; // ensure animation/keyed visibility cannot re-show this slot
            }
        }
    }

    private static bool IsArmSeverDropBodyPart(BodyPartType bodyPart)
    {
        switch (bodyPart)
        {
            case BodyPartType.ArmLowerFront:
            case BodyPartType.ArmLowerBack:
            case BodyPartType.ArmUpperFront:
            case BodyPartType.ArmUpperBack:
                return true;
            default:
                return false;
        }
    }

    private static bool IsLegSeverDropBodyPart(BodyPartType bodyPart)
    {
        switch (bodyPart)
        {
            case BodyPartType.LegLowerFront:
            case BodyPartType.LegLowerBack:
            case BodyPartType.LegUpperFront:
            case BodyPartType.LegUpperBack:
            case BodyPartType.FootFront:
            case BodyPartType.FootBack:
                return true;
            default:
                return false;
        }
    }

    private void SpawnSeveredPartBundle(
        List<SeveredPartDropPrefab> dropPrefabs,
        SeveredPartEntry entry,
        Bone bone,
        Vector2 hitPoint,
        float severity)
    {
        if (dropPrefabs == null || dropPrefabs.Count == 0)
        {
            SpawnSeveredPartVisual(entry, bone, hitPoint, severity);
            return;
        }

        int spawnIndex = 0;
        for (int i = 0; i < dropPrefabs.Count; i++)
        {
            SeveredPartDropPrefab drop = dropPrefabs[i];
            if (drop == null || drop.Prefab == null)
            {
                continue;
            }

            int count = Mathf.Max(1, drop.Count);
            for (int c = 0; c < count; c++)
            {
                SpawnSingleSeveredPartPrefab(drop.Prefab, entry, bone, hitPoint, severity, spawnIndex);
                spawnIndex++;
            }
        }

        if (spawnIndex == 0)
        {
            SpawnSeveredPartVisual(entry, bone, hitPoint, severity);
        }
    }

    private void SpawnSeveredPartVisual(SeveredPartEntry entry, Bone bone, Vector2 hitPoint, float severity)
    {
        if (bone == null || _skeletonAnimation == null)
        {
            return;
        }

        string boneName = bone.Data != null ? bone.Data.Name : string.Empty;
        GameObject prefab = entry != null ? entry.Prefab : null;
        if (prefab == null)
        {
            prefab = ResolveFallbackSeverPrefabByBoneName(boneName);
        }

        if (prefab == null)
        {
            if (_debugSeverLogs)
            {
                Debug.LogWarning(
                    $"[ParatrooperView_V2] Body sever requested but no prefab found for bone '{boneName}'. " +
                    "Assign a prefab in SeveredPartEntries or GibPartPrefabs.");
            }
            return;
        }

        SpawnSingleSeveredPartPrefab(prefab, entry, bone, hitPoint, severity, 0);
    }

    private void SpawnSingleSeveredPartPrefab(
        GameObject prefab,
        SeveredPartEntry entry,
        Bone bone,
        Vector2 hitPoint,
        float severity,
        int spawnIndex)
    {
        if (prefab == null || bone == null || _skeletonAnimation == null)
        {
            return;
        }

        string boneName = bone.Data != null ? bone.Data.Name : string.Empty;
        Vector3 worldBone = _skeletonAnimation.transform.TransformPoint(new Vector3(bone.WorldX, bone.WorldY, 0f));
        Vector3 localOffset = entry != null ? entry.LocalOffset : Vector3.zero;
        Vector3 spawnPos = worldBone + localOffset;

        if (spawnIndex > 0)
        {
            float angleRad = spawnIndex * 2.39996323f;
            float radius = 0.06f + spawnIndex * 0.015f;
            spawnPos += new Vector3(Mathf.Cos(angleRad), Mathf.Sin(angleRad), 0f) * radius;
        }

        spawnPos.z = _gibWorldZ;

        Vector2 launchDir = ((Vector2)spawnPos - hitPoint);
        if (launchDir.sqrMagnitude < 0.0001f)
        {
            launchDir = UnityEngine.Random.insideUnitCircle;
        }
        launchDir.Normalize();
        launchDir.y = Mathf.Max(0.08f, launchDir.y);

        float angle = Mathf.Atan2(launchDir.y, launchDir.x) * Mathf.Rad2Deg + UnityEngine.Random.Range(-16f, 16f);
        GameObject severed = Instantiate(prefab, spawnPos, Quaternion.Euler(0f, 0f, angle));
        float severScale = entry != null ? entry.Scale : 1f;
        if (severScale > 0.001f)
        {
            severed.transform.localScale *= severScale;
        }

        ForceGibVisible(severed);

        Rigidbody2D rb = severed.GetComponent<Rigidbody2D>();
        if (rb == null)
        {
            rb = severed.AddComponent<Rigidbody2D>();
        }

        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.simulated = true;
        rb.gravityScale = 1f;
        rb.linearDamping = 0.24f;
        rb.angularDamping = 0.14f;
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
        float force = _severedPartForce * Mathf.Max(0.35f, severity);
        rb.AddForce(launchDir * force, ForceMode2D.Impulse);
        rb.AddTorque(UnityEngine.Random.Range(-_severedPartTorque, _severedPartTorque), ForceMode2D.Impulse);

        if (_debugSeverLogs)
        {
            Debug.Log(
                $"[ParatrooperView_V2] Sever spawn OK bone='{boneName}', prefab='{prefab.name}', " +
                $"force={force:0.##}, severity={severity:0.##}, spawnIndex={spawnIndex}");
        }

        Destroy(severed, Mathf.Max(0.3f, _severedPartLifetime));
    }

    private void UpdateSkinPlaceholdersAfterSever(BodyPartType newlySeveredPart)
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        bool bothUpperLegsSevered =
            _alreadySeveredParts.Contains(BodyPartType.LegUpperBack) &&
            _alreadySeveredParts.Contains(BodyPartType.LegUpperFront);

        // For stable LateUpdate re-application, pick the random variant once per sever event.
        if (bothUpperLegsSevered)
        {
            _torsoShootChoice = null; // force new random torso-shoot variant
            ApplySeveredBodyPartPlaceholdersFromState();
            return;
        }

        switch (newlySeveredPart)
        {
            case BodyPartType.Head:
                _torsoShootChoice = null;
                break;

            case BodyPartType.LegLowerBack:
            case BodyPartType.LegLowerFront:
            case BodyPartType.LegUpperBack:
            case BodyPartType.LegUpperFront:
                _legUpperShootChoice = null;
                break;

            case BodyPartType.FootBack:
            case BodyPartType.FootFront:
                _legLowerShootChoice = null;
                break;

            case BodyPartType.ArmLowerFront:
            case BodyPartType.ArmLowerBack:
            case BodyPartType.ArmUpperFront:
            case BodyPartType.ArmUpperBack:
                _armUpperShootChoice = null;
                break;
        }

        ApplySeveredBodyPartPlaceholdersFromState();
    }

    private void ApplySeveredBodyPartPlaceholdersFromState()
    {
        if (_skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        if (_alreadySeveredParts.Count == 0)
        {
            return;
        }

        string[] torsoOptions = { "torso-shoot", "torso-shoot2", "torso-shoot3" };
        string[] legUpperShootOptions =
            { "leg-upper-shoot", "leg-upper-shoot2", "leg-upper-shoot3", "leg-upper-shoot4" };
        string[] legLowerShootOptions =
            { "leg-lower-shoot1", "leg-lower-shoot2", "leg-lower-shoot3", "leg-lower-shoot4" };
        string[] armUpperShootOptions = { "arm-upper-shoot", "arm-upper-shoot2" };

        bool bothUpperLegsSevered =
            _alreadySeveredParts.Contains(BodyPartType.LegUpperBack) &&
            _alreadySeveredParts.Contains(BodyPartType.LegUpperFront);

        // 1) Combined rule (both upper legs severed) has priority over any other leg rule.
        if (bothUpperLegsSevered)
        {
            if (_debugSeverLogs)
            {
                Debug.Log(
                    $"[ParatrooperView_V2] Combined legs severed: hide leg-upper/back/front + leg-lower/back/front + foot/back/front. " +
                    $"alreadySevered={_alreadySeveredParts.Count}");
            }

            if (string.IsNullOrWhiteSpace(_torsoShootChoice))
            {
                _torsoShootChoice = torsoOptions[Random.Range(0, torsoOptions.Length)];
            }

            HidePlaceholderAttachment("leg-upper-back");
            HidePlaceholderAttachment("leg-upper-front");
            HidePlaceholderAttachment("leg-lower-back");
            HidePlaceholderAttachment("leg-lower-front");
            HidePlaceholderAttachment("foot-back");
            HidePlaceholderAttachment("foot-front");

            HidePlaceholderAttachments(legUpperShootOptions);
            HidePlaceholderAttachments(legLowerShootOptions);
            HidePlaceholderAttachments(torsoOptions);
            ShowPlaceholderAttachment(_torsoShootChoice);
        }
        else
        {
            // 2) Leg rules (single-side severing).
            if (_alreadySeveredParts.Contains(BodyPartType.LegUpperBack))
            {
                if (string.IsNullOrWhiteSpace(_legUpperShootChoice))
                {
                    _legUpperShootChoice = legUpperShootOptions[Random.Range(0, legUpperShootOptions.Length)];
                }

                HidePlaceholderAttachment("leg-upper-back");
                HidePlaceholderAttachment("leg-lower-back");
                HidePlaceholderAttachment("foot-back");
                HidePlaceholderAttachments(legUpperShootOptions);
                ShowPlaceholderAttachment(_legUpperShootChoice);
            }

            if (_alreadySeveredParts.Contains(BodyPartType.LegUpperFront))
            {
                if (string.IsNullOrWhiteSpace(_legUpperShootChoice))
                {
                    _legUpperShootChoice = legUpperShootOptions[Random.Range(0, legUpperShootOptions.Length)];
                }

                HidePlaceholderAttachment("leg-upper-front");
                HidePlaceholderAttachment("leg-lower-front");
                HidePlaceholderAttachment("foot-front");
                HidePlaceholderAttachments(legUpperShootOptions);
                ShowPlaceholderAttachment(_legUpperShootChoice);
            }

            if (_alreadySeveredParts.Contains(BodyPartType.LegLowerBack))
            {
                if (string.IsNullOrWhiteSpace(_legUpperShootChoice))
                {
                    _legUpperShootChoice = legUpperShootOptions[Random.Range(0, legUpperShootOptions.Length)];
                }

                HidePlaceholderAttachment("leg-lower-back");
                HidePlaceholderAttachment("foot-back");
                HidePlaceholderAttachments(legUpperShootOptions);
                ShowPlaceholderAttachment(_legUpperShootChoice);
            }

            if (_alreadySeveredParts.Contains(BodyPartType.LegLowerFront))
            {
                if (string.IsNullOrWhiteSpace(_legUpperShootChoice))
                {
                    _legUpperShootChoice = legUpperShootOptions[Random.Range(0, legUpperShootOptions.Length)];
                }

                HidePlaceholderAttachment("leg-lower-front");
                HidePlaceholderAttachment("foot-front");
                HidePlaceholderAttachments(legUpperShootOptions);
                ShowPlaceholderAttachment(_legUpperShootChoice);
            }

            if (_alreadySeveredParts.Contains(BodyPartType.FootBack))
            {
                if (string.IsNullOrWhiteSpace(_legLowerShootChoice))
                {
                    _legLowerShootChoice = legLowerShootOptions[Random.Range(0, legLowerShootOptions.Length)];
                }

                HidePlaceholderAttachment("foot-back");
                HidePlaceholderAttachments(legLowerShootOptions);
                ShowPlaceholderAttachment(_legLowerShootChoice);
            }

            if (_alreadySeveredParts.Contains(BodyPartType.FootFront))
            {
                if (string.IsNullOrWhiteSpace(_legLowerShootChoice))
                {
                    _legLowerShootChoice = legLowerShootOptions[Random.Range(0, legLowerShootOptions.Length)];
                }

                HidePlaceholderAttachment("foot-front");
                HidePlaceholderAttachments(legLowerShootOptions);
                ShowPlaceholderAttachment(_legLowerShootChoice);
            }
        }

        // 3) Head rule.
        if (_alreadySeveredParts.Contains(BodyPartType.Head))
        {
            HidePlaceholderAttachment("head");
            if (!bothUpperLegsSevered)
            {
                if (string.IsNullOrWhiteSpace(_torsoShootChoice))
                {
                    _torsoShootChoice = torsoOptions[Random.Range(0, torsoOptions.Length)];
                }

                HidePlaceholderAttachments(torsoOptions);
                ShowPlaceholderAttachment(_torsoShootChoice);
            }
        }

        // 4) Arm rules.
        // Spec mapping:
        // - arm-lower-*
        // - arm-upper-front -> hide arm-lower-front
        // - arm-upper-back  -> hide arm-lower-back
        bool wantArmFront = _alreadySeveredParts.Contains(BodyPartType.ArmLowerFront) ||
                             _alreadySeveredParts.Contains(BodyPartType.ArmUpperFront);
        bool wantArmBack = _alreadySeveredParts.Contains(BodyPartType.ArmLowerBack) ||
                            _alreadySeveredParts.Contains(BodyPartType.ArmUpperBack);

        if (wantArmFront || wantArmBack)
        {
            if (string.IsNullOrWhiteSpace(_armUpperShootChoice))
            {
                _armUpperShootChoice = armUpperShootOptions[Random.Range(0, armUpperShootOptions.Length)];
            }

            if (wantArmFront)
            {
                HidePlaceholderAttachment("arm-lower-front");
            }

            if (wantArmBack)
            {
                HidePlaceholderAttachment("arm-lower-back");
            }

            HidePlaceholderAttachments(armUpperShootOptions);
            ShowPlaceholderAttachment(_armUpperShootChoice);
        }
    }

    /// <summary>
    /// Caps noisy per-slot HidePlaceholder logs when sever debug is enabled (inner loop can hit many slots per frame).
    /// </summary>
    private bool TryEmitHidePlaceholderDebugLog()
    {
        float now = Time.realtimeSinceStartup;
        const float windowSec = 2f;
        const int maxPerWindow = 8;
        if (_hidePlaceholderDebugLogWindowStartRealtime < 0f ||
            now - _hidePlaceholderDebugLogWindowStartRealtime >= windowSec)
        {
            _hidePlaceholderDebugLogWindowStartRealtime = now;
            _hidePlaceholderDebugLogsInWindow = 0;
        }

        if (_hidePlaceholderDebugLogsInWindow >= maxPerWindow)
        {
            return false;
        }

        _hidePlaceholderDebugLogsInWindow++;
        return true;
    }

    private void HidePlaceholderAttachment(string attachmentName)
    {
        if (string.IsNullOrWhiteSpace(attachmentName) || _skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        string prefixedName = attachmentName.StartsWith("skin placeholder ", StringComparison.OrdinalIgnoreCase)
            ? attachmentName
            : $"skin placeholder {attachmentName}";

        var slots = _skeletonAnimation.Skeleton.Slots;
        if (slots == null)
        {
            return;
        }

        for (int i = 0; i < slots.Count; i++)
        {
            Spine.Slot slot = slots.Items[i];
            if (slot == null)
            {
                continue;
            }

            string current = slot.Attachment != null ? slot.Attachment.Name : null;
            bool matchesExact =
                current != null &&
                (string.Equals(current, attachmentName, StringComparison.Ordinal) ||
                 string.Equals(current, prefixedName, StringComparison.Ordinal));

            bool matchesSubstring =
                current != null &&
                // Bidirectional substring match:
                // - slot attachment can be less specific (e.g. "leg-lower") while the rule asks more specific
                //   (e.g. "leg-lower-back")
                // - or vice versa, depending on authoring/naming in Spine
                (current.IndexOf(attachmentName, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 attachmentName.IndexOf(current, StringComparison.OrdinalIgnoreCase) >= 0);

            bool debugLegFootRelevant =
                _debugSeverLogs &&
                (attachmentName.Equals("leg-lower-back", StringComparison.OrdinalIgnoreCase) ||
                 attachmentName.Equals("leg-lower-front", StringComparison.OrdinalIgnoreCase) ||
                 attachmentName.Equals("foot-back", StringComparison.OrdinalIgnoreCase) ||
                 attachmentName.Equals("foot-front", StringComparison.OrdinalIgnoreCase));

            if (debugLegFootRelevant && current != null)
            {
                // Keep logs focused on the problematic region: when attempting to hide leg-lower/foot placeholders,
                // report what Spine attachment name we actually see in the slot.
                if (current.IndexOf("leg-lower", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    current.IndexOf("foot", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (TryEmitHidePlaceholderDebugLog())
                    {
                        string slotNameForLog = slot.Data != null ? slot.Data.Name : string.Empty;
                        Debug.Log(
                            $"[ParatrooperView_V2] HidePlaceholderAttachment('{attachmentName}') slot='{slotNameForLog}' currentAtt='{current}' " +
                            $"matchesExact={matchesExact} matchesSubstring={matchesSubstring}");
                    }
                }
            }

            if (matchesExact || matchesSubstring)
            {
                slot.Attachment = null;
                slot.A = 0f; // also force alpha down so it cannot be keyed back in the same frame

                // Keep logs focused on the problematic region: confirm that the slot got hidden.
                if (debugLegFootRelevant && current != null && TryEmitHidePlaceholderDebugLog())
                {
                    string slotNameForLog = slot.Data != null ? slot.Data.Name : string.Empty;
                    Debug.Log(
                        $"[ParatrooperView_V2] Hide OK: '{attachmentName}' slot='{slotNameForLog}' currentWas='{current}' " +
                        $"matchesExact={matchesExact} matchesSubstring={matchesSubstring}");
                }
            }
        }
    }

    private void HidePlaceholderAttachments(string[] attachmentNames)
    {
        if (attachmentNames == null)
        {
            return;
        }

        for (int i = 0; i < attachmentNames.Length; i++)
        {
            HidePlaceholderAttachment(attachmentNames[i]);
        }
    }

    private void ShowPlaceholderAttachment(string attachmentName)
    {
        if (string.IsNullOrWhiteSpace(attachmentName) || _skeletonAnimation == null || _skeletonAnimation.Skeleton == null)
        {
            return;
        }

        string prefixedName = attachmentName.StartsWith("skin placeholder ", StringComparison.OrdinalIgnoreCase)
            ? attachmentName
            : $"skin placeholder {attachmentName}";

        // Find the slot which contains this attachment name in the skeleton's default skin.
        // Then set slot.Attachment to that attachment instance.
        var slots = _skeletonAnimation.Skeleton.Slots;
        if (slots == null)
        {
            return;
        }

        bool shown = false;
        for (int i = 0; i < slots.Count; i++)
        {
            Spine.Slot slot = slots.Items[i];
            if (slot == null)
            {
                continue;
            }

            string slotName = slot.Data != null ? slot.Data.Name : string.Empty;
            if (string.IsNullOrWhiteSpace(slotName))
            {
                continue;
            }

            // Try both raw and "skin placeholder X" variants.
            Attachment att = _skeletonAnimation.Skeleton.GetAttachment(slotName, attachmentName);
            if (att == null)
            {
                att = _skeletonAnimation.Skeleton.GetAttachment(slotName, prefixedName);
            }
            if (att == null) continue;

            slot.Attachment = att;
            slot.A = 1f;
            shown = true;
        }

        if (_debugSeverLogs && !shown)
        {
            Debug.LogWarning($"[ParatrooperView_V2] Could not find placeholder attachment '{attachmentName}' in any slot.");
        }
    }

    private void ShowRandomPlaceholderSet(string[] options)
    {
        if (options == null || options.Length == 0)
        {
            return;
        }

        HidePlaceholderAttachments(options);
        string choice = options[Random.Range(0, options.Length)];
        ShowPlaceholderAttachment(choice);
    }

    private GameObject ResolveFallbackSeverPrefabByBoneName(string boneName)
    {
        if (_gibPartPrefabs == null || _gibPartPrefabs.Count == 0 || string.IsNullOrWhiteSpace(boneName))
        {
            return null;
        }

        for (int i = 0; i < _gibPartPrefabs.Count; i++)
        {
            GibPartPrefabEntry candidate = _gibPartPrefabs[i];
            if (candidate == null || candidate.Prefab == null || string.IsNullOrWhiteSpace(candidate.BoneName))
            {
                continue;
            }

            if (string.Equals(candidate.BoneName, boneName, StringComparison.OrdinalIgnoreCase))
            {
                return candidate.Prefab;
            }
        }

        return null;
    }
}
}
