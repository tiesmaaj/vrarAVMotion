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
straight away with **Editor Config File** (default `01_Motion_Interleaved_ConstantStimuli.json`), or leave it
unticked to go through the setup menu. With the menu skipped, **Editor Site** (V, Y, I or C) and **Editor Group**
set the group ID used in the file names. Press **Play** and click in the Game view.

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

In the headset: thumbstick + A/X to choose **experiment file → site → group → participant → session**;
participants use the **left / right triggers** to respond and **A/X** to continue. Section 6 is the full
procedure for running a participant.

## 6. Running a session

Use a native build (§5) for data. The steps are the same for every experiment file.

**Site and group.** Every data file name starts with a group ID: the site letter
(**V** = Vanderbilt, **Y** = Yale, **I** = IIT, **C** = CHUV) plus a group number from 01 to 99, e.g. `V01`.
Use the group number the study coordinator gives you, and change it only when you are told the task
version has changed. The headset remembers the last site and group; confirm them at the start of every
session. Participant numbers only need to be unique within a group ID.

**Before the participant arrives (~10 min)**
1. Charge the headset (≥ 50%) and clean the face pad and lenses.
2. Set the system volume to the level fixed for your site during calibration (full documentation §5) and
   note it.
3. Turn on Do Not Disturb (Quick Settings) and set a stationary (seated) boundary.
4. If data from earlier sessions are still on the headset, pull them off first (§8).
5. Launch **Library → Unknown Sources → AVMotionVR**.

**Fit the headset (~5 min)**
6. Seat the participant. Ask them to keep their head still and their eyes on the red fixation cross
   throughout; head movement is logged.
7. Tighten the rear dial and adjust the lens spacing until the cross looks sharp. Hand over both controllers.
8. Explain the controls: **left trigger** = left, **right trigger** = right, **A or X** = continue past
   instruction and break screens.

**Start the session** (the experimenter uses the controller, or watches the cast view)
9. In the setup menu, choose the experiment file, confirm the **site** and **group**, then set the
   **participant** and **session** numbers.
10. If a resume prompt appears, that participant and session did not finish earlier. Resume only if it
    is the same person continuing; otherwise start over (the earlier files are kept).
11. Check the experimenter summary (group ID, participant, blocks, refresh rate, warnings), then hand the
    controllers back.

**During the session**
12. Practice blocks give feedback and repeat automatically if accuracy is under the criterion.
13. Main blocks have self-paced breaks; check in with the participant at each break. If they need to stop,
    quit the app; later, start again with the same group, participant and session numbers and choose
    resume.

**After the session**
14. Remove and clean the headset.
15. **Pull the data right away** (§8). Uninstalling the app deletes everything on the headset.
16. Open the trial `.csv` and check that it has the expected number of rows, `frames_skipped` is 0 and
    `head_flag` is mostly 0.
17. Log the group ID, participant, session, date, volume and any problems.

## 7. Experiment files

The app reads experiment files from `AVMotionConfigs/` (paths in §8) and lists every `.json` there in the
setup menu. On launch it (re)writes the seven presets if they are missing; these are generated from
`Assets/AVMotionVR/Core/Presets.cs`.

| File | Design |
|---|---|
| `01_Motion_Interleaved_ConstantStimuli.json` | **Default.** Motion only (the original pilot): 24-trial practice + one interleaved A/V/AV constant-stimulus block (396 trials, balanced transitions for serial dependence, 3 self-paced breaks every 99 trials). ~20 min of trials; **~30 min** with participants' breaks |
| `02_Static_PilotV0.json` | Static only (~20 min): sound check (sound alone at 9 pans, left/right of straight ahead), full pan alignment, static practice, static block |
| `03_MotionStatic_PilotV0.json` | Static + motion: pan alignment (210 trials), then motion (24-trial practice + the 01 block of 396 trials, 1.5–2.0 s window) and static (24-trial practice + 315 trials of a 100 ms dot cloud (20 dots, 14° × 2° SD) / noise burst at 0, ±2, ±5, ±10°, left or right of fixation) in counterbalanced order (odd participants static first). **~45–50 min**. Details: full documentation §3b |
| `04_MotionStatic_PilotV0_QuickTest.json` | 03 with a handful of trials per block (~3 min) to check everything runs. Not for data |
| `05_Motion_CRT_Replication.json` | Paper design: A and V weighted staircases, then cued AV blocks |
| `06_Motion_QUEST_then_ThresholdMatchedAV.json` | QUEST thresholds, then threshold-matched AV |
| `07_Motion_AV_SOA_TemporalBinding.json` | AV stimulus-onset-asynchrony factor |

`Assets/AVMotionVR/ExampleConfigs/` holds copies of these for reference and version control; **the app
does not read them**. To make a new design:

1. Copy a file in `AVMotionConfigs/`, rename it (e.g. `05_MyPilot.json`), and edit it
   (parameter reference in the full documentation).
