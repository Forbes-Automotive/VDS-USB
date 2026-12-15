# 06 - Cluster gauges and steering wheel controls

Live gauges on the Golf Mk4 cluster's two LCDs, chosen and controlled from the steering wheel. The same buttons also
change the OpenHaldex mode and raise or lower the air suspension.

| Part | Version | Job |
|---|---|---|
| VDO cluster 3B0920929A (VWK503MH) | image `canclock_cc_fs1_welcome2_gx_kl`, SHA-8 **5C7A4F3E** | takes code loaded over CAN at power-up, and draws the AirLift's text on its LCDs |
| AirLift controller | V2.23 | collects values over ESP-NOW, runs the buttons and menus, sends the LCD text to the cluster |
| MQB steering wheel controller (MFSW) | fw 1.24 | sends the wheel buttons you choose to the AirLift over ESP-NOW. Those buttons never reach the car |
| OpenHaldex, usb2ip, can2gauge | unchanged | already broadcast their values over ESP-NOW |

**Status (2026-12-15):** everything is written; the cluster image passes 21 emulator checks. None of it has run on
a car yet. See section 9.

---

## 1. How It Fits Together

```
 steering wheel ──LIN──> MFSW ──ESP-NOW (paired)──> AirLift ──comfort or powertrain CAN──> cluster LCDs
                                                      ^
 OpenHaldex  ──ESP-NOW (status + relayed powertrain CAN)┤
 usb2ip      ──ESP-NOW (aftermarket ECU values)────────┤
 can2gauge   ──ESP-NOW (its chain data)────────────────┘
 AirLift ──ESP-NOW (signed mode command)──> OpenHaldex
 AirLift ──its own controller link──> air suspension
```

All devices use WiFi channel 1 by default, so they hear each other with no setup. A device joined to a home
network moves to the router's channel, and the others must follow (each page warns when a device is on another
channel).

---

## 2. The Two LCDs

| Name | Where | Digits |
|---|---|---|
| **Left LCD** | the clock block | 4 |
| **Right LCD** | the odometer row | 6 |
| Trip row (above the odometer) | stays stock | 5, with the only decimal point |

Seven-segment digits can't show every letter. K and X show as H, M and N as an upside-down U, V and W as U. Names
are therefore picked to stay readable: `boSt`, `CooL`, `EHPErt` (Expert).

Neither LCD has a decimal point (section 7), so every value is a whole number, in a stated unit:

| Value | Shown as | Example |
|---|---|---|
| Lambda | ×100 | 0.98 → `98` |
| Battery, Haldex supply | V ×10 | 13.8 V → `138` |
| Oil, fuel, tyre pressure | bar ×10 | 3.5 bar → `35` |
| Knock retard | degrees ×10 | |
| Boost | mbar | |
| Temperatures | °C | |
| Air suspension | psi | |
| RPM | as it is | |

A value too long for the LCD shows `HI` or `LO`. A source not heard for 2 s shows `---`.

---

## 3. Buttons

On the MFSW page you give any wheel button an AirLift function: OK, Up, Down (and others for later use). Those
buttons go only to the AirLift.

| Button | While driving | While choosing |
|---|---|---|
| **OK (short)** | start choosing: the left LCD blinks. If a Haldex mode is picked, send it instead | swap to the other LCD |
| **OK (long, 0.8 s)** | | done |
| **Up / Down** | drive the control item on the LCD that owns them (section 4). Nothing if neither LCD shows one | next / previous item in that LCD's list. Its name shows for 1 s, then the value |
| (5 s with no press) | | done |

Each LCD has **Normal** (the stock clock or odometer) plus up to 8 items you pick on the AirLift page. The choice is
kept through power cycles.

---

## 4. What Can Be Shown

### Gauges

Picked on the AirLift page from lists grouped by source. A selection of what's offered:

| Source | Gauges |
|---|---|
| AirLift | air front, air rear (psi), tank (psi) |
| usb2ip (aftermarket ECU) | rpm, boost, MAP, lambda, lambda target, coolant, intake air, oil temp and pressure, fuel pressure, EGT, timing, knock retard, injector duty, battery, speed, pedal, throttle, load, ethanol, gear |
| can2gauge | its chain values: the same engine values plus gearbox temp, outside air, fuel level, tyre pressures |
| Powertrain CAN (relayed by OpenHaldex) | rpm, boost, coolant, intake air, oil temp, speed, pedal, throttle, torque, fuel |
| Haldex | mode, requested lock `r 65`, actual lock `A 50`, req / act ` 65 50` (right LCD only), clutch, oil and module temps, supply volts |

When the name shows for 1 s on the right LCD, it carries a source letter: `boSt E` = usb2ip, `H` OpenHaldex,
`C` relayed CAN, `G` can2gauge.

**Haldex mode** names: `StOC` `FUd` `50-50` `60-40` `75-25` `EHPErt` (right) / `StOC` `FUd` `5050` `6040` `7525`
`EPrt` (left). During a force mode (traction control off, hazards, external button) it alternates with `FOrCE` /
`FOrc` every second.

