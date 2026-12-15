# 05 - Patches as pseudocode

Every patch in this project is described below as readable pseudocode. Real addresses are in the trailing comments
(`[$xxxx]` = where it sits in the module's code). The exact bytes come from the build scripts named in each section.
Those scripts are the authority: if this page and a script disagree, the script wins.

Confidence: **H** = read directly from the module's code, **M** = the code path is clear but the real-world name is
inferred, **L** = guess. "Unproven" means it has not been seen working on a car.

## Status

| Patch | Module | Built by | On a car? | Proven? |
|---|---|---|---|---|
| Fast needle sweep (fs1) | cluster 17 | `cluster_re/fastsweep_build.py` (and inside `canclock_build.py`) | yes, inside `canclock_cc_fs1_welcome2_kl` | yes: cold start and quick ignition cycle (2026-12-12) |
| fs1 "nosweep" | cluster 17 | `fastsweep_build.py fs1_nosweep` | no | no. Do not rebuild from the current source (see 1.2) |
| hayperek_retimed | cluster 17 | `cluster_re/hayperek_retime.py` | no | no |
| Original third-party sweep | cluster 17 | (found in the cluster) | yes, as found | yes (it was in the car) |
| Clock over CAN | cluster 17 | `cluster_re/canclock_build.py` | yes | **no**: the frame reached the slot, the handler fix came after |
| Welcome text | cluster 17 | `canclock_build.py` | yes | built-in text yes; frames A2/A3/A4 no (they need the CAN link) |
| Comfort slot keeper | cluster 17 | `canclock_build.py` | yes | slot restored on the car (16:34); handler still unproven |
| Key-learning gate | cluster 17 | `cluster_re/add_gate.py`, `keylearn_build.py` | inside `_kl` images | gate not yet checked live |
| Slot probe | cluster 17 | (test image) | yes | yes: **6 slots** |
| Gauges (code loaded over CAN at power-up) | cluster 17 | `canclock_build.py` + `ext_build.py` (`_gx_kl`, 5C7A4F3E) | no | 21 emulator checks; see [`06_cluster_gauges_and_wheel_controls.md`](06_cluster_gauges_and_wheel_controls.md) |
| Fold on lock / unfold on unlock | driver's door (via 46) | `door_re/foldlock_build.py` | no | no |
| Pin finder (CCM code hook) | comfort module 46 | `ccm_re/ccmpatch_build.py` | no | no |

---

# 1. Instrument cluster (VDO 3B0920929A, VWK503MH, ROM id 00AE)

**How a cluster patch loads.**
* All cluster patches sit in the EEPROM patch area $04F6-$07FF.
* At every CPU reset the ROM loader (bank 2 $E493) checks the header and checksum, copies the code and data to RAM
  ($0E83 onwards, RAM = EEPROM + $0987) and loads the slot table.
* Each **slot** swaps one ROM byte at a physical address, which is how a ROM call is turned into a call to the patch.
  The cluster has **6** slots (slot probe, 1.10).
* A bad header or checksum leaves the patch unit off, and the cluster runs stock.
* A new image needs a full cluster power cut to load. The "reinstall" header bit did not work on the car.

Words used below:
- **pass**: one run of the main loop, 25 ms (M-H).
- **tenths**: the ROM's 100 ms counter since ignition-on ($0CC1). It stops at 255.
- **X**: the stepper handler index the ROM is about to jump to.
- **S**: the stepper state, `$0B37 & $3C`.
- **Gauge channels**: ch0 coolant, ch1 rev counter, ch2 speedometer, ch3 fuel. The full-scale values are proven;
  which channel drives which gauge is M.

## 1.1 Fast needle sweep (fs1)

**README name:** "Fast needle sweep" (function 40).
**Files:**
- Built by `tools/re/cluster_re/fastsweep_build.py`, variant `fs1`.
- Image `fastsweep_fs1.bin`: 298 bytes, EEPROM $04F6-$061F, header `34 96 0E 01 00 AE`, 5 slots.
- With the clock options ticked, the image comes from `canclock_build.py`, whose hook 1 has the same logic.

**What it does.** At ignition-on the needles go to full scale, come back to zero and then show live values after
about 1.7 s. The warning LEDs light one by one and go out again while this happens. Nothing hides the warning inputs.

**Hooks.**
- **Hook 1** takes the place of the stepper dispatcher `JMP ($550F,X)` at fixed ROM [$55F9]; the slots write
  `JMP $0E83` there. It runs once per pass from the stepper main tick [$5587], with the ignition on (main state $0E)
  and in ignition-off state 4.
- **Hook 2** changes the operand of `JSR $C805` at bank 2 [$C658] to `JSR $0F10`. It runs once per pass in the lamp
  task, ignition on.

**State** (RAM, loaded from EEPROM at every reset):

| RAM | EEPROM | Meaning |
|---|---|---|
| $0F51 `ST` | $05CA | 0 = armed, 1 = sweeping, 2 = done for this ignition cycle |
| $0F52 `CNT` | $05CB | passes since the sweep started |
| $0F53 `UPN` | $05CC | 36: passes at full scale (0.90 s) |
| $0F54 `ENDN` | $05CD | 68: pass at which the sweep ends (1.70 s) |
| $0F55 `FULLT` | | targets $0500 / $0FCF / $0FF1 / $0500 (ch0-ch3), as in the third-party block |
| $0F5D / $0F6E / $0F7F | | `LT1` / `LT2` / `LT3`, 17 lamp steps each |

It also writes ROM-owned bytes:
- the needle targets $026E-$0275 and the stepper state $0B37;
- `$0269` and `$0B36` bit 1, on the homed path only;
- the LED driver bytes $0AC9/$0ACA, port $1F86 bit 0 and its shadow $43.

```python
# ---- Hook 1: stepper dispatcher, once per 25 ms pass ----
def stepper_dispatch(X, S):
    if main_state != IGNITION_ON:                 # $8A != $0E, e.g. ign-off state 4    [$0E84]
        ST = 0                                    # re-arm for the next ignition-on    [$0E8A]
        return rom_dispatch(X)

    if ST == 2:                                   # already swept (or gave up) this cycle
        return rom_dispatch(X)

    if ST == 1:                                   # sweep running
        CNT += 1                                  # [$0E98]
        if CNT < UPN:    set_all_targets(FULLT)   # 0.00-0.90 s    [$0EF5]
        elif CNT < ENDN: set_all_targets(0)       # 0.90-1.70 s    [$0F02]
        else:            ST = 2                   # 1.70 s: targets are the application's again
        return rom_dispatch(X)

    # ST == 0: first ignition-on dispatches. Sweep only when the needle positions are known.
    if X == 0x0E:          start_sweep()          # parked (S=$00) or just homed (S=$0C)    [$0EAF]
    elif X == 0x08:        start_sweep()          # S=$1C: a short ign-off ended before parking began
    elif X in (0x14, 0x16): homed_then_start()    # $14: stall-homing just finished, ign on (cold boot or
                                                  #   quick cycle); $16: ign back on while needles return to 0
    elif X == 0x04:                               # stall-homing still running
        if S == 0x08:                             # cold-boot homing, position unknown:
            return rom_dispatch(X)                #   wait, ST stays 0
        homed_then_start()                        # S=$14 (ign-off homing): cut it short, sweep now
    elif X == 0x02 and tenths < 5:                # parked, gauges not active yet:
        return rom_dispatch(X)                    #   wait, at most 0.5 s    [$0ECC]
    else:
        ST = 2                                    # anything else: no sweep, ROM sequence untouched    [$0ED7]
        return rom_dispatch(X)

def homed_then_start():                           # replaces ROM $57F3 (21-microstep creep, about 1.9 s)    [$0EDE]
    rehome_requests = 0                           # $0269 := 0
    clear_bit($0B36, 1)                           # cold/park flag off
    start_sweep()

def start_sweep():                                # [$0EE6]
    stepper_state = 0x25                          # $0B37 := S=$24 + done bit
    X = 0x1E                                      # run resync handler $58BC now: track from the counted
                                                  #   position, no creep, no stall check
    ST, CNT = 1, 0
    set_all_targets(FULLT)                        # full scale from this same pass
    return rom_dispatch(X)                        # normal return path: power-fail handling ($5698) stays live

# ---- Hook 2: lamp task, once per 25 ms pass, ignition on ----
def lamp_task():                                  # [$0F10]
    clear zp $01-$03 and LED driver bytes $0AC9/$0ACA     # exactly what ROM $C805 does, on every path
    if ST != 1:
        goto rom_lamp_evaluation                  # JMP $C811    [$0F4E]
    k = CNT // 4                                  # 100 ms steps, 0..16
    led_bytes = LT1[k], LT2[k]                    # level = min(k, 16-k): lamps on one by one in the
                                                  #   third-party block's order, all on at k = 8, then off in reverse
    with stepper_irq_masked:                      # ROM helpers $6111 / $6103
        shadow_43 = (shadow_43 & ~1) | LT3[k]     # port lamp (bit 0) on for levels 6-8
        port_1F86 = shadow_43
    goto send_leds                                # JMP $C930: the ROM lamp evaluation is skipped this pass
```

**Timeline from parked.**
- About 25 ms after ignition-on: the sweep starts.
- About 0.93 s: the targets go to zero.
- About 1.73 s: live values.
- Simulated (`sweep_sim.py`): the needles reach 97 % at 0.90-0.99 s and are back within 3 % at 1.66-2.12 s. The
  spread comes from the stepper interrupt period, which is not proven.

**Limits.**
- **No check for a running engine or a moving car.** The live speed and rpm RAM has not been found in the dumped code.
  - It sweeps on any ignition-on with known needle positions, including X=$08 (stepper still running).
  - By the code, a CPU reset with the ignition on that restores S=$1C would also sweep. This is not tested.
- **The lamps are taken over for the whole 1.7 s.** The ROM lamp evaluation does not run.
  - The warning inputs are not masked, so real warnings show from the first pass after the sweep.
  - During the animation, the lamps on those bits show the pattern.
- **Coolant and fuel may settle slowly.** Their targets are filtered in place by bank 3 (divisor 44), so forcing them
  to full scale and then 0 restarts the filters. Not measured (L).
- **The ignition-off homing can be skipped.** The X=$16 path and X=$04 with S=$14 skip or cut short the ignition-off
  stall-homing. A position error is then fixed at the next completed ignition-off homing. Cold-boot homing is never
  cut short.
- **Slots:** 5, or 6 with the key-learning gate.
- **Undo:** `$04F6 := $96`, which makes byte 0 equal byte 1. **Tuning:** `UPN`/`ENDN` at EEPROM $05CC/$05CD; rebuild
  with the script for a new checksum.
- **Crash risk:** if a patch passes the checksum but its code crashes, the cluster could reset-loop. Recovery is then
  reading the external EEPROM on the bench.
- **With the clock options:**
  - hook 1 takes 1 or 2 slots;
  - the LED animation is left out only when the image would not fit;
  - the welcome text shows only while the sweep runs.

**Confidence.**
- Hooks and loader format: H.
- On the car, inside `canclock_cc_fs1_welcome2_kl`: the cold-start sweep worked, and so did the quick ignition cycle
  after the X=$08 fix (2026-12-12).
- Untested: power-on with the ignition already on; a supply dip during the sweep; accuracy after 50 cycles; 10 min
  running.

## 1.2 fs1 "nosweep" variant (not in the app)

**Files:** `fastsweep_build.py fs1_nosweep` builds `fastsweep_fs1_nosweep.bin`. The file on disk is 164 bytes, header
`0C 8E 90 00 00 AE`, 3 slots, hook 1 only.

**What it does.** No sweep and no lamp animation. At ignition-on it skips the ROM's creep and stall check (about 2.2 s),
so the gauges are live about 25-50 ms after ignition-on.

**State:** `ST` at RAM $0F06: 0 = armed, 2 = done.

The pseudocode below is of the image on disk, which predates the X=$08 case:

```python
def stepper_dispatch(X, S):
    if main_state != IGNITION_ON:                 # [$0E84]
        ST = 0                                    # re-arm
        return rom_dispatch(X)
    if ST != 0:
        return rom_dispatch(X)
    if X == 0x0E:           resync_now()          # parked / just homed    [$0EAF]
    elif X in (0x14, 0x16): homed_then_resync()   # same flag resets as fs1 ($0269 := 0, $0B36 bit 1 off)
    elif X == 0x04:
        if S == 0x08: return rom_dispatch(X)      # cold-boot homing: wait
        homed_then_resync()                       # S=$14: cut the ign-off homing short
    elif X == 0x02 and tenths < 5:
        return rom_dispatch(X)                    # wait, at most 0.5 s
    else:
        ST = 2                                    # includes X=$08 (running): done for this cycle    [$0ED3]
        return rom_dispatch(X)

def resync_now():                                 # [$0EE2]
    stepper_state = 0x25; X = 0x1E                # resync handler $58BC: track from the counted position
    return rom_dispatch(X)                        # ST stays 0; the next pass (S=$1C, X=$08) sets ST = 2
```

**Warning: do not rebuild it from the current source.**
- The current `fastsweep_build.py` sends X=$08 to `START` for every variant.
- In `fs1_nosweep`, `START` does not write `ST`.
- A rebuilt image would therefore send every running pass into the resync handler for the whole drive.
- Fix `START` to set `ST` first.

Undo: `$04F6 := $8E`. Not on a car and not run in the emulator.

## 1.3 hayperek_retimed (proposal, not in the app)

**Files:** `tools/re/cluster_re/hayperek_retime.py` writes `hayperek_retimed.bin`: 380 bytes, header
`C5 16 60 01 00 AE`, 5 slots.

**What it does.** It is the third-party sweep (1.4) with a shorter schedule and the warning masking turned off. Needles
are live after about 1.8 s instead of 2.7 s. Everything else, including the LED animation and its bugs, is unchanged.

**What changes:** four operand bytes plus the checksum. The hooks are the same as the original.

| EEPROM | RAM | Old | New | Effect |
|---|---|---|---|---|
| $04F6 | - | F4 | C5 | checksum |
| $053E | $0EC5 | 03 | 00 | full scale from tenths 0 (was 3) |
| $0542 | $0EC9 | 0E | 09 | full scale until tenths 9 (was 14) |
| $0568 | $0EEF | 1B | 12 | targets forced to 0 until tenths 18 (was 27) |
| $0584 | $0F0B | 1E | 00 | `CPY #$00` always branches: the masking and the return-address trick never run |

```python
# ---- Hook 1 (JMP $0E83 at $55F9), once per 25 ms pass ----
def stepper_dispatch(X):
    count = tenths                                # $0CC1    [$0E84]
    if main_state != IGNITION_ON:
        active = 0                                # re-arm    [$0E8D]
        return rom_dispatch(X)
    if first_run:                                 # set again at every CPU reset    [$0E93]
        if X == 0x0E: first_run = 0               # the ROM starts its creep this pass
        return rom_dispatch(X)
    if not active:
        if count >= 3: return rom_dispatch(X)     # trigger window still 0.3 s    [$0EA6]
        if X == 0x06:                             # creep in progress: abort creep and stall check
            stepper_state = 0x25; X = 0x1E        # resync from the counted position    [$0EB8]
        elif X not in (0x08, 0x1E):
            return rom_dispatch(X)                # retry next pass
    active = 1                                    # [$0EBF]
    if count < 9:    set_all_targets(FULL)        # 0.0-0.9 s from ignition-on
    elif count < 18: set_all_targets(0)           # 0.9-1.8 s
    return rom_dispatch(X)                        # masking code is now dead    [$0F0A]

# ---- Hook 2 (JSR $0F26 at bank 2 $C658), unchanged from the original ----
def lamp_task():
    if first_run: goto rom_lamp_evaluation        # without the $C805 clears (bug B2)
    clear zp $01-$03 and LED bytes $0AC9/$0ACA
    if tenths >= 26: goto rom_lamp_evaluation     # animation runs until 2.6 s
    i = 0 if tenths >= 24 else tenths
    led_bytes = T1[i], T2[i]
    port_1F86 = (shadow_43 AND zp_FE) | T3[i]     # zp $FE = clock hours (bug B3); no IRQ mask, shadow not updated
    goto send_leds                                # ROM lamp evaluation skipped
```

**Limits.**
- **Fixed:** B1 (warnings masked for 3 s) and B4 (power-fail resync put off to 3.0 s).
- **Still there:** bugs B2, B3 and B5-B9 of the original (see 1.4). The lamps stay taken over until 2.6 s, after the
  needles are live.

Undo: `$04F6 := $16`. Built offline and passes the loader check; not on a car.

## 1.4 The original third-party sweep (for comparison)

**What it is.** hayperek's "fullsweep503_00ae" LED full-sweep patch (Comfort catalogue, LGPL v3), as found in the
cluster: EEPROM $04F6-$0671, header `F4 16 60 01 00 AE`, 5 slots. Its hooks are the same as fs1.

| Time since ignition-on | Needles | Lamps and inputs |
|---|---|---|
| 0-0.3 s | targets forced to 0 (the trigger comes on pass 2, X=6, then resync) | animation |
| 0.3-1.4 s | full scale | animation |
| 1.4-2.7 s | forced to 0 | animation until 2.6 s (blank at 2.4-2.6 s) |
| 2.7 s | gauges live | ROM lamp evaluation from 2.6 s |
| until 3.0 s | | warning-request bits $C1 3-7 and debounced inputs $75 bits 3,4,6,7 cleared every pass; the handler's return address is changed to $560E |

The pseudocode is that of 1.3 with the old schedule (0 below tenths 3, full scale at 3-13, 0 at 14-26). While
tenths < 30 it also runs:

```python
    if count < 30:                                # [$0F0A]
        clear warning-request bits 3-7 of $C1     # TRB $C1 #$F8
        clear debounced input bits 3,4,6,7 of $75 # TRB $75 #$D8
        rom_dispatch(X) returning to $560E        # skips TRB $0B36 #$40 and JSR $5698 (power-fail/resync)
```

**Problems with it.**
- **B1:** warnings are masked for 3 s at every start.
- **B2:** lamps latch on after a reset with the ignition on.
- **B3:** port $1F86 follows the hour of day for 2.6 s.
- **B4:** a power-dip resync while cranking is put off until 3.0 s.
- **B5 / B6:** no sweep if the 0.3 s window is missed, or after a cold start.
- **B7:** no check for a running engine or a moving car.
- **B8:** the lamp animation runs even without a needle sweep.

Confidence: H for the code. It ran on the car before our patches replaced it.

## 1.5 Clock over CAN (frame A1)

**README name:** "Clock over CAN" (function 40). **Images:** `canclock_pt`, `canclock_cc`, `canclock_dual`, and their
`_fs1`, `_welcome2` and `_kl` forms.

**What it does.** The cluster sets its own clock from a CAN frame that the AirLift controller sends about once a
second. Without frames it keeps its normal clock.

**Hooks.**
- **Receive hook.** One byte of a receive-object handler pointer is changed to $0F, so it points at a copy of the
  descriptor in patch RAM. The CAN driver calls it when a frame arrives on that object. It may run in interrupt
  context, so it uses only A, Y and its own RAM.
  - Powertrain: RX object 4. Pointer [$7948] goes from $7E41 to $0F41, which leads to `CBP`.
  - Comfort: RX object 3. Pointer [$7BDD] goes from $7E32 to $0F32, which leads to `CBC`.
- **Main hook.** The lamp task's `JSR $C805` becomes `JSR $0F05` [bank 2 $C65A], which leads to `H2`. It runs every
  25 ms with the ignition on, then carries on to the original $C805.

**State.**
- A one-frame mailbox: `RXF` (flag) and `RXB` (bytes 0-4).
- `LAST`: the last tenths value [$0CC1].
- ROM clock RAM written by the patch: hours [$020E], minutes [$020F], seconds [$0210], ticks [$0211], and the
  complement copies [$0212/$0213].

**Frame:** standard 11-bit ID, DLC 6, `A1 hh mm ss ff cks`, where cks = B0^B1^B2^B3^B4^$5A.

```python
# --- receive side: called by the CAN driver for the hooked receive object ---
def check_frame(frame):                                      # CHK
    if high nibble of frame[0] != 0xA:
        return NOT_OURS
    if frame[5] != frame[0] ^ frame[1] ^ frame[2] ^ frame[3] ^ frame[4] ^ 0x5A:
        return NOT_OURS
    # DLC, type, value ranges and the flag byte are NOT checked here (or anywhere)
    if mailbox is full:
        return OURS                                          # frame is dropped, not queued
    copy frame bytes 0-4 into the mailbox                    # RXB
    mark the mailbox full                                    # RXF = 1
    return OURS

def powertrain_receive():                                    # CBP (descriptor $0F41)
    if dual image:
        point the comfort frame pointer at the powertrain frame   # $28/$29 -> $50/$51
    if check_frame(received frame) == OURS:
        return 1                                             # same return value as $7806
    jump to the original immobiliser-answer callback         # JMP $7806

def comfort_receive():                                       # CBC (descriptor $0F32)
    if the diagnostic gateway is in a session:               # $092C != 1
        call the original bank-3 handler with bank 3 selected, return its result   # JSR $AD1B
    fetch the received frame the way the ROM handler does    # $2E/$2F -> $50/$51, JSR $2267
    check_frame(that frame)                                  # result not used
    return 1                                                 # frames that are not ours are dropped

# --- main side: H2, every 25 ms with the ignition on ---
def h2_every_25ms():                                         # bank 2 $C65A -> $0F05 -> H2
    if comfort or dual image:
        comfort_slot_keeper()                                # 1.7
    if tenths_since_ignition_on < LAST:                      # $0CC1: a new ignition cycle
        empty the mailbox                                    # drop a frame left over from before
        start_welcome_if_no_sweep()                          # 1.6
    LAST = tenths_since_ignition_on
    if mailbox is full:
        frame_type = low nibble of mailbox[0]
        if frame_type == 1:
            set_clock()
        elif welcome image and frame_type in (2, 3, 4):
            handle_welcome_frame(frame_type)                 # 1.6
        empty the mailbox                                    # any other type: ignored
    welcome_timer_step()                                     # 1.6 (welcome images only)
    run the LED sweep step or the original lamp routine      # JMP $C805

def set_clock():                                             # TIME / SET
    hours, minutes, seconds = mailbox[1], mailbox[2], mailbox[3]
    # no "hours < 24" or other range check; mailbox[4] (valid flag) and the clock buttons are not looked at
    clock_hours = hours;      clock_hours_inverted = NOT hours      # $020E / $0212
    clock_minutes = minutes;  clock_minutes_inverted = NOT minutes  # $020F / $0213
    clock_seconds = seconds                                         # $0210
    clock_ticks = 0                                                 # $0211
    redraw the clock, applying the cluster's 12/24 h coding         # JSR $A080
```

**Limits.**
- **Main open point, both buses (unproven).** The CAN driver sits in the internal ROM, which cannot be read.
  - It may read its receive table only once at start-up, before the patch loads.
  - If so, the frames do nothing, the clock stays stock, and the welcome still works.
  - That is why each bus is tested first with the `_id010` / `_id7ff` image.
- **Possible reset (unproven).** If the driver uses the handler descriptor differently from how it reads in the ROM,
  the cluster could reset when one of our frames arrives.
- **No value checks.** Every frame with a valid checksum sets the clock, so the sender must send valid times only. The
  AirLift controller sends hours 0-23, and only once its own clock has been set.
- **The clock buttons don't take priority.** A frame overrides a time set with the buttons.
- **DCF77:** if the cluster is coded for radio time ($160E bit 4), the two will fight.
- **Timing.**
  - The mailbox holds one frame and is emptied every 25 ms: keep at least 30 ms between frames, 50 ms recommended.
  - A frame that arrives while the mailbox is full is dropped.
  - Frames work only with the ignition on.
  - Wait 0.5-1 s after power-up before the first frame.
- **Powertrain.** Our frames skip the original callback $7806 and its call to internal $385F. No effect is expected.
  Bench check: immobiliser groups 022/025 unchanged.
- **Comfort.**
  - During a diagnostic session through the cluster's gateway, clock frames are ignored.
  - After the session they can be missed for up to 25 ms.
  - While the gateway is idle, other frames on this object are dropped.
- **Dual images:** the powertrain hook overwrites zero-page $50/$51 (the comfort frame pointer) before the check.
- **DLC:** send exactly 6 bytes. Other lengths are untested.

**Confidence.**
- On the car (2026-12-12 16:34) a valid time frame was seen in comfort slot $1AC0, but the mailbox stayed empty. The
  cause was `CHK` reading the wrong frame pointer, which is fixed in the current images.
- **There is no car result after that fix, on either bus.**

## 1.6 Welcome text (frames A2, A3, A4, and the built-in text)

**README name:** "Welcome at ignition-on" (function 40). The app offers it only with "Clock over CAN" ticked.
**Images:** `canclock_*_welcome2` (both displays). The older `canclock_pt_fs1_welcome1` (mileage row only) is not in
the app.

**What it does.** At ignition-on the cluster shows a short text across its two displays, then returns to the normal
mileage and clock. The built-in text reads "HEY AdAM": " HEy" on the clock display and "AdAM  " in the mileage row.
The AirLift controller can load its own 10 characters, show them for a set time, stop them, and choose which display
to use.

**Hooks.**
- **Display hook.** `JSR $EEFF` inside the display-block send routine $C48B becomes `JSR $0FFF` [bank 2 $C49A]. It runs
  just before each display block goes to the LCD driver: the odometer block and the clock block.
- **Frames and timer:** in `H2` (1.5), every 25 ms with the ignition on.
- **With the needle sweep:** the sweep code starts the welcome when the sweep starts.

**State.**
- `WTMR`: time left, in 25 ms passes.
- `MODE`: bit 0 = mileage row, bit 1 = clock display (default 3).
- `TEXT`: 10 glyph bytes. Positions 0-5 are the mileage row, 6-9 the clock, both left to right.
- The text lives in patch RAM, so loaded text stays until the next CPU reset (battery or fuse), then the EEPROM text
  returns.
- The app writes the user's text straight into the image and fixes the checksum.

**Frames** (DLC 6, same check as 1.5):
- `A2 dd 00 00 00 cks`: show for dd × 100 ms. `00` = 3.0 s, `FF` = stop now.
- `A3 pp g1 g2 g3 cks`: write 3 glyphs (a = bit 0 … g = bit 6) at positions pp, pp+1, pp+2.
- `A4 mm 00 00 00 cks`: mode. Bit 0 = mileage row, bit 1 = clock display.

```python
def start_welcome_if_no_sweep():                  # in H2, at a new ignition cycle
    if welcome image and no needle sweep in the image:
        WTMR = 120                                # 3.0 s (WDEF)
        request redraw of both blocks             # $0A4C |= $05

def on_needle_sweep_start():                      # H1 START, sweep + welcome images
    WTMR = 1                                      # held by the timer step until the sweep ends
    request redraw of both blocks

def handle_welcome_frame(frame_type):             # in H2, mailbox bytes 1-4
    if frame_type == 2:                           # show / stop
        if mailbox[1] == 0xFF:
            WTMR = 1                              # ends at the next timer step
        else:
            passes = (mailbox[1] * 4) mod 256     # 100 ms = 4 passes; no clamp
            WTMR = passes if passes != 0 else 120 # 0 (also 64, 128, 192) -> 3.0 s
        request redraw of both blocks
    elif frame_type == 3:                         # load text
        pos = mailbox[1]
        for glyph in mailbox[2], mailbox[3], mailbox[4]:
            if pos > 9:
                break                             # positions past 9 are ignored
            TEXT[pos] = glyph
            pos += 1
        if WTMR != 0:
            request redraw of both blocks         # redraw only while a welcome is showing
    elif frame_type == 4:                         # mode
        MODE = mailbox[1] & 3
        if WTMR != 0:
            request redraw of both blocks

def welcome_timer_step():                         # in H2, every pass
    if WTMR == 0:
        return
    if sweep image and the sweep is waiting or still running:     # ST < 2
        return                                    # hold the timer
    WTMR -= 1
    if WTMR == 0:
        request redraw of both blocks             # normal mileage and clock come back

def before_display_block_is_sent():               # bank 2 $C498 -> $0FFF
    if WTMR == 0:
        send the block unchanged                  # JMP $EEFF
        return
    if main state is not "ignition on":           # $8A != $0E
        WTMR = 0                                  # welcome cleared at ignition-off
        request redraw of both blocks
        send the block unchanged
        return
    if block is the odometer block and MODE bit 0 is set:
        map = $BEF2 if odometer map bit is set else $BE9E          # $160B bit 6
        clear the 6 digits x 7 segments
        draw TEXT[5] ... TEXT[0], right to left   # ROM glyph writer $C4BA
    elif block is the clock block and MODE bit 1 is set:
        layout = clock coding & 7                 # $1612
        if layout is 1, 3 or 4:                   # map $BF46 / $BF64 / $BF90
            clear the 4 digits x 7 segments and the colon
            draw TEXT[9] ... TEXT[6], right to left
        # any other layout: the clock block is left alone
    send the block                                # JMP $EEFF
```

**Limits.**
- **With the needle sweep:**
  - the built-in welcome shows only while the sweep runs;
  - an ignition-on without a sweep shows no welcome;
  - an `A2` that arrives during the sweep is held until it ends.
- **Without the sweep** the built-in welcome lasts 3.0 s.
- **It can't be switched off inside an image.** The welcome shows at every ignition-on, because `AUTO` is not used by
  the code. To have no welcome, untick the option.
- **`A2` is not clamped.** dd = 64-254 wraps. The AirLift controller limits dd to 1-63.
- **`A3` / `A4` redraw only while a welcome is showing.** Otherwise the change shows at the next welcome.
- **The clock display is drawn only for clock-layout coding 1, 3 or 4.**
- **Older images:** `canclock_pt_fs1_welcome1` has the mileage row only, takes positions 0-3 only, and has no `A4`.

**Confidence.**
- The built-in welcome with the sweep was seen on the car (2026-12-12).
- Frames A2/A3/A4 are checked only in the emulator, and they depend on the CAN link (1.5).

## 1.7 Comfort-bus slot keeper

**What it does.** It keeps the cluster's comfort-bus receive slot switched on and set to our ID, so the AirLift
controller's frames can get in. It is part of every comfort and dual image and has no option of its own.

**Why it is needed.**
- The hardware slot behind comfort object 3 [$1AC0] is switched off by bank 3 at CAN init, at CAN start and at every
  ignition-on.
- A diagnostic gateway session leaves its own ID in the slot.

```python
def comfort_slot_keeper():                        # start of H2, cc and dual images, every 25 ms
    save flags and disable interrupts             # PHP / SEI
    if gateway is idle and slot receive bit is off:          # $092C == 1, $1AC0 bit 6 == 0
        slot ID high byte = our ID >> 3           # $1AC1: $DC for $6E7, $FF for $7FF
        slot ID low byte  = (our ID & 7) << 5     # $1AC2: $E0
        switch slot receive on                    # $1AC0 |= $40
    restore flags                                 # PLP
```

**Limits.**
- It runs only with the ignition on. After a gateway session the slot can stay off for up to 25 ms.
- During a session the slot belongs to the gateway, whose replies still reach the original handler.
- Comfort images built before the keeper (`obsolete_no_cc_slot_keeper\`) never receive a frame. Do not load them.

**Confidence.**
- Before the keeper the car showed the slot off, holding ID $2E1 (H).
- With the keeper (16:34) the slot held a valid time frame.

## 1.8 Bus and ID variants

| Variant | Bus, bitrate | Receive object hooked | Frame ID | In the app |
|---|---|---|---|---|
| `canclock_pt*` | powertrain, 500 kbit/s | RX object 4 (immobiliser answer), pointer [$7948]; ID table byte [$78D1] $02 → $D8 | **$6C0** | "Powertrain CAN ($6C0)" |
| `canclock_pt*_id010` | powertrain | same, original ID | $010 | bench test only |
| `canclock_cc*` | comfort, 100 kbit/s, fault-tolerant (TJA1055/1054) | RX object 3 (unused $7FF placeholder), pointer [$7BDD]; ID written by the slot keeper | **$6E7** | "Comfort CAN ($6E7)" |
| `canclock_cc*_id7ff` | comfort | same | $7FF | bench test only |
| `canclock_dual*` | both | both hooks | $010 (powertrain) and $6E7 (comfort) | "Both buses ($010 / $6E7)" |
| `canclock_dual*_id7ff` | both | both hooks | $010 and $7FF | bench test only |

- **Why $6C0 and not $6E0.** Powertrain objects 0-4 come in through the masked slot $1BF0, which passes an ID only if
  ID bits 5, 2 and 1 are 0. $6E0 has bit 5 set. $6C0 and $010 pass (M, read from the car's CAN registers).
- **Slot cost:**

  | Item | Slots |
  |---|---|
  | lamp-task hook | 1 |
  | each receive hook | 1 |
  | powertrain ID | 1 |
  | both-display welcome | 1 |
  | needle sweep | 1 or 2 |
  | key-learning gate | 1 |

  The cluster has 6 slots and 778 bytes.

## 1.9 Key-learning gate

**README name:** "Key learning without engine ECU" (function 40), used by function 41 ("Check gate", "Learn keys").
**Images:** `keylearn.bin` (gate only), and every `<image>_kl.bin` twin made by `add_gate.py`.

**What it does.** It lets the cluster accept a new key count on adaptation channel 21 when no engine ECU answers, as
with an aftermarket ECU. The SKC login is still needed. Keys are then learned the normal way, by switching the
ignition on with each key.

**How.** One ROM byte is replaced through a patch slot: bank 1 [$E249] changes from `CLC` to `SEC`. No patch code runs.
It is the last slot of the image. `add_gate.py` adds 4 to the table length, sets the next enable bit and recomputes the
checksum.

```python
def channel21_gate():                             # bank 1 $E229, for ch 21 Test and Save
    if immobiliser is off:                        # JSR $77A0
        return REFUSE                             # unchanged by the patch
    if a CAN engine ECU is confirmed:             # $0CAD == 2
        if immobiliser status is 3, 6 or 7:       # $1589 & $0F
            return ACCEPT
    if a K/W engine ECU has answered:             # $0CAD == 4
        return ACCEPT
    return ACCEPT     # stock: REFUSE (CLC at $E249); patched: SEC
                      # so with the patch: accept whenever the immobiliser is on

def channel21_test_or_save():                     # $ADB7 / $ADC8, unchanged
    if not logged in with the SKC:                # $07F2 bit 3
        answer NAK
    elif channel21_gate() == REFUSE:
        answer NAK
    else:
        carry on (Save: new key count, status 7, learned count 0, then key learning)
```

**Limits.**
- **A wrong SKC counts toward the cluster's lock-out.** The 3rd failure starts a lock, and every 2nd failure after
  that a longer one.
- **With the immobiliser strapped off,** the gate still refuses.
- **Learned keys are never erased by patch uploads.** Uploads write only $04F6-$07FF.
- **Unproven learn-mode details:**
  - how an already-known key is handled;
  - whether the key in the lock at Save time is taken at once;
  - the learn timeout, likely 30 s (M).
- **Remote buttons** are learned on the comfort module (address 46), without this gate.

**Confidence.**
- The gate logic is read from bank 1 (H).
- No live result yet. The planned check is that `vdo 17 mem 1E249` reads `38`, and that "Check gate" answers OPEN.

## 1.10 Test image: slot probe

**Image:** `tools/re/cluster_re/slotprobe.bin` (SHA-8 9511E3E4, 70 bytes, 15 slots).

**What it does.** It finds out how many patch slots the cluster's loader really has. Images with 6 slots depend on
the answer.

```
at CPU reset, the cluster's patch loader:               # bank 2 $E5E5-$E626
    for slot in 1..15:                                  # one-hot slot select $1E69:$1E68
        map ROM byte $7F00 + (slot - 1) to the value $A5    # unused zero tail of the fixed ROM
read back afterwards: vdo 17 mem 7F00 7F0E
    every $A5 = a slot that works; $00 = no slot
```

Nothing reads $7F00-$7F0E, so the probe changes nothing the cluster does.

**Result (car, 2026-12-12 10:07): 6 slots.** Slots 1-6 read $A5; 7-15 do not. Every image with 6 slots or fewer can
run, including all key-learning twins.

---

# 2. Driver's door module: fold mirrors on lock, unfold on unlock

**Plans:** `tools/re/door_re/foldonly.plan` (coding only), `foldlock_fs.plan` (coding + patch), `fs_patch_restore.plan`
(stock FS patch back). Built by `foldlock_build.py`. Written from our own reading of the FS (driver) door firmware.

**What it does.** Folding mirrors (the door module with the extra fold chip fitted) fold when the car is locked and
unfold when it is unlocked. The mirror selector still works as before, and the driver's choice is never overridden.

**Hook.** The FS door has a 54-byte EEPROM patch area ($13C-$171). At power-on and at every wake-up, the loader
(`$8BFF`) copies $140-$171 to RAM $014B-$017C and checks the header checksum. Then `JSR $014B + $13D` runs at the end of
every 2 ms scheduler cycle (`$8C9E`). Our header is `D7 01 FF FF`: hook at offset 1, no break address.

**State.** RAM $00FF holds the last lock state seen: 0 = none yet, 3 = unlocked, 4 = locked. It is cleared at power-on
and kept across sleep. The firmware's fold machine $0297 has rest states 3 = folded and 4 = unfolded, and run states
6 = fold and 7 = unfold.

**Coding.** The fold-enable bit (EE $01F/$04C/$079 bit 2, $9B → $9F) is set in both front doors. The passenger (BF)
door needs no patch: it follows CAN $501 byte 1 from the driver's door.

```
every scheduler cycle:                                  # hook at RAM $014C (EE $141)
    # keep the stock EEPROM-timing fix that this patch area held before
    if EE1DIVL == $FF: EE1DIVL = $8C                    # $FE1B
    EE1DIVH = 0                                         # $FE1A

    lock_class = 4 if latch_switch_locked else 3        # $84 bit 4: locked or SAFE (also the mechanical key)
    if lock_class == last_lock_class: return            # $00FF: act only on an edge
    last_lock_class = lock_class                        # the edge is used up here, whatever happens next

    if selector_in_fold_position: return                # $D5 bit 2: the driver chose folded
    if ignition_on: return                              # $5F bit 4 (terminal 15): never while driving
    if fold_state != lock_class: return                 # $0297: fold only if unfolded (4),
                                                        #        unfold only if folded (3)
    if lock_class == locked:
        set fold request; enter fold run                # BSET 3,$D5 ; JMP $D44C -> state 6
    else:
        set unfold request; enter unfold run            # BSET 5,$D5 ; JMP $D41B -> state 7
```

The stock fold machine then runs the motors for the coded time (EE $029/$02A × 100 ms, about 8 s). It sends
CAN $501 byte 1 every 100 ms so the passenger door follows, and keeps the door awake until the run ends.

**Limits.**
* Unlocking while the 8 s fold still runs (or locking during an unfold) is ignored. The next lock/unlock pair or the
  selector puts it right. There is no room for a reversal in 50 bytes.
* After a battery disconnect the fold state is unknown (0). The function stays dormant until the selector has been
  used once.
* "$84 bit 4 = locked" rests on a deduction from the lock state codes (M). Check it on the bench first: read RAM $84
  and $02DA, locked and unlocked.
* Whether the mirror motors have power with the ignition off is a hardware question. If they don't, nothing moves.
* Other tools that write the door patch area overwrite this patch, and the reverse.
* **Not yet written to a car.**

---

# 3. Comfort module (CCM 1C0959799B): EEPROM code hook and pin finder

**Plans:** `tools/re/ccm_re/ccm_pinfind.plan` (SHA-8 35C0E1E5), `ccm_stock.plan` (undo, SHA-8 EFFC0D3B). Built by
`ccmpatch_build.py`, written with `KlTest ccmpatch 46`. Notes: `tests/rea/ccm_leaving_home.md`.

**What it does.** It is a test patch, the first step toward leaving-home lighting. With the alarm siren coded in, the
old alarm-horn output (PTD0) is never used by the CCM. The patch switches it on and off with the ignition on, so the
pin can be found at the connector. The blink rate also gives the CCM's main-loop rate.

**Hook.** When option byte $1103 bit 4 is set, the CCM copies EEPROM $11A0-$11FF to RAM $0178-$01D7. It does this at
start-up and after every EEPROM write. Routine `$459D` (main-loop slots 3 and 5) then calls `JSR $0178` if RAM $0178
holds $9D (NOP).

**State.** A 16-bit pass counter in RAM $01D6:$01D7, the last two bytes of the patch copy.

```
every pass of $459D:                                    # hook at RAM $0178 (EE $11A0, first byte $9D)
    if not siren_coded: return                          # $7E bit 4 ($110F bit 4): without the siren this
                                                        #   pin drives a real horn - never touch it
    if not ignition_on:                                 # $84 bit 2 (terminal 15)
        horn_pin = off                                  # BCLR 0,$8A
        return
    pass_counter += 1                                   # $01D6:$01D7
    if pass_counter bit 8 is set:                       # flips every 256 passes
        keep_horn_bit_this_pass = true                  # BSET 3,$6B: the stock horn logic ($4A2E) would
                                                        #   otherwise clear the bit before it reaches the port
        horn_pin = on                                   # BSET 0,$8A (port D shadow, copied to PTD at $4F6B)
    else:
        horn_pin = off                                  # BCLR 0,$8A
```

Why `$6B` bit 3: later in the same pass, the stock horn logic clears $8A bit 0 unless one of three flags is set. Two
of them ($6C bit 6, $87 bit 5) also send a chirp to the siren. $6B bit 3 does not: the only code that reads it is
that one check.

**How it is written (`KlTest ccmpatch`).** Only $1103-$1105 (bit 4 only) and $11A0-$11FF may be written. The tool
backs up $1000-$11FF first. Writes go in this order: marker $11A0 off → body → marker $9D → option byte copies last.
The code is never live while it is half-written.

**Limits.**
* A bad patch can hang the CCM. Recovery (clearing bit 4 over K-line) needs the diagnostic task to keep running.
* The connector pin and the output stage type (high- or low-side) are still unknown: that is what this test finds.
* **Not yet written to a car.**

**Next: leaving-home lighting** (design only, waiting for the pin finder's result).

| Item | Design |
|---|---|
| When | after a remote unlock with the ignition off, for N s |
| Default | **off**: a short tap of a remote button turns it on (the reverse can be chosen when building). A Mk4 has no light sensor, so the tap stands in for one |
| Ends | ignition on, a lock, or the time running out |
| Boot button | the boot-button hold event ($6C bit 2) can light the rear (e.g. number plate lights to light the ground behind the car), even though the stock CCM does not count it as an unlock from sleep |
| What it drives | through a relay: front fogs or headlights, or the "coming home" input of a Skoda Superb 3U coming-home relay, which then lights the same lamps as its coming-home function |
| Limits | one free port D pin on this car, so a separate rear output needs a relay split or another pin; all of it must fit in 94 bytes |

The idea came from a Mk4 owner who had a similar patch from the same person as the mirror patches; it was never
shared, so this one is written from our own reading of the CCM code.

---

# 4. Where older notes disagree with the code

The build scripts are the authority. These older notes are out of date:

| Note | Says | The code does |
|---|---|---|
| `docs/04` sections 4, 7, 8; `tests/cluster_display_clock.md` 4.2 | time frames with hours ≥ 24 or flag 0 are ignored; a held clock button wins; the clock is set only when it is off by 2 s | every frame with a valid checksum sets the clock (the checks were dropped to save room) |
| `docs/04` example `A1 07 05 00 00 F9` | "not valid (ignored)" | would set 07:05:00 |
| `docs/04` section 8, `tests/cluster_display_clock.md` 0/1.4 | built-in text " HELLO" / "AdAM" | "AdAM  " (mileage) + " HEy" (clock) |
| `docs/04` section 2 | `AUTO` switches the auto welcome | only `WDEF` (the time) has an effect |
| `tests/cluster_display_clock.md` 0/3.4/4.1 | comfort ID patched at $7B75 | dropped; the slot keeper writes the ID into the hardware slot |
| `docs/04` section 2 SHA tables | e.g. `canclock_cc_fs1_welcome2_kl` = 55B89E20 | before the 16:40 comfort frame-fetch fix; the app's image is A94EC5E8 |
| `canclock_build.py` VARIANTS comment | `canclock_dual_fs1_welcome2` "not built" | built: 746 bytes / 5 slots (750 / 6 with the gate) |
| `docs/02` 2.7 | header byte $16 = XOR of the code; hook 2 was `JMP $C811`; animates LCD segments | $F4 is the checksum, $16 the table length; it was `JSR $C805`; it drives the LED driver and port $1F86 bit 0 |
| `tests/needle_sweep_patch.md` | fs1 = 264 bytes, checksum $25; nosweep = 134 bytes | current fs1 is 298 bytes (`34 96`), nosweep on disk 164 bytes |
| `fastsweep_build.py` comment | the reinstall bit loads a new image without a power cut | it did not fire on the car (2026-12-12 15:36) |
| README (function 40) | every image gets a 65C02 emulator run | only the canclock images are emulated; the sweep-only image gets the loader check |
