# 03 - Turning the cluster immobiliser off in hardware (3B0920929A, VDO V04)

Cluster: VDO 3B0920929A "KOMBI+WEGFAHRSP VDO V04", software VWK503MH 09.00, Passat-B5-type, fitted in a Golf Mk4 with
an aftermarket engine ECU (no immobiliser). Problem: with the ignition on, the cluster's immobiliser sends a 5-baud $01
wake-up every ~10.4 s looking for an engine ECU that never answers.

This document proposes a **hardware** fix with no write to the cluster: make the cluster believe at power-up that it is
a non-immobiliser board ("KOMBIINSTRUMENT"). It is written for a spare PCB on the bench first. Nothing here has been
tried yet. Code references are to `tools\re\cluster_re\fixed_lin.asm` (CPU $4000-$7FFF) and `bank1_lin.asm` (bank 1,
$8000-$FFFF). Confidence: **H** = seen directly in code or a primary document, **M** = strong inference, **L** = guess
that needs checking on the board.

Background: `02_reverse_engineering.md` section 2.6 (the gate), `tests\cluster_map.md`, `tests\immo_off_research.md`
(wiring route P0 and the public immo-off research, not repeated here).

---

## 1. Summary

| Item | Finding | Conf. |
|---|---|---|
| What switches the immobiliser on | One port pin, CPU register **$1FC4 bit 1**, read **once at CPU reset**. Pin reads **low -> immobiliser on**; high -> off | H |
| Where the result goes | $0B38 bit 0 -> $0C25 bit 0 -> accessor `$77A0`, which every immobiliser function asks. No EEPROM byte is involved | H |
| Same pin later | Output, driven only when the immobiliser is on: it is set when the cluster receives a tester's 5-baud address and cleared again when it goes back to immobiliser master mode, so it switches the K/W path | H (code) / M (function) |
| Why an immobiliser board reads low | Most likely the K/W-switch drive network (transistor base or MOSFET gate pull-down) loads the pin to ground. A non-immobiliser board leaves that circuit out, so the pin reads high | M |
| Physical pin | **Not identified from documents.** The chip belongs to the Micronas CDC16xxF family (65C816 core, PQFP100 in the documented parts), but the family's I/O register map is not public, so which package pin $1FC4 bit 1 is cannot be looked up. Find it on the bench (section 5) | M (family) / - (pin) |
| Proposed mod | Remove the one part that pulls the pin low at power-up (series base/gate resistor, or a strap resistor). Add a 47 k pull-up to the CPU's 5 V only if the pin then does not read high reliably. Fully reversible | M |
| Expected result | Ident "KOMBIINSTRUMENT VDO ...", address $25 silent, groups 22-25 refused, $0B38.0 = 0 and $0C25.0 = 0, no 5-baud wake-ups, cluster diagnosis on $17 still works. The EEPROM (odometer, keys, VIN, immobiliser data) is not touched | H for gate and ident; M-H that the wake-ups stop |
| Side effect | The K/W switch stays in its idle state. If anything still needs to be reached over the cluster's W pin, that path is lost. For this car (no ECU on W) that does not matter | M |

This is the hardware version of write proposal P4 in doc 02 (patch `00 5F 6B 00` = "strap flag never set"). It needs
no unlock, no write and no patch loader, and it acts before any immobiliser code runs.

Security note: the car has no working immobiliser already, because the aftermarket ECU never asks the cluster for
permission to start. This mod does not change that. It only stops a cluster that is looking for a partner that is not there.

---

## 2. What the firmware does with the strap

### 2.1 The read at reset (fixed ROM $5F41, called once from the reset path $6994 -> $5F37)

