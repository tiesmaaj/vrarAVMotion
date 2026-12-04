# vrarAVMotion

Auditory, visual and audiovisual left/right motion-direction discrimination task for **Meta Quest Pro**
(Unity 2022.3, OpenXR). Adapted from the CRT version in Tiesman et al. (2026, *Scientific Reports*):
a random-dot kinematogram and a four-component stereo auditory motion stimulus, with every
experimental variable set in a JSON experiment file read from the headset.

**Full documentation:** [`Assets/AVMotionVR/README_AVMotionVR.md`](Assets/AVMotionVR/README_AVMotionVR.md)
(setup, experiment-file reference, stimulus design notes, calibration checklist, EEG, output files).

## Quick start

1. Clone, then open the folder in **Unity 2022.3.47f1** (Unity Hub > Add project from disk) with Android Build Support installed.
2. Menu **AVMotion > Configure Project for Quest** (Android target, IL2CPP/ARM64, audio latency, XR packages, TextMeshPro fonts).
3. Project Settings > **XR Plug-in Management** > Android: tick **OpenXR** + **Meta Quest** feature group;
   OpenXR: Single Pass Instanced, add **Oculus Touch Controller Profile**; 90 Hz, foveation/SpaceWarp off.
4. New scene > **AVMotion > Build Task Scene** > save as `Assets/Scenes/AVMotionTask.unity` > add to Build Settings.
5. Connect the headset (developer mode) > **Build And Run**.
6. In the headset: choose an experiment file, participant and session numbers, and run.

Example experiment files: `Assets/AVMotionVR/ExampleConfigs/` (also written to the headset on first launch).

```
adb push MyExperiment.json /sdcard/Android/data/com.wallacelab.avmotionvr/files/AVMotionConfigs/
adb pull /sdcard/Android/data/com.wallacelab.avmotionvr/files/AVMotionData ./AVMotionData
```

> Once one person has completed steps 2–4, commit `ProjectSettings/`, `Packages/` and all `.meta`
> files; later clones then only need step 5.

## Status

Stimulus generation, trial generation, staircases/QUEST and ordering were dry-run tested outside
Unity (results in the documentation). Not yet verified on hardware: compilation in Unity, on-device
frame timing, A–V synchrony, sound level, eye-tracking input. Run the calibration checklist before
collecting data.