**Mode pop-up:** when the Haldex mode changes, or a force mode starts or ends, the new mode shows for 2 s on one LCD
(page setting: on by default, right LCD by default), then the chosen item comes back. It never covers the LCD being
chosen.

### Control items

Picked like a gauge. When choosing ends with an LCD on a control item, that LCD **owns** Up / Down from then on (the
one chosen last, if both show controls). It blinks twice so you know which.

| Item | Right LCD | Left LCD | Up / Down |
|---|---|---|---|
| **Haldex** | ` 65 50` (req / act) | the mode | pick the next / previous mode: it blinks. **OK sends it.** 3 s with no OK cancels. Then `donE`, or `Err` + a letter, for 2 s |
| **Air front** | `F 85` | `F 85` | hold to raise / lower the front axle, release to stop |
| **Air rear** | `r 80` | `r 80` | the same for the rear |
| **Air both** | ` 85 82` | `F` / `r` alternating | both axles |

Haldex mode steps one per press (holding does not race through the modes), and skips modes OpenHaldex would refuse.
Picking first and sending on OK means the mode never passes through FWD on the way from Stock to 75:25.

**Air moves stop** on release, at **75 psi** going up, at **0 psi** going down, after 5 s held, if a release from the
wheel goes missing, and when the cluster stops showing gauges (ignition off).

**Refusals** (shown on the LCD):

| Text | Means |
|---|---|
| `SPd` | over the "wheel air moves allowed up to N km/h" limit (page setting, 0 = no limit), or a limit is set and no speed is heard |
| `SEnS` | no pressure reading |
| `bUSY` | the AirLift is busy, e.g. driving a preset |
| `toP` | already at 75 psi |
| `EMPt` | already at 0 psi |
| `Err A` | Haldex refused: wrong OpenHaldex WiFi password on the AirLift |
| `Err d` | Haldex refused: "control over ESP-NOW" is off in OpenHaldex |

---

## 5. Setting It Up

| Step | Where | What |
|---|---|---|
| 1 | VDS-USB, function 40 (or `vdopatch`) | write the gauges image `canclock_cc_fs1_welcome2_gx_kl` (5C7A4F3E) to the cluster, then a power-down |
| 2 | MFSW page → Setup | tick **ESP-NOW (AirLift)** |
| 3 | MFSW page → Buttons | in the ESP-NOW column, give the buttons you want an AirLift function (OK, Up, Down) |
| 4 | either page | **Pair** (section 6) |
| 5 | AirLift page → Cluster | tick **Send the cluster code (gauges)**; build each LCD's list |
| 6 | AirLift page (only if OpenHaldex's hotspot has a password) | enter the same password, so mode commands are signed correctly. With an open hotspot (as shipped) leave it blank |

OpenHaldex's **control over ESP-NOW** is on by default. can2gauge has the same password field for the same reason.

---

## 6. Pairing And Status

**Pair from one page, either one.** Each page lists the devices of the other kind it hears (name, MAC, channel,
signal, who it's paired to), each with a **Pair** button.

1. Pair sends a request straight to that device, every 500 ms, up to 10 times.
2. The other device accepts **on its own** if it isn't paired, or is already paired to the one asking. Both are now
   locked together and stored through power cycles.
3. A device already paired to something else refuses: the page says *paired to another device: Forget it there first*.
4. **Forget** on either page unpairs both.

Once paired, the wheel sends only to its AirLift and the AirLift takes buttons only from its wheel. Until then it
works with any wheel. Every packet goes out on each device's WiFi station interface, so the MAC never changes with
the hotspot or power state; each page shows its own **ESP-NOW MAC**.

| Page | Shows |
|---|---|
| MFSW (Setup and Buttons) | its ESP-NOW MAC and channel; paired to (or not, or "pairing…"); AirLift connected (heard in 6 s) with signal, or last heard; events sent, delivery failures, last button |
| AirLift (Cluster → ESP-NOW) | its ESP-NOW MAC and channel; one row each for steering wheel, OpenHaldex, can2gauge, usb2ip: connected or last heard, MAC, signal, packets, channel warning. The wheel row adds paired state, firmware, last button, and a warning if the two sides disagree about the pairing |

**Limits:** pairing is not password-protected. With ESP-NOW on, the MFSW's radio stays on with the ignition (about
80-120 mA). In MFSW passthru mode the car also gets the AirLift buttons.

---

## 7. Cluster Side

### Code loaded at power-up

The cluster's EEPROM patch area is full (6 slots, about 778 bytes, all used by the clock, welcome, sweep and
key-learning patches). The gauge code doesn't fit, so the image carries a small **loader** instead, and the AirLift
sends the gauge code into free cluster RAM ($1200-$13FF) after each power-up.

| Frame (cluster ID, 6 bytes) | Means |
|---|---|
| `A5 kk d0 d1 d2 cks` | write 3 bytes at $1200 + kk |
| `A7 kk d0 d1 d2 cks` | write 3 bytes at $1300 + kk |
| `A6 ss 00 00 00 cks` | run, if ss = (seed + sum of $1200-$13FF) & $FF and $1200 holds a JMP |