```
5F41  AD D5 5E  LDA $5ED5        ; ROM constant $06 = normal setting of port config $1FC6
5F44  29 06     AND #$06
5F46  09 20     ORA #$20         ; $26: bit 5 added for the read
5F48  8D C6 1F  STA $1FC6
5F4B  85 20     STA $20
5F4D  AD 0F 1F  LDA $1F0F        ; save bank register
5F50  48        PHA
5F51  A9 02     LDA #$02
5F53  8D 0F 1F  STA $1F0F        ; bank 2
5F58  20 B3 F8  JSR $F8B3        ; bank 2 routine, not dumped; most likely a settling delay
5F5E  8D 0F 1F  STA $1F0F        ; (after PLA) bank restored
5F63  AD C4 1F  LDA $1FC4
5F66  29 02     AND #$02         ; pin 1 of this port
5F68  D0 07     BNE $5F71        ; HIGH -> clear the flag
5F6A  A9 01     LDA #$01
5F6C  0C 38 0B  TSB $0B38        ; LOW  -> $0B38 bit 0 = 1 ("immobiliser hardware fitted")
5F6F  80 05     BRA $5F76
5F71  A9 01     LDA #$01
5F73  1C 38 0B  TRB $0B38
5F76  AD D5 5E  LDA $5ED5
5F79  8D C6 1F  STA $1FC6        ; back to $06
5F7C  60        RTS
```

`$1FC6` is a configuration register of the same port (its exact bit meanings are not public, see 3). The reading in doc 02,
"bit 5 = pull-up on pin 1 during the read", fits the code but is an inference (M-L). What is certain (H): the firmware changes
the port setup, waits, samples bit 1 of $1FC4, and treats **low as "immobiliser fitted"**.

### 2.2 From the flag to the gate (bank 1 $FB77, reset $69D1) and the accessor $77A0

```
FB77  20 7D 5F  JSR $5F7D        ; $5F7D: A = $FF if $0B38 bit 0, else $00
FB7A  AA        TAX
FB7B  F0 05     BEQ $FB82
FB7D  A9 01     LDA #$01
FB7F  0C 25 0C  TSB $0C25        ; the only write to $0C25 in the visible code
FB82  20 A0 77  JSR $77A0
FB85  90 0F     BCC $FB96        ; gate off -> no immobiliser module is started
FB87  20 6D DF  JSR $DF6D        ; ... immobiliser init, transponder reader ($817A), PIN entry ($F352) ...

77A0  A9 01     LDA #$01
77A2  2C 25 0C  BIT $0C25
77A5  D0 03     BNE $77AA
77A7  18        CLC              ; C = 0: immobiliser off
77A8  80 01     BRA $77AB
77AA  38        SEC              ; C = 1: immobiliser on
77AB  60        RTS
```

About 45 call sites use `$77A0`: the periodic immobiliser task, the ignition dispatchers, the K/W switch, the slave
dispatcher (address $25 is accepted only when on, $4D05), measuring groups 22-25, and the ident text. The ident code at
bank 1 $9796 picks the text at $96B3 "KOMBIINSTRUMENT VDO ..." when C = 0 and $96D7 "KOMBI+WEGFAHRSP VDO ..." when
C = 1 (H, strings seen in `bank1.bin`). $9783 also sets $07C1 bit 7 only when the gate is on (probably the extra ident
with Immo-ID/VIN, L).

### 2.3 The strap is read only at a CPU reset

`$5F37` (strap + two other inits) is called from the reset sequence at $6994. A second start-up path at $6B68 calls
`$5F3A`, which skips the strap read (M: probably wake-up from sleep when terminal 15 comes on while terminal 30 stays).
$0C25 is RAM and is cleared only at reset. **Consequence for testing: after any change, remove terminal 30 (and 15) for
at least 10 s, not just the ignition.** Otherwise the old result stays in RAM.

### 2.4 The same pin as an output: the K/W switch

