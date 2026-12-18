# AVMotionVR — configurable A / V / AV motion-direction task for Meta Quest Pro

Every experimental variable lives in a **JSON experiment file** that is read from the headset at
start-up, so you can change designs without rebuilding the app. The stimulus code is
plain C# (`Core/`) that was dry-run tested outside Unity (results at the end of this file).

```
AVMotionVR/
  Core/      RDKCore, AuditoryMotionSynth, Adaptive (staircases + QUEST), ExperimentConfig,
             TrialGeneration, ConfigValidator, Presets, PanMap  (no UnityEngine dependency)
  Unity/     AVMotionSession (runner), RDKRenderer, FixationCross, SyncPatch, AudioStimulusPlayer,
             ResponseInput, HeadGazeMonitor, InstructionDisplay, TrialLogger, EventMarkers, ConfigStore
  Editor/    AVMotionSceneBuilder  (menu: AVMotion > Build Task Scene)
  Shaders/   AVMotionDot.shader
  link.xml   keeps config types from being stripped in IL2CPP builds
```
Tests for `Core/` live outside Unity in `Tests/CoreTests/` at the repo root (`dotnet run -c Release`, §8).

---

## 1. Setup (Unity 2022.3, Built-in Render Pipeline)

1. Copy the `AVMotionVR` folder into your project's `Assets/` (already done if you cloned the vrarAVMotion repo).
   **Shortcut:** menu **AVMotion > Configure Project for Quest** does steps 3–4 and installs the XR packages;
   then only the OpenXR checkboxes in step 2 and step 5 remain.
2. **XR**: Package Manager → install *XR Plugin Management* and *OpenXR*.
   Project Settings → XR Plug-in Management → Android tab → tick **OpenXR**, then
   *OpenXR → Android*: enable the **Meta Quest** feature group, add the **Oculus Touch Controller
   Profile** (and *Eye Gaze Interaction Profile* if you will use eye tracking).
   Render Mode **Single Pass Instanced**.
3. **Build target**: File → Build Settings → Android; Texture compression ASTC; Player → Other →
   Scripting Backend IL2CPP, ARM64; Managed Stripping Level *Minimal* (link.xml covers *Low/Medium*).
4. **Audio**: Project Settings → Audio → *DSP Buffer Size* = **Best latency**, *System Sample Rate* = 48000,
   *Spatializer Plugin* = None.
5. **Headset display**: in the Meta Quest OpenXR feature settings set the refresh rate to **90 Hz**
   (or the rate you will report), turn **off foveated rendering** and **Application SpaceWarp**.
6. New scene → **AVMotion > Build Task Scene**. Save the scene and add it to Build Settings.
   The camera does not need head tracking: every stimulus is parented to the camera (head-locked);
   head rotation is read directly from the XR device for logging.
7. Build & Run. On first launch the app writes the preset experiment files to the headset.

**Editor testing**: tick *Skip Setup Menu In Editor* on the `AVMotionSession` object and press Play.
Keyboard: ←/→ respond, Space = continue, ↑/↓ = menu. Presets are written to
`~/Library/Application Support/<Company>/<Product>/AVMotionConfigs/` on macOS.

## 2. Running a session

In the headset (thumbstick + A/X): **choose experiment file → site → group number → participant number →
session number** → resume prompt (if that participant/session stopped early) → validation → experimenter
summary (group ID, blocks, refresh rate, warnings) → participant instructions. The step-by-step procedure
for running a participant is in the repository README (§6).

Site (V = Vanderbilt, Y = Yale, I = IIT, C = CHUV; fixed in `Core/SiteGroup.cs`) and group number (01–99)
form the group ID, e.g. `V01`, used in every data file name. Change the group number when the task version
changes. The headset remembers the last site and group (Unity PlayerPrefs) and the experimenter confirms
them each session. In the Editor with the menu skipped, the AVMotionSession fields *Editor Site* and
*Editor Group* are used.

Participant controls: **left trigger / right trigger** = the two response options, **A/X** = continue.

### Moving files on/off the headset (adb)