2. Editor: set **Editor Config File** to the new name and press Play. The validator lists any errors
   before the first trial.
3. Headset: `adb push 05_MyPilot.json /sdcard/Android/data/com.wallacelab.avmotionvr/files/AVMotionConfigs/`
   (no rebuild needed).
4. Save a copy in `ExampleConfigs/` and commit it.

## 8. Where files are stored

Paths come from Unity's `persistentDataPath` on whichever device **runs** the task (not the one that built it).

| Running on | Experiment files | Data |
|---|---|---|
| Quest headset | `/sdcard/Android/data/com.wallacelab.avmotionvr/files/AVMotionConfigs/` | `.../files/AVMotionData/` |
| Editor / Link, Windows | `%USERPROFILE%\AppData\LocalLow\WallaceLab\AVMotionVR\AVMotionConfigs\` | `...\AVMotionVR\AVMotionData\` |
| Editor / Link, macOS | `~/Library/Application Support/WallaceLab/AVMotionVR/AVMotionConfigs/` | `.../AVMotionVR/AVMotionData/` |

Each session writes `avmotionVR_<group ID>_P###_S#_<experiment file>_<yyyyMMdd_HHmmss>`
(e.g. `avmotionVR_V01_P007_S1_01_Motion_Interleaved_ConstantStimuli_20261218_140509`):

| Part | Meaning |
|---|---|
| `V01` | site letter + group number |
| `P007` | participant |
| `S1` | session |
| `01_Motion_Interleaved_ConstantStimuli` | experiment file |
| `20261218_140509` | date and time the session started |

Each session's files are that name + `.csv` (one row per
trial; includes `site`, `group` and `group_id` columns), `_events.csv`, `_thresholds.csv`, `_session.json`
(device, Unity version, seed, group) and `_config.json` (the exact experiment file used), plus
`progress_<group ID>_P###_S#.json` for resuming and, for static tasks, `panmap_<group ID>_P###.json`.
Files are never overwritten. Sessions recorded before 2026-12-18 have no group ID in their names.

```
adb pull /sdcard/Android/data/com.wallacelab.avmotionvr/files/AVMotionData ./AVMotionData
```
(`adb` is in the Unity install under `Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\`.)

> **Pull data after every session.** Uninstalling the app (or a factory reset) deletes the whole
> `Android/data/com.wallacelab.avmotionvr/` folder. Rebuilding over an installed copy keeps it.

## 9. Troubleshooting

| Problem | Fix |
|---|---|
| Pressing Play does nothing | The open scene is empty: open `Assets/Scenes/AVMotionTask.unity` or run §2.4 |
| No **AVMotion** menu | Scripts did not compile: check the Console (Window → General → Console) |
| Keyboard does nothing in Play mode | Active Input Handling = Both; click in the Game view |
| Nothing appears in the headset over Link | Link app *Unknown Sources* on; Link set as OpenXR runtime; PC-tab OpenXR ticked with *Play Mode OpenXR Runtime* = Oculus; headset already in Link before pressing Play |
| Quest not in Run Device | Developer mode on, USB debugging accepted, Meta Quest ADB driver installed, data-capable cable |
| Data files have the wrong site or group | The headset remembers the last site and group: confirm them in the setup menu every session. Rename the files (and fix the `site`/`group` columns) before analysis |
| Changed `editorConfigFile` in code but the old file still runs | The scene stores its own value: change it in the AVMotionSession Inspector and save the scene |

## Status

- `Core/` (stimuli, trial generation, staircases/QUEST, ordering) passed dry-run tests outside Unity
  (results in the full documentation).
- **2026-12-14:** compiles in Unity 2022.3.62f3; full `02_Interleaved_ConstantStimuli` (now `01_Motion_Interleaved_ConstantStimuli`) session run in the
  Editor over Link (444 trials, ~23 min, 72 Hz, 0 skipped frames).
- **2026-12-17 (branch `pilot-v0`):** Pilot v0 built: `static` and `panAlignment` task types, per-participant
  pan map, signed `s_A` / `s_V` log columns, `report` per block, Pilot v0 presets (now 02–04). Core tests pass
  (`Tests/CoreTests`, including a regression proving the four original motion designs, now 01 and 05–07,
  give identical trial lists).
  The Unity scripts compile against stand-in Unity APIs; not yet opened in Unity or run in the headset.
- **2026-12-18:** experiment files renumbered and renamed by task (Motion / Static / MotionStatic); site +
  group ID (e.g. `V01`) chosen in the setup menu and used in every data file name. Core tests: 55 checks pass.
- **Not yet verified:** native Quest build (90 Hz, `frames_skipped` = 0), A–V synchrony (photodiode +
  microphone), sound level at the ear, eye-tracking input. Run the calibration checklist in the full
  documentation before collecting data.