```
4A45  20 A0 77  JSR $77A0        ; only if the gate is on
4A48  90 05     BCC $4A4F
4A4A  A9 02     LDA #$02
4A4C  1C C4 1F  TRB $1FC4        ; pin LOW
4A50  20 A0 77  JSR $77A0        ; only if the gate is on
4A53  90 05     BCC $4A5A
4A55  A9 02     LDA #$02
4A57  0C C4 1F  TSB $1FC4        ; pin HIGH
4A5B  AD C4 1F  LDA $1FC4        ; read back: if LOW and gate on ->
4A5E  89 02     BIT #$02         ;   $1FBE = $06 (ROM $5F36), $1FB8 bit 5 = 0, $0AD3 bit 7 = 1
                                 ; $4A78 (gate on): $1FBE = $46 (ROM $5F35), $1FB8 bit 5 = 1, $0AD3 bit 7 = 0
```

When the pin is driven:

| Event | Code | Pin |
|---|---|---|
| Ignition on, gate on | bank 1 $FCF9 -> $FCFE `JSR $4A45` | LOW |
| A tester's 5-baud address is received: $17 (`$97` with parity) -> $4CD3, $19, $BF, $25 (gate on), $01/$33 and any other address -> $4D36 (pass-through to bank 3 $CEB5) | $4D26 / $4D36 / $4D5D `JSR $4A50` | HIGH |
| Session over / back to immobiliser master | $4DED, $4F1E `JSR $4A45` | LOW |
| Timer $0AE6 runs out; ignition-off path | bank 1 $FCD8, $FD0B, $FD23 `JSR $4A50` | HIGH |

So **HIGH = a tester is talking on the K-line (the K/W path is open to the tester)**, **LOW = the cluster keeps the W
side for its own immobiliser exchange**. That reading is M: the code proves when the pin moves, not what the circuit does
with it. With the gate off, none of these writes happen; the pin stays as the reset code leaves it.

**Conclusion (H):** the immobiliser is on when $1FC4 bit 1 reads low during the reset-time read. Make that pin read high
at reset and the whole immobiliser is off for that power cycle, every time.

---

## 3. The CPU: what the data sheets say

| Question | Answer | Conf. |
|---|---|---|
| Family | Micronas (ex ITT) CDC16xxF "Car Dashboard Controller": WDC **65C816** core (runs 65C02 code in emulation mode, which fits the disassembly), banking unit, "**Patch module (up to 5 cells)**", one UART, five stepper drivers, 48x4 LCD. The 5-cell patch module matches the 5-entry ROM patch table in this cluster's EEPROM ($065C-$066F, doc 02 section 2.7) | M (family), H (patch match) |
| Member | Not known. The CDC1631F-E has only 64 KB ROM; this cluster has more (fixed + several 32 KB banks), so it is a bigger mask or a VDO-specific part. **Read the marking** (photo, section 9) | - |
| Package | CDC1607F-E and CDC1631F-E: **PQFP100, 0.65 mm pitch**, 14 x 20 mm body; the family is stated to be pin-compatible | H for those parts, M for this board |
| Pin numbering (PQFP100) | Pin 1 next to the corner marked by the dot/bevel; counting anticlockwise seen from the top: pins 1-30 on the first long side, 31-50 on the short side, 51-80 on the other long side, 81-100 on the other short side | H (standard QFP, labels 1/30/31/50/51/80/81/100 in the CDC1607F-E figure) |
| Port types | 52 U-ports (universal: GPIO or LCD), 24 H-ports (high-current), P0 = analogue inputs | H |
| CDC1607F-E basic pin functions | 1-4 U3.3-U3.0, 5-8 U6.7-U6.4, 9 TEST, 10 RESETQ, 11-12 XTAL2/1, 13 VSS, 14 VDD, 15-18 U6.3-U6.0, 19-26 U1.7-U1.0, 27-32 H1.5-H1.0, 33-34 HVDD1/HVSS1, 35-40 H0.5-H0.0, 41-46 H3.5-H3.0, 47-48 HVDD2/HVSS2, 49-54 H2.5-H2.0, 55-63 P0.9-P0.1, 64 VREF, 65-66 AVDD/AVSS, 67-74 U2.7-U2.0, 75-82 U5.7-U5.0, 83-90 U4.7-U4.0, 91-94 U7.3-U7.0, 95-96 UVSS/UVDD, 97-100 U3.7-U3.4 | M (reconstructed from extracted text; check against the PDF figure) |
| Register map ($1FC4, $1FC6, $1FD0, $1FBE ...) | **Not public.** The public CDC16xxF documents (CDC1607F-E specification, CDC1631F-E product information) give pins and features but no I/O register list; they refer to a family user manual that is not online. The later ARM-based CDC32xxG documents say their I/O block at $00F90000 was "formerly 1F00", which confirms the $1Fxx I/O page lineage, but their port registers were moved, so the offsets cannot be carried over | H that it is not public |

