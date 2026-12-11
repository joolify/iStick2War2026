---
name: spine-2d-unity-development
description: >-
  Guides Esoteric Software Spine in Unity: spine-unity runtime, SkeletonAnimation
  vs SkeletonGraphic, AnimationState tracks, skins, events, atlases, materials,
  sorting, and version alignment between Spine Editor and spine-unity. Use when
  integrating or debugging Spine skeletons, IK, mesh attachments, UI Spine,
  mixing animations, or when the user mentions Spine, SkeletonDataAsset, or
  spine-unity.
---

# Spine 2D in Unity (spine-unity)

Always check **Spine Editor export version** matches the **spine-unity runtime** major expectations for the project; mismatches cause import errors or silent playback issues.

## Assets and import

- **Exported files:** `.json` or `.skel.bytes`, `.atlas.txt`, texture(s); import via Spine’s Unity runtime (SkeletonData asset pipeline).
- **SkeletonDataAsset** references atlas and skeleton data; **reimport** after Spine export changes.
- **Premultiply alpha:** Keep export and material/shader settings consistent with art to avoid fringe halos.

## Components

- **SkeletonAnimation:** World-space skeleton with `MeshRenderer` / sorting integration (depends on spine-unity version and render pipeline).
- **SkeletonGraphic (UGUI):** Canvas UI; different update and mask behavior than world skeletons.
- **SkeletonRenderer** variants: Match project pattern (URP/Built-in, separate slot materials if used).

## AnimationState and tracks

- **SetAnimation(trackIndex, name, loop):** Replaces animation on that track.
- **AddAnimation:** Queued after current; use for attack chains, transitions.
- **Mix duration:** Set per animation pair or defaults; too short = pops, too long = mushy combat.
- **Empty animations / setup pose:** Useful for resetting partial tracks without clearing entire state.

## Skins and attachments

- **Skin combinations:** Combine skins when the runtime API allows; avoid duplicating skeleton data for simple wardrobe swaps if combine suffices.
- **Attachment visibility:** Slots and keys drive visibility; code toggles should respect timeline keys to avoid fighting the animator.

## Events and callbacks

- **AnimationState.Event** (or timeline events depending on API): Use for footstep SFX, spawn hitboxes, VFX spawn; avoid heavy work directly on event thread—queue if needed.
- **Complete / End / Interrupt** callbacks: Distinguish natural end vs interrupt for combo systems.

## Update and time

- **Update mode / unscaled time:** For pause menus with Spine UI, align with `Time.timeScale` policy (unscaled deltas where required).
- **Freeze / speed:** Match gameplay pause and hitstop without desyncing queued animations.

## Physics and hitboxes

- **BoundingAttachment / custom hitboxes:** Prefer short-lived colliders driven by animation events or frame-accurate windows, not always-on huge boxes.
- **BoneFollower / linked transforms:** Watch execution order so hitboxes follow bones after Spine updates.

## Performance

- **Draw calls:** Separate materials per slot increase batches; atlas packing matters.
- **Mesh generation:** Many deformations and weights cost CPU; profile before adding heavy mesh effects on crowds.

## Pipeline notes (URP / 2D)

- Ensure Spine shaders/materials are **SRP-compatible** for the project’s pipeline.
- Sorting: align with **sorting layers** / **order** conventions used by non-Spine sprites.

## Debugging checklist

- Export version vs runtime?
- Atlas region names match attachment paths after rename?
- Animation name typos (case sensitivity)?
- Track 0 replaced unintentionally when using multi-track?
- UI: Canvas scaler and mask clipping hiding mesh?

## Scope

- Follow **existing project wrappers** (e.g. custom `SpineCharacter` facades) instead of inventing new abstractions unless asked.
- Do not edit `.spine` source in Unity unless the user explicitly works in Spine Editor; Unity side is JSON/skel + atlas + textures.
