# Handoff: vrarAVMotion, session of 2026-12-14 (afternoon/evening, Windows lab PC)

*Use this to write the `projects/human-vrar/log.md` entry in the TEBA prompt library
(`Motion_Project/claude-prompt-library`) and to continue the work. It follows the earlier handoff from
2026-12-14 morning (Mac), which covered the repo's design and verification. TEBA was not reachable in this
chat either, so no log entry has been written for this work or the earlier one yet.*

## Ground rules from the user (unchanged)
- **Git authorship:** every commit is authored by the user (Adam Tiesman, adam.j.tiesman@vanderbilt.edu).
  Never put Claude's name, "Co-Authored-By", session links or any mention of Claude in commits, commit
  messages or anything that appears on GitHub.
- Ask clarifying questions before answering. Before any large task, restate it and get confirmation.
- Figures: publication quality, with the styling code included.
- Project instructions: read the TEBA prompt library (`_shared/thesis-context.md`,
  `_shared/computers-and-paths.md`, `projects/human-rig-coding/instructions.md`, latest
  `projects/human-vrar/log.md`) before starting.

## Project in one paragraph
`vrarAVMotion` (github.com/tiesmaaj/vrarAVMotion, private) is a Unity / OpenXR port of the user's left/right
auditory, visual and audiovisual motion-direction task (Tiesman et al., 2026, *Scientific Reports*) for the
Meta Quest Pro, using the headset's built-in stereo speakers. Every experimental variable is set in a JSON
experiment file read at start-up. Code lives in `Assets/AVMotionVR/` (`Core/` plain C#, `Unity/` runtime,
`Editor/` menu tools). Full docs: `Assets/AVMotionVR/README_AVMotionVR.md`.

## What happened in this session
1. **Push confirmed.** The repo was cloned from GitHub onto the Windows lab PC at
   `C:\Users\tiesmaaj\Documents\GitHub\vrarAVMotion`, so the user's earlier first push succeeded.
2. **Unity version changed to 2022.3.62f3** (the latest 2022.3 LTS available in Unity Hub; 2022.3.47f1 was not
   offered). `ProjectSettings/ProjectVersion.txt` now says 2022.3.62f3. Unity 6 (6000.4.2f1 installed, 6.7 asked
   about) was deliberately **not** used: the code targets 2022.3 APIs (separate TMP package, legacy input,
   `BuildTargetGroup` PlayerSettings calls). Any move to Unity 6 should come after the native build works and
   be done on a separate branch.
3. **First open in Unity succeeded with no compile errors.** Unity generated `.meta` files, ProjectSettings and
   `Library/`. The user ran **AVMotion → Configure Project for Quest** (TMP essentials imported, Android target,
   XR packages), built the scene with **AVMotion → Build Task Scene** and saved it as
   `Assets/Scenes/AVMotionTask.unity`.
4. **Editor test worked.** Early confusion: pressing Play on the empty default scene did nothing (the scene had
   not been built yet). Resolved once the scene was built.
5. **Headset test over Meta Horizon Link worked.** The user followed the Link route (Unity Play mode streamed to
   the headset): Link app installed, PC-tab OpenXR enabled. Troubleshooting suggestions given when nothing
   appeared at first: Link app *Unknown Sources* on, Link set as active OpenXR runtime, *Play Mode OpenXR
   Runtime* = Oculus, *Run In Background* fix. The user did not report which of these fixed it.
   The colleague's suggestion to install the **Meta XR Core SDK** was **not** followed (not needed; its Project
   Setup Tool could push the project toward a conflicting XR setup). Revisit only if needed for eye tracking.