**Result:** $1FC4 is the data register of one 8-bit port (bit 0 = a pulse-capture input read at $5289, bit 1 = the strap /
K/W switch, bit 6 = an input sampled every 1 ms at $5445), and $1FC6 is a configuration register for it. Which package
pin that is can only be found on the board. Use the method in section 5.

---

## 4. Cluster hardware

### 4.1 Connector pins for the bench

The working harness or adapter on the car is the authority: it already powers this cluster. The table below is from
forum pinouts of VDO Mk4/B5-era clusters (two 32-pin connectors, blue T32a and green T32b). Check every pin against the
PCB before powering: terminal 30/15 go to the regulator input through protection parts, terminal 31 to the wide ground copper.

| Function | Pin (forum) | Conf. |
|---|---|---|
| Terminal 15 (ignition) | blue 1 | M |
| Terminal 30 (battery) | blue 23 | M |
| Terminal 31 (ground) | blue 24 (some posts add blue 9; blue 7 reported not needed) | M |
| K-line (diagnosis, to OBD pin 7) | blue 25 | M |
| W-line (immobiliser to engine ECU) | green 5 | M-L |
| Immobiliser reader coil | green 2 = coil 1 (green 1 probably coil 2) | L |
| Bench comfort | ground blue 22 (coolant level) and blue 8 (coolant warning) to stop the STOP warnings | L |

### 4.2 Immobiliser parts on the PCB (what to look for)

No public teardown of a 3B0920xxx VDO board names the immobiliser parts, so this is what the code and the VW
immobiliser design imply, not a parts list:

| Block | What it probably looks like | Conf. |
|---|---|---|
| Transponder reader | A 125 kHz base-station IC (types such as the Temic/Atmel U2270B or the Philips/NXP PCF7991 are used for this job; **neither is confirmed for this board**) next to the green connector's coil pins, with a few film capacitors and resistors of the LC antenna circuit | L |
| K/W switch | Between the K pin (blue 25) and the W pin (green 5): one or two small transistors or a small MOSFET (SOT-23 / SOT-323), possibly a dual digital transistor, with protection (series resistor, zener/TVS or diode) on each line. Its control comes from a CPU pin through a resistor. That CPU pin is the strap pin | M |
| K-line transceiver | A K-line interface IC or discrete transistor stage on the K pin, feeding the CPU UART (RX also seen as port $1FD0 bit 1 in the 5-baud receiver at $4B1C-$4C1F) | M |

### 4.3 Immobiliser and non-immobiliser boards

Non-immobiliser B5 clusters exist: Ross-Tech says most 1998-2001 B5 Passats for the US/Canada, and some other
pre-2001.5 B5s, have no immobiliser at all. The firmware carries both ident texts and decides by the strap, so the same
software (and very probably the same PCB) is built in both variants. The cheapest way to tell the board variant is
**unfitted footprints**: on a "KOMBIINSTRUMENT" board the reader IC, the coil-circuit parts and the K/W switch parts are
expected to be missing (M). If any spare in the pile identifies as KOMBIINSTRUMENT, photograph it next to an immobiliser
board: the parts that are missing on it, around the strap pin, are the ones to remove.

### 4.4 Public information on a hardware "immo off" for these clusters

Nothing found. Public immo-off work for these cars is done in the engine ECU, or with immobiliser emulators fitted to the
W-line; no source describes a strap or a "remove this resistor" change on VDO B5/Mk4 clusters (see also
`tests\immo_off_research.md`). The strap described here comes from this cluster's own firmware.