```
# experiment files (edit on your computer, then push)
adb push MyExperiment.json /sdcard/Android/data/<package.name>/files/AVMotionConfigs/
# data
adb pull /sdcard/Android/data/<package.name>/files/AVMotionData ./AVMotionData
```
The same presets are included in `ExampleConfigs/` so you can read and edit them before building. Push edited copies to the headset folder above (or, in the Editor, to the AVMotionConfigs folder in §1).

Start a new design by copying a preset (`01_Motion_Interleaved_ConstantStimuli.json` … `07_Motion_AV_SOA_TemporalBinding.json`;
numbering since 2026-12-18: 01 motion only, 02 static only, 03 static + motion, 04 short test of 03, 05–07 the older designs). Presets are rewritten only
if missing, so edit a *renamed copy*. Any field you leave out of the JSON takes its default.

---

## 3. Experiment-file reference

Text options are case-insensitive. Directions: **0° = rightward, 90° = up, 180° = leftward**.
Everything under `stimulus` can be changed for one block (`overrides`) or varied trial-by-trial
(`factors`) by its path, e.g. `"visual.speedDegPerSec"`, `"av.soaMs"`, `"timing.stimulusDurationSec"`.

### `session`
| field | default | meaning |
|---|---|---|
| seed | 0 | 0 = new seed per session (logged); fixed value = identical trial sequences |
| blockOrder | asListed | `asListed`, `randomWithinGroups`, `latinSquareWithinGroups` (Williams square indexed by participant number) — applies to consecutive blocks sharing a `counterbalanceGroup` |
| welcomeText / endText | | screens shown at start / end |
| allowResume | true | offer to resume an unfinished participant+session at the next block |

### `stimulus.visual`
| field | default | meaning |
|---|---|---|
| apertureShape | circle | `circle` or `square` |
| apertureDiameterDeg | 14 | diameter (circle) or side (square) |
| apertureCenterAzDeg / ElDeg | 0 / 0 | aperture position relative to fixation |
| dotDensity | 0.765 | visible dots per deg² (CRT version: 150 / 14²) |
| dotCount | 0 | > 0 overrides density: expected number of dots visible in the aperture |
| dotDiameterDeg | 0.2 | dot size |
| dotColor / dotColor2 / fractionColor2 | #FFFFFF / #000000 / 0 | e.g. 0.5 = mixed-polarity dots |
| backgroundColor | #000000 | |
| speedDegPerSec | 20 | |
| algorithm | limitedLifetime | `limitedLifetime` or `shadlen3` (3 interleaved frame sets, Shadlen/Newsome style) |
| dotLifetimeSec | 0.15 | limitedLifetime: dot lifetime (≤ 0 = unlimited) |
| noiseType | randomDirection | `randomDirection` (fixed per dot life), `randomWalk` (new direction each frame), `randomPosition` (re-plotted each frame) |
| signalSelection | fixed | `fixed` signal slots, or `redraw` a new signal subset every frame |
| fieldMarginDeg | 1 | wrapping field margin outside the aperture |
| fixationExclusionDeg | 0 | no dots within this radius of fixation |
| viewingDistanceM | 1.2 | virtual distance of the stimulus surface (sets vergence/accommodation, not size) |
| fixationSizeDeg / ThicknessDeg / Color | 0.5 / 0.08 / #FF0000 | |

### `stimulus.auditory` (left/right only on the headset speakers)
| field | default | meaning |
|---|---|---|
| durationSec | −1 | ≤ 0 = same as `timing.stimulusDurationSec` |
| rampSec | 0.01 | raised-cosine on/off ramps |
| leadSilenceSec | 0 | silence before the noise (CRT version: 3 ms) — compensated in scheduling |
| noiseInterauralCorrelation | 0.5 | background noise: N1/N2 independent vs N3 common |
| panLaw | equalPower | `equalPower` or `linear` (linear adds a coherence-dependent loudness cue — validator warns) |
| panStart / panEnd | 0 / 1 | trajectory extent for rightward motion (mirrored for leftward); 0.25→0.75 halves the ILD sweep |
| lowCutHz / highCutHz | 0 / 0 | 4th-order zero-phase band-pass (0 = off) |
| levelDb | 0 | level re `referenceGain` |
| referenceGain | 0.12 | digital gain (no clipping at c = 1); calibrate SPL at the ear |

