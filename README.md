<div align="center">

# VDS-USB

### KW1281 Diagnostics For Older VW And Audi Modules, From A USB K-Line Cable On Windows

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078d4)
![Protocol](https://img.shields.io/badge/protocol-KW1281%20K--line-8a2be2)
![Cable](https://img.shields.io/badge/cable-USB%20KKL%20(FTDI)-orange)
![Install](https://img.shields.io/badge/install-nothing-blue)
![Status](https://img.shields.io/badge/status-first%20release%2C%20car%20testing-yellow)

**by [Forbes Automotive](https://github.com/Forbes-Automotive)** · modelled on **VDS-PRO** (Glindemann Marketingservice, 1998)

</div>

---

## The Short Version

VDS-PRO was a DOS diagnostic program for VW and Audi control units that talk **KW1281** over the K-line: engine
ECUs, gearboxes, ABS, airbags, clusters, comfort and window modules from the 1990s and early 2000s. It still works,
but only on a PC with a **real serial port, booted into real DOS**. That's close to impossible to set up now.

VDS-USB is a new Windows program that works the same way, as a single `.exe` for a cheap **USB K-line cable**:

| | VDS-PRO (DOS) | VDS-USB |
|---|---|---|
| Runs on | MS-DOS only | Windows 10 / 11 |
| Interface | A built-in COM1–4 serial port | Any COM port, including USB "KKL" cables |
| Functions | 00–27 | The same 00–27, plus memory dumps and a raw-block tool |
| Measured values | Decoded with units | Decoded with the same units and layout |
| Settings | `VD.CFG` | The same keys. An old `VD.CFG` is read on first start |
| Install | Boot floppy, `VAG.BAT` | Copy one `.exe` |

> VDS-PRO was the guide and example for this program: its functions, numbering, settings and screen layout. VDS-USB
> is written from scratch for Windows, and VDS-PRO itself is not included.

---

## The Golf Mk4 Projects

VDS-USB grew out of work on one Golf Mk4 (VDO cluster 3B0920929A, comfort module 1C0959799B, four door modules). Each
piece has its own page in [`docs/`](docs); this is the map.

| Project | In One Line | Status | Read |
|---|---|---|---|
| Reading the modules | What each module gives over K-line, memory dumps, the read-only guard | done | [01](docs/01_reads_and_firmware.md) |
| How the modules work | Memory maps, the immobiliser, the patch loaders, option bits for the cluster, comfort module and doors | done | [02](docs/02_reverse_engineering.md) |
| Cluster immobiliser off | A hardware fix for cars with a standalone engine ECU | done | [03](docs/03_cluster_immo_hardware_fix.md) |
| Fast needle sweep | Needles and warning LEDs sweep at ignition-on, gauges live after ~1.7 s | **on the car** | [05 §1.1](docs/05_patch_pseudocode.md) |
| Clock and welcome text over CAN | The AirLift sets the cluster clock and shows your text at ignition-on | on the car, CAN side not proven | [04](docs/04_airlift_can_display_clock.md) |
| Key learning without an engine ECU | Learn keys on a car with an aftermarket ECU | on the car, not yet checked | [05 §1.9](docs/05_patch_pseudocode.md) |
| **Cluster gauges and wheel controls** | Live gauges on both LCDs (ECU, Haldex, air), chosen with the steering wheel; the same buttons change the Haldex mode and move the air suspension | **written, not yet on a car** | [06](docs/06_cluster_gauges_and_wheel_controls.md) |
| Mirror fold on lock | Driver's door module folds the mirrors on lock, unfolds on unlock | written, not yet on a car | [05 §2](docs/05_patch_pseudocode.md) |
| Comfort and door settings | Locking, alarm, convenience and mirror options as checkboxes (function 42) | in the app | [below](#comfort-and-door-settings-42) |
| Leaving-home lighting | The comfort module's spare alarm-horn output lights fogs, headlights or a Superb coming-home relay after unlock | pin finder ready, logic designed | [05 §3](docs/05_patch_pseudocode.md) |

---

## Why Not Just Use A USB Adapter?

That's the first thing to try with an old serial-port tool, and with VDS-PRO it doesn't work. Like many DOS
diagnostic programs of its time, it talks to the PC's serial chip directly instead of going through DOS. It also uses
the PC's own timer to send the slow 5-baud "wake-up" that starts every KW1281 conversation. That needs a COM port
built into the motherboard and a PC booted into DOS. A USB adapter has neither, and Windows doesn't let programs
reach the hardware that way.

VDS-USB does the same job through the normal Windows serial driver. The 5-baud wake-up is sent by switching the line's
break signal on and off with millisecond timing, and everything after that is ordinary reads and writes. That works
with any USB K-line cable, on any Windows 10 or 11 PC.

---

## Functions

| No. | Function | What It Does |
|---|---|---|
| 00 | Automatic test | Choose address `00` and Connect: every system is called in turn and its faults are read |
| 01 | Control unit ID | Part number, component text, coding and workshop code |
| 02 / 05 | Faults | Read stored faults (5-digit code, status, sporadic flag) / clear them |
| 03 | Actuator test | Steps through the module's output tests |
| 04 / 08 | Basic settings / measured values | Live groups 0–255, four values at a time |
| 06 | Close | Ends the session |
| 07 | Coding | Writes a new coding (short and long coding formats) |
| 09 | Single value | Reads one channel |
| 10 | Adaptation | Read, test and save adaptation channels |
| 11 | Login | Sends a login code |
| 20–27 | Memory | RAM, ROM and EEPROM read, EEPROM write, user function, cyclic RAM read |
| **30** | **Memory dump** | Saves a ROM/EEPROM/RAM range to a `.bin` file (new) |
| **31** | **Full module dump** | Everything the module will give, in one folder (new) |
| **40** | **Cluster patches** | VDO cluster (VWK503MH, ROM id 00AE): tick fast needle sweep, clock + welcome text over CAN (comfort, powertrain or both) and key learning without an engine ECU; the matching patch is written to EEPROM $04F6-$07FF with a backup first (new) |
| **41** | **Cluster key learning** | Same cluster: check the key-learning gate or learn 1-8 keys with the SKC (typed, or taken from an EEPROM dump) (new) |
| **42** | **Comfort and door settings** | Comfort module 1C0959799 (address 46) and its front door modules: locking, alarm/horn/flash, convenience open/close and mirror options as checkboxes; shows the exact bytes, backs up, writes and reads back (new) |
| **99** | **Raw block** | Send any command by hand (new) |

### Measured Values

Measured-value groups are decoded into real units, with the same rounding and layout that VDS-PRO users will
recognise. More than 100 value types are covered, for example:

| Type | Shows |
|---|---|
| `01` | Engine speed: ` 820/min` |
| `04` | Ignition timing: ` 6.0°v.OT` (BTDC) / `n.OT` (ATDC) |
| `05` | Temperature: ` 87.5 °C` |
| `0A` | `cold` / `warm` |
| `10` | Switch states as bits: ` 10110001 ` |
| `25` | Status texts: `idling`, `part load`, `ADP OK` |

Unknown types are shown as their two raw bytes, and the raw block is always shown under the decoded values.

### Timings And Settings

The KW1281 timings (`t_r0`, `t_r4`, `t_r6`, `t_rb`, `t_rbmax`, `t_rkmax` …), the baud-rate list, connect retries,
display options and log options use the same names and meanings as `VD.CFG`. The settings window describes each one.

---

## Features

| Feature | Detail |
|---|---|
| All the usual functions | 00–11 and 20–27, numbered as in VDS-PRO and the VAG 1551/1552 testers |
| Live measured values | Groups 0–255, four large value boxes, change group while running, raw bytes shown underneath |
| **30 Memory dump** | ROM/EEPROM (`03`), serial EEPROM (`19`) or RAM (`01`), any range, chunked, with retry. Refused bytes are listed in a `.map` |
| **31 Full module dump** | ID, coding, faults, groups 0–255, adaptation channels 1–99 and memory, saved in one folder with a `report.txt` |
| **99 Raw block** | Send any title + data, for poking at undocumented modules |
| Port picker | Shows the device name (`COM7 – USB Serial Port`) and picks a USB cable by default |
| Protocol trace | Every block in and out, live, at the bottom of the window |
| Log file | VD.LOG style: hex dump or decoded, four time-stamp formats, comments |
| Safe writes | Coding, adaptation save, EEPROM writes and raw blocks all ask first |
| Keys | F5 run, Esc stop, Alt+R reset, Alt+X quit (as in VDS-PRO) |
| Nothing to install | One `.exe` on .NET Framework 4, which every Windows 10/11 PC already has |

---

## What You Need

| Item | Notes |
|---|---|
| Windows 10 or 11 PC | Any. A laptop is easiest in the car |
| **USB K-line cable** | A "dumb" **VAG KKL 409.1** style cable, ideally with an **FTDI FT232R** chip. CH340 cables often work, but FTDI is the safe choice |
| The car's OBD socket | Pin 7 = K-line, 16 = +12 V, 4/5 = ground. On pre-OBD cars with the round 2×2 diagnostic plugs, use the matching adapter |

> **These will not work:** ELM327 (Bluetooth or USB), HEX-USB+CAN, HEX-V2, VCDS-Lite clones in "smart" mode, or any
> CAN-only interface. KW1281 needs a cable that passes raw K-line bytes through to the PC.

### Setting Up An FTDI Cable

The FTDI driver waits up to **16 ms** before passing received bytes on. KW1281 sends each byte and then waits for the
other side's complement, so that delay adds up fast, and some modules give up.

1. Device Manager → **Ports (COM & LPT)** → **USB Serial Port (COMx)** → Properties
2. **Port Settings** → **Advanced…**
3. **Latency Timer (msec)** → **1** → OK

---

## Download

Get `VDS-USB.exe` from the [latest release](https://github.com/Forbes-Automotive/VDS-USB/releases/latest)
(also in [`Releases/`](Releases)). Copy it anywhere and run it. Windows may show a SmartScreen warning the first time,
because the exe isn't code-signed: **More info → Run anyway**.

---

## Build

```powershell
.\build_exe.cmd
```

This runs the C# compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), so
there's nothing to install. The result is `dist\VDS-USB.exe`. The source sticks to C# 5, which is what that compiler accepts.

---

## Using It

1. Plug in the cable and turn the ignition **on** (engine running is fine for measured values).
2. Pick the **port** and the **address word**, for example `01` for the engine or `46` for the central comfort module.
3. **Connect.** VDS-USB sends the address at 5 baud, waits for the `55` sync byte and the keywords, and reads the
   identification. The ID, coding and workshop code appear at once.
4. Pick a function on the left and press **Run** (or double-click it). Esc stops continuous functions (04, 08, 25)
   and long dumps.
5. **Disconnect (06)** when finished. The module drops the link on its own about a second after the PC stops talking.

If the connection fails, the trace at the bottom shows how far it got:

| Trace Says | Usually Means |
|---|---|
| `No echo from the cable` | No 12 V on the K-line: ignition off, or the cable isn't seated |
| `No sync byte 0x55` | Wrong address, wrong baud rate, or that module isn't fitted. The baud list is tried in turn |
| `Wrong complement` / `Echo mismatch` | Timing or noise: set the FTDI latency to 1 ms. Raise `t_r6` a little |
| `Timeout waiting for block start` | The module stopped answering: usually a long pause, or the ignition went off |
| `The K-line is held low` | No 12 V on the K-line (ignition off, cable not seated, OBD socket fuse), or a module is pulling the line down |
| `Another tester is on the K-line` | Something else on the line keeps sending 5-baud wake-ups, and every session drops when it does. VDS-USB times its wake-ups into the gaps, so short jobs work; for long dumps, find and disconnect it. A cluster immobiliser looking for an engine ECU that isn't there (standalone ECU) does this |

> **Baud rate:** the DOS version measured the speed from the sync byte's bit timing. A USB cable can't do that, so
> VDS-USB tries `BaudTry_1…6` in turn (9600, 10400, 4800 by default). If a module only connects at an unusual speed,
> add it in Configuration.

---

## Dumping A Module's Memory

This is the reason VDS-USB has functions 30 and 31: getting a module's ROM and EEPROM out to study them.

1. Connect to the module and run **01**. Note the part number and coding. Then run **02** to read the faults.
2. **30 – Dump memory to .bin:** choose **ROM / EEPROM (03)**, `$0000`–`$FFFF`, 8 bytes per request, Run.
3. If the `.map` shows everything **REFUSED**, the module wants a login. Run **11** with its login code, then dump
   again. Also try a smaller range, the **serial EEPROM (19)**, or fewer bytes per request.

> **Comfort (46), central locking (35) and central electrics (09) modules** keep their settings in a serial EEPROM.
> Log in first (**11**: `19283` for 46/35, `21318` for 09, workshop code `222`), then read it with **26** or **30 →
> Serial EEPROM**, 8 bytes per request. Function 22 reads a different memory and is always refused on these modules.
> VDS-USB fills these values in when it's connected to one of those addresses.
4. **31 – Full module dump** collects everything the module will give in one go. If the module stops answering part
   way, VDS-USB wakes it up again, sends the login again and carries on. `report.txt` is saved even if the dump stops.

Files go to `Dumps\<part number>_addr<XX>_<date>_<time>\` next to the exe:

| File | Contents |
|---|---|
| `ROM.bin`, `SEEPROM.bin`, `RAM.bin` | The memory, starting at the address given in the `.map`. Refused bytes are `0xFF` |
| `*.map` | Which address ranges were read and which were refused |
| `report.txt` | ID, coding, faults, every group that answered (raw and decoded), every adaptation channel |

> **Speed:** KW1281 has every byte answered with a complement, so a full 64 KB at 8 bytes per request takes a long
> time. The status bar shows the time left. **Limit:** KW1281 addresses are 16-bit, so each memory type tops out at 64 KB.

Option bits in body modules (one-touch windows, comfort close, mirror fold and so on) often sit in **coding** or
**EEPROM**, not in the program ROM. Check those first.

---

## Cluster Patches (40) And Key Learning (41)

For the VDO cluster with software VWK503MH (ROM id 00AE, e.g. 3B0920929A). Connect to address `17`, pick 40 and tick:

| Option | What it does |
|---|---|
| Fast needle sweep | Needles and warning LEDs sweep at ignition-on with no wait (gauges live after about 1.7 s, real warnings not hidden). After the power was cut, the sweep follows the needle homing at once instead of the ROM's slow 1.9 s creep |
| Clock over CAN | The cluster takes the time from a CAN frame (comfort ID `$6E7` at 100 kbit/s, powertrain `$6C0` at 500 kbit/s, or both) |
| Welcome at ignition-on | Your text, 6 characters in the odometer row and 4 in the clock (7-segment letters). With the sweep ticked it shows only while the needles sweep (3 s at ignition-on without the sweep), and is cleared at ignition-off. On the Passat-type cluster the 6-character display is the mileage one |
| Key learning without engine ECU | Opens the cluster's key-learning gate when no engine ECU answers, and keeps it open whatever else is loaded |

The label under the options shows the image that will be written, its size, its patch slots (the cluster has 6) and its
SHA. Run (F5) unlocks the cluster, backs up $04F6-$07FF to the dumps folder, switches the old patch off, writes and reads
back every byte, and writes the checksum last: a stopped upload leaves the cluster on stock code. **Then pull the cluster
fuse (or the battery) for about 10 s**: the patch loads only at a CPU reset. "Restore backup..." puts a saved backup back,
"Switch all patches off" returns the cluster to stock.

Function 41 logs in with the SKC once (a wrong code counts toward the cluster's lock-out), reads adaptation channel 21 and
tests it ("Check gate"). "Learn keys" saves the key count; then switch the ignition on with each key in turn.

Every image is built and checked offline by `tools/re/cluster_re/export_app_images.py` (loader rules and a 65C02
emulator run of each feature) and stored in `src/ClusterImages.cs`.

## Comfort And Door Settings (42)

For the Golf/Bora Mk4 comfort module 1C0959799 (address `46`) and the door modules behind it. Connect to `46` with the
ignition on, pick 42 and Run (F5): the page logs in (19283), reads the option bytes and ticks what is on now. Only bits
whose effect was read from the module's own firmware are offered; hover over an option for the byte and bit. "(M)" means
the code path is clear but the real-world name is inferred.

| Group | Options |
|---|---|
| Locking | Auto-lock when driving off (ch 3), auto-unlock when the key is pulled (ch 4), deadlock (SAFE), boot button opens the boot |
| Alarm, horn and lights | Alarm armed on lock (ch 5), horn on lock / unlock (ch 7 / 6), indicators flash on lock / unlock (ch 9 / 8) |
| Windows and convenience | Convenience open/close, by holding the remote, and with the key in |
| Mirrors | Heated mirrors (with the rear window heater), mirror fold with the selector (folding mirrors only), passenger mirror adjusts with the driver's |

"Apply changes..." lists every byte it will write (old -> new) and every adaptation channel it will save, and asks first.
It then reads the car again and writes nothing if the values differ from that list, backs up the whole CCM EEPROM (and each
door it touches) to the dumps folder, and reads back every byte. Options with an adaptation channel are saved through the
channel. The other CCM bits are written to all three copies (lowest first, so a stopped write still leaves a valid vote),
and the CCM is then made to reload them by saving channel 7 again with its current value. **Door options take effect after
the door restarts** (pull its fuse or the battery for about 10 s): the doors read their coding only at power-up.
"Restore backup..." puts back the bytes this page manages from a backup it made.

Bit meanings: the comfort module and door sections of [`docs/02_reverse_engineering.md`](docs/02_reverse_engineering.md).

## How The Patches Work

Every patch is written out as pseudocode in [`docs/05_patch_pseudocode.md`](docs/05_patch_pseudocode.md): what it
hooks, what it keeps in RAM, step-by-step logic with the real addresses in comments, its limits, and whether it has
been proven on a car.

| Patch | Module | Hook | Proven on a car? |
|---|---|---|---|
| Fast needle sweep | cluster | stepper dispatcher + lamp task, every 25 ms | yes |
| Clock over CAN | cluster | one CAN receive handler pointer + lamp task | not yet |
| Welcome text | cluster | display-block send routine | built-in text yes, CAN frames not yet |
| Comfort slot keeper | cluster | lamp task: keeps the comfort receive slot on our ID | slot restored, handler not yet |
| Key learning without engine ECU | cluster | one ROM byte (`CLC` → `SEC` in the channel-21 gate) | not yet |
| Fold mirrors on lock / unfold on unlock | driver's door | the door's EEPROM patch hook, every 2 ms | not yet |
| Gauges (code loaded at power-up) | cluster | a loader in the image; the AirLift sends the gauge code over CAN after each power-up ([06](docs/06_cluster_gauges_and_wheel_controls.md)) | not yet |
| CCM code hook (pin finder, then leaving-home lighting) | comfort module | the CCM's EEPROM code hook ($1103 bit 4) | not yet |

The page also lists where older notes in `docs/` and `tests/` disagree with the current build scripts.

---

## Settings

**Configuration** opens every setting with its description, and saves to `VDS-USB.cfg` next to the exe in VD.CFG format:

| Key | Default | Meaning |
|---|---|---|
| `COMPort` | | Port name (`COM7`). A number from an old VD.CFG becomes `COMn` |
| `StartBaud` / `BaudFixed` / `BaudTry_1…6` | AutoDetect / 9600 / 9600, 10400, 4800 | Baud list tried in turn, or one fixed rate |
| `ConnectRetries` | 3 | Rounds of the baud list before giving up |
| `KLineEcho` | JA | The cable reads back what it sends (all KKL cables do) |
| `DTR` / `RTS` | NEIN / JA | Modem lines, as VDS-PRO set them. Some cables need DTR on for power |
| `t_r0_usec` | 600000 | Idle before the 5-baud address (≥ 400 ms) |
| `t_r4_usec` | 40000 | Wait before answering keyword 2 (25–50 ms) |
| `t_r6_usec` / `t_r6_ack_usec` | 1024 | Gap between bytes (1–50 ms) |
| `t_r6max_usec` | 150000 | Byte timeout inside a block (≤ 200 ms) |
| `t_rb_usec` / `t_rb_ack_usec` / `t_rb_idle_usec` | 60000 / 30000 / 600000 | Gap between blocks: normal, before ACK, keep-alive |
| `t_rbmax_usec` | 1100000 | Block timeout |
| `t_rkmax_usec` | 800000 | Timeout for the sync byte after the address |
| `NewMWGroupPreAck` | JA | Send an ACK before switching measured-value group |
| `HugeMWDisplay` / `HexMWDisplay` | JA / JA | Large value boxes, group 0 in hex |
| `LogMode` / `LogTimeStamp` / `LogFileMode` | HexDump / Sec100 / Overwrite | Log format |
| `MemChunk` | 8 | Bytes per memory-read request (1–64) |
| `DumpFolder` | | Where dumps go. Empty = `Dumps` next to the exe |

---

## Documentation

| Document | What |
|---|---|
| [`README.md`](README.md) | This page: what VDS-USB does, setup, functions and patches |
| [`docs/01_reads_and_firmware.md`](docs/01_reads_and_firmware.md) | Golf Mk4 K-line diagnostics on the car: what was read and how, the read-only guard, memory dumps per module, the door units, VDS-USB 1.0.4 fixes |
| [`docs/02_reverse_engineering.md`](docs/02_reverse_engineering.md) | Reverse engineering of the VDO cluster, the comfort module and the door units: memory maps, the immobiliser, the patch loaders, option bits |
| [`docs/03_cluster_immo_hardware_fix.md`](docs/03_cluster_immo_hardware_fix.md) | Turning the cluster immobiliser off in hardware (3B0920929A, VDO V04), for cars with a standalone engine ECU |
| [`docs/04_airlift_can_display_clock.md`](docs/04_airlift_can_display_clock.md) | Cluster clock and welcome text over CAN from the AirLift controller: images, wiring, frames, timing, bench test |
| [`docs/05_patch_pseudocode.md`](docs/05_patch_pseudocode.md) | Every patch as pseudocode, with its hooks, limits and car-test status |
| [`docs/06_cluster_gauges_and_wheel_controls.md`](docs/06_cluster_gauges_and_wheel_controls.md) | Live gauges on the cluster LCDs and steering wheel controls (Haldex mode, air suspension) with the AirLift and MQB wheel controller: setup, pairing, what each item shows, frames, status |
| [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) | Licence of the kw1281test code used for the VDO seed/key |

Sensitive values (SKC, secrets, VINs, key and immobiliser IDs) are given by address only. The raw dumps, logs and
analysis tools mentioned in the documents stay local and are not in this repository.

## Project Layout

| Path | What |
|---|---|
| [`src/KLine.cs`](src/KLine.cs) | The cable layer: 5-baud wake-up, echo handling, timed reads |
| [`src/Kw1281.cs`](src/Kw1281.cs) | KW1281 blocks, the wake-up sequence, every function's request and answer |
| [`src/MeasuredValueFormulas.cs`](src/MeasuredValueFormulas.cs) | Measured-value types and their units |
| [`src/Dumper.cs`](src/Dumper.cs) | Memory dumps and the full module dump |
| [`src/MainForm.cs`](src/MainForm.cs) | The window |
| [`src/VdoCluster.cs`](src/VdoCluster.cs), [`src/ClusterImages.cs`](src/ClusterImages.cs) | VDO cluster unlock, patch upload, key learning; the patch images (generated) |
| [`src/ComfortSettings.cs`](src/ComfortSettings.cs) | Comfort module and door option bits, read / write / reload / restore (function 42) |
| [`src/VdoKey.cs`](src/VdoKey.cs), [`src/VdoCodes.cs`](src/VdoCodes.cs) | VDO cluster seed/key and unlock codes, from kw1281test (MIT, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)) |
| [`src/Worker.cs`](src/Worker.cs) | The background thread that owns the cable and sends keep-alives |
| [`src/Config.cs`](src/Config.cs) | Settings in VD.CFG format |
| [`src/Format.cs`](src/Format.cs), [`src/ProtocolLog.cs`](src/ProtocolLog.cs), [`src/Tables.cs`](src/Tables.cs), [`src/Timing.cs`](src/Timing.cs) | Text output, log file, menus, 1 ms timing |
| [`build_exe.cmd`](build_exe.cmd) | Builds `dist\VDS-USB.exe` |

---

## Not Included (Yet)

| VDS-PRO Feature | Why |
|---|---|
| Script language (`VD.SCR`: REPEAT, END, DELAYMS, EEPROM …) | Not needed for day-to-day use. The raw block tool (99) covers one-off commands |
| 15 Readiness code | Not added yet |
| Help file `VD.HLP` | Compressed Turbo Vision help. The menus and settings carry the useful text instead |
| "Measured" baud detection | Can't be done through a USB cable. The baud list is tried instead |
| Measured-value curve interpolation | Only used when a module sends a curve with the value. The raw bytes are still shown |

---

## Credits

| Project | Used For |
|---|---|
| **VDS-PRO** by Glindemann Marketingservice (1998) | The example this program follows: its functions, numbering, settings and screen layout |
| [blafusel.de – KW1281](https://www.blafusel.de/obd/obd2_kw1281.html) | Florian Schäffer's write-up of the KW1281 protocol (German) |
| [kw1281test](https://github.com/gmenounos/kw1281test) by Greg Menounos (MIT) | VDO cluster seed/key and unlock codes (`src/VdoKey.cs`, `src/VdoCodes.cs`); licence in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) |

## Related Reading

| Link | What |
|---|---|
| [kw1281test](https://github.com/gmenounos/kw1281test) | Greg Menounos' command-line KW1281 tool, with cluster and immobiliser utilities |
| [can2gauge](https://github.com/Forbes-Automotive/can2gauge) | Forbes Automotive gauge with K-line support |

> Not affiliated with Glindemann Marketingservice, Volkswagen AG or Audi AG. Use at your own risk: coding,
> adaptation and EEPROM writes change how a module behaves. Write down the original values first.

---

## History

| Version | Date | Changes |
|---|---|---|
| 1.1.0 | 2026-12-12 | **Comfort and door settings (42)**: comfort module and front-door options as checkboxes, from bits read in the firmware; exact-byte confirmation, backup, triple-copy write order, CCM reload and read-back. **Cluster patches (40)** and **cluster key learning (41)** for the VDO VWK503MH cluster: fast needle sweep, clock and welcome text over comfort or powertrain CAN, key learning without an engine ECU, as checkboxes; backup, safe write order and read-back as tested on the car. VDO seed/key and unlock codes from kw1281test (MIT) |
| 1.0.4 | 2026-12-11 | Car test fixes (Golf Mk4: 1C0959799B comfort module, 3B0920929A cluster). Connect reads only the module's own ID; function 01 wakes the module again and reads every further ID page (comfort module: all four door modules; cluster: VIN + immobiliser ID). 1.0.3 read them on connect, and a dropped link on any page failed the whole connect; a page that fails now re-opens the link and keeps what was read. Each ID page on its own line. Umlauts in the HD44780 codes modules send for the 1551/1552 display (E1 ä, EF ö, F5 ü, E2 ß). The K-line is checked before each wake-up: "held low" is reported as such instead of "no sync byte", and recovery waits up to 3 min for it. **Another tester on the line** (e.g. a cluster immobiliser that keeps waking a missing engine ECU) is detected from its line breaks and wake-ups are started in its gaps. Memory dumps: bytes lost to a dropped link are retried and listed as LOST in the .map, apart from REFUSED (NAK); a short answer carries on from the first byte not sent |
| 1.0.3 | 2026-12-09 | Identification: bit 7 of a text block's first byte is the "more ID data" flag, not part of the text (the part number no longer starts with a stray character). Further ID pages are read with another ID request and shown on the second line |
| 1.0.2 | 2026-12-08 | Identification read the VDS-PRO way: a block starting with `00` is the coding, everything else is text (umlauts no longer break the part number, coding and WSC). Adaptation channels show the values the module sends with them. Text-only groups (e.g. 080) are shown as text. Full dump lists the raw ID blocks |
| 1.0.1 | 2026-12-07 | Login is remembered and sent again after a reconnect. Full dump carries on after a dropped link and always saves its report. Comfort/locking modules: login and serial EEPROM filled in, 8 bytes per read by default, clearer "refused" messages |
| 1.0.0 | 2026-12-05 | First release. USB K-line cables, all the usual functions, measured values, memory dump, full module dump, raw block |