---

## 5. Finding the pin

Do A first (power off, no risk). B confirms it live. C proves it without soldering.

### A. Trace from the W pin (power off)

1. Find green pin 5 on the PCB connector. Follow its copper: usually a series resistor / protection, then the
   collector or drain of a small transistor. Photograph the area.
2. Identify that transistor's base or gate. It goes through a resistor (typically 1 k-47 k) to a **CPU pin**. There may
   also be a resistor from base/gate to ground. Follow the trace to the CPU with a needle probe and a meter on beep.
3. Note the CPU pin number counting from the pin-1 mark (section 3). Measure:
   * CPU pin to ground, meter on diode test (red on the pin): a base path shows a resistor plus a ~0.6 V junction
     (reading higher than 0.6 V, steady); a gate with a pull-down shows a plain resistance.
   * Compare with two or three neighbouring CPU pins so you know what "normal" looks like.
4. Also check whether the other side of the switch goes to blue pin 25 (K). If yes, this is the K/W switch (M -> H).

### B. Live check (bench power, ignition on)

Bench supply 12-13.8 V, current limit 1 A, terminal 30 and 15 on, 31 to ground. The K-line cable needs 12 V on its OBD
pin 16 and ground on 4/5; its pin 7 goes to the cluster's K pin. No engine ECU is connected, so the cluster behaves
exactly as in the car.

1. Scope (10x probe, ground on terminal 31) on the CPU-side pad of the resistor found in A, second channel on the K pin.
2. Run `KlTest probe 17`. Expected (from 2.4): on the 5-baud $17 the pin goes **high** about 2 s after the start of
   the address byte, and goes **low** again a few seconds after the session ends ($4D26 then $4DED/$4F1E). This is the
   most reliable trigger, because you start it yourself.
3. Leave the line alone and watch for a minute. The 5-baud $01 wake-ups appear every ~10.4 s on the K and/or W pin
   (200 ms per bit). Whether the strap pin also moves around each wake-up is not proven (the sender is in undumped
   code), so treat a toggle here as extra evidence only.
4. If A found nothing clear, use B on its own: with the probe on each candidate (pads around the K/W area, then CPU
   pins via the resistors next to them), the right net is the one that **changes state with every `probe 17`**.
5. Optional: trigger the scope on terminal 30 rising and look at the pin during the first ~0.5 s. If the config change
   at $5F48 works as a pull-up, the pin may show a short step while the reset code reads it; on the immobiliser board it
   should stay below ~1 V.

### C. No-solder proof

1. Ignition off, terminal 30 off for 10 s.
2. Clip a **2.2 k resistor from the CPU's 5 V** (regulator output or a decoupling capacitor at VDD; measure it first)
   to the CPU-side pad of the resistor found in A. Measure the voltage on the pad while powered: it must be above about
   3.5 V. If it stays lower (a low-value base resistor), skip to section 6; do not lower the 2.2 k.
3. Power up (30, then 15). Run `KlTest probe 17`: the ident should now read **KOMBIINSTRUMENT VDO**. Remove the clip,
   power-cycle 30 again: it must go back to KOMBI+WEGFAHRSP. That pair of results identifies the pin beyond doubt.

Only clip onto nets that measure between 0 and 5 V with power on. Never clip onto anything connected to 12 V.

---

## 6. The modification

### 6.1 Preferred: remove the pull-down (reversible)

Lift or remove **the one part that gives the pin its path to ground at power-up**:

| Board shows | Remove | After it |
|---|---|---|
| CPU pin -> series resistor -> transistor base (NPN) | the series resistor (lift one end or remove it; keep it) | Transistor stays off (its base-emitter resistor holds it off; if there is none, also remove the transistor or fit 22 k base-emitter so the base does not float) |
| CPU pin -> resistor -> MOSFET gate, gate pull-down resistor to ground | the series resistor (the gate pull-down then has no effect on the CPU pin) | MOSFET held off by its own pull-down |
| A separate resistor (or 0 ohm link) from the pin to ground, besides the switch | that resistor | Switch circuit unchanged; check after it that the switch is not driven at start-up |

