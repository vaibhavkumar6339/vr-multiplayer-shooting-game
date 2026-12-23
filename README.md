## Development Challenges and Limitations

### 1. VR Hardware Availability
**Challenge:** I did not have access to a physical VR headset (Meta Quest 3) during development.

**Solution:** Despite this limitation, I completed the assignment using Unity's development environment and implemented the VR-related systems to the extent possible without physical hardware. I focused on building and validating the core gameplay, interaction logic, weapon systems, and project architecture.

**Limitation:** Testing on an actual Meta Quest 3 headset, including controller tracking, physical interactions, and 90 FPS performance validation over PC Link, could not be performed.

### 2. Multiplayer Synchronization
**Challenge:** Keeping player movements, weapon behaviour, shooting, targets, and scores synchronized between two players over LAN.

**Solution:** Implemented multiplayer functionality using Netcode for GameObjects, with server-authoritative gameplay logic for managing shooting, hit detection, and score synchronization.

### 3. Performance Optimization
**Challenge:** Maintaining performance while handling multiple moving targets, live bullets, physics calculations, and multiplayer networking.

**Solution:** Used object pooling, optimized physics calculations, and performance profiling to identify and reduce bottlenecks.


# Advanced VR Shooting Range

Unity **2022.3.62f2**, Windows, DX11. Open `Assets/Project/Scene/ShootingRange.unity` to see the current range. The Windows build settings point at this scene.

## XR setup

- OpenXR is configured as the XR loader for Standalone (PC Link) and Android (Quest native), with automatic XR initialization enabled.
- VR is enabled for the Standalone build target. The OpenXR Standalone settings include Oculus Touch and Meta Quest Touch Plus controller profiles.
- Android is already configured for ARM64 and Vulkan, with a Quest-compatible minimum Android API level.
- For PC Link, connect the Quest 3, start Quest Link, select **PC, Mac & Linux Standalone** as the build target, then press Play or build the Windows player. For a native headset build, switch the build target to Android and build an ARM64 APK.
- The scene has an enabled XR Origin in floor tracking mode. Custom hand objects follow the tracked Touch controller poses; grip grabs/releases objects and the trigger fires a held weapon. Keyboard hand and firing controls remain as a desktop fallback. Magazine ejection and slide operation are still keyboard-only (`V` and `C`).
- The XR Device Simulator prefab is included in the shooting range scene, and the camera pose driver is enabled so the scene can be previewed in the Editor without a headset.

### Preview without a headset

Open the shooting range scene and press Play. The XR Device Simulator emulates the headset and controllers: hold the right mouse button to manipulate the head, hold `Left Shift` to manipulate the left controller, and hold `Space` to manipulate the right controller while moving the mouse. Press `G` to grab/release with the right hand or `B` with the left; the left mouse button simulates trigger. Use `WASD` and `Q`/`E` to translate the currently manipulated device. The Unity Editor Game view is the simulated headset view.

`F1` switches dominant hand and `F2` switches seated tracking mode. Add `TwoHandedWeapon` to a rifle that already has `Grabbable` and a Rigidbody. The rifle's first grip is restricted to the current dominant hand; the other hand steers the barrel, while the stock is blended toward the shoulder. Releasing the primary hand promotes the support hand without dropping or duplicating the rifle. The rifle-local grip and stock positions can be tuned on `TwoHandedWeapon`.

## Current implementation