### `stimulus.av` and `stimulus.timing`
| field | default | meaning |
|---|---|---|
| av.soaMs | 0 | auditory onset − visual onset (+ = audio later) |
| timing.stimulusDurationSec | 0.7 | |
| timing.preStimulusMinSec / MaxSec | 0 / 0 | jittered fixation before each stimulus |
| timing.allowResponseDuringStimulus | true | |
| timing.waitForResponse | false | false = fixed response window (CRT); true = wait (with optional deadline) |
| timing.responseWindowMinSec / MaxSec | 1.5 / 2.5 | fixed-window mode, after stimulus offset |
| timing.responseDeadlineSec / postResponseSec | 0 / 0.5 | wait mode |
| timing.scheduleLeadSec | 0.15 | audio scheduling lead |
| timing.avOffsetCalibrationMs | 0 | measured hardware A–V offset correction (§5) |
| timing.fallbackRefreshHz | 90 | used if the refresh rate cannot be read |

### `stimulus.staticStim` (static and pan-alignment blocks only; motion blocks ignore it)
| field | default | meaning |
|---|---|---|
| durationSec | 0.1 | A and V duration (always identical) |
| rampSec | 0.005 | auditory on/off ramps |
| levelRoveDb | 3 | overall auditory level roved uniformly by ± this per trial, so loudness in one ear is not a location cue |
| cloudDotCount / cloudSdDeg / cloudSdYDeg | 20 / 14 / 2 | Gaussian dot cloud (RDK dot size and colours); horizontal SD sets visual reliability (14° = Rohe & Noppeney's low-reliability cloud); vertical SD 2° keeps the cloud a horizontal band (≤ 0 = same as horizontal) |
| recenterCloud | false | false: the cloud's centre varies around the target by SD/√n (3.1° for 20 dots at 14°), which sets visual reliability; the actual centre is logged in `cloud_centroid_deg`. true: centre exactly on the target |
| lightSizeDeg / lightElevationDeg | 0.6 / −2 | pan-alignment light: one disc, drawn below fixation so the cross never hides it |
| responseMode | singleInterval | left/right of fixation; `twoIFC` is not built yet (validator error) |
| panMapSource | participant | `participant` (map saved by the pan-alignment block) or `linear` (testing only: pan 0/1 at ∓`linearPanRangeDeg`) |
| linearPanRangeDeg | 30 | |
| maxAzimuthDeg | 30 | validator limit on \|azimuth\| |

The burst uses the motion stimulus's band-pass, pan law, `referenceGain` and `levelDb`, so the static
and motion tasks play at the same overall level (checked in §8).

### `response`, `feedback`, `monitoring`, `eeg`
| field | default | meaning |
|---|---|---|
| response.optionDirectionsDeg | [180, 0] | direction meant by [left trigger, right trigger]; target = option nearest the cued direction. Up/down task: `[270, 90]` |
| response.mapping | fixed | `fixed`, `swapped`, `byParticipantParity` (odd participants swapped) |
| response.collectConfidence / confidenceLevels / confidenceTimeoutSec | false / 4 / 4 | thumbstick rating after each response |
| feedback.correctToneHz / incorrectToneHz / toneDurationSec / toneGain | 2000 / 800 / 0.1 / 0.1 | used in blocks with `feedback: true` |
| feedback.fixationColorFeedback | false | fixation flashes green/red |
| monitoring.headRotationFlagDeg | 2 | flag trials with more head rotation during the stimulus |
| monitoring.useEyeTracking / gazeFlagDeg | false / 2.5 | Quest Pro eye tracking (verify on your headset first, §5) |
| monitoring.repeatFlaggedTrials / maxRepeatsPerTrial | false / 1 | re-queue flagged trials at the end of the block |
| eeg.syncPatch, syncPatchAzDeg/ElDeg/SizeDeg, syncPatchFrames, syncPatchOnAudioOnly | off | photodiode patch (§6) |
| eeg.lslMarkers / lslStreamName | false | LSL markers (needs the AVMOTION_LSL define, §6) |

### `blocks[]`
| field | default | meaning |
|---|---|---|
| name, instructions | | |
| cue | none | which modality defines the correct answer on AV trials: `auditory`, `visual`, `both`/`none` (incongruent trials then have no correct answer) |
| modalities | ["V"] | any of `A`, `V`, `AV`. **Several = interleaved within the block**; for blocked presentation use separate blocks |
| method | constant | `constant` or `staircase` |
| directionsDeg | [0, 180] | any angles for V; A/AV need a horizontal component |
| repeats, breakEvery, feedback | 1, 0, false | |
| isPractice, practiceCriterion, maxPracticeRepeats | false, 0, 3 | repeat practice until accuracy ≥ criterion |
| counterbalanceGroup | "" | see `session.blockOrder` |
| counterbalanceUnit | "" | inside a group, consecutive blocks with the same unit move together when the group is reordered (e.g. a practice stays right before its task) |
| taskType | motion | `motion` (the existing task), `static`, `panAlignment` or `audioPan` (§3b) |
| report | "" | `""` = use `cue` (existing behaviour); `A`, `V` or `event` set which cue defines the correct answer and are logged |
| **static:** azimuthsDeg | [0, ±2, ±5, ±10] | signed azimuths re fixation (deg, + = right), crossed with modalities and `trialsPerCondition`; AV trials carry separate auditory and visual azimuths (equal in Pilot v0) |
| **audioPan:** pans | 0.3–0.7 in 0.05 steps | raw pan values for the sound-only check ("left or right of straight ahead?"); no pan map; correct = side of 0.5 |
| **panAlignment:** panAlignment.lightAzimuthsDeg | [−16, −8, 0, 8, 16] | light positions |
| panAlignment.panOffsets / guessPanPerDeg | ±0.3 in 0.1 steps / 0.5/30 | pans played = 0.5 + guess × light azimuth + offset (clamped to 0–1) |
| **constant:** visualCoherences / auditoryCoherences | | `CoherenceSet` (below) |
| avPairing | matched | `matched` (level i with level i) or `crossed` (all combinations) |
| trialsPerCondition | 10 | per modality × coherence × direction × factor level |
| incongruentPerCondition | 0 | AV: extra trials with auditory direction opposite |
| noiseTrialsPerModality | 0 | 0 % coherence trials |
| ordering | random | `random`, `maxRun` (longest same-direction run ≤ `maxRunLength`), `balancedTransitions` (previous→current transitions balanced on `balanceOn`: `direction`, `modality`, `condition`) |
| **staircase:** staircase.type | weighted | `weighted` (CRT version), `nDown1Up`, `quest` |
| staircase.startCoherence / stepFactor / min / max | 1 / √2 / 0.005 / 1 | |
| staircase.pLowerAfterCorrect / pRaiseAfterIncorrect | 1/3, 2/3 | weighted rule (→ ~66.7 % correct) |
| staircase.nDown | 2 | nDown1Up (2 → 70.7 %, 3 → 79.4 %) |
| staircase.reversalsToStop / reversalsForThreshold | 30 / 10 | threshold = geometric mean of last n reversals |
| staircase.quest* | prior 0.15, SD 0.5 log10, β 3.5, δ 0.01, γ 0.5, target 0.75, 60 trials | QUEST (Watson & Pelli 1983) in log10 coherence |
| staircase.noiseTrialProbability | 0 | catch trials (don't update the staircase) |
| staircase.saveThreshold / thresholdKeyPrefix | true / "" | saves `A`, `V`, `AV` (with prefix) for later `thresholdScaled` blocks |
| overrides | [] | `{"key":"visual.speedDegPerSec","value":10}`; text fields use `"text"` |
| factors | [] | `{"key":"av.soaMs","values":[-150,0,150]}` — crossed with all conditions |

**`CoherenceSet`**: `mode` = `list` (`values`), `linear` / `log` (`nLevels`, `min`, `max`), or
`thresholdScaled` (`thresholdKey`, `multipliers` × a threshold saved by an earlier staircase block —
e.g. present A and V at 0.5×, 1×, 2× each participant's own threshold).

**Validator**: runs before every session and refuses to start on errors (unknown options, vertical
directions with auditory motion, matched pairing with unequal level counts, missing thresholds,
bad override paths, ...). Warnings (e.g. dots smaller than the display can render cleanly,
linear panning) are shown on the experimenter summary screen.

## 3b. Pilot v0: static task and pan alignment

`03_MotionStatic_PilotV0` runs: **pan alignment → then the motion task and the static task in counterbalanced
order**, each preceded by its own practice (`latinSquareWithinGroups` with `counterbalanceUnit`): odd
participant numbers do static practice + static first, even numbers do motion practice + motion first.
The motion practice and motion block keep the trial lists of `01_Motion_Interleaved_ConstantStimuli` (the
CoreTests check this) but use a **1.5–2.0 s** response window (01 stays at 1.5–2.5 s). The static
practice mirrors the motion practice: 24 trials (A, V, AV at ±8° and ±12°, 2 each) with feedback,
repeated if accuracy is under 80%. About 45–50 min per participant.

`04_MotionStatic_PilotV0_QuickTest` is the same session with very few trials in every block (~3 min of trials) for
checking that everything runs. Not for data.

`02_Static_PilotV0` tests the static task alone (~16 min of trials, same order for everyone): a
**sound check** (`taskType: "audioPan"`, sound only at raw pans 0.3–0.7 × 8 reps = 72 trials, "left or right
of straight ahead?"), then the full pan alignment, static practice and static block from `03_MotionStatic_PilotV0`.
The sound check shows where the participant hears straight ahead and how fast lateralization grows with pan,
independent of the light-based map.

* **Pan alignment** (`taskType: "panAlignment"`, 5 lights × 7 pans × 6 reps = 210 trials): a brief light
  and a noise burst together; "was the SOUND left or right of the LIGHT?". At the end of the block a
  logistic fit per light gives the pan that lines up with it (the PSE); the PSEs are forced to be monotonic
  in azimuth and saved as the participant's map, `AVMotionData/panmap_<group ID>_P###.json`, plus a copy with the
  session's files (`..._panmap_block#.json`). `usableRangeDeg` reports how far the map reaches on both sides
  with PSEs that are not saturated at full left/right. If the fit fails (e.g. the participant always
  answered "right"), a message tells the experimenter and later static blocks with sound are skipped.
* **Static block** (`taskType: "static"`, azimuths 0, ±2, ±5, ±10° × 15 reps × A/V/AV = 315 trials): a Gaussian dot cloud
  (20 dots, 14° SD, not recentred, so its centre varies ~3.1° around the target; the correct answer is scored
  against the intended azimuth, and `cloud_centroid_deg` gives the actual centre),
  a noise burst, or both at the same azimuth; "LEFT or RIGHT of the red cross?". The auditory pan for each
  azimuth comes from the participant's map (linear interpolation; azimuths outside the measured range are
  extrapolated, clamped to 0–1 and flagged in `pan_clamped`). Azimuth 0 has no correct answer
  (`is_noise = 1`, `correct = −1`). The block uses a 1.0–1.5 s response window (block override).
* The experimenter summary shows whether a pan map exists for the participant. For a quick test without a
  calibration, set `stimulus.staticStim.panMapSource` to `"linear"` (the validator warns; the log records
  `pan_map_source = linear`).
* Not in v0: conflict trials, second-order stimuli, the visual reliability factor, eye-tracked fixation,
  unity judgments, threshold-unit scaling and BCI blocks.

---

## 4. Stimulus design notes (why it is built this way)

**RDK.** Positions, sizes and speeds are in visual angle (dots sit on a sphere around the eye), and
the stimulus is head-locked so head movements cannot add retinal motion. Dots live on a wrapping
field larger than the aperture and only those inside the aperture are drawn: no edge streaks, no
edge depletion, uniform density. Signal and noise dots share one speed, and limited lifetime
(default 150 ms) stops any single dot from being tracked; with `fixed` selection the number of
signal dots is exact on every frame and the visible signal fraction is logged per trial. Motion is
advanced in whole frames on a schedule anchored to the first stimulus frame; dropped frames are
stepped through and counted (`frames_skipped`).

**Auditory.** The four-component noise design of the CRT version. Overall level is held constant
across coherence (the signal/noise mix is normalised), so loudness carries no coherence
information; equal-power panning keeps the signal's summed power constant along the trajectory.
The two headset speakers sit beside the ears, so panning produces interaural level differences
(lateralisation), not free-field localisation as with the CRT speakers — report this, and note that
elevation (up/down) cannot be rendered reliably with these speakers.

**Correctness**: the correct answer is the response option nearest the *cued* direction; on
incongruent AV trials with cue `both`/`none` there is none (`correct = -1`).

## 5. Calibration checklist (do before collecting data)

1. **Refresh rate**: confirm the summary screen shows the intended rate; `frames_skipped` should be 0.
2. **Luminance**: photometer on the lens: dot and background luminance; report them.
3. **Sound level**: fix the Quest system volume (note the setting), measure SPL at the ear position
   (sound level meter or ear simulator) with c = 1 noise; adjust `levelDb`/`referenceGain`.
4. **A–V synchrony**: photodiode on the lens over the sync patch + microphone at the speaker into a
   scope or EEG amp; measure audio onset − visual onset over ~50 AV trials (SOA 0). Enter the mean
   as `timing.avOffsetCalibrationMs` (positive = delay audio) and report the residual SD.
5. **Eye tracking** (optional): enable eye tracking in headset settings, grant the permission, set
   `useEyeTracking: true`, and check `gaze_valid_frac` ≈ 1 in a test run. If it stays NaN/0, the gaze
   pose is not reaching Unity's XR input (try Meta's eye-tracking OpenXR feature).
6. Keep the headset strap and fit consistent; the virtual viewing distance (1.2 m) is fixed.

## 6. EEG

* **Photodiode patch** (`eeg.syncPatch: true`): a square in the periphery (default 30° left,
  25° down) turns white on the first stimulus frame. Tape a photodiode over it on the lens and
  record it on an aux channel: this gives true photon onsets. Route the headset audio through a
  splitter into another aux channel for true sound onsets.
* **Event log**: every event (trial start, visual on/off, audio on/off, response, feedback) is
  written to `_events.csv` with frame time and DSP time, with a condition label.
* **LSL markers** (optional): add LSL4Unity / liblsl C#, add `AVMOTION_LSL` to Player → Scripting
  Define Symbols, set `eeg.lslMarkers: true`. Wireless LSL timing jitters by tens of ms — use the
  markers for condition labels and the photodiode for timing.
* Cap fit: the Quest Pro rear cradle presses over O1/Oz/O2 and the forehead pad over frontal sites.

## 7. Output files (`AVMotionData/`)

| file | contents |
|---|---|
| `avmotionVR_<group ID>_P###_S#_<config>_<time>.csv` | one row per trial (≈70 columns: design, stimulus parameters actually used, response/target/correct, RT, confidence, staircase state, timing, frames, realised RDK statistics, head/gaze) |
| `..._events.csv` | event timeline |
| `..._thresholds.csv` | staircase/QUEST thresholds per block |
| `..._session.json` | device, Unity, refresh (reported and measured), audio buffer, seed, block plan, warnings, full config |
| `..._config.json` | copy of the experiment file used |
| `progress_<group ID>_P###_S#.json` | resume state |
| `panmap_<group ID>_P###.json` | the participant's current pan-to-degree map (written by a pan-alignment block, read by static blocks) |
| `..._panmap_block#.json` | the pan map fitted in this session (kept even if the fit failed) |

**Pilot v0 columns** (appended after the existing ones, so older analysis code keeps working):
`task_type`, `report`, `cue_effective`, `s_A`, `s_V` (signed cue values: signed coherence for motion,
+ = rightward; azimuth in deg for static; NaN when the modality is absent), `cue_unit`,
`vis_azimuth_deg`, `aud_azimuth_deg`, `aud_pan`, `pan_offset`, `pan_clamped`, `pan_map_source`,
`static_duration_ms`, `aud_rove_db`, `cloud_n_dots`, `cloud_sd_deg`, `cloud_centroid_deg`,
`cloud_sd_realised_deg`, then `site`, `group`, `group_id`. On static and pan-alignment trials `vis_coherence` and `aud_coherence` are NaN.

`rt_ms` is from the first stimulus onset (visual frame / audio target) and has one-frame resolution
(~11 ms at 90 Hz). `response_option`: 0 = left trigger, 1 = right trigger, −1 = none.

## 8. Verification

### C# Core tests (`Tests/CoreTests`, `dotnet run -c Release`; 42 checks, all passing on 2026-12-17)

| check | result |
|---|---|
| preset regression: every trial of 01–04 (presets and example JSON, 5 participants, same seeds) | identical before and after the Pilot v0 changes (SHA-256 of the full dump in `golden/`) |
| 05 motion and practice blocks vs 02 | identical trial lists |
| static block | 315 trials, 15 per modality × azimuth; AV s_A = s_V; right → right trigger, left → left, 0 → none |
| pan-map fit, 300 simulated linear observers | 300/300 usable maps; mean \|PSE error\| 0.026 pan units; range reaches ±16° |
| pan-map fit, compressed observers (saturating beyond ~8°) | map stays monotonic; usable range reported under ±16° |
| static burst | equal-power ILD exact; level constant across pan; +3 dB rove = +3.00 dB; same overall level as the motion stimulus (0.00 dB); no clipping at +3 dB, any pan |
| static cloud | mean exactly at the target; realised SD 5.8° for SD 6° (20 dots); no motion across frames |
| validator | rejects twoIFC, unknown taskType, azimuths beyond the limit, non-constant static blocks; warns on missing pan map and zero rove |

### Dry-run verification (Python port of `Core/`, run before delivery)

| check | result |
|---|---|
| RDK density inside aperture (all algorithms/noise types, circle & square, oblique directions) | uniform within ±3–4 % (sampling noise); no left/right or up/down asymmetry |
| signal vs noise dot speed | identical (0.222 deg/frame at 20 deg/s, 90 Hz) |
| visible signal fraction | equals nominal coherence (e.g. 0.301 at c = 0.3) |
| motion energy along the signal direction | matches theory (limited lifetime: × (L−1)/L for re-born dots; Shadlen 3-frame: 3-step displacement) |
| square 14° aperture at default density | 150 visible dots (= CRT version) |
| audio level across coherence (equal power) | constant (RMS 0.120 at c = 0 … 1); no clipping at c = 1 |
| ILD sweep (c = 1) | ±16 dB full pan; ±6 dB with pan 0.25→0.75 |
| band-pass 500–4000 Hz | 98 % of power in band |
| weighted staircase | converges at 67.2 % correct (theory 66.7 %), median 146 trials to 30 reversals |
| 2-down-1-up | 70.6 % correct (theory 70.7 %) |
| QUEST, 60 trials | threshold 0.123 for a true 0.12 (±11 %), 76.6 % correct (target 75 %) |
| balancedTransitions (396 trials) | max deviation from expected transition counts 0.7 trials (random shuffle: ~6) |
| maxRun 1–4 | always satisfied |
| Williams squares n = 2–5 | each ordered pair of blocks equally often |
| CRT preset AV block | 212 trials, as in the paper |

**Not yet verified (needs the headset):** compiling in your Unity project, on-device frame timing,
A–V synchrony, SPL, and eye-tracking input. Do §5 before piloting.
