# Meta Quest 3 USB-C Wired Fast Start (OpenXR + Passthrough)

This is the **lowest-friction** path to get this project running quickly on Quest 3:
- USB-C cable
- Unity **Build And Run**
- OpenXR + Meta passthrough features

Estimated first-time setup: ~20–40 minutes.  
After setup, each iteration is usually just `Build And Run`.

---

## 0) What this guide optimizes for
1. Fastest successful run on device
2. Minimal moving parts (no SteamVR / Virtual Desktop in deploy path)
3. OpenXR-only runtime

---

## 1) One-time prerequisites
1. Use a **USB-C data cable** (not charge-only).
2. Install Unity Android modules for `2022.3.62f3`:
   - Android Build Support
   - Android SDK & NDK Tools
   - OpenJDK
3. Enable Developer Mode on Quest 3:
   - Meta Horizon phone app -> Devices -> Quest 3 -> Developer Mode -> ON.

---

## 2) Connect headset and verify ADB
1. Plug Quest 3 into Mac via USB-C.
2. Put headset on and accept:
   - **Allow USB debugging** (check “Always allow”)
   - File access prompt (optional)
3. Verify in terminal:

```bash
ADB="/Applications/Unity/Hub/Editor/2022.3.62f3/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
$ADB devices
```

Expected: one Quest serial with status `device`.

If not visible:

```bash
$ADB kill-server
$ADB start-server
$ADB devices
```

---

## 3) Switch project to Android
1. Unity -> `File -> Build Settings`.
2. Select `Android`.
3. Click `Switch Platform`.

---

## 4) Install XR packages (OpenXR path)
Unity -> `Window -> Package Manager`:
1. Install `XR Plug-in Management` (`com.unity.xr.management`)
2. Install `OpenXR Plugin` (`com.unity.xr.openxr`)
3. Install `Unity Meta OpenXR` (`com.unity.xr.meta-openxr`) for passthrough support

If `Unity Meta OpenXR` does not appear in this editor, update editor to a compatible LTS and reopen project.

---

## 5) Android Player settings (required for Quest 3)
Unity -> `Edit -> Project Settings -> Player -> Android`:
1. `Package Name`: set unique id (example: `com.yourname.semanticgpt`)
2. `Scripting Backend`: `IL2CPP`
3. `Target Architectures`: `ARM64` only
4. `Minimum API Level`: API 29 or newer
5. `Target API Level`: Automatic (highest installed)

---

## 6) OpenXR configuration (Android)
Unity -> `Edit -> Project Settings -> XR Plug-in Management`:
1. Android tab -> enable `OpenXR`
2. OpenXR features:
   - Enable Meta Quest/Meta OpenXR feature group
   - Enable controller interaction profile(s)
   - Enable passthrough-related Meta OpenXR feature(s)
   - Hand tracking only if needed

---

## 7) Scene and build sanity checks
1. `Assets/Scenes/SampleScene.unity` should be in Build Settings scene list.
2. Confirm visualization appears in editor Play mode.
3. For correct framing in editor tests: Game tab scale = `1x`.

---

## 8) Fastest deploy: Build And Run (wired)
1. Keep Quest connected via USB-C.
2. Unity -> `File -> Build Settings`.
3. Confirm Android + Run Device shows Quest.
4. Click `Build And Run`.

Unity builds, installs, and launches app automatically.

---

## 9) First launch checks in headset
1. App opens in standalone mode.
2. Head tracking works.
3. Visualization appears.
4. Passthrough appears where expected.

---

## 10) Daily frictionless iteration loop
1. Make changes.
2. Click `Build And Run`.
3. Repeat.

No SteamVR / Virtual Desktop needed for deploy and passthrough validation.

---

## Quick troubleshooting (only what blocks launch)

### Quest not listed in Unity Run Device
1. Re-seat USB cable.
2. Re-accept USB debugging prompt in headset.
3. Run `adb devices` and ensure state is `device`.

### `unauthorized` in `adb devices`
1. In Quest Developer settings, revoke USB debugging authorizations.
2. Replug cable and accept prompt again.

### Build succeeds but app crashes / fails quickly
1. Re-check `IL2CPP + ARM64`.
2. Confirm OpenXR enabled for Android.
3. Confirm Meta OpenXR package/features are enabled.

### Passthrough not visible
1. Confirm Meta OpenXR passthrough feature is enabled.
2. Confirm app is running on Quest standalone (not PCVR stream).
3. Check logs:

```bash
ADB="/Applications/Unity/Hub/Editor/2022.3.62f3/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
$ADB logcat | rg -i "openxr|xr|passthrough|unity|exception"
```

---

## Optional: keep wireless as backup only
If USB disconnects are frequent, you can still use wireless ADB as backup for install.  
But for fastest first success and least setup complexity, stay wired.
