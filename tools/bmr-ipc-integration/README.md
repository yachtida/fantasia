# Real two-product DLL integration smoke

This optional verification uses the stable BMR compatibility preview at
https://github.com/yachtida/bossmodreborn/tree/fantasia-readonly-ipc/7.5.8.39
(commit 490010a806fa) and the actual Fantasia .42 release build. It is deliberately
not part of Fantasia's independent distribution pipeline: no BMR binary is
included or built in the Fantasia distribution.

Set DALAMUD_HOME to the extracted Dalamud SDK, BMR_BUILD to the compatible
BMR build directory, and FANTASIA_DLL to the absolute path of Fantasia.dll.
Then run:

    dotnet run -c Release --project tools/bmr-ipc-integration

The WorldState construction and shared transport driver are adapted from the
compatible BMR preview's BSD-3-Clause real-smoke program. Both actual DLLs
execute their real IPC producer/reader and hint projection. The reader is
instantiated by reflection, not a test reimplementation. Synthetic world-state
inputs and modeled Dalamud call-gate transport are NOT a live game session;
this test checks the actual HUD row model and the separate bmr-ipc-smoke
verifies the actual HUD draw commands using a modeled ImGui.

23 checks passed including raw API registration, NPC registry, actual
Rangda tether, ownership removal, true-empty state, Gyascutus raidwide with
BMR UI off, cast end, predicted damage and countdown, module reset and
provider unregister. See result.log for the actual console output.
