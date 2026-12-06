<div align="center">

# VDS-USB

### KW1281 Diagnostics For Older VW And Audi Modules, From A USB K-Line Cable On Windows

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078d4)
![Protocol](https://img.shields.io/badge/protocol-KW1281%20K--line-8a2be2)
![Cable](https://img.shields.io/badge/cable-USB%20KKL%20(FTDI)-orange)
![Formulas](https://img.shields.io/badge/formulas%20verified-256%20types%20%C3%97%2065%2C536-2ea44f)
![Install](https://img.shields.io/badge/install-nothing-blue)
![Status](https://img.shields.io/badge/status-first%20release%2C%20car%20testing-yellow)

**by [Forbes Automotive](https://github.com/Forbes-Automotive)** · a Windows rewrite of **VDS-PRO** (Glindemann Marketingservice, 1998)

</div>

---

## The Short Version

VDS-PRO was a DOS diagnostic program for VW and Audi control units that talk **KW1281** over the K-line: engine
ECUs, gearboxes, ABS, airbags, clusters, comfort and window modules from the 1990s and early 2000s. It still works,
but only on a PC with a **real serial port, booted into real DOS**. That's close to impossible to set up now.

VDS-USB is the same tool rebuilt as a single Windows `.exe` for a cheap **USB K-line cable**:

| | VDS-PRO (DOS) | VDS-USB |
|---|---|---|
| Runs on | MS-DOS only (refuses to start under Windows) | Windows 10 / 11 |
| Interface | 8250/16550 UART at COM1–4, driven register by register | Any COM port, including USB "KKL" cables |
| Functions | 00–27 | The same 00–27, plus memory dumps and a raw-block tool |
| Measured values | 256-entry formula table | **The same table**, checked against the original code for every input |
| Settings | `VD.CFG` | The same keys. An old `VD.CFG` is read on first start |
| Install | Boot floppy, `VAG.BAT` | Copy one `.exe` |

> **VDS-PRO's own program is not in this repo.** It was taken apart to rebuild it. Nothing from it is shipped except
> the menu texts, the protocol behaviour and the measured-value formulas, which this program needs to show the same results.

---

## Why It Had To Be A Rewrite

The obvious fix for an old serial-port tool is a USB-serial adapter. That doesn't work here, and the reason is in the
code. VDS-PRO never asks DOS or the BIOS for the serial port. It drives the PC hardware directly:

| What It Touches | Where In `VDC_E.EXE` | What It Does |
|---|---|---|
| The UART chip | Segment `12c1`; port addresses held at `DS:0FD0`–`0FE2` (base +0 … +6) | Reads and writes the data, IER, IIR, LCR, MCR, LSR and MSR registers with `in`/`out` |
| The interrupt controller | `12c1:0001` (handler), `12c1:0612` (open) | Hooks IRQ 3/4 through the 8259 PIC at ports `20h`/`21h` and `A0h`/`A1h` |
| The PC timer chip | Segment `125d` | Reprograms the 8253 (ports `40h`/`43h`) for microsecond timing. On each tick it toggles the UART's **BREAK** bit to send the 5-baud wake-up address |
| Echo and complement checks | `12c1:0030`, `12c1:0161` | Reads back every byte it sends and checks the module's complement |
| Line setup | `12c1:07be` | MCR = `0x0A`: RTS on, DTR off, OUT2 on |

A USB adapter has no 8250 at an I/O address, and Windows doesn't let programs run `in`/`out` anyway. So the bottom
layer was rewritten on the Windows serial API (`src/KLine.cs`): BREAK on/off for the 5-baud bits, and ordinary reads
and writes for the rest. Everything above it, meaning the protocol, the functions and the formulas, was rebuilt from the binary.

---

## What Came Across From The Original

### Commands

These are the block titles in VDS-PRO's command builder (segment `10c2`), with the same data layouts:

| Function | Block Sent | Answer |
|---|---|---|
| Keep-alive | `09` | `09` |
| 01 Control unit ID | `00` | `F6` text blocks, then a coding block |
| 02 Read faults / 05 Clear faults | `07` / `05` | `FC` (code hi, code lo, status) × n |
| 03 Actuator test | `04 00` | `F5` actuator number |
| 04 Basic settings / 08 Measured values | `28` / `29` + group (`11` / `12` for group 0) | `E7` / `F4` (type, a, b) × 4 |
| 06 Close | `06` | none |
| 07 Coding | `10` + coding (15 bit) + workshop code (17 bit) | New ID blocks |
| 09 Single value | `08` + channel | value block |
| 10 Adaptation read / test / save | `21` / `22` / `2A` + channel, value, WSC | `E6` |
| 11 Login | `2B` + code + WSC | `09` accepted / `0A` refused |
| 20, 25 RAM read | `01` + count + address | data |
| 21, 22 ROM / EEPROM read | `03` + count + address | data |
| 26 Serial EEPROM read | `19` + count + address | data |
| 23 / 27 EEPROM write | `0C` / `1A` + 1 + address + value | `09` |
| 24 User function | `1B` + 2 bytes | any |

The coding block in the ID is decoded the same way as VDS-PRO's `10c2:0001`. Both the 4-byte (7-bit coding) and the
5-byte (15-bit coding) variants are handled, and coding is written back in the matching format.

### Measured-Value Formulas

VDS-PRO turns each (type, a, b) triple into text with one of ~100 small routines, picked from a 256-entry table at
`DS:100C`. Types `01`–`4B` and `80`–`99` have formulas, and anything else prints as `nw.. mw..`. All of them were
ported to `src/MeasuredValueFormulas.cs` with the same integer maths, clamps, rounding and print widths. For example:

| Type | Formula | Shows |
|---|---|---|
| `01` | ((a·b + 25) / 50) · 10 | ` 820/min` |
| `04` | (b − 127) · a / 10, sign picks BTDC/ATDC | ` 6.0°v.OT` |
| `05` | a · (b − 100) / 10 | ` 87.5 °C` |
| `0A` | b < a | `cold` / `warm` |
| `10` | bits of b, masked by a | ` 10110001 ` |
| `25` | key a·256 + b in a 421-entry status-text table inside the EXE | `idling`, `part load`, `ADP OK` |

**How they were checked:** the original EXE was loaded into a 16-bit x86 emulator and every formula routine was run
for all 65,536 (a, b) pairs. The C# port gives **identical text in all 256 × 65,536 cases**. A deliberately wrong
constant was caught by the same test, which shows the check has teeth. The scripts are in [`tools/re`](tools/re).

### Timings And Settings

The KW1281 timings (`t_r0`, `t_r4`, `t_r6`, `t_rb`, `t_rbmax`, `t_rkmax` …), the baud-rate list, connect retries,
display options and log options have the same names and meanings as in `VD.CFG`. The settings window shows VDS-PRO's
own description next to each one.

---

## Features

| Feature | Detail |
|---|---|
| All VDS-PRO functions | 01–11 and 20–27, numbered as in VDS-PRO and the VAG 1551/1552 testers |
| 00 Automatic test | Choose address `00` and Connect: every system is called in turn and its faults are read |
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
4. **31 – Full module dump** collects everything the module will give in one go.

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

## Project Layout

| Path | What |
|---|---|
| [`src/KLine.cs`](src/KLine.cs) | The new bottom layer: 5-baud address by BREAK, echo handling, timed reads |
| [`src/Kw1281.cs`](src/Kw1281.cs) | KW1281 blocks, the wake-up sequence, every function's request and answer |
| [`src/MeasuredValueFormulas.cs`](src/MeasuredValueFormulas.cs) | VDS-PRO's 256 measured-value formulas, verified |
| [`src/Dumper.cs`](src/Dumper.cs) | Memory dumps and the full module dump |
| [`src/MainForm.cs`](src/MainForm.cs) | The window |
| [`src/Worker.cs`](src/Worker.cs) | The background thread that owns the cable and sends keep-alives |
| [`src/Config.cs`](src/Config.cs) | Settings in VD.CFG format |
| [`src/Format.cs`](src/Format.cs), [`src/ProtocolLog.cs`](src/ProtocolLog.cs), [`src/Tables.cs`](src/Tables.cs), [`src/Timing.cs`](src/Timing.cs) | Text output, log file, menus, 1 ms timing |
| [`tools/re`](tools/re) | The disassembly, emulator and verification scripts (bring your own `VDC_E.EXE`) |
| [`build_exe.cmd`](build_exe.cmd) | Builds `dist\VDS-USB.exe` |

---

## Not Ported (Yet)

| VDS-PRO Feature | Why |
|---|---|
| Script language (`VD.SCR`: REPEAT, END, DELAYMS, EEPROM …) | Not needed for day-to-day use. The raw block tool (99) covers one-off commands |
| 15 Readiness code | Its request hasn't been traced in the binary yet |
| Help file `VD.HLP` | Compressed Turbo Vision help. The menus and settings carry the useful text instead |
| "Measured" baud detection | Can't be done through a USB cable. The baud list is tried instead |
| Measured-value curve interpolation | Only used when a module sends a curve with the value. The raw bytes are still shown |

---

## Credits

| Project | Used For |
|---|---|
| **VDS-PRO** by Glindemann Marketingservice (1998) | The original program: functions, protocol handling, timings and measured-value formulas |
| [Capstone](https://www.capstone-engine.org) | Disassembling the 16-bit DOS code |
| [Unicorn](https://www.unicorn-engine.org) | Running the original formula routines to check the port against them |

## Related Reading

| Link | What |
|---|---|
| [blafusel.de – KW1281](https://www.blafusel.de/obd/obd2_kw1281.html) | Florian Schäffer's write-up of the KW1281 protocol (German) |
| [kw1281test](https://github.com/gmenounos/kw1281test) | Greg Menounos' command-line KW1281 tool, with cluster and immobiliser utilities |
| [can2gauge](https://github.com/Forbes-Automotive/can2gauge) | Forbes Automotive gauge with K-line support |

> Not affiliated with Glindemann Marketingservice, Volkswagen AG or Audi AG. Use at your own risk: coding,
> adaptation and EEPROM writes change how a module behaves. Write down the original values first.

---

## History

| Version | Date | Changes |
|---|---|---|
| 1.0.0 | 2026-12-05 | First release. USB transport, all VDS-PRO functions, verified formulas, memory dump, full module dump, raw block |