Then power-cycle 30 and check (section 7). If the pin reads high, stop: that is the mod.

**If it does not read high reliably** (ident changes from cycle to cycle, or stays KOMBI+WEGFAHRSP), the CPU side has
no internal pull-up during the read: fit a **47 k from the CPU-side pad to the CPU's 5 V**. With the gate off the
firmware never drives this pin, and even if the reset code drives it low, 47 k costs about 0.1 mA.

### 6.2 If the pull-down cannot be separated from the switch

If the base/gate network is the strap and you want to keep the switch working, there is no clean split, because the
firmware's own definition of "immobiliser fitted" is "the switch circuit is there". Options:

| Option | How | Side effect |
|---|---|---|
| 6.1 as above (switch disabled) | remove the series resistor | The K/W switch stays off. K and W stay separated |
| Switch disabled + permanent link | 6.1, plus a wire (or 0 ohm) K-W at the harness or across the switch | Tester on OBD pin 7 reaches whatever is on W, as on a non-immobiliser car. Only useful if something on W must be diagnosed |
| Strong pull-up, switch left fitted | 4.7 k from 5 V to the CPU pin side, nothing removed | The pull-up must beat the base network at reset (check with the 3.5 V rule); it also turns the transistor on, so K and W are joined permanently. Equivalent to the link above, but harder to predict. Second choice |

**For this car:** the aftermarket ECU is not on the W-line, so the switch is not needed. Option 6.1 is the recommendation.
The other modules on OBD pin 7 (ABS, airbag, etc.) are on the K-line directly in the Mk4 wiring, not through the
cluster's W pin (M), so they are not affected either way.

### 6.3 What the mod does not touch

* The external EEPROM: odometer, coding, adaptation, SKC/PIN, keys, VIN, Immo-ID, immobiliser status (06) and the needle
  sweep patch block stay exactly as they are. The gate is RAM only, decided at each reset.
* Undo = solder the part back (or remove the pull-up) and power-cycle 30. The cluster comes back as KOMBI+WEGFAHRSP
  with the same keys and status, because nothing was forgotten.

---

## 7. What to expect, and how to check it (read-only tools)

All commands are the existing read-only harness `tools\kltest\KlTest.exe`. Do every check after a **full power cycle
(terminal 30 off for 10 s)**.

| Check | Command | Before | After the mod | Conf. |
|---|---|---|---|---|
| Ident text | `KlTest probe 17` | `KOMBI+WEGFAHRSP VDO V04` | starts with `KOMBIINSTRUMENT VDO` (part number 3B0920929A unchanged) | H |
| Extra ident (Immo-ID / VIN) | `KlTest probe 17` | present | probably absent ($07C1 bit 7 not set) | L |
| Address $25 | `KlTest probe 25` | answers (immobiliser) | no answer (not accepted by the slave dispatcher at $4D05) | H |
| Measuring groups 22-25 | `KlTest groups 17 22 23 24 25` | 022 = 1/0/1/1, 023 = 1/1/1/6 ... | refused (NAK) | H (code $C411) |
| Strap and gate in RAM | `KlTest vdo 17 watch 60` (column $0B38, and the last byte of the $0C1C+10 column = $0C25) | $0B38 bit 0 = 1, $0C25 bit 0 = 1 | **$0B38 bit 0 = 0, $0C25 bit 0 = 0**; $0CAD stays 0 and nothing changes on a 10.4 s rhythm | H |
| 5-baud wake-ups | `KlTest listen 60` (nothing else on the line) | a foreign break every ~10.4 s (about 5-6 in 60 s) | **0 foreign breaks** | M-H (the sender is in undumped code, but every immobiliser module is started only when the gate is on) |
| W pin on the scope | scope on green 5 | wake-up traffic every ~10.4 s | quiet | M-H |
| Cluster diagnosis | `KlTest probe 17`, `KlTest vdo 17 info` | works | works: the $17 slave path does not depend on the gate | H |
| Fault memory | read faults on $17 | immobiliser / ECU-not-responding faults | none new after clearing | M |
| Gauges, odometer, LCD | visual | normal | unchanged (EEPROM not touched) | H |
| Immobiliser lamp | visual | immobiliser logic active | no immobiliser lamp logic | M |

