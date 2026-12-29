# Day 1 — run it

## Your steps
1. Install Unity Hub + Unity 6000.6.3f1+ (Android Build Support), Blender, Git + Git LFS.
2. In Unity Hub: **Add > Add project from disk** and pick this folder. First open takes a few minutes.
3. Menu **ST Bus Sim > 1. Install URP (once)**. Wait for the package manager to finish.
4. Menu **ST Bus Sim > 2. Build Day 1 Test Scene**, then press Play.
5. Menu **ST Bus Sim > 3. Android Build Settings**, then File > Build Settings > Android > Build And Run with the A35 plugged in (USB debugging on, `adb devices` lists it).
6. Download the CGTrader "Indian Bus Model Type 3" and send me a screenshot of Blender's Outliner and the triangle count.

## Keyboard (editor)
W/S throttle/brake, A/D steer, Space handbrake, R drive/reverse (only when stopped), H horn, F door, Q/E indicators, X hazard, V camera.

## Phone controls
Steering wheel (drag it), GO and BRAKE pedals, P handbrake, HORN, DOOR, `<` `!` `>` indicators, D/R gear, CAM.

## Report back
- Does the bus drive straight, steer, brake, reverse? Does it roll over or bounce?
- Frame rate on the phone, and whether the controls feel right.
- Any red errors in the Console (paste them).

Tuning lives in the BusController inspector (gear torque, brakes, steering).
