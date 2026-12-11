@AGENTS.md

# iStick2War — Claude Code guidance

Ported from `.cursor/rules/istick2war-unity-skills.mdc` (kept for Cursor). If you change one, update the other.

## Project skills (`.claude/skills/`)

Invoke the relevant skill so recommendations stay consistent:

| Skill | When |
|--------|------|
| `istick-v2-csharp-documentation` | C# for `*_V2`, especially `Assets/Scripts/Game_V2`: file-level `/* */`, `//` line comments, **no** `///` XML docs |
| `unity-2d-game-development` | Sprites, camera, sorting, Tilemap, 2D physics, 2D animation |
| `unity-2d-performance-quality` | Profiler, GC, batching, build and frame budgets |
| `unity-urp-2d-rendering` | URP 2D Renderer, Light2D, shadows, lit sprites |
| `spine-2d-unity-development` | spine-unity, SkeletonAnimation / SkeletonGraphic, tracks, events |

## Repository map (where to look first)

| Area | Path | Notes |
|------|------|--------|
| Wave loop, shop, spawner, telemetry, pooling | `Assets/Scripts/Game_V2/` | Many files include a **`NAVIGATION (Game_V2)`** block in the file header. |
| Hero stack | `Assets/Scripts/Hero_V2/` | Composition root **`Hero_V2.cs`**; see its architecture comment. |
| Enemies (V2 aircraft, paratrooper, mech, …) | `Assets/Scripts/Enemies/**` | Composition roots per unit (e.g. `BombDrone_V2`, `Helicopter_V2`, `Paratrooper` in `Paratrooper_V2/`). |
| Shared aircraft abstractions | `Assets/Scripts/Enemies/AircraftBaseClasses/` | State machine bases, Spine view bases, horizontal flight base, health composition root. |
| Unity version | `ProjectSettings/ProjectVersion.txt` | Authoritative editor version (e.g. 6000.x). |

## Working principles

- Align **Unity version**, **URP**, and **Spine runtime** with what the project declares (`ProjectVersion.txt`, `Packages/manifest.json`).
- Change only what the task requires; avoid broad drive-by refactors unless explicitly requested.

## Shared V2 aircraft bases (`AircraftBaseClasses`)

When editing **BombDrone**, **KamikazeDrone**, **Helicopter**, or **BombPlane** stacks, reuse the shared types under `Assets/Scripts/Enemies/AircraftBaseClasses/` instead of duplicating state / Spine / horizontal-flight glue:

- **`IAircraftStateMirror_V2<TState>`** / **`IAircraftStateChangedSource_V2<TState>`**: model ↔ state machine ↔ view contracts.
- **`AircraftStateMachineBase_V2<TState, TModel>`**: sticky terminal state, `OnStateChanged`, mirror to model.
- **`AircraftMotionModelBase_V2`**: shared horizontal-pass fields (bomb drone, bomb plane); thin state-only models use the mirror interface with a serialized backing field.
- **`AircraftDualClipSpineViewBase_V2<TState>`**: fly loop + optional one-shot drop clip (bomb drone, bomb plane); **`AircraftSingleClipSpineViewBase_V2<TState>`**: one loop clip (kamikaze, helicopter).
- **`AircraftSpineEventForwarderBase_V2`**: raw Spine `Event` subscription; **`AircraftFlyStartedSpineEventForwarderBase_V2<TController>`**: optional `flyStartedEventName` → `DeployStarted` (kamikaze, helicopter).
- **`AircraftHorizontalFlightControllerBase_V2`**: orthographic camera bounds + pool despawn helpers (bomb drone, bomb plane controllers).
- **`AircraftHealthCompositionRootBase_V2`**: resolve `AircraftHealth_V2`, subscribe `OnDestroyed` (bomb drone, kamikaze, helicopter). **`Bombplane_V2`** stays the bomb-plane composition root (serialized tuning on root); its Model / StateMachine / View / Controller / Spine forwarder still sit on those bases.

When renaming a **serialized** `currentState` field to a private backing field, add **`[FormerlySerializedAs("currentState")]`** so existing prefabs keep values.

## Before changing any V2 system

1. **Identify the owning layer:** Model, Controller, StateMachine, View, WeaponSystem, DamageReceiver, DeathHandler (or the closest existing pattern). Do not assign new responsibility to the wrong layer.
2. **Do not place gameplay logic in View.** View is presentation and VFX; gameplay decisions stay in Controller / Model / state.
3. **Do not place rendering or VFX logic in Model.** Keep Models oriented around data and rules, not drawing.
4. **Prefer events** (or existing project indirection) over new tight coupling or ad-hoc direct cross-system calls.
5. **Spine:** forward animation events through the project's established path; do not embed business rules in raw Spine callbacks.
6. **State:** keep state-machine transitions explicit; avoid new hidden global state for feature work unless there is a clear, documented reason.
7. **Weapons and hits:** reuse existing separation (e.g. projectile vs hitscan, weapon composition); do not duplicate hit resolution.
8. **Telemetry:** add or update telemetry for new gameplay-critical behavior when player-visible or balance-relevant outcomes change.
9. **Integration tests:** add or update automated wave / integration coverage when weapons, enemies, waves, or core combat flow change.
10. **Serialization:** new `[SerializeField]` fields need safe defaults; non-obvious fields get a short `//` comment per V2 style (file-level `/* */` blocks where appropriate, no `///` XML). If you rename or encapsulate a serialized field (e.g. public `currentState` → private backing), use **`[FormerlySerializedAs("oldName")]`** so prefabs and scenes do not lose data.