If the ident changes but `listen` still shows breaks, the sender has another trigger that does not depend on $0C25.
Then stop and look at the bank-2 code (`02_reverse_engineering.md` P2) before going further.

---

## 8. Bench test plan for a spare PCB

| # | Step | Photograph / measure | Pass |
|---|---|---|---|
| 0 | Choose a spare that is also 3B0920xxx VDO. Photograph its label (part number, VDO number, date) | label, both PCB sides (section 9) | - |
| 1 | Power it on the bench (4.1 pins, current-limited supply). `KlTest probe 17`, `KlTest vdo 17 info` | supply current; ident; software version (`1B 84`) | Ident KOMBI+WEGFAHRSP and software **VWK503MH 09.00**. If the software differs, the strap may be elsewhere: check its code before relying on this document |
| 2 | Baseline: `KlTest vdo 17 watch 60`, `KlTest listen 60`, `KlTest groups 17 22 23 24 25` | save the logs; scope shot of K and W during a wake-up | $0B38.0 = 1, $0C25.0 = 1, breaks every ~10.4 s |
| 3 | Power off. Section 5 A: trace W pin -> switch -> resistor -> CPU pin | close-up photo with the parts marked; diode-test readings of the pin and 3 neighbours | One CPU pin with a path to ground through the switch drive |
| 4 | Power on. Section 5 B: scope the CPU-side pad, run `probe 17` | scope shot showing the pin going high on the 5-baud $17 and low after | Pin follows the session |
| 5 | Section 5 C: 2.2 k clip to 5 V, power-cycle 30, `probe 17`; remove clip, power-cycle, `probe 17` | pad voltage with the clip; both ident texts | KOMBIINSTRUMENT with the clip, KOMBI+WEGFAHRSP without |
| 6 | Section 6.1: lift the series (or strap) resistor. Keep the part | photo before and after | - |
| 7 | Power-cycle 30 five times; each time `probe 17` | ident each time | KOMBIINSTRUMENT 5 of 5. If not: fit the 47 k pull-up and repeat |
| 8 | Full check of section 7: `vdo 17 watch 60`, `listen 60`, `groups ...`, `probe 25`, faults, gauges | logs, scope shot of the W pin | All as in the "After" column |
| 9 | Leave it powered 30 min with ignition on, then `listen 60` again | supply current | Still 0 breaks, no resets |
| 10 | Undo test: refit the part, power-cycle, `probe 17` | ident | KOMBI+WEGFAHRSP back, group 023 = .../6 as before |
| 11 | Only then repeat 3, 6, 7, 8 on the car's own cluster (or fit the modified spare after copying the car's EEPROM to it, which is a separate job with its own risks) | - | - |

---

## 9. Risks

| Risk | What could happen | Prevention |
|---|---|---|
| ESD | CMOS CPU, EEPROM and the reader IC damaged | Grounded wrist strap and mat; board on the mat, not on plastic |
| Wrong pin | Pulling up or cutting a reset, stepper, LCD or supply net | Do A, B and C in order; clip only onto 0-5 V nets through 2.2 k; never solder on the 0.65 mm QFP pins themselves, work on the discrete resistor |
| Breaking the cluster's own K-line path | If the lifted part was in the K receive/transmit chain, $17 diagnosis stops | Check `probe 17` straight after step 6; the part is kept and goes back |
| K/W path lost | Nothing reachable through the cluster's W pin any more | Not needed with the aftermarket ECU; add a K-W link if ever needed (6.2) |
| Floating pin | Ident alternates between the two texts on different starts | 47 k pull-up to 5 V (6.1) |
| Undumped sender | The wake-ups could have a trigger other than $0C25 | Step 8 checks it with `listen`; if breaks remain, stop and read bank 2 first |
| Odometer / EEPROM | Not touched by this mod: no write, no unlock needed beyond the read-only session | Still keep the full EEPROM backups of the car's cluster from earlier reads; never run a write command during these tests |
| Power | Reverse polarity or a spike on the bench | Current-limited supply, fuse in the 30 line |
| Mechanics | Bending stepper needles, tearing the LCD flex | Do not move needles by hand; support the board on the bench |
| Wrong software | A spare with another software version may read the strap differently | Step 1 checks the version |

