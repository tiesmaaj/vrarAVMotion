# vrarAVMotion

Auditory, visual and audiovisual left/right motion-direction discrimination task for **Meta Quest Pro**
(Unity 2022.3 LTS, OpenXR). Adapted from the CRT version in Tiesman et al. (2026, *Scientific Reports*):
a random-dot kinematogram and a four-component stereo auditory motion stimulus. Every experimental
variable is set in a JSON experiment file read at start-up, so designs change without rebuilding.

**Full documentation:** [`Assets/AVMotionVR/README_AVMotionVR.md`](Assets/AVMotionVR/README_AVMotionVR.md)
(every experiment-file parameter, stimulus design notes, calibration checklist, EEG, output columns).

---

## 1. Install (once per computer)

1. **Unity Hub → Installs → Install Editor → Unity 2022.3.62f3** (the version pinned in
   `ProjectSettings/ProjectVersion.txt`). Stay on 2022.3; Unity 6 has not been tested with this project.
2. Modules to tick:
   - **Android Build Support**, including **OpenJDK** and **Android SDK & NDK Tools** (required for the Quest)
   - Microsoft Visual Studio Community (optional, if you have no code editor)
   - Nothing else is needed (no Windows/Mac/iOS/WebGL modules).
3. **Unity Hub → Projects → Add → Add project from disk** → select the repo folder (the one containing `Assets/`).
   Open it. The first import takes several minutes.

## 2. First-time project setup

Skip this section if `ProjectSettings/`, the `.meta` files and `Assets/Scenes/AVMotionTask.unity` are
already committed.

1. Menu **AVMotion → Configure Project for Quest → Configure**. This switches the build target to Android
   (IL2CPP, ARM64, API 29+, Linear), sets audio to 48 kHz / Best latency, installs XR Plugin Management +
   OpenXR, and imports TextMeshPro (click **Import** in the TMP window).
2. **Edit → Project Settings → Player → Other Settings → Active Input Handling = Both.**
   The Editor keyboard controls need the old input manager.
3. **Project Settings → XR Plug-in Management**:
   - **Android tab:** tick **OpenXR** and the **Meta Quest** feature group. Under *OpenXR (Android)*:
     Render Mode **Single Pass Instanced**, add **Oculus Touch Controller Profile**; in the Meta Quest
     feature settings set **90 Hz** and turn foveated rendering and SpaceWarp **off**.
   - **PC tab** (only for testing over Link, §4): tick **OpenXR**, add **Oculus Touch Controller Profile**,
     set *Play Mode OpenXR Runtime* = **Oculus OpenXR**.
   - Click **Fix All** on any ⚠ warning (e.g. *Run In Background*).
4. **File → New Scene → Basic (Built-in)** → menu **AVMotion → Build Task Scene** →
   **File → Save As** `Assets/Scenes/AVMotionTask.unity` (create the `Scenes` folder) →
   **File → Build Settings → Add Open Scenes**.
5. Commit `ProjectSettings/`, `Packages/`, `Assets/Scenes/`, `Assets/TextMesh Pro/` and all `.meta`
   files so later clones skip this section.

## 3. Test in the Unity Editor (no headset)

Select **AVMotionSession** in the Hierarchy. In the Inspector, tick **Skip Setup Menu In Editor** to start
straight away with **Editor Config File** (default `02_Interleaved_ConstantStimuli.json`), or leave it
unticked to go through the setup menu. Press **Play** and click in the Game view.

Keyboard: **← / →** respond, **Space** continue, **↑ / ↓** menus.
`frames_skipped` > 0 is normal on a desktop monitor.

## 4. Test in the headset over Link (quick look, not for data)

Unity runs on the PC and streams to the headset. Needs a PC with a dedicated NVIDIA/AMD graphics card and
a data-capable USB-C cable (USB 3).

1. Install the **Meta Horizon Link** app on the PC, sign in, add the Quest Pro.
2. In the Link app: **Settings → General → Unknown Sources = on**, and
   **OpenXR Runtime → Set Meta Horizon Link as active**.
3. Plug in the headset → in the headset, **Quick Settings → Link** → wait for the Link home space.
4. Make sure the **PC tab** XR settings from §2.3 are set, then press **Play** in Unity.
5. If sound comes from the PC speakers, set Windows sound output to the Oculus Virtual Audio Device.

> **Do not use Link sessions for data.** The stream is compressed, adds latency, and runs at 72 Hz;
> timing and A–V synchrony are only meaningful in a native build (§5).

## 5. Build and run on the headset (native)

1. **Developer mode (once):** create an organization at developers.meta.com with the headset's Meta
   account, then in the **Meta Horizon phone app → Devices → Quest Pro → Headset Settings →
   Developer Mode = on**. Restart the headset.
2. Plug in the headset, put it on, accept **Allow USB debugging** (tick *Always allow*).
3. **File → Build Settings**: platform **Android**, `Scenes/AVMotionTask` ticked, **Run Device** → Refresh →
   select the Quest Pro. If it is not listed, install the **Meta Quest ADB driver** (developers.meta.com).
