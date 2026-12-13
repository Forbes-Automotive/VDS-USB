# Golf Mk4 K-line diagnostics, 11 Dec 2026: what was read, how, and what VDS-USB does

Part 1 of 2. This document covers the reads on the car, the test method, the memory dumps and the
VDS-USB 1.0.4 release. The code-level work on the dumps (disassembly, region maps of the cluster and
comfort-module firmware) is in [02_reverse_engineering.md](02_reverse_engineering.md) and is only
summarised here.

**Nothing was written to any module all day.** Every request title that left the laptop is listed in
section 2.4, and all of them are reads, logins, ACKs or the end-of-session block.

Sensitive values are given by address only: the cluster's SKC (EEPROM $010A, stored 3 times), its secret
blocks ($0070, $0090, $00B0, and the RAM copy at $0100), the immobiliser ID and the VINs. The dump files
themselves contain all of these. Keep them off the internet.

Contents

1. [Summary](#1-summary)
2. [Setup and method](#2-setup-and-method)
3. [Function flows on the car](#3-function-flows-on-the-car)
4. [Memory reads per module](#4-memory-reads-per-module)
5. [Door control units](#5-door-control-units)
6. [VDS-USB 1.0.4](#6-vds-usb-104)
7. [Still to do / pending](#7-still-to-do--pending)
8. [Appendix: index of every run and dump](#appendix-index-of-every-run-and-dump)

---

## 1. Summary

### 1.1 What was achieved

* Every read function of VDS-USB was run against the two K-line modules on the car: identification, faults,
  measuring groups, single values, adaptation read, login, keep-alive, the three memory reads, the full
  dump and reconnect. Section 3 lists each one with its result.
* Nine problems in the app were found on the car and fixed, plus one in the test harness: ten items in
  all. The app fixes went into **VDS-USB 1.0.4**, released the same day (section 6).
* The cause of the dropped sessions was found: the cluster's immobiliser sends a 5-baud $01 wake-up about
  every 10.4 s while the ignition is on. VDS-USB now detects it and starts its own wake-ups in the gaps.
* **Cluster:** unlocked with the VDO custom commands (`1B 80`, `1B 9D`, seed/key to access level 7). The
  complete 2 KB EEPROM was read (master backup). The CPU memory map behind `1B 86` was probed and the fixed
  ROM ($4000-$7FFF) and bank 1 were dumped with 0 bytes lost.
* **Comfort module:** after login 19283, title 19 turned out to be a gateway with the address format
  `[P][module][12-bit offset]`. The module's own EEPROM, the EEPROMs of all four door modules (over the
  comfort CAN) and 4 KB CPU windows of the comfort module and the doors were dumped with 0 bytes lost.
* **Door modules:** identified, their EEPROMs backed up, and the top of their flash read. Two spare units
  were opened and photographed (section 5.3).

### 1.2 Modules on the car

| Addr | Module | Part number | Software | Coding | WSC | Baud | Reached |
|---|---|---|---|---|---|---|---|
| $17 | Instrument cluster, "KOMBI+WEGFAHRSP VDO V04" (Passat-type VDO, immobiliser inside) | 3B0920929A | VWK503MH 09.00 ("VW/Sk MH ROM-Maske") | 00411 | 00000 | 10400 | K-line, 5-baud wake-up |
| $25 | Immobiliser address | (answers with the text "Bitte Adresse 17 eingeben") | it is the cluster | - | - | 10400 | K-line; faults NAK |
| $46 | Comfort module, "6G Komfortgerät HLO 0003" | 1C0959799B | HLO 0003; group 080 "HLO-KSG 06.09.03 2.9 5.2 0001 0001" | 00259 | 01266 | 9600 | K-line, 5-baud wake-up |
| via $46 | Driver door (FS, J386) "6G Türsteuer.FS" | 1C2959802A | KLO 0202 | - | - | CAN 100 kbit/s | comfort-module ID page 2, title-19 module 2 |
| via $46 | Passenger door (BF, J387) "1X Türsteuer.BF" | 1C2959801A | KLO 0002 | - | - | CAN 100 kbit/s | ID page 3, module 3 |
| via $46 | Rear left (HL, J388) "1X Türsteuer.HL" | 1C0959811A | KLO 0002 | - | - | CAN 100 kbit/s | ID page 4, module 4 |
| via $46 | Rear right (HR, J389) "1X Türsteuer.HR" | 1C0959812A | KLO 0002 | - | - | CAN 100 kbit/s | ID page 5, module 5 |

Not answering: the engine ECU (aftermarket, no K-line, no immobiliser) and every other address on the
standard scan list ($01 $02 $03 $08 $09 $12 $14 $15 $16 $18 $22 $24 $26 $34 $35 $36 $37 $41 $45 $47 $55 $56
$65 $66 $75 $76). $46 did not answer in the 11:32 scan either; that was VDS-USB 1.0.3's connect bug
(section 6.1, item 1), not the module.

The driver door is the -802 (right-hand) part, so the car is right-hand drive.

The cluster's second ID page holds the VIN and the immobiliser ID (values not shown here). The comfort
module's further ID pages are the four door modules. The door ID strings are stored in each door's own
EEPROM at offset $1B5.

### 1.3 Fault memory (read only, not cleared)

Cluster $17, 8 entries, the same in every read of the day:

| Code | Status | Elab. | Sporadic | Usual VAG text (not decoded by VDS-USB) |
|---|---|---|---|---|
| 00562 | $1E | 30 | | Oil level/temperature sensor G266 |
| 00779 | $9E | 30 | yes | Outside air temperature sensor G17 |
| 00779 | $9D | 29 | yes | (same) |
| 01177 | $C0 | 64 | yes | Engine control unit |
| 01312 | $A5 | 37 | yes | Drivetrain data bus |
| 01336 | $A5 | 37 | yes | Comfort data bus |
| 01336 | $B1 | 49 | yes | (same) |
| 01336 | $D0 | 80 | yes | (same) |

Comfort module $46: 11 entries in the raw title-07 read at 11:58, **12 entries** in the full dump at 12:50
(01299 was new). The 12:50 list:

| Code | Status | Elab. | Sporadic | Usual VAG text |
|---|---|---|---|---|
| 01336 | $50 | 80 | | Comfort data bus |
| 01334 | $B1 | 49 | yes | Door control module rear right J389 |
| 01333 | $B1 | 49 | yes | Door control module rear left J388 |
| 01332 | $B1 | 49 | yes | Door control module passenger J387 |
| 01299 | $B1 | 49 | yes | Diagnostic interface for data bus J533 |
| 01134 | $B1 | 49 | yes | Alarm horn H12 |
| 01135 | $A4 | 36 | yes | Interior monitoring sensors |
| 00928 | $9B | 27 | yes | (not looked up) |
| 01359 | $9B | 27 | yes | (not looked up) |
| 00934 | $A3 | 35 | yes | (not looked up) |
| 00934 | $3E | 62 | | (not looked up) |
| 00930 | $9B | 27 | yes | (not looked up) |

The text column is the usual VAG meaning of the code number, given for orientation only. It was not
checked against this module's own fault table.

---

## 2. Setup and method

### 2.1 Hardware and software

| Item | Value |
|---|---|
| PC | Laptop, Windows |
| Interface | FTDI K-line cable on COM2, latency timer 1 ms, powered from OBD pin 16. Cable echoes its own bytes (`echo=True`); DTR off, RTS on |
| App | VDS-USB 1.0.4 (built during the day as the fixes went in; released at the end) |
| Harness | `tools\kltest\KlTest.exe`, a console program that runs the same classes as the app (`KLine`, `Kw1281`, `Dumper`, `Worker`, `Format`) so every read path can be run unattended and logged |
| Baud lists | cluster runs 10400 / 9600 / 4800, comfort-module runs 9600 / 10400 / 4800 (the rate that worked is tried first) |
| Car | Golf Mk4 (2002), Passat-type VDO cluster 3B0920929A, comfort module 1C0959799B gatewaying four door modules on the 100 kbit/s fault-tolerant comfort CAN, aftermarket engine ECU |

### 2.2 KlTest commands used

| Command | What it does |
|---|---|
| `scan` | Every address on the list: connect, ID, faults, end |
| `probe <addr>` | 01 (all ID pages, twice), 02, 08 groups 0-12 + 3 live repeats, keep-alive, 09 ch 0-3, 10 ch 0-5, memory reads before login (26/21-22/20/25 at fixed addresses), 11 login (known codes only), the same memory reads after login, a link-drop test (3 s silence, reconnect, re-login), 06 |
| `groups <addr> <g...>` | 08 for the listed groups in one session |
| `dump <addr>` | Flow 31 without memory: ID, faults, groups 0-255, adaptation channels 1-99 |
| `mem <addr> <19/03/01> <from> <to>` | Flow 30: range read to `.bin` + `.map` (login first when the code is known) |
| `map <addr> 19` | One byte every 256 bytes over $0000-$FFFF: page map of readable/refused areas |
| `raw <addr> <title> [hex] / ...` | Single requests, read-only titles only, several separated by `/` |
| `listen <s>` | Passive: is the line powered, and does another tester use it |
| `vdo <addr> info / eeprom / mem / peek / nec / watch` | VDO cluster: unlock, then EEPROM read (title 19), CPU memory read (`1B 86`), bank probe, NEC display-ROM read (`1B A6`), or immobiliser-RAM polling |
| `idle <addr> <s>`, `scan --all` | Keep-alive soak and full $01-$7F scan: **not run yet** (section 7) |

Most runs used a 22 s listen before the first wake-up (`--learn`), so another tester on the line is seen
before VDS-USB sends anything.

### 2.3 The read-only guard

Every block goes through `Kw1281.Send`, which calls the harness's `OnBlock("TX")` handler **before the first
byte is written**. The handler throws for any request title that is not on the read-only list, so a
coding, adaptation save, basic setting, actuator test, fault clear or memory write can never reach the
K-line from the harness, whatever is typed.

| Allowed title | Meaning |
|---|---|
| $00 | read ID |
| $01 | RAM read |
| $03 | ROM/EEPROM read |
| $06 | end output |
| $07 | read faults |
| $08 | single value |
| $09 | ACK |
| $12 | read group 0 |
| $19 | serial EEPROM read |
| $21 | adaptation read |
| $29 | read group |
| $2B | login |

* **Logins** are only sent where the code is known and harmless: $46 and $35 (19283, WSC 222), $09 (21318,
  WSC 222). Never on the engine, immobiliser or cluster.
* **VDO custom title $1B** passes only inside the `vdo` command and only in these forms: `1B 80`, `1B 84`,
  `1B 9D`, `1B 86`, `1B A6`, and `1B 96` with sub-command $01, $02 or $04. `1B 87` (RAM write), `1B 82`
  (reset), `1B A7` and every other custom command are refused before sending.
* `raw` checks the whole request list before it opens the port.

**Self-test** (`KlTest selftest`, no port; any byte that reached the port layer would throw):

| Check | Result (self-test run 11 Dec 18:50 on the harness build with `watch`) |
|---|---|
| All 256 titles with the normal guard | 12 allowed, **244 non-read titles blocked** before sending, 0 problems |
| Title $1B with `vdo` on: 256 first bytes x 8 sub-bytes = 2048 forms | **43 pass** (80, 84, 9D, 86, A6 with any sub-byte = 40, plus 96 01 / 96 02 / 96 04), **2005 blocked** |
| Seed/key port (`VdoKey.cs`) against kw1281test's captured seed/key pairs | **OK** (all pairs match) |

**Guard tests on the day:** `raw 46 05` and `raw 46 2A 01 00 01` (07:00:56, on the non-existent port
COM99) and `raw 46 19 01 00 00 / 2A 01` (12:36:46) were all refused with "BLOCKED (read-only guard): title
xx is not a read" before any port was opened.

### 2.4 What was actually sent (all logs, all day)

Count of every request block (`TX` lines) in `tests\20261211\*.log`, by title:

| Title | Count | | Title | Count |
|---|---|---|---|---|
| $00 read ID | 19 | | $29 read group | 540 |
| $01 RAM read | 21 | | $2B login | 254 |
| $03 ROM read | 244 | | $1B 80 unlock commands | 818 |
| $06 end output | 45 | | $1B 84 software version | 44 |
| $07 read faults | 8 | | $1B 9D EEPROM-read unlock code | 818 |
| $08 single value | 12 | | $1B 86 memory read | 5236 |
| $09 ACK | 13157 | | $1B 96 04 access level | 12 |
| $12 read group 0 | 5 | | $1B 96 01 seed / 96 02 key | 1 / 1 |
| $19 serial EEPROM read | 4375 | | $1B A6 NEC ROM read | 12 |
| $21 adaptation read | 216 | | | |

No $0C/$1A (EEPROM write), $2A (adaptation save), $10 (coding), $04 (basic setting), $05 (clear faults),
`1B 87` or any other write title appears. The counts include the still-running bank-2 dump up to 19:32.

### 2.5 Logging

Each run writes two files to `tests\20261211\`, named `<HHMMSS>_<command>_<args>`:

* `.txt`: the summary (PASS / NAK / FAIL per step, decoded values) ending with
  `RESULT pass=<n> nak=<n> fail=<n>`.
* `.log`: the byte-level trace with a millisecond time stamp, e.g. `00031.370 RX 0F 01 F6 B3 42 ...` and
  `00031.405 TX 03 02 09 03`, plus the connect steps, foreign-tester notes and reconnects.

Memory reads save `<tag>_<from>-<to>.bin` and `.map` in `tests\dumps\<part>_addr<xx>_<date>_<time>\`.
Bytes not read are $FF in the `.bin`. The `.map` lists ranges as `read`, `REFUSED` (the module NAKed) or
`LOST` (the link dropped and the retries did not get it), with the totals on the last line.

Result words used below: **PASS** = the module answered with data or ACK. **NAK** = the module answered
with a refusal block ($0A): the function, channel or address is not supported or not allowed. VDS-USB
reports it as a refusal, and that is correct behaviour. **FAIL** = a transport error (echo mismatch,
wrong complement, bad block length, no echo). Every FAIL on the day was a collision with the cluster's
immobiliser wake-up (section 2.6) and recovered on reconnect.

### 2.6 The other tester on the line, and how VDS-USB avoids it

**What it is.** With the ignition on, the cluster's immobiliser tries to wake an engine ECU on address $01
every ~10.4 s with a 5-baud wake-up on the K/W line. The aftermarket ECU never answers, so it never stops.
Each wake-up pulls the K-line low and cuts whatever session is running. On the FTDI cable it shows up as two
line-break events 0.40 s apart (the $01 byte at 5 baud: 200 ms start bit, one 200 ms high bit, then 1.4 s
low), e.g. `4 foreign line break(s) seen in 22 s: 9.18 9.58 19.58 19.98`. The rest of the immobiliser story
(why it polls, the RAM flag that enables it, what could stop it) is in `tests\cluster_map.md` and
[02_reverse_engineering.md](02_reverse_engineering.md).

Evidence from the day: 40 runs logged foreign breaks in their 22 s listen, almost always 4-6 breaks in two
pairs ~10.4 s apart. A 35 s `listen` at 12:21:11 saw none (line idle high); the next `listen` 48 s later
saw the pairs again and found the line low at its start.

**How VDS-USB handles it (1.0.4, `src\KLine.cs` and `src\Kw1281.cs`):**

1. `KLine` subscribes to the FTDI break event (`PinChanged`, `SerialPinChange.Break`). Breaks during VDS-USB's
   own 5-baud address (2 s window) are ignored; breaks closer than 50 ms to the last one are merged. The last
   64 are kept.
2. `ForeignTester()` groups the breaks of the last 65 s into bursts (a new burst after 2.5 s of quiet). Two or
   more bursts with a median spacing of 3-60 s count as another tester; the median is the period. Only the
   period and the latest burst are used, because the immobiliser's timer shifts when it sees other traffic.
3. `AvoidForeignTester()` runs before every wake-up. It reports the tester once ("Another tester is on the
   K-line: it sends a 5-baud wake-up about every 10.4 s ..."). If a burst is on the line, it waits until 2.6 s
   after the burst started. If less than ~5 s of quiet line is left before the next expected burst
   (0.9 x period - 0.7 s), it waits for the next burst to actually appear (no prediction), up to
   1.5 x period + 2 s, and starts 2.6 s after it.
4. `WaitForLine()` then checks the line is idle high: the cable must echo one $FF byte (3 tries). If the line
   is held low, the error says so ("The K-line is held low ...") instead of "no sync byte"; during recovery it
   waits up to 180 s for the line to come back.
5. A wake-up plus ID takes about 4-5 s, so sessions now start cleanly. Long reads still lose the link at
   every wake-up; the dumper and the full dump reconnect (and re-send the login or the VDO unlock) and carry
   on. Memory dumps retry lost bytes at the end (section 4).

The README troubleshooting table has two rows for this: "The K-line is held low" and "Another tester is on
the K-line".

---

## 3. Function flows on the car

Function numbers are the VDS-PRO/VDS-USB ones; the KW1281 title is given where it matters.

### 3.1 Cluster $17

| Flow | Result | Notes and evidence |
|---|---|---|
| Wake-up: 5 baud + sync $55 + keywords | PASS | 10400 Bd, keywords `01 8A`. Failed at first (11:32-12:05) until the foreign-tester avoidance worked; reliable after 12:09 |
| 01 identification, all pages | PASS | Page 1: part, component, coding, WSC. Page 2: VIN + immobiliser ID. "01 again" also PASS (fixed in 1.0.4) |
| 02 read faults | PASS | 8 entries, section 1.3 |
| 08 measuring groups | PASS 1, 2, 3, 22, 23, 24, 25 (probe); NAK 0, 4, 6-12 | NAK = group not defined on this cluster. Group 5 FAILed by collision in both probes. Full dump also found 50, 125-136, 141-143, 201, 202 |
| 08 live repeat (group 1 x3) | PASS | |
| 09 single value | NAK (ch 0, 2, 3 / ch 0, 1, 2) | Not supported. One channel per probe FAILed by collision |
| 10 adaptation read | PASS ch 2, 4; NAK ch 0, 1, 3, 5 | NAK = channel unknown or needs login. Full dump: ch 2, 4, 9, 21, 35, 40-46 answer |
| 11 login | not sent | No safe login for the cluster (immobiliser inside); the harness never logs in here |
| Keep-alive (ACK) | PASS | 146-161 ms |
| 26 serial EEPROM read (title $19), before unlock | PASS $0000-$001E, $0026-$0061, $0064-$0065; NAK elsewhere | A remapped pre-unlock view, 93 of 256 bytes (section 4.1) |
| 21/22 ROM read (title $03), before unlock | PASS same 93 bytes; NAK $0100, $1000, $4000, $8000, $C000, $FFF8 | Title $03 returns exactly the same window as title $19 (files identical) |
| 20 RAM read (title $01) | NAK ($0100, $0200, $0400, $1000) | CPU memory is read with `1B 86` instead (section 4.1) |
| 25 RAM cyclic | NAK | |
| 06 end output | PASS | |
| VDO unlock (`1B 80`, `1B 84`, `1B 9D`, `1B 96`) | PASS | Section 4.1.2 |
| Full dump (31, no memory) | PASS | 42 group entries (23 with data, 19 skipped by link reset) and 19 channel entries (11 with data, 8 skipped); 27 link resets. `dumps\3B0920929A_addr17_20261211_123822\report.txt` |
| Reconnect after a dropped link | PASS | Hundreds of times: 364 reconnects with re-unlock in the bank-1 dump alone |

**Measured values (cluster, probe 12:14 and groups 12:06):**

| Group | Field 1 | Field 2 | Field 3 | Field 4 |
|---|---|---|---|---|
| 001 | 0 km/h | 0/min | EOP 2<min (oil pressure) | 00:46 h |
| 002 | 192480 km | 28 l | 169 Ohm (fuel sender) | 60.0 °C (-45.0 °C at 12:07) |
| 003 | 5.0 °C | nOK | 155.0 °C (raw 255) | |
| 022 | 1 start permitted | **0 ECU not responding** | 1 key OK | 1 key adapted |
| 023 | 1 variable code OK | 1 transponder locked | 1 fixed code OK | **6 = adapted (normal)** |
| 024 | 0 | 0 | 0 | 0 (no lock times) |
| 025 | **0** = no ECU protocol found | | | |
| 050 (dump) | 192480 km | 0/min | 155.0 °C | 5.0 °C |
| 201 (dump) | 23400 | | | |
| 202 (dump) | open | | | |

Groups 125-136 and 141-143 are the CAN-bus member lists ("motor 1", "ABS 1", "steer.sh.1", "airbag 1",
"4w drv 0", "A/C 0", the rest blank). Meanings of 022-025 follow Ross-Tech's Immo III measuring-block page;
the reading of 025 comes from the cluster firmware (RAM $0CAD, see doc 02). Groups 022-025 say the
immobiliser is fully adapted and simply never hears an ECU.

Adaptation channels (read only, full dump): ch 2 = 0; ch 4 = 2 (language); ch 9 = 19248 (km in 10 =
192480 km); ch 21 = 1 (old key number); ch 35 = 0; ch 40 = 5, ch 41 = 77 (inspection actual values);
ch 43 = 50 (oil, x1000 km); ch 44 = 730 (inspection days); ch 45 = 4; ch 46 = 25 (consumption).

### 3.2 Comfort module $46

| Flow | Result | Notes and evidence |
|---|---|---|
| Wake-up | PASS | 9600 Bd, keywords `01 8A`. Failed in 1.0.3 (bug 1, section 6.1) |
| 01 identification, all pages | PASS (5 pages) | Own ID + the four door modules |
| 02 read faults | PASS | 12 entries (section 1.3). One FAIL by collision in the 12:33 probe |
| 08 measuring groups | PASS 1-12 (probe), NAK 0 | Full dump: 1-16 and 080 with data |
| 08 live repeat | PASS x2, 1 FAIL (collision) | |
| 09 single value | NAK ch 0-3 | Not supported |
| 10 adaptation read | PASS ch 1, 3, 4, 5; NAK 0, 2 | Full dump: ch 1, 3-10 with data |
| 11 login 19283 (WSC 222) | PASS | Title $2B `4B 53 00 00 DE` |
| Re-login after reconnect | PASS | Link-drop test: 3 s silence, reconnect, login re-sent automatically, EEPROM read OK |
| Keep-alive | PASS | 101-110 ms |
| 26 serial EEPROM (title $19) before login | NAK everywhere | Needs the login |
| 26 serial EEPROM (title $19) after login | PASS | Gateway reads, section 4.2 |
| 21/22 ROM read (title $03) | NAK at every address, before and after login | |
| 20 RAM read (title $01) | NAK | |
| 25 RAM cyclic | NAK | |
| 06 end output | PASS | |
| Full dump (31, no memory) | PASS | 30 group entries (16 with data, 14 link resets), 14 channel entries (9 with data, 5 link resets); 19 link resets. `dumps\1C0959799B_addr46_20261211_125050\report.txt` |
| Reconnect | PASS | 102 reconnects with re-login in the $9000-$B5FF dump |

**Measured values (comfort module, probe 12:33 and full dump 12:50):**

| Group | 1 | 2 | 3 | 4 |
|---|---|---|---|---|
| 001 | not activ | no | off | |
| 002 | not activ | not activ | not activ | |
| 003 | not activ | not activ | (blank) | off |
| 004 | not activ | no | (blank) | |
| 005 | not activ | no | not activ | no |
| 006 | **12.4 V** | CLP.15 on | applied | 0 km/h |
| 007 | not activ x4 | | | |
| 008 | close | not activ | open | no |
| 009 | debolted | debolted | safe | debolted |
| 010 | door close x4 | | | |
| 011 | yes | not activ | yes | -------- |
| 012 | -------- x4 | | | |
| 013 | not activ | close | 0.0 % | |
| 014 | k.value x3 | | | 0 |
| 015 | 0 0 0 0 | no | off | |
| 016 | 128 | 64 | 64 | 64 |
| 080 | text: "HLO-KSG 06.09.03  2.9 5.2 0001 0001" | | | |

Adaptation channels: 1 = 1 (key), 3 = 1 (auto-lock on), 4 = 1 (on), 5 = 1 (interior monitoring on),
6 = 0 (horn on unlock off), 7 = 1 (horn on lock on), 8 = 1 (flash on unlock on), 9 = 1 (flash on lock on),
10 = 2.

### 3.3 What NAK means here

A NAK is the module's own answer and is reported as such. On this car the NAKs are:

* functions the module does not implement (09 single value on both, RAM reads $01 and $25 on both, ROM read
  $03 on the comfort module);
* groups and channels that are not defined (cluster groups 0, 4, 6-12; channels 0, 1, 3, 5 on the cluster;
  0, 2 on the comfort module);
* memory the module protects: on the cluster before the VDO unlock and, at access level 4, the immobiliser
  and odometer areas; on the comfort module everything before the login and, after it, any address outside
  the gateway windows (section 4.2).

---

## 4. Memory reads per module

All `.bin` paths are under `C:\.platformio\VDS-USB\tests\dumps\`.

### 4.1 Cluster $17 (3B0920929A, VWK503MH 09.00)

#### 4.1.1 Before the unlock

Title $19 (and title $03, identical answer) at $0000-$00FF, 8 bytes per request with 1-byte fallback. The
cluster answers 93 of 256 bytes: $0000-$001E, $0026-$0061, $0064-$0065; the rest is NAK ($0A). This is a
remapped view, not the real EEPROM layout: the unlocked dump shows different data at the same addresses.
The pre-unlock window contains VIN #1 (from $0026) and a 12-byte copy of the $0070 secret (at $0042-$004D),
so these files are sensitive too. Three runs gave byte-identical files.

#### 4.1.2 The VDO unlock sequence (kw1281test's method, ported)

| Step | Request | Answer on this car |
|---|---|---|
| 1 | `1B 80 01 02 03 04` (enable custom commands) | ACK |
| 2 | `1B 84 00` .. `1B 84 03` (software version) | `VWK503MH` + `00 09` = "VWK503MH 09.00"; `59 20`; `13 0B 02 0D 37 03`; "VW/Sk MH ROM-Maske" |
| 3 | `1B 9D <code>` (EEPROM-read unlock) | Version is in kw1281test's table: code `3E 35 3D 3A`, ACK on the first try |
| 4 | `1B 96 04` (access level) | 04 at 12:54-13:12 |
| 5 | `1B 96 01` (seed) then `1B 96 02 <key>` (key from kw1281test's `VdoKeyFinder`, level 7) | Done once at 13:16: 10-byte seed, 7-byte key, ACK, **access level 7** |

After 13:16 every session read access level 7 at step 4 without a new seed/key, for the rest of the day.
The cluster keeps the level itself (kw1281test describes it as a RAM state); VDS-USB sent nothing else. After
each reconnect the harness re-sends steps 1 and 3 (`re-unlock after reconnect: ACK`), and the seed/key too
if it was needed in that run.

#### 4.1.3 EEPROM (title $19, 16 bytes per request, `19 10 hi lo`)

| Run | Access level | Result | Link resets | File |
|---|---|---|---|---|
| 12:55-13:12 | 4 | 1836 of 2048 read, 212 REFUSED, 0 lost. Refused: $0056-$005B, $0070-$0139, $017A-$017B, $03CC-$03CD | 37 | `3B0920929A_addr17_20261211_131255\VDO_EEPROM_000000-0007FF.bin` |
| 13:17-13:32 | 7 | **2048 of 2048 read, 0 refused, 0 lost** | 21 | `3B0920929A_addr17_20261211_133210\VDO_EEPROM_000000-0007FF.bin` |

**The level-7 file is the master backup** of the cluster EEPROM (odometer, immobiliser data, SKC, VINs,
coding, the third-party patch at $04F6-$0671). Every byte the level-4 run could read is identical in both
files except $005C-$005D, a word the cluster updates while the ignition is on. The protected areas
($0056-$005B, $0070-$0139, $017A-$017B, $03CC-$03CD) were read only once; read them again at level 7 and
compare before any write is ever considered. Layout and meaning: `tests\immo_eeprom_analysis.md` and doc 02.

#### 4.1.4 CPU memory (`1B 86 cnt lo mid hi`, 15 bytes per request)

The cluster is a CDC16xx-type part with a 65C02 core (doc 02). `1B 86` takes a 24-bit address. Probing
15 bytes every $4000 from $000000 to $3FC000 (18:04-18:20: 219 of the 256 addresses answered, 37 were lost
to collisions; the RESULT line's 227 passes include the unlock steps) and the earlier
spot reads (13:36) give this map:

| Address | What reads back |
|---|---|
| Bits 16-19 | Bank number (ABR). The space is 1 MB and wraps at $100000: $100000 reads the same as $000000 |
| $N0000-$N7FFF (any N) | The fixed half, the same for every N: $0000-$00FF zero page, RAM, $1F00 I/O page, $2000-$3FFF internal ROM (**reads as $00**, holds code that cannot be read this way), $4000-$7E44 fixed ROM, $7E45-$7FFF $00 |
| $N8000-$NFFFF | Bank window, bank N. Bank 0 = mirror of $0000-$7FFF ($00C000 = $004000) |
| Banks 1-4 | Code. Bank 4 only in $8000-$BFFF ($04C000 reads $00) |
| Banks 5, 6 | $00 |
| Bank 7 and up | Empty / open bus ($80 and $C0 fill) |
| `1B A6` (NEC display-controller ROM read) | **Refused (NAK)** at every address tried |

The $1F00 I/O page was sampled once (15 bytes at 13:36) and is not dumped. RAM at $0100 holds a copy of the
$0070 secret (values not shown).

Dumps:

| Range | Bytes | Result | Link resets | Run | File |
|---|---|---|---|---|---|
| $00FFE0-$00FFFF | 32 | 32 read, all $00 (bank 0 mirror of $7FE0-$7FFF) | 1 | 13:34 | `3B0920929A_addr17_20261211_133606\VDO_MEM_00FFE0-00FFFF.bin` |
| $004000-$004A31 | 2610 | Run stopped at about $4A3x; the bytes were rebuilt from the `.log` trace | many | 13:39-13:54 | `cluster_flash_4000_partial_from_log.bin` |
| $004A30-$007FFF | 13776 | 13776 read, 0 refused, 0 lost | 153 | 14:43-15:55 | `3B0920929A_addr17_20261211_155520\VDO_MEM_004A30-007FFF.bin` |
| **$004000-$007FFF** | **16384** | **Fixed ROM, complete.** Stitched from the two files above; the 2-byte overlap $4A30-$4A31 (`0D D7`) matches. Last non-zero byte $7E44 | - | - | `cluster_flash_004000-007FFF.bin` |
| **$018000-$01FFFF** | **32768** | **Bank 1, complete:** 32768 read, 0 refused, 0 lost (includes bank 1's vectors at $FFC0-$FFFF) | 364 | 15:55-18:03 | `3B0920929A_addr17_20261211_180326\VDO_MEM_018000-01FFFF.bin` |
| $028000-$02FFFF | 32768 | **Running** (bank 2, about 30 % at 19:32, 160 re-unlocks so far) | - | from 18:21 | will be `3B0920929A_addr17_<date>_<time>\VDO_MEM_028000-02FFFF.bin` |
| Banks 3, 4 | - | **Pending** | | | |

At about 4.3 bytes per second through the immobiliser drops, a 32 KB bank takes about two hours.

What the firmware shows (summary; details in doc 02 and `tests\cluster_map.md`): the "immobiliser enabled"
switch is a RAM flag set at power-up from a hardware strap, not an EEPROM byte; the routine that bit-bangs
the 5-baud $01 is not in the fixed ROM or bank 1 (it must be in banks 2-4 or the unreadable internal ROM);
the EEPROM patch at $04F6-$0671 is a start-up needle sweep. Nothing was written, and every proposal in those
reports is for the owner to decide.

### 4.2 Comfort module $46 (1C0959799B)

#### 4.2.1 Login and request format

Title $19 is refused until login 19283 / WSC 222 (title $2B `4B 53 00 00 DE`). After it, title $19 takes
`[count][hi][lo]`. Count 1 or 8 works; count $10 is refused. $0000 always returns one byte `00`, whatever
count is asked. Titles $01 and $03 are refused at every address.

#### 4.2.2 Address decoding: `[P][module][12-bit offset]`

Worked out from single-byte probes (13:55-13:57) and the page map (13:58-14:00, one byte every 256):

* Bits 14-12: **module**: 1 = comfort module, 2 = FS, 3 = BF, 4 = HL, 5 = HR (the doors store the same
  number as their position byte: FS $82, BF $83, HL $04, HR $05).
* Bit 15 (P) = 0: **EEPROM** space. The offset counts from the EEPROM base (CPU $0800). Door EEPROMs are read
  over the comfort CAN.
* Bit 15 (P) = 1: **CPU** space, a 4 KB page of that module's own 64 KB map: $9xxx comfort module,
  $Axxx FS, $Bxxx BF, $Cxxx HL, $Dxxx HR.
* Refusals: the comfort module NAKs at once (~110 ms) for modules 0, 6, 7 and for its own EEPROM beyond $1FF.
  Out-of-range requests to doors 3/4/5 take 150-190 ms before the NAK, so they go over CAN and the door (or a
  CCM timeout) refuses. The FS door (KLO 0202) refuses nothing in its window.

Page map of title $19 (13:58-14:00):

| Range | P / module | Contents | Limited by |
|---|---|---|---|
| $0000 | 0 / 0 | one byte `00` | comfort module |
| $0001-$0FFF | 0 / 0 | REFUSED | comfort module |
| $1000-$11FF | 0 / 1 | comfort-module EEPROM (CPU $0800-$09FF) | comfort module |
| $2000-$2FFF | 0 / 2 | FS EEPROM at $2000-$21FF; $2200-$2FFF = unimplemented, reads $95 | FS: no limit |
| $3000-$31FF | 0 / 3 | BF EEPROM | BF |
| $4000-$41FF | 0 / 4 | HL EEPROM | HL |
| $5000-$51FF | 0 / 5 | HR EEPROM | HR |
| $6000-$8FFF | | REFUSED | comfort module |
| $9000-$9FFF | 1 / 1 | comfort-module CPU page | comfort module |
| $A000-$AFFF | 1 / 2 | FS CPU page | FS |
| $B000-$B5FF | 1 / 3 | BF CPU page, offsets $000-$5FF | BF |
| $C000-$C5FF | 1 / 4 | HL CPU page, $000-$5FF | HL |
| $D000-$D5FF, $D800-$D9FF | 1 / 5 | HR CPU page, $000-$5FF and $800-$9FF | HR |
| $DA00-$FFFF | | REFUSED | comfort module |

Long runs such as "$2000-$31FF" or "$9000-$B5FF" are adjacent windows that join up because FS has no limit.

#### 4.2.3 Page 0 versus page F

The CPU windows did not always show the same 4 KB page. At 13:57 and 13:59-14:00 they showed **page 0**
($0000-$0FFF: I/O, RAM, msCAN, EEPROM). From 14:17 on they showed **page F** ($F000-$FFFF: top of flash,
system registers, monitor ROM, vectors). **Every CPU-window dump was made in the page-F state.** Only
ordinary reads were sent in between (titles $2B, $19, $09, $06), so the page is a comfort-module state that
VDS-USB does not control yet. If another page can be selected, the whole comfort-module firmware and the door
flash could be read over the K-line 4 KB at a time. That test is pending (section 7).

The comfort module is an MC68HC908AZ60 and the doors are MC68HC908AZ-family parts (AZ32A most likely); the
evidence is in `tests\ccm_map.md` and doc 02. From the page-F reads, the monitor-mode security bytes at
$FFF6-$FFFD are known for the comfort module (`76 4B 40 00 79 2E 40 00`) and the FS door
(`83 EF 00 00 00 00 85 01`).

#### 4.2.4 Comfort-module dumps (all after login, 8 bytes per request)

| Range | Bytes | Holds | Result | Link resets | File |
|---|---|---|---|---|---|
| $0008-$000F | 8 | (test) | 0 read, 8 REFUSED | 0 | `1C0959799B_addr46_20261211_123506\SEEPROM_0008-000F.bin` |
| $0000-$001F | 32 | (test) | 1 read ($0000), 31 REFUSED | 1 | `1C0959799B_addr46_20261211_123556\SEEPROM_0000-001F.bin` |
| $0000-$00FF | 256 | module 0 | 1 read, 255 REFUSED, 0 lost | 11 | `1C0959799B_addr46_20261211_140309\SEEPROM_0000-00FF.bin` |
| $1000-$11FF | 512 | **Comfort-module EEPROM** (13:57) | 512 read, 0 lost | 4 | `1C0959799B_addr46_20261211_135707\SEEPROM_1000-11FF.bin` |
| $1000-$11FF | 512 | **Comfort-module EEPROM** (14:04, second copy) | 512 read, 0 lost | 5 | `1C0959799B_addr46_20261211_140431\SEEPROM_1000-11FF.bin` |
| $2000-$31FF | 4608 | **FS EEPROM** ($2000-$21FF) + FS filler ($2200-$2FFF) + **BF EEPROM** ($3000-$31FF) | 4608 read, 0 lost | 51 | `1C0959799B_addr46_20261211_141353\SEEPROM_2000-31FF.bin` |
| $4000-$41FF | 512 | **HL EEPROM** | 512 read, 0 lost | 5 | `1C0959799B_addr46_20261211_141550\SEEPROM_4000-41FF.bin` |
| $5000-$51FF | 512 | **HR EEPROM** | 512 read, 0 lost | 5 | `1C0959799B_addr46_20261211_141713\SEEPROM_5000-51FF.bin` |
| $9000-$B5FF | 9728 | Comfort module CPU $F000-$FFFF + FS CPU $F000-$FFFF + BF CPU $F000-$F5FF (page F) | 9728 read, 0 lost | 102 | `1C0959799B_addr46_20261211_143524\SEEPROM_9000-B5FF.bin` |
| $C000-$C5FF | 1536 | HL CPU $F000-$F5FF (page F) | 1536 read, 0 lost | 17 | `1C0959799B_addr46_20261211_143851\SEEPROM_C000-C5FF.bin` |
| $D000-$D5FF | 1536 | HR CPU $F000-$F5FF (page F) | 1536 read, 0 lost | 16 | `1C0959799B_addr46_20261211_144211\SEEPROM_D000-D5FF.bin` |
| $D800-$D9FF | 512 | HR CPU $F800-$F9FF (all $83 fill) | 512 read, 0 lost | 5 | `1C0959799B_addr46_20261211_144334\SEEPROM_D800-D9FF.bin` |

The two comfort-module EEPROM reads differ only at $1019 and $101B (0D -> 28), which looks like fault memory
being updated in between. The comfort module's own code ($4000-$EFFF) is not in any window: its top 4 KB is
$83 fill apart from a trailer and the vectors. BF, HL and HR return byte-identical code in $F000-$F5FF (one
KLO 0002 build); FS (KLO 0202) is a different build. EEPROM layouts (triple-stored option bytes at
$1100-$1117, remote-key counters, the 45-byte door parameter block stored 3 times, etc.) are in
`tests\ccm_map.md`, `tests\door_modules_research.md` and doc 02.

---

## 5. Door control units

### 5.1 What the comfort module already gives

| | FS 1C2959802A | BF 1C2959801A | HL 1C0959811A | HR 1C0959812A |
|---|---|---|---|---|
| Software | KLO 0202 | KLO 0002 | KLO 0002 | KLO 0002 |
| Title-19 module | 2 | 3 | 4 | 5 |
| EEPROM (512 B, on-chip, CPU $0800-$09FF) | $2000-$21FF, read | $3000-$31FF, read | $4000-$41FF, read | $5000-$51FF, read |
| CPU window (page F) | $A000-$AFFF = $F000-$FFFF, complete incl. vectors | $B000-$B5FF = $F000-$F5FF | $C000-$C5FF = $F000-$F5FF | $D000-$D5FF + $D800-$D9FF |
| Refuses | nothing | EEPROM beyond $1FF, CPU offsets $600+ | same | same, but allows $800-$9FF |
| MON08 security bytes | `83 EF 00 00 00 00 85 01` (read) | unknown (above the window) | unknown | unknown |
| Not readable | flash $8000-$EFFF, RAM | flash $8000-$EFFF, $F600-$FFFF, RAM | same | same |

### 5.2 Front versus rear (from `tests\door_modules_research.md`)

* **Firmware:** BF, HL and HR run the same KLO 0002 build (byte-identical in $F000-$F5FF). FS runs a
  separate KLO 0202 build. The passenger front and both rears are the same program, set up by EEPROM.
* **EEPROM:** one 45-byte parameter block stored three times (majority vote). Byte +04 is the position:
  FS $82, BF $83, HL $04, HR $05 (bit 7 = front door, low bits = title-19 module number). The fronts have
  extra equipment bytes (+09..+0D = C8 50 50 96 64) that are $FF on the rears. A per-door-type table at
  $0A6-$113 holds curves that look like anti-pinch thresholds along the window travel. Small HC08 patch
  routines run from EEPROM (CPU $0940) and differ between BF and the rears.
* **Hardware:** fronts have a 29-pin harness connector and drive the mirror motors and heating as well;
  rears have an 18-pin connector (the spare rear board carries a 10-pin, single-row header; the front
  board about 20 pins in two rows). There is no position-strap pin: a unit's position comes from its own
  EEPROM.
* **Bus:** 100 kbit/s fault-tolerant comfort CAN (ISO 11898-3), shared with infotainment on the Golf IV,
  gateway in the cluster. CAN-H or/gn, CAN-L or/br.

### 5.3 The spare units (photos)

Two spare window-motor units were opened: a rear unit (rear/left) and a front unit. Both carry the same
VW-marked Motorola MCU, so the same bench method applies to both.

| | Rear spare | Front spare |
|---|---|---|
| MCU | Motorola QFP-64 `S6630 0034x / TSG VW 3G 0001 / 0J66D / ?HQX0202` | Motorola QFP-64 `66650 00341 / TSG VW 3G 0001 / 0J66D / HMPH0151` |
| CAN, supply, watchdog | Infineon TLE 6261 G "KORMORAN" (low-speed fault-tolerant CAN system-basis chip) | same TLE 6261 G |
| Window motor | Tyco V23084-C2001-A303 twin relay + power transistor | Tyco V23084-C2001-A30x relay |
| Other drivers | Second 28-pin Infineon SO (marking not fully legible) | Infineon TRILITHIC BTS7740G (H-bridge, lock/fold motor), TLE 6208-3 (triple half-bridge, mirror adjust), 14-pin SO and SO-8 (not read) |
| Crystal | 4.0 MHz | crystal, frequency not read |
| Other | Four gold pads next to the TLE 6261 (not identified; CAN or power test points likely); Hall-sensor tab at the motor shaft | Unpopulated SO footprint next to the BTS7740G |

`TSG VW 3G 0001` is a VW custom part number on the mask set 0J66D; it fits the MC68HC908AZ family found in the
reads but the exact part is not printed on the package. The coating on the boards is **conformal coating**,
partly lifted or scraped where the markings were cleaned. The bubbles and brown patches are in the coating;
none of the photos shows heat damage.

**Rear unit**

![Rear unit: Infineon TLE 6261 G "KORMORAN" (fault-tolerant CAN transceiver with regulator and watchdog) under its conformal coating, with the four unidentified gold pads above it; the bubbles are in the coating](images/rear_door_01.jpg)

![Rear unit: the 64-pin QFP MCU before cleaning; the marking cannot be read through the coating](images/rear_door_02.jpg)

![Rear unit, solder side, with the 10-pin single-row connector at the bottom and the window-motor gearbox behind the board](images/rear_door_03.jpg)

![Rear unit, component side: 4.0 MHz crystal and QFP-64 MCU (top left), Tyco V23084-C2001-A303 twin relay (top right), second 28-pin Infineon SO (left), TLE 6261 G with the four gold pads (right), 10-pin connector (bottom)](images/rear_door_04.jpg)

![Rear unit, edge view: the Hall-sensor tab on the board extension that reaches the motor shaft, next to the relay; the motor lies behind](images/rear_door_05.jpg)

![The two spare units as received: Brose (BRF) window motors labelled "Golf A4", dated 19.02.2002, each with its door control unit in the black housing](images/rear_door_06.jpg)

![Rear unit MCU after cleaning: Motorola QFP-64 marked S6630 0034x / TSG VW 3G 0001 / 0J66D / ?HQX0202 (VW custom marking, mask set 0J66D)](images/rear_door_07.jpg)

![Rear unit: the second 28-pin Infineon SO (marking not legible), the power transistor above it, the MCU below (upside down, 0J66D visible)](images/rear_door_08.jpg)

![Rear unit: MCU with the coating partly lifted over the marking; 0J66D still readable; crystal on the left, 28-pin SO below](images/rear_door_09.jpg)

![Rear unit: close-up of the second 28-pin Infineon device; only fragments of its marking survive under the coating](images/rear_door_10.jpg)

![Rear unit: TLE 6261 G KORMORAN marking after cleaning, with the four gold pads above the chip](images/rear_door_11.jpg)

**Front unit**

![Front unit, solder side, with the two-row connector (about 20 pins) at the top; the darker areas are conformal coating](images/front_door_01_back.jpg)

![Front unit, component side: two-row connector (top), BTS7740G and the smaller SO drivers below it, QFP-64 MCU with crystal (centre), TLE 6261 G (right), Tyco V23084-C2001-A30x relay (bottom)](images/front_door_02_front.jpg)

![Front unit: power parts near the connector: a power transistor, an SO-8 (marking not read) and a 22 µF 35 V capacitor](images/front_door_03.jpg)

![Front unit: Infineon TRILITHIC BTS7740G H-bridge (date code 0130), with a 14-pin SO above it and an unpopulated SO footprint beside that](images/front_door_04.jpg)

![Front unit: Infineon TLE 6208-3 triple half-bridge (mirror adjust) below the BTS7740G; crystal and MCU at the bottom](images/front_door_05.jpg)

![Front unit MCU: Motorola QFP-64 marked 66650 00341 / TSG VW 3G 0001 / 0J66D / HMPH0151, the same VW part and mask set as the rear unit](images/front_door_06.jpg)

![Front unit: Infineon TLE 6261 G KORMORAN, the same CAN/supply chip as on the rear board](images/front_door_07.jpg)

### 5.4 Three routes to the full door firmware

What the K-line route cannot give today is the door flash below $F000 (and $F600-$FFFF on KLO 0002 units).

**Route 1: comfort-module page select over the K-line (test pending tonight).**
If the comfort module's CPU window can be moved to pages other than 0 and F, title 19 reads the whole door
flash ($8000-$EFFF) and the comfort-module firmware ($4000-$EFFF), 4 KB at a time, with the existing tool and
no hardware. Read-only test plan (from `tests\ccm_map.md`):
1. One byte at $9E20 (page F gives $45, page 0 gives $83) and one at $9900 (page 0 gives $65): shows the current page.
2. One byte at $0000: if it ever reads something other than $00, it may be the page register.
3. Repeat 1 after an ignition cycle, after the comfort CAN has gone to sleep, and after a battery reconnect.
4. Re-probe one byte each at $B800 / $C800 / $D800 (why HR allows $800-$9FF when BF and HL do not).

Result: **PENDING**

**Route 2: direct CAN to the door with an ESP32 + TJA1055 / TJA1054.**
1. In the car, listen-only: capture the comfort CAN while VDS-USB reads a door EEPROM window and an ID page
   through $46. Pick out the comfort-module-to-door request frame (module, address, count), the door's
   replies, the periodic frames and the wake/key-state frame.
2. On the bench: power the spare (12-13.5 V, current-limited to 300-500 mA at first, fused), log what it sends
   by itself, replay the periodic frames so it stays out of emergency mode, then replay the captured read
   request with the spare's module number.
3. Interface: ESP32 TWAI + TJA1055T/3 at 100 kbit/s (a TJA1054 needs its 5 V outputs level-shifted).
   A high-speed transceiver is only good for listening. **Never replay a write.** Transmit only on the bench.

Alternative without new code: wire the spare into the car's comfort CAN in place of the door with the same
position byte (unplug that door first; never two units with one position on the bus) and read it through
$46 exactly as today.

**Route 3: MON08 monitor mode on the bench.**
* Needs the 8 security bytes at $FFF6-$FFFD. **FS / KLO 0202: `83 EF 00 00 00 00 85 01`** (read through the
  comfort module). **KLO 0002: unknown** (above the window those units allow).
* Needs IRQ at V_TST (about 7.5-9 V), PTA0 single-wire serial, an OSC1 clock (external; note the 4.0 MHz
  crystal on the rear board), RST, VDD/VSS and the mode pins as in the AZ data sheet.
* The TLE 6261's watchdog must be kept from resetting the MCU while it sits in monitor mode (check the TLE 6261
  data sheet before any bench work; holding the SBC's watchdog/reset path or supplying the MCU separately are
  the options to evaluate).
* A wrong security guess does not erase an HC908; the flash just stays locked until a power cycle.
  **Never use a programmer's "unsecure" or "mass erase" function**: the firmware could not be got back.
* With the full image: the CAN message set, the diagnostic service behind the title-19 gateway and the
  meaning of every EEPROM parameter.

The spares' own software version is not known yet (their labels were not fully read and they have not been
on a bus). Route 3 with the known bytes only works on a KLO 0202 unit.

---

## 6. VDS-USB 1.0.4

### 6.1 Bugs found on the car and fixed

| # | Problem in 1.0.3 | Fix in 1.0.4 | Evidence |
|---|---|---|---|
| 1 | The comfort module could never be connected. Connect read every further ID page, and any page lost to a dropped link failed the whole connect (reported as "no sync byte" from the retry) | Connect reads only the module's own ID page; function 01 reads the further pages with recovery and keeps what was read | 11:43 and 11:48 probes: FS and BF pages arrived, then the connect failed |
| 2 | Function 01 inside a running session returned the *next* ID page instead of page 1 | Function 01 wakes the module again and reads every page from the start | "01 identification again" PASS in every probe |
| 3 | Umlauts shown as CP437 characters | The HD44780 codes modules send for the 1551/1552 display: $E1 ä, $EF ö, $F5 ü, $E2 ß, and ° | "Komfortgerät", "Türsteuer" correct |
| 4 | A K-line held low was reported as "no sync byte" | Checked before each wake-up; reported as "The K-line is held low ..."; recovery waits up to 3 min for it | 11:49-11:56 runs |
| 5 | The line check was too strict straight after opening the port | Three samples, after t_r0 | |
| 6 | Another tester on the line was not handled | Detection from foreign line breaks, period estimate, wake-ups timed into the gaps (section 2.6). Rewritten twice on the car (the 12:18 run still estimated 8.5 s) | Every run after 12:09 |
| 7 | The line check ran during the foreign burst | Order fixed: avoid the burst first, then check the line | |
| 8 | The dumper marked bytes lost to a dropped link as REFUSED | Marked LOST, retried at the end (up to 3 rounds), shown apart from REFUSED in the `.map` | Every `.map` from 12:27 on has the "refused / lost" totals |
| 9 | A short memory answer left the rest of the chunk unrequested | Carries on from the first byte not sent | |
| 10 | (Harness) `probe` stopped when the first connect failed although its reconnect succeeded | Fixed in `KlTest.cs` | |

Items 1-9 are in the app (and its README history row for 1.0.4); item 10 is in the harness only. The README
troubleshooting table gained the rows "The K-line is held low" and "Another tester is on the K-line".

### 6.2 Release

| Item | Value |
|---|---|
| Version | 1.0.4, channel stable, 2026-12-11 |
| File | `C:\.platformio\VDS-USB\Releases\V1.0.4\VDS-USB.exe` |
| Size | 114688 bytes |
| SHA-256 | `b4a3ba5a8eeead16f1e5a238a87bf81cecce1db801dbb02513e8c52d5572f8ff` (checked against the file) |
| Index | `Releases\releases.json`, `"latest": "1.0.4"` |
| Notes | "Tested on a Golf Mk4 (comfort module + cluster)..." (see releases.json) |

The harness (`tools\kltest\KlTest.exe`) is not part of the release. Its VDO unlock-code table
(`VdoCodes.cs`) and seed/key (`VdoKey.cs`) are ported from kw1281test by Greg Menounos (MIT licence), with
the source and licence named in both files.

---

## 7. Still to do / pending

Each item below is open. Fill in the result line when it is done.

| # | Item | How | Status |
|---|---|---|---|
| P-1 | Cluster bank 2 dump, $028000-$02FFFF | `KlTest vdo 17 mem 28000 2FFFF` (running since 18:21, ~30 % at 19:32) | **PENDING** - result: |
| P-2 | Cluster bank 3 dump, $038000-$03FFFF | `KlTest vdo 17 mem 38000 3FFFF` | **PENDING** - result: |
| P-3 | Cluster bank 4 dump, $048000-$04BFFF | `KlTest vdo 17 mem 48000 4BFFF` | **PENDING** - result: |
| P-4 | Comfort-module page-select test (route 1, section 5.4) | `KlTest raw 46 --login 19 01 9E 20 / 19 01 99 00 / 19 01 00 00`, repeated across ignition / sleep / battery states; re-probe $B800/$C800/$D800 | **PENDING (tonight)** - result: |
| P-5 | Immobiliser RAM capture (cluster_map.md P1) | `KlTest vdo 17 watch 120`: polls $0AD3+15, $0AE2+5, $0BED+11, $0C1C+10, $0CAC+3, $1589+8 with `1B 86` and logs the time since the last foreign break | **PENDING** - result: |
| P-6 | Idle soak (keep-alive through the app's idle loop, count contact breaks) | `KlTest idle 46 <s>` and `idle 17 <s>` | **PENDING** - result: |
| P-7 | Full address scan $01-$7F | `KlTest scan --all` | **PENDING** - result: |
| P-8 | Retry the "(link reset)" items of the two full dumps | Cluster groups 9, 22, 34, 48, 62, 76, 89, 103, 117, 129, 140, 153, 167, 180, 194, 208, 222, 236, 249 and channels 6, 18, 30, 42, 52, 65, 78, 92. Comfort groups 10, 27, 47, 66, 84, 103, 122, 141, 160, 179, 198, 217, 236, 255 and channels 14, 33, 52, 70, 89. Use `groups` and a channel read | **PENDING** - result: |
| P-9 | Second level-7 read of the cluster EEPROM protected areas, compared with the master backup | `KlTest vdo 17 eeprom 0000 07FF`, compare $0056-$005B, $0070-$0139, $017A-$017B, $03CC-$03CD | **PENDING** - result: |

---

## Appendix: index of every run and dump

### A.1 Runs (`tests\20261211\`, `.txt` + `.log` each)

| Time | Command | Result | One line |
|---|---|---|---|
| 07:00:56 | `raw 46 05` | 0/0/0 | Guard test on COM99: title 05 BLOCKED before opening the port |
| 07:00:56 | `raw 46 2A 01 00 01` | 0/0/0 | Guard test: title 2A BLOCKED |
| 11:32:27 | `scan` | 3/1/0 | $17 ID + 8 faults; $25 "Bitte Adresse 17 eingeben", faults NAK; $46 failed (1.0.3 connect bug) |
| 11:43:17 | `probe 46` | 0/0/1 | Comfort module: ID pages arrived, connect failed (bug 1) |
| 11:48:04 | `probe 46` | 0/0/1 | Same |
| 11:49:45 | `raw 17 07` | 0/0/0 | K-line held low |
| 11:52:28 | `raw 46 07` | 0/0/0 | No sync byte |
| 11:53:29 | `raw 17 07` | 0/0/0 | K-line held low |
| 11:56:54 | `raw 17 07` | 0/0/0 | K-line held low |
| 11:57:35 | `raw 17 07` | 0/0/0 | No sync byte |
| 11:58:25 | `raw 46 07` | 1/0/0 | Comfort-module faults, raw title 07: 11 entries |
| 12:04:28 | `probe 17` | 0/0/1 | First foreign-tester detection; connect failed |
| 12:06:44 | `groups 17 22 23 24 25` | 5/0/0 | Immobiliser groups 022-025 |
| 12:07:43 | `probe 17` | 15/16/3 | Cluster probe, stopped at an EEPROM read collision |
| 12:10:26 | `groups 17 1` | (none) | Line held low at connect; 8 breaks in 32 s logged |
| 12:11:53 | `probe 17` | 18/32/3 | Full cluster probe incl. memory reads before login, 06 |
| 12:14:52 | `mem 17 19 0000 00FF` | 1/0/0 | Pre-unlock window, 93 of 256 |
| 12:18:03 | `mem 17 03 0000 00FF` | 0/0/1 | Line held low (period estimate 8.5 s, later fixed) |
| 12:21:11 | `listen 35` | 1/0/0 | Line idle high, no breaks in 35 s |
| 12:21:52 | `groups 17 22` | 2/0/0 | Group 022 |
| 12:21:59 | `listen 25` | 0/0/1 | Line low at start; 4 breaks (two wake-ups) |
| 12:23:47 | `mem 17 19 0000 00FF` | 1/0/0 | Pre-unlock window again, 93 of 256, new `.map` format |
| 12:28:01 | `mem 17 03 0000 00FF` | 1/0/0 | Title 03: same 93 bytes |
| 12:32:24 | `probe 46` | 28/44/4 | Full comfort-module probe, login, reconnect + re-login |
| 12:34:33 | `mem 46 19 0008 000F` | 1/1/0 | All refused |
| 12:35:20 | `mem 46 19 0000 001F` | 2/0/0 | Only $0000 |
| 12:36:46 | `raw 46 19 01 00 00 / 2A 01` | 0/0/0 | Guard test: 2A BLOCKED before connecting |
| 12:36:52 | `raw 46 19 ...` (6 requests) | 3/4/0 | Request-format tests |
| 12:37:55 | `dump 17` | 1/0/0 | Cluster full dump, 27 link resets |
| 12:50:24 | `dump 46` | 1/0/0 | Comfort-module full dump, 19 link resets |
| 12:54:24 | `vdo 17 info` | 8/0/0 | Unlock, version VWK503MH 09.00, access level 4 |
| 12:55:03 | `vdo 17 eeprom 0000 07FF` | 9/0/0 | Level 4: 1836 of 2048, 37 link resets |
| 13:16:23 | `vdo 17 info` | 9/0/0 | Seed/key: access level 7 |
| 13:17:01 | `vdo 17 eeprom 0000 07FF` | 9/0/0 | Level 7: 2048 of 2048, 21 link resets (master backup) |
| 13:34:55 | `vdo 17 mem FFE0 FFFF` | 9/0/0 | First `1B 86` dump, 32 bytes |
| 13:36:27 | `vdo 17 peek` | 22/9/3 | `1B 86` spot reads; `1B A6` refused |
| 13:39:19 | `vdo 17 mem 4000 7FFF` | (none) | Stopped at about $4A3x; partial rebuilt from the log |
| 13:54:29 | `raw 46 19 08 11 00 / ...` | 3/4/0 | Title 03 refused where 19 reads |
| 13:55:13 | `raw 46 19 08 08 00 / ...` (14 requests) | 6/9/0 | Window edges around $1000-$2000 |
| 13:55:52 | `mem 46 19 1000 11FF` | 2/0/0 | Comfort-module EEPROM, 512/512 |
| 13:57:09 | `raw 46 19 08 20 F8 / ...` (10 requests) | 9/2/0 | Door windows found ($2000, $4000, $C000) |
| 13:58:00 | `map 46 19` | 3/0/0 | Page map of title 19 |
| 14:00:47 | `mem 46 19 0000 00FF` | 2/0/0 | 1 of 256 |
| 14:03:11 | `mem 46 19 1000 11FF` | 2/0/0 | Comfort-module EEPROM, second copy |
| 14:04:33 | `mem 46 19 2000 31FF` | 2/0/0 | FS + BF EEPROM, 4608/4608, 51 link resets |
| 14:13:55 | `mem 46 19 4000 41FF` | 2/0/0 | HL EEPROM |
| 14:15:52 | `mem 46 19 5000 51FF` | 2/0/0 | HR EEPROM |
| 14:17:15 | `mem 46 19 9000 B5FF` | 2/0/0 | CCM + FS + BF CPU windows (page F), 102 link resets |
| 14:35:25 | `mem 46 19 C000 C5FF` | 2/0/0 | HL CPU window |
| 14:38:53 | `mem 46 19 D000 D5FF` | 2/0/0 | HR CPU window |
| 14:42:13 | `mem 46 19 D800 D9FF` | 2/0/0 | HR $F800-$F9FF |
| 14:43:36 | `vdo 17 mem 4A30 7FFF` | 9/0/0 | Rest of the fixed ROM, 153 link resets |
| 15:55:22 | `vdo 17 mem 18000 1FFFF` | 9/0/0 | Bank 1, 364 link resets |
| 18:04:09 | `vdo 17 peek 0 3FC000` | 227/0/37 | Bank map, 256 addresses |
| 18:21:42 | `vdo 17 mem 28000 2FFFF` | (running) | Bank 2 |

Result = pass/nak/fail from the RESULT line.

### A.2 Dump folders (`tests\dumps\`)

| Folder / file | Contents |
|---|---|
| `3B0920929A_addr17_20261211_121801\SEEPROM_0000-00FF.bin` | Cluster pre-unlock window, title 19, 93/256 (old `.map` format) |
| `3B0920929A_addr17_20261211_122759\SEEPROM_0000-00FF.bin` | Same, 93/256, 163 refused, 0 lost |
| `3B0920929A_addr17_20261211_123208\ROM_0000-00FF.bin` | Same window through title 03, identical |
| `3B0920929A_addr17_20261211_123822\report.txt` | Cluster full dump (ID, faults, groups, channels) |
| `3B0920929A_addr17_20261211_131255\VDO_EEPROM_000000-0007FF.bin` | Cluster EEPROM at level 4, 1836/2048 |
| `3B0920929A_addr17_20261211_133210\VDO_EEPROM_000000-0007FF.bin` | **Cluster EEPROM at level 7, 2048/2048: master backup** |
| `3B0920929A_addr17_20261211_133606\VDO_MEM_00FFE0-00FFFF.bin` | 32 bytes, all $00 |
| `cluster_flash_4000_partial_from_log.bin` | $4000-$4A31, 2610 bytes rebuilt from the 13:39 log |
| `3B0920929A_addr17_20261211_155520\VDO_MEM_004A30-007FFF.bin` | Fixed ROM $4A30-$7FFF, 13776 bytes |
| `cluster_flash_004000-007FFF.bin` | **Fixed ROM $4000-$7FFF, 16384 bytes (stitched)** |
| `3B0920929A_addr17_20261211_180326\VDO_MEM_018000-01FFFF.bin` | **Bank 1, 32768 bytes** |
| `1C0959799B_addr46_20261211_123506\SEEPROM_0008-000F.bin` | 0/8, refused |
| `1C0959799B_addr46_20261211_123556\SEEPROM_0000-001F.bin` | 1/32 |
| `1C0959799B_addr46_20261211_125050\report.txt` | Comfort-module full dump |
| `1C0959799B_addr46_20261211_135707\SEEPROM_1000-11FF.bin` | Comfort-module EEPROM, 512 |
| `1C0959799B_addr46_20261211_140309\SEEPROM_0000-00FF.bin` | 1/256 |
| `1C0959799B_addr46_20261211_140431\SEEPROM_1000-11FF.bin` | Comfort-module EEPROM, 512 (second copy) |
| `1C0959799B_addr46_20261211_141353\SEEPROM_2000-31FF.bin` | FS EEPROM + filler + BF EEPROM, 4608 |
| `1C0959799B_addr46_20261211_141550\SEEPROM_4000-41FF.bin` | HL EEPROM, 512 |
| `1C0959799B_addr46_20261211_141713\SEEPROM_5000-51FF.bin` | HR EEPROM, 512 |
| `1C0959799B_addr46_20261211_143524\SEEPROM_9000-B5FF.bin` | CCM / FS / BF CPU windows (page F), 9728 |
| `1C0959799B_addr46_20261211_143851\SEEPROM_C000-C5FF.bin` | HL CPU window, 1536 |
| `1C0959799B_addr46_20261211_144211\SEEPROM_D000-D5FF.bin` | HR CPU window, 1536 |
| `1C0959799B_addr46_20261211_144334\SEEPROM_D800-D9FF.bin` | HR $F800-$F9FF ($83 fill), 512 |

### A.3 Analysis reports (`tests\`)

| File | Subject |
|---|---|
| `RESULTS_20261211.md` | Draft summary of the day (this document supersedes it) |
| `immo_off_research.md` | Why the immobiliser polls; no documented switch; wiring fix; the kw1281test VDO sequence |
| `immo_eeprom_analysis.md` | Cluster EEPROM map from the level-7 dump |
| `cluster_map.md` | Cluster firmware region map, the immobiliser gate, the EEPROM patch, proposals P0-P5 (nothing written) |
| `ccm_map.md` | Comfort-module title-19 decoding, page 0 / page F, region maps, security bytes |
| `door_modules_research.md` | Door units: bus, pinouts, front/rear comparison, bench plan, spare-unit findings (section 7) |