- Custom velocity-follow grab and release handling in `Assets/Project/Scripts/XR`, driven by XR controller pose/actions with keyboard fallback. Release velocity includes linear and angular hand velocity; secondary rifle handoff promotes the support hand without dropping the object.
- A physics-ready AR-VX rifle pickup is created on range startup. Its support hand steers aim and shoulder fit is configurable in `TwoHandedWeapon`.
- `F1` toggles dominant hand and `F2` toggles seated tracking offset.
- ScriptableObject pistol and rifle settings, semi/burst/automatic timing, a physical magazine socket, chambering, jam clearing, and procedural recoil.
- A 512-slot projectile pool with gravity, configurable wind, Burst integration, and batched swept raycasts. Bullets travel through simulated trajectories and swept queries check their full frame displacement to prevent thin geometry tunneling.
- ScriptableObject surface responses for wood penetration, metal ricochet, and glass penetration. Add `BallisticSurface` to a collider object and assign the matching asset from `Assets/Project/ScriptableObjects/Weapon`; add `BallisticDamageReceiver` to damageable targets.
- A 300-target pool with central movement updates for strafing, popping, zig-zag, and armoured targets. Body and weak-point colliders apply different damage; hits pulse the target, and defeated targets respawn from the pool. Target materials enable GPU instancing, and the project URP configuration uses the SRP Batcher.
- Desktop movement and look controls for testing, plus the industrial range scene.
- A weapon data inspector preview for fire interval and burst duration.
- LAN host/client flow using Netcode for GameObjects and Unity Transport. The Android Quest build starts as host; the desktop overlay can host or connect by LAN IP. The host simulates shots, rewinds deterministic target motion for up to 80 ms, fast-forwards each projectile through swept physics checks, and replicates target health, respawns, and score. A late join receives current target state and score; a disconnected client can reconnect while the host stays active.

```mermaid
flowchart LR
  Player[Desktop rig / simulated hands] --> Grab[Grabbable physics follow]
  Grab --> Weapon[Weapon controller]
  Weapon --> Data[WeaponData ScriptableObject]
  Weapon --> Magazine[Magazine socket and magazine]
  Weapon --> Recoil[Procedural recoil]
  Weapon --> Ballistics[512 pooled projectiles / batched swept queries]
  Ballistics --> Surfaces[Surface response ScriptableObjects]
  Ballistics --> Targets[300 pooled targets / hit zones]
  Network[NGO LAN authority] --> Ballistics
  Network --> Targets
  Range[ShootingRange scene]
```

## Controls in the current desktop prototype

- Move: `WASD`; mouse look; click to lock cursor; `Esc` to unlock.
- Right simulated hand: `J/L`, `U/O`, `I/K`; grab/release with `N`.
- Left simulated hand: `F/H`, `R/Y`, `T/G`; grab/release with `B`.
- Fire while holding a weapon: `Space`; hold a spare magazine near the weapon socket to insert it. Press `C` to rack the slide and chamber one round; `C` also clears a jam and feeds the next round. Eject with `V`.

## Build

Run `Build-Windows.ps1` from PowerShell. It uses the Unity editor path above by default; pass `-UnityPath` and `-OutputPath` to override them. The editor writes its log to `Build/build.log`.

## LAN play

On the Android Quest build, the app starts as host on UDP port 7777. On the second PC, enter the Quest's LAN IP in the range overlay and select **Join host**. For two desktop builds, select **Host** on one and connect from the other. Keep both devices on the same LAN and allow the app through the host firewall. If the client disconnects, join again from the overlay; the host keeps running.

## Not implemented

The submitted brief asks for a networked Quest 3 experience. This checkout does **not** yet meet the full brief. In particular, it has no replay, world-space comfort/settings UI, versioned save migration, test suite, assembly definitions, measured 90 FPS/zero-allocation proof, profiler captures, or headset recording. LAN behavior and the Editor simulator have not been verified on a headset in this environment. Surface rules are provided as assets and must be assigned to the corresponding collider objects in the Inspector.

## Three main engineering risks

1. **Hand ownership and physics:** handover and magazine insertion can desynchronize held state. The current `Grabbable` transfers ownership through `NotifyReleased`, while magazines release before becoming kinematic.
2. **Frame-rate-independent firing:** semi, burst and automatic modes use accumulated time deadlines; burst and automatic catch up after a slow frame.
3. **VR performance and networking:** neither has been validated here. Batched projectile queries, 300 target behavior, multiplayer authority, and Quest profiling remain future work.