* The **seed** is a CRC-8 of the image's layout (the RAM addresses the loaded code shares with the image). Code built
  for another image layout fails the check and never runs.
* Accepted **once per power-up**. After that, frames go to the loaded code.
* The gauge code is 454 bytes: 141 frames plus the run frame, about 6 s at 40 ms apart. The AirLift sends it after
  ignition-on, and again every 60 s (every 20 s when it can't see the ignition) in case the cluster has restarted.
  A cluster already running the code ignores the repeat.
* `cks` on every frame = XOR of bytes 0-4, XOR $5A. The cluster reads one frame per 25 ms, so frames go at least
  30 ms apart.

### Gauge frames

| Frame | Means |
|---|---|
| `A8 pp g1 g2 g3 cks` | 3 glyphs into the gauge buffer at pp: 0-5 = odometer row left to right, 6-9 = clock left to right. Glyph bits 0-6 = segments a-g, bit 7 unused |
| `A9 vv ff tt 00 cks` | vv bit 0 / bit 1: odometer row / clock shows the buffer (clear = stock). ff bit 0 / bit 1: blink that LCD (the cluster blinks it at 2.5 Hz). tt: hold in 100 ms steps; no A9 within tt → back to stock (0 = keep) |

The AirLift sends changed glyphs at up to 4 Hz, and resends A9 (tt = 30) and all glyphs every second while a gauge
shows. If the AirLift goes quiet, the cluster is back to stock within 3 s. At each new ignition cycle the cluster
turns the gauges off; the AirLift's resend brings them back within about a second. Clock and welcome frames (types
1-4) work as before; while gauges show, welcome text frames are ignored. The trip button works as stock.

### Why no decimal point

The cluster draws both LCDs from segment maps in its ROM. The odometer row and the clock have 7 segments per digit
(plus the clock's colon); there is no point segment to switch. The trip row above the odometer has a fixed tenths
point, drawn from separate segments. A later image could draw the trip row too, giving a third, 5-digit gauge slot
with one decimal place. That needs a bench test to find which bit is the point.

### Images

| Image | SHA-8 | Size | Slots | Use |
|---|---|---|---|---|
| `canclock_cc_fs1_welcome2_gx_kl` | **5C7A4F3E** | 764 B | 5 | the gauges image, with the key-learning gate (for this car) |
| `canclock_cc_fs1_welcome2_gx` | C99939D5 | 760 B | 4 | the same without the gate |
| `canclock_cc_fs1_welcome2_kl` | A94EC5E8 | 776 B | 6 | the image before gauges (clock, welcome, sweep, gate) |

Every image keeps the fast needle sweep, LED sweep, CAN clock, welcome text and comfort-bus slot keeper (see
[`05_patch_pseudocode.md`](05_patch_pseudocode.md) and [`04_airlift_can_display_clock.md`](04_airlift_can_display_clock.md)).

---

## 8. ESP-NOW Formats

| Format | From → to | Carries |
|---|---|---|
| BTNNOW v2 (`btnnow_proto.h`, shared by MFSW and AirLift) | MFSW ↔ AirLift | button events, status (HELLO), pairing |
| OHX v1 (`ohx_proto.h`) | OpenHaldex → all; AirLift / can2gauge → OpenHaldex | status every 100 ms (mode, lock requested / actual, speed, rpm, boost, temps); signed commands; the gauge's "listening" HELLO every 2 s, which keeps OpenHaldex's WiFi from switching off |
| CANNOW | OpenHaldex → all | relayed powertrain CAN frames |
| ECUNOW | usb2ip → all | aftermarket ECU values |
| can2gauge chain | can2gauge → all | its signal values |

**BTNNOW v2:**

| Type | Direction | Carries |
|---|---|---|
| 1 EVENT | wheel → AirLift | button (OK 1, Up 2, Down 3, Left 4, Right 5, Back 6, Menu 7, Vol+ 8, Vol− 9, Mute 10, Next 11, Prev 12, Voice 13, Phone 14), event (press 1, release 2, long at 800 ms 3, repeat every 200 ms 4), time held. Sent 3 times with one sequence number |
| 3 HELLO | both, every 2 s | role, firmware, paired MAC, channel, name |
| 4 PAIR_REQ / 5 PAIR_ACK / 7 PAIR_NAK | either | pairing request / accepted / refused (with who it's paired to) |
| 6 UNPAIR | either → partner | forget me |

Type 2 (capture, v1) is retired.

---

## 9. What Is Proven

| Item | State |
|---|---|
| Gauge image and loaded code | 21 emulator checks pass (loading, wrong-layout refusal, A8/A9, blink, hold, ignition cycle). Not yet on a cluster |
| AirLift V2.23, MFSW 1.24 | written; not yet built or run |
| Pairing, status | not yet run |
| Haldex mode command | uses can2gauge's working signing code; not yet tried from the AirLift |
| Air moves from the wheel | reuse the AirLift's manual-key path; **test the 75 / 0 psi stops with the car stationary first** |
| Trip row as a third slot | idea only |

Test order: write the cluster image, pair the wheel and AirLift, check both status panels, then choose gauges, then
the Haldex control, then the air control with the car stationary.
