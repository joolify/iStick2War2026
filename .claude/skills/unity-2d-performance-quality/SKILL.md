---
name: unity-2d-performance-quality
description: >-
  Targets frame time, memory, and visual quality for Unity 2D: batching, overdraw,
  animator cost, physics step tuning, mobile constraints, and profiling workflow.
  Use when optimizing 2D Unity builds, fixing spikes, reducing APK/IPA size,
  improving battery on mobile, or when the user mentions Profiler, overdraw,
  GC spikes, or 2D performance.
---

# Unity 2D: performance and quality

Match **target platform** (PC vs mobile vs console) before recommending defaults.

## Measurement first

- **Profiler (CPU + GPU):** Identify whether cost is scripts, physics, rendering, animation, or GC.
- **Frame Debugger / URP debug:** Confirm batch breaks, dynamic batching, Sprite Atlas usage.
- **Memory Profiler:** Textures, atlases, duplicate meshes, AudioClip load type.

## Rendering (2D)

- Reduce **transparent** fullscreen layers; prefer opaque where art allows.
- **Sprite Atlas** boundaries: fewer materials → fewer batches; avoid atlas churn (frequent runtime changes).
- **URP 2D Renderer:** Know project’s **Light Blend Styles** count; each lit layer adds cost.
- **Post-processing:** Mobile-friendly toggles; bloom and depth-of-field are expensive.

## Scripts and GC

- Avoid per-frame **allocations** in hot paths (LINQ, string concat in `Update`, boxing).
- Cache **WaitForSeconds**, component lookups, and **Physics2D** query results where sensible.
- Prefer **structs** and object pools for frequent spawns (bullets, particles as pooled objects).

## Physics 2D

- Lower **Default Contact Offset** only with care; can cause tunneling.
- Reduce **solver iterations** only after profiling shows headroom; can increase jitter.
- Fewer active **Dynamic** bodies and smaller **contact counts** help most.

## Animation

- Limit layers and blend tree complexity on crowds.
- **Cull** off-screen animators if gameplay allows (disable Animator/SpriteRenderer).

## Load times and builds

- **Addressables** or streaming for large content if project uses them.
- Audio: **Streaming** vs **Compressed In Memory** tradeoffs on mobile.

## Quality gates (lightweight)

- Establish budget: e.g. ms/frame for scripts, physics, render on min-spec device.
- After changes: compare **median and worst frame** in a recorded scene, not editor-only.