6. **Full session completed** with `02_Interleaved_ConstantStimuli` (participant 000, session 1, run started
   2026-12-14 17:36:42) over Link. From the data files:
   - 444 trials: 48 practice (practice repeated once: 50% on attempt 1, 96% on attempt 2; criterion 80%) +
     396 main (148 each of A, V, AV including 12 noise trials per modality); 432 responses, 12 timeouts.
   - Main-block accuracy 0.794.
   - Duration: ~23.4 min from first screen to end (practice ~2.7 min, main block ~20.4 min including 4 breaks);
     median ~2.9 s from one trial start to the next.
   - `refresh_hz` = 72 (Link default), `frames_skipped` = 0 on every trial.
   - **Not usable for timing claims:** Link streams compressed video and may route audio through the PC.
   - Data (Editor/Link runs, Windows):
     `C:\Users\tiesmaaj\AppData\LocalLow\WallaceLab\AVMotionVR\AVMotionData\`. Earlier short test runs (CRT
     replication P001, interleaved P000 at 13:20) are also there, including one empty CRT file from an aborted
     start.
7. **Code change:** `Assets/AVMotionVR/Unity/AVMotionSession.cs` now makes the interleaved file the default:
   - `editorConfigFile` default changed from `01_CRT_Replication.json` to `02_Interleaved_ConstantStimuli.json`.
   - The in-headset setup menu now starts on the file named by `editorConfigFile` (falls back to the first file).
   - **The user must also change the *Editor Config File* field on the AVMotionSession object in the saved
     scene** (the scene stores its own value) and save the scene. Not confirmed yet.
8. **Root `README.md` rewritten** (the detailed `README_AVMotionVR.md` left unchanged by the user's choice):
   install and modules, first-time setup, Editor test, Link test (with "not for data" warning), native build
   steps, experiment-file table (interleaved = default, ~22–24 min), storage paths for headset/Windows/Mac, data
   safety warnings, troubleshooting table, status as of 2026-12-14.
9. **Not committed yet (as far as this chat knows):** the code change, the README, the generated
   ProjectSettings/Packages/`.meta` files, `Assets/Scenes/`, `Assets/TextMesh Pro/`. Suggested:
   `git add -A`, `git commit -m "Unity setup files, task scene, interleaved default config, updated README"`,
   `git push`, as the user.

## Facts worth knowing about the code (learned this session)
- Experiment files are read from `<persistentDataPath>/AVMotionConfigs/`; data go to
  `<persistentDataPath>/AVMotionData/`. Headset: `/sdcard/Android/data/com.wallacelab.avmotionvr/files/...`.
- On launch the app writes the four presets **generated from `Core/Presets.cs`**, only if missing. The JSON
  files in `Assets/AVMotionVR/ExampleConfigs/` are reference copies and are **never read by the app**, so the
  two can drift apart. Offered (not done): make the app copy the repo's ExampleConfigs instead.
- `02_Interleaved_ConstantStimuli` preset: practice (A/V/AV at 0.5/0.8 coherence, 2 per condition, criterion
  0.8, up to 3 repeats) + main block (5 log-spaced coherences 0.03–0.48, matched AV pairing, 12 trials per
  condition per direction, 12 noise trials per modality, `balancedTransitions` on direction, `breakEvery` 90).
- Uninstalling the app deletes all data on the headset; rebuilding over an installed copy keeps it.
- File names are `avmotionVR_P###_S#_<config>_<timestamp>` with no site or headset ID.

## Open items / next steps
1. Confirm the commit and push (above), and that the scene's *Editor Config File* was updated.
2. **Native Quest build** (developer account and developer mode, ADB driver if needed, Android-tab XR settings:
   OpenXR + Meta Quest feature group, Single Pass Instanced, Touch profile, 90 Hz, foveation/SpaceWarp off,
   Build And Run). Check `refresh_hz` ≈ 90 and `frames_skipped` = 0. If the app installs but will not launch,
   that is unexpected on 2022.3 (GameActivity is a Unity 6 issue); check logcat.
3. Calibration (README §5 of the detailed docs): luminance, SPL at the ear with system volume fixed, A–V offset
   with photodiode + microphone (~50 trials) to set `timing.avOffsetCalibrationMs`, eye-tracking input if used.
4. **Multi-site data handling, proposed and awaiting the user's answers:**
   - Add a site/headset ID (from a per-headset `site.json`, or entered in the setup menu?) to file names and
     `_session.json`.
   - A pull script (`.bat` and `.sh`) that `adb pull`s to TEBA `behavior_data` (folder layout to be decided)
     and verifies before anything is removed from the headset.
   - How participant numbers are assigned across consortium sites.
5. Still open from the morning call with the lab manager and software engineer: who keeps the Unity + headset
   dev setup, whether photodiode/oscilloscope equipment is available, whether the repo moves to a lab GitHub
   org for consortium sites.
6. Later: EEG with the headset (Quest Pro rear cradle sits over O1/Oz/O2; plan the cap fit). Possible Unity 6
   migration on a branch.

## Suggested log entry (for `projects/human-vrar/log.md`)
> **2026-12-14 — vrarAVMotion first run (Windows lab PC).** Cloned repo, opened in Unity 2022.3.62f3 (no
> compile errors), configured for Quest, built and saved `Assets/Scenes/AVMotionTask.unity`. Ran a full
> `02_Interleaved_ConstantStimuli` session in the headset over Meta Horizon Link: 444 trials, ~23 min,
> main-block accuracy 0.79, 72 Hz, 0 skipped frames (Link timing not valid for data). Made the interleaved
> file the default (`AVMotionSession.cs`; also update the scene's Editor Config File) and rewrote the root
> README. Decided: stay on 2022.3 until the native build works; skip the Meta XR Core SDK. Next: commit as
> Adam, native Quest build (90 Hz, 0 skipped frames), A–V calibration, decide site-ID / data-pull approach
> for consortium sites.