---

## 10. Photos that would pin it down

1. Both sides of the whole PCB, flat, even light, high resolution (every part marking readable when zoomed).
2. The connector area, both connectors, with pin 1 of each connector visible, and the copper around green 5 and blue 25.
3. The CPU: top marking (all lines) and the pin-1 corner; the same for the EEPROM and any second large IC.
4. The reader IC and the parts around the coil pins (green 1/2).
5. Close-ups of every SOT-23/SOT-323 part between the connectors and the CPU, with the markings readable.
6. The voltage regulator and the 5 V rail (a capacitor at the CPU VDD pin).
7. If any spare identifies as KOMBIINSTRUMENT: the same views of that board, same angle, so unfitted footprints show.

---

## 11. Still unknown

* The physical pin and the exact strap parts (needs the board: sections 5 and 10).
* The bit meanings of $1FC6, $1FBE and $1FB8 (no public register map).
* Whether the K/W switch, when off, separates K and W completely (measure K-W resistance with power off, then with the
  pin high and low).
* Whether the 5-baud sender in bank 2/3 checks only $0C25 (the `listen` check in step 8 answers this for the mod).
* The CPU's exact part number (photo of the marking).

---

## Sources

* Micronas CDC1607F-E Automotive Controller specification (Advance Information, 31 Mar 2003, 6251-608-2AI): pin
  assignment, PQFP100, port types - https://manualzilla.com/doc/5748363/micronas
* Micronas CDC1631F-E product information (Aug 2005, 6251-617-1PI): 65C816 core, "Patch module (up to 5 cells)", banking,
  family pin compatibility, 100-pin PQFP 0.65 mm - https://dtsheet.com/model/1182344
* Micronas CDC3231G-C specification (ARM-based successor; I/O block "formerly 1F00", port register names) -
  https://manualzilla.com/doc/5724321/micronas
* Micronas press release, CDC32xxG in the 2005 Passat (later generation, for family context) -
  https://www.micronas.tdk.com/en/node/39760
* Ross-Tech wiki, VW Passat (3B) Immobilizer (B5 cars without immobiliser; Immo II/III) -
  https://wiki.ross-tech.com/wiki/index.php/VW_Passat_(3B)_Immobilizer
* TDIClub, bench-powering a VDO cluster (blue 1/23/24/25, warning inputs) - https://forums.tdiclub.com/showthread.php?t=309672
* Ross-Tech forum thread 32166 (K into the cluster, W out to the ECU) - https://forums.ross-tech.com/index.php?threads/32166/
* VW Golf Mk3 workshop manual, immobiliser self-diagnosis (immobiliser and engine ECU talk over the W line) -
  https://workshop-manuals.com/volkswagen/golf-mk3/vehicle_electrics/electrical_system/self_diagnosis_v.a.g_inspection_service/self-diagnosis_of_immobilizer/
* Cluster FAQ (VW Vortex, copy on Scribd; reader coil on green 2, W-line on green 5; unverified) -
  https://www.scribd.com/document/329205392/Cluster
* Searched without result: a public teardown naming the reader IC (U2270B / PCF7991) on 3B0920xxx boards, the CDC16xxF
  family user manual (register map), and any public "strap" or "remove a resistor" immo-off for these clusters.