4. **Build And Run**, saving the APK to `Builds/` (git-ignored). The first IL2CPP build takes 10–20+ min.
5. To relaunch later: headset **Library → Unknown Sources → AVMotionVR**.
6. Check that the trial CSV reports `refresh_hz` ≈ 90 and `frames_skipped` = 0.

In the headset: thumbstick + A/X to choose **experiment file → participant → session**; participants use
the **left / right triggers** to respond and **A/X** to continue.

## 6. Experiment files

The app reads experiment files from `AVMotionConfigs/` (paths in §7) and lists every `.json` there in the
setup menu. On launch it (re)writes the four presets if they are missing; these are generated from
`Assets/AVMotionVR/Core/Presets.cs`.

| File | Design |
|---|---|
| `01_CRT_Replication.json` | Paper design: A and V weighted staircases, then cued AV blocks |
| `02_Interleaved_ConstantStimuli.json` | **Default.** Practice + one interleaved A/V/AV constant-stimulus block (396 trials, balanced transitions for serial dependence, break every 90 trials). **~22–24 min** |
| `03_QUEST_then_ThresholdMatchedAV.json` | QUEST thresholds, then threshold-matched AV |
| `04_AV_SOA_TemporalBinding.json` | AV stimulus-onset-asynchrony factor |

`Assets/AVMotionVR/ExampleConfigs/` holds copies of these for reference and version control; **the app
does not read them**. To make a new design:

1. Copy a file in `AVMotionConfigs/`, rename it (e.g. `05_MyPilot.json`), and edit it
   (parameter reference in the full documentation).
2. Editor: set **Editor Config File** to the new name and press Play. The validator lists any errors
   before the first trial.
3. Headset: `adb push 05_MyPilot.json /sdcard/Android/data/com.wallacelab.avmotionvr/files/AVMotionConfigs/`
   (no rebuild needed).
4. Save a copy in `ExampleConfigs/` and commit it.

## 7. Where files are stored

Paths come from Unity's `persistentDataPath` on whichever device **runs** the task (not the one that built it).

| Running on | Experiment files | Data |
|---|---|---|
| Quest headset | `/sdcard/Android/data/com.wallacelab.avmotionvr/files/AVMotionConfigs/` | `.../files/AVMotionData/` |
| Editor / Link, Windows | `%USERPROFILE%\AppData\LocalLow\WallaceLab\AVMotionVR\AVMotionConfigs\` | `...\AVMotionVR\AVMotionData\` |
| Editor / Link, macOS | `~/Library/Application Support/WallaceLab/AVMotionVR/AVMotionConfigs/` | `.../AVMotionVR/AVMotionData/` |

Each session writes `avmotionVR_P###_S#_<config>_<yyyyMMdd_HHmmss>` + `.csv` (one row per trial),
`_events.csv`, `_thresholds.csv`, `_session.json` (device, Unity version, seed) and `_config.json` (the exact
experiment file used), plus `progress_P###_S#.json` for resuming. Files are never overwritten.

```
adb pull /sdcard/Android/data/com.wallacelab.avmotionvr/files/AVMotionData ./AVMotionData
```
(`adb` is in the Unity install under `Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\`.)

> **Pull data after every session.** Uninstalling the app (or a factory reset) deletes the whole
> `Android/data/com.wallacelab.avmotionvr/` folder. Rebuilding over an installed copy keeps it.
> File names do not yet include a site or headset ID; keep participant numbers unique across sites.

## 8. Troubleshooting

| Problem | Fix |
|---|---|
| Pressing Play does nothing | The open scene is empty: open `Assets/Scenes/AVMotionTask.unity` or run §2.4 |
| No **AVMotion** menu | Scripts did not compile: check the Console (Window → General → Console) |
| Keyboard does nothing in Play mode | Active Input Handling = Both; click in the Game view |
| Nothing appears in the headset over Link | Link app *Unknown Sources* on; Link set as OpenXR runtime; PC-tab OpenXR ticked with *Play Mode OpenXR Runtime* = Oculus; headset already in Link before pressing Play |
| Quest not in Run Device | Developer mode on, USB debugging accepted, Meta Quest ADB driver installed, data-capable cable |
| Changed `editorConfigFile` in code but the old file still runs | The scene stores its own value: change it in the AVMotionSession Inspector and save the scene |

## Status

- `Core/` (stimuli, trial generation, staircases/QUEST, ordering) passed dry-run tests outside Unity
  (results in the full documentation).
- **2026-12-14:** compiles in Unity 2022.3.62f3; full `02_Interleaved_ConstantStimuli` session run in the
  Editor over Link (444 trials, ~23 min, 72 Hz, 0 skipped frames).
- **Not yet verified:** native Quest build (90 Hz, `frames_skipped` = 0), A–V synchrony (photodiode +
  microphone), sound level at the ear, eye-tracking input. Run the calibration checklist in the full
  documentation before collecting data.
