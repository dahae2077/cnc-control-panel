# GrblPilot

Grbl/GrblHAL GCode 송신기. 이 저장소는 원본 **ioSender**(WPF, v2.x)를 **Avalonia 기반으로 재작성한 v3 앱 GrblPilot**의 소스입니다.

- 솔루션: `GrblPilot.slnx` (7개 프로젝트) — `dotnet build GrblPilot.slnx`
- 앱 실행: `dotnet run --project GrblPilot.Avalonia.App`
- 테스트: `dotnet test GrblPilot.Core.Tests` · `GrblPilot.IntegrationTests` · `GrblPilot.E2ETests`

**라이선스 / 귀속**: BSD 3-clause — 원저작 **ioSender / Io Engineering (Terje Io)** 의 라이선스와 저작권 고지를 그대로 따릅니다
(`LICENSE` 및 각 소스 파일의 `part of ioSender ...` 헤더 참조). 원본 WPF 앱(v2.x)과 XL 에디션은
`ioSender/`, `ioSender XL/`에 레거시로 남아 있으며, 아래 문서는 원본 ioSender 프로젝트의 설명을 유지합니다.

---

## ioSender - a gcode sender for grblHAL and Grbl controllers

---

Please check out the [Wiki](https://github.com/terjeio/Grbl-GCode-Sender/wiki) for further details.

8-bit Arduino controllers needs _Toggle DTR_ selected in order to reset the controller on connect. Behaviour may be erratic if not set.

![Toggle DTR](Media/Sender8.png)

#### Edge pre-releases

Edge pre-releases can be [downloaded from here](https://www.io-engineering.com/downloads), they contains changes yet to be incorporated in a main release and might be buggy and even break existing functionality.  
Use with care and please [post feedback](https://github.com/terjeio/ioSender/discussions/436) on any issues encountered!

No prereleases yet for v2.0.48.

#### General

If you want to test ioSender with grblHAL but do not have a board yet you can use the [grblHAL simulator](https://github.com/grblHAL/Simulator).
Build it with the [Web Builder](https://svn.io-engineering.com:8443/?driver=Simulator&board=Windows), unpack the .exe-files in the downloaded .zip somewhere and
open a command window (cmd or PowerShell) in the folder by \<Shift\>+Right clicking in it, select _Open PowerShell window here_ or
_Open command window here_ from the popup menu to open it.
Then find your computers IP address by typing `ipconfig` - the IP address can be found in the report generated.  
Run the simulator by typing `./grblHAL_sim -p 23` - 23 is the default Telnet port number and you may have to change it if a Telnet server is already running on the machine.
Leave the window open.  
Now start ioSender and select the _Network_ tab in the sender connection dialog, change the port number if you run the simulator with a different port,
type in your computers IP address and click _Ok_ to connect.  
You can run gcode programs, jog, access settings etc. but _not_ use gcodes that needs input - e.g. probing.  
The simulator can be stopped by typing \<Ctrl\>+C in the command window or by closing it.

---

Latest release is [2.0.47](https://github.com/terjeio/ioSender/releases/tag/2.0.47), see the [changelog](changelog.md) for details. 

---

Some UI examples:

![Sender](Media/Sender.png)

Main screen.
<br><br>

![3D view](Media/Sender2.png)

3D view of program, with live update of tool marker.
<br><br>

![3D view](Media/Sender2_XL.png)

XL version, German translation.
<br><br>

![Jog flyout](Media/Sender7.png)

Jogging flyout, supports up to 9 axes. The sender also supports keyboard jogging with \<Shift\> \(speed\) and \<Ctrl\> \(distance\) modifiers.
<br><br>

![Easy configuration](Media/Sender3.png)

Advanced grbl configuration with on-screen documentation. UI is dynamically generated from data in a file and/or from the controller.
<br><br>

![Probing options](Media/Sender4.png)

Probing options.
<br><br>

![Easy configuration](Media/Sender5.png)

Lathe mode.
<br><br>

![Easy configuration](Media/Sender6.png)

Conversational programming for Lathe Mode. Threading requires [grblHAL](https://github.com/grblHAL) controller with driver that has spindle sync support.

---
2026-04-29
