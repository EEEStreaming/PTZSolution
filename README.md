![Build PTZPadController](https://github.com/EEEStreaming/PTZSolution/workflows/Build%20PTZPadController/badge.svg)

# PTZPadController Application for controlling cameras
## Objectives & Requirements
The objectives of this project are:
  - To develop software that will allow the Streaming operator to safely control the cameras using a joystick.
  - Tell the speaker which camera is OnAir
## Success Measurement Criteria
As a minimum, the program must be able to control the position and zoom of the cameras. For other settings, Gain, Brightness, White Balance, etc., the operator will go through the camera's web interface. The program should also not be connected to OBS or StreamDeck.
Important limitations
This program will be developed for the Windows OS, and only for the Datavideo PTC-140 cameras and the ATEM Mini Pro video mixer. However we will be careful to make technological choices that do not close the door to the Mac world.

## Requirements
Design a desktop application that allows the cameras to be controlled using a joystick from the EEA Streaming computer. The application should also be able to turn the camera's LED to green when it is in Preview of the ATEM Mini and to red when it is in Program.
The application will be used live, so it must be extremely stable and manage automatic disconnection and reconnection with the different peripherals without having to reboot the application.

## Installation
PTZPadControler use API of "Blackmagic ATEM Switchers" https://www.blackmagicdesign.com/support/family/atem-live-production-switchers.
But if you want use it without the installation of ATEM Switcher, so you need to register manualy ATEM Switcher API

download BMDSwitcherAPI.zip on release and unzip within you PTZPad folder.

Open windows command in administrator mode and run :
```
cd [your PTZPadController folder]
regsvr32 BMDSwitcherAPI.dll
regsvr32 BMDSwitcherAPI64.dll
```

## Simulation mode (development without the studio)
The application can run against a virtual studio: no ATEM, no network camera and no gamepad needed.
Started normally (no argument), the application stays in **studio mode**, exactly as before.

Start the simulation with one of:
- Visual Studio: choose the launch profile **PTZPadController (Simulation)**.
- Command line: `PTZPadController.exe --simulation` (aliases `--sim`, `--dev`), or `dotnet run --project PTZPadController -- --simulation`.
- Environment variable `PTZPAD_SIMULATION=1`.

`--studio` always forces the studio mode. In simulation the main window shows an orange **SIMULATION** banner.

What is simulated:
- **A 3D studio** (stage, speaker, band, projection screen, audience) filmed by one virtual camera per configured camera,
  placed side by side at the same height: camera 1 on the left, camera 2 in the middle, camera 3 on the right.
- **Virtual PTZ cameras** (pan, tilt, 20x zoom, focus, memories, tally lamps). The application uses its production camera
  chain (`CameraHandler` → `CameraPTC140Parser` → `SocketAutoConnectParser`); only the host/port change, to a VISCA endpoint
  listening on `127.0.0.1`. Every byte sent by the parser is decoded as a real camera would.
- **A fake ATEM Mini Pro** (4 inputs) replacing the Blackmagic SDK: preview/program, CUT, AUTO (1 s mix), and the same notifications
  as the real switcher, so tallies and the camera selection behave as in production.

The **Studio virtuel** window shows the PREVIEW and PROGRAM outputs, the image of every camera with its tally lamp and position,
a virtual ATEM panel (to act as an operator pressing the switcher buttons), a plan of the studio, and per camera the focus settings
(AF / MF / one push, like the camera web interface) and a **network cable** checkbox to test disconnection and automatic reconnection.
Closing it only hides it: the **Studio virtuel** button of the banner shows it again.

Notes:
- The simulation uses its own files, the studio configuration is never modified: `Configuration.Simulation.json`
  (created from `Configuration.json` on first run, then used for preset icons and window positions) and `Simulation.CameraPresets.json`
  (memories of the virtual cameras).
- The PTC-140 parser does not send focus commands any more (focus is set in the cameras), so the virtual cameras start in auto focus.
  The focus can be changed in the simulator window; the VISCA focus commands are decoded if they are sent again.
- Everything can be driven with the buttons of the main window; a gamepad, if connected, works as in the studio.
