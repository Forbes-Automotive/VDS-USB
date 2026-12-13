# 04 - Airlift controller: cluster clock and welcome text over CAN (drivetrain or comfort bus)

Cluster: VDO 3B0920929A (VWK503MH, ROM id 00AE), Passat-B5 type, fitted in the Golf Mk4.

The cluster gets an EEPROM patch (section 1). The airlift controller (ESP32) then sends CAN frames that:
* set the cluster clock;
* show a welcome text in the odometer row (6 characters) and in the clock display (4 characters).

The airlift has one setting, **"cluster time on powertrain"** or **"cluster time on comfort"**. The frames are the same
on both buses; the bitrate, transceiver, tap point and CAN ID differ.

Background and evidence: `tests\cluster_display_clock.md`. Upload procedure and test order:
`tests\patch_upload_plan.md`. **Nothing has been written to a cluster yet. Bench cluster first.**

---

## 1. What changes per bus

| | Powertrain (drivetrain) CAN | Comfort CAN |
|---|---|---|
| Bitrate | 500 kbit/s | **100 kbit/s** (confirmed 2026-12-12 from the comfort module's CAN setup: CBTR0/1 = $81/$3E on its 8 MHz clock; 62.5 kbit/s ruled out, see `tests\rea\ccm_comms.md`). Sniff once to confirm. The comfort module never uses $6E7 |
| Transceiver | high-speed: SN65HVD230 (3.3 V), TJA1051T/3, MCP2562 | **fault-tolerant low-speed: TJA1055 (or TJA1054)**. A high-speed transceiver does **not** work on this bus |
| Wires (Mk4, verify on the car) | CAN-H orange/black, CAN-L orange/brown | CAN-H orange/green, CAN-L orange/brown |
| Tap point | the drivetrain pair at the cluster or behind the dash, where the ECU/ABS/airbag pair is spliced | the comfort module (CCM, J393) harness or a door harness |
| Termination | none, if the bus already measures 60-70 ohm (see 2.1) | each node terminates itself through the transceiver's RTH/RTL pins (see 2.2) |
| Bus sleep | awake with the ignition | sleeps when the car is locked and quiet; awake with the ignition on |
| CAN ID | **$6C0** (test image: $010) | **$6E7** (test image: $7FF) |
| Images | `canclock_pt_*.bin` | `canclock_cc_*.bin` |
| Both buses | `canclock_dual_*.bin` accepts frames on either bus (drivetrain ID $010 there, comfort ID $6E7) | |

* **Changed 2026-12-12: the powertrain ID is now $6C0, not $6E0.** The cluster's catch-all receive slot passes an
  ID only if ID bits 5, 2 and 1 are all 0. $6E0 has bit 5 set, so it was probably filtered out before the patch saw it.
  $6C0 and $010 pass. This is read from the car's CAN registers (`tests\rea\cluster_bank3_4.md`, section 4), M.
  The airlift firmware must send **$6C0** with the plain powertrain images.
* **Changed 2026-12-12: every comfort and dual image now has a slot keeper.** Without it, the cluster's comfort slot for
  $6E7/$7FF is off whenever no diagnostic session is running through the cluster, and a session leaves its own ID in it.
  The car showed exactly that: the slot was off and held ID $2E1. The keeper puts the ID back and turns the slot on
  every 25 ms while the gateway is idle. The comfort images built before 2026-12-12 would never have received a frame.
  They are in `obsolete_no_cc_slot_keeper\`: do not load them.
* **Why the two IDs differ:** each ID change costs one patched byte. The comfort object's low 3 ID bits are fixed at 111,
  so it can only get IDs ending in 7; the drivetrain object's end in 000, and bit 5 must be 0 (see above).
* **With the dual image** the airlift setting can change without reflashing the cluster. Send on **$010** when on the
  powertrain and on **$6E7** when on the comfort bus.

---

## 2. Which image to load

All images are in `tools\re\cluster_re\` and are built by `canclock_build.py` (then `add_gate.py` for the `_kl`
twins). Upload with `tools\kltest\KlTest.exe vdopatch 17 <image> --approve <SHA-8>`, and only once Adam has approved
that SHA. Power-cycle the cluster after an upload: the patch loads only at a CPU reset.

**Load the `_kl` twin.** It is the same image plus the key-learning gate (one more slot), so keys can be learned without
an engine ECU whatever image is in. Slot counts above 5 need the slot probe first (`tests\patch_upload_plan.md`).

| Image | Bus, ID | Does | Slots (`_kl`) | SHA-8 | SHA-8 `_kl` |
|---|---|---|---|---|---|
| `canclock_pt_welcome2` | powertrain $6C0 | clock + welcome on both displays | 4 (5) | EE3A8F4A | 9A0B642A |
| `canclock_pt_fs1_welcome2` | powertrain $6C0 | + fs1 needle sweep | 5 (6) | 1D4E4824 | 5D94967C |
| **`canclock_cc_fs1_welcome2`** | comfort $6E7 | **fs1 needle sweep + clock + welcome on both displays**; sweep right after cold-boot homing, welcome held until the sweep ends | 5 (6) | 609C98CA | **55B89E20** |
| `canclock_cc_welcome2` | comfort $6E7 | clock + welcome on both displays | 3 (4) | BC0CA3E0 | 310BC306 |
| **`canclock_dual_welcome2`** | powertrain $010 **or** comfort $6E7 | clock + welcome, either bus | 4 (5) | 25E67A49 | 76B1247D |
| `canclock_dual_fs1` | powertrain $010 or comfort $6E7 | fs1 sweep + clock (no welcome) | 4 (5) | ADBDEB56 | 24E6FD5E |

Bench test images:

| Image | ID used | SHA-8 | SHA-8 `_kl` |
|---|---|---|---|
| `canclock_pt_id010` | $010 | 1F243AA1 | 8392A8DE |
| `canclock_pt` | $6C0 | 888CD0A3 | C928925B |
| `canclock_pt_welcome2_id010` | $010 | 2DCF4EDD | 3E6CF0E0 |
| `canclock_pt_fs1_welcome2_id010` | $010 | 58229EC2 | F27A8778 |
| `canclock_cc_id7ff` | $7FF | 99440749 | 1447DEDA |
| `canclock_cc_fs1_welcome2_id7ff` | $7FF | B4E647F4 | 54A55BA3 |
| `canclock_cc` | $6E7 | BFD15C9B | E2BB3D2B |
| `canclock_cc_welcome2_id7ff` | $7FF | 5360C6A3 | 1BF9D2B7 |
| `canclock_dual_welcome2_id7ff` | $010 + $7FF | 826605F0 | 3D49D119 |
| `canclock_pt_fs1_welcome1` (fs1 with the warning-lamp animation, welcome in the odometer row only: text frames take positions 0-3 only, so "AdAM" at 6/9 is ignored, and the mode frame A4 is not handled) | $6C0 | DDA25023 | 62215FBA |

Limits:
* Every sweep image now has the **LED sweep** too (since 11:15: half-size mirrored lamp tables, and time frames are
  applied every time instead of range and "within 1 s" checks, which made the room).
* **Comfort + fs1 + welcome2 fits** (2026-12-12): the comfort ID slot was dropped (the keeper writes the ID), the sweep
  hook uses `JMP $0F0F` (2 slots, no 32-byte table), and a packed layout fills every gap. 764 bytes with the gate,
  6 slots; the slot probe found exactly 6. Checked on an emulator against the classic layout (`canclock_sim.py`).
* **Where the texts show:** text positions 0-5 go to the 6-character mileage display, 6-9 to the 4-character clock.
  On this Passat-type cluster the mileage display is on the right and the clock on the left, so the built-in text
  (since 12:35) is clock " HEy" + mileage "AdAM  ", reading "HEY AdAM" across.
* **AirLift:** "send to cluster" on its Cluster tab is off by default. Until it is on, and the phone has set the
  AirLift's clock (lost at every AirLift restart), the cluster gets no time and no text and runs its own clock.
* **Time frames:** every frame now sets the clock (no range check), so send only valid times; the AirLift does.
* Dual + sweep + welcome fits since 11:40 (table hook in the packed layout): `canclock_dual_fs1_welcome2`, 736 bytes.
* After a diagnostic session that the cluster routes to a comfort-bus module, clock frames may be missed for up to
  25 ms while the keeper restores the slot. During such a session the slot belongs to the session.

What the cluster does with the patch:
* **At every ignition-on** it shows the built-in text, then the normal odometer and clock. With a sweep image the text
  shows only while the needle sweep runs (no sweep, no welcome) (also after a cold boot, where the sweep now follows the needle homing at
  once); without a sweep it stays 3 s:
  * clock display (left) `" HEy"` (no capital Y on 7 segments), right-aligned, with the colon off;
  * mileage display (right) `"AdAM  "`, left-aligned, so it reads "HEY AdAM" across.
* It accepts time, text, show/stop and mode frames from the airlift (section 3).
* It ignores everything else, and passes other frames on to the cluster's own handling.

The VDS-USB app (function 40) changes the text without rebuilding. To change the 3 s or the auto-show: edit `WDEF` or `AUTO` in
`canclock_build.py`, rebuild, and re-check with `KlTest vdopatch 17 <img> --against <EEPROM dump>`.

---

## 3. Wiring

General:
* ESP32 TWAI TX/RX pins go to the transceiver's TXD/RXD.
* Transceiver supply: 3.3 V for SN65HVD230. 5 V for TJA1055 and TJA1051, using the 3.3 V-I/O version or a level
  shifter on RXD.
* Common ground with the car.
* Keep the stub from the splice short (under about 30 cm) and twisted.
* Check the wire colours and pins with the wiring diagram for this car, or measure them (2.1, 2.2). This cluster is a
  Passat-type unit on a Golf harness.

### 3.1 Powertrain CAN (500 kbit/s, high-speed)

* **Identify the pair:** ignition on. CAN-H idles at about 2.5 V and pulses up to about 3.5 V; CAN-L idles at about
  2.5 V and pulses down to about 1.5 V.
* **Termination:** battery disconnected, ohmmeter across CAN-H and CAN-L.
  * About 60-70 ohm: terminated, add nothing.
  * About 1-3 kohm: the main terminator (normally in the VW engine ECU) is missing, which is possible with the
    aftermarket ECU. Add one 120 ohm resistor at the airlift end.
* The transceiver needs no wake/standby wiring (tie the S/RS pin low for normal mode).

### 3.2 Comfort CAN (low-speed, fault-tolerant)

* **Transceiver: TJA1055T (or TJA1054T).**
  * Connect BAT to the switched or permanent 12 V supply (through the usual reverse-protection diode), and VCC to 5 V.
  * **EN = 1 and STB = 1 = normal mode.** Drive both from ESP32 GPIOs and set them high once the ignition is on.
  * Set STB = 0 and EN = 0 to sleep.
  * ERR (open drain, low = bus fault) can go to a GPIO for diagnostics.
* **Termination:** this bus has no 120 ohm resistors. Every node has its own termination resistors from the
  transceiver's **RTH** pin to CAN-H and its **RTL** pin to CAN-L.
  * Fit RTH and RTL resistors on the airlift board per the TJA1055 datasheet (allowed range 500 ohm to 16 kohm per
    node).
  * A value in the few-kohm range (e.g. 4.7-5.6 kohm) adds little load to an existing VW bus with CCM, doors and cluster.
  * Check the datasheet's whole-network rule before fixing the value.
  * Do not fit a 120 ohm resistor across the pair.
* **Identify the pair:** with the bus awake (ignition on), CAN-H sits near 0 V and pulses up to about 3.6 V; CAN-L sits
  near 5 V and pulses down to about 1.4 V. When the bus sleeps, CAN-L goes up to battery voltage and CAN-H to about 0 V.
* **Bus sleep:** the comfort bus sleeps when the car is locked and the modules go quiet. The airlift should only
  transmit with the ignition on. A frame sent into a sleeping bus wakes it (and the CCM).
* **The fault-tolerant bus keeps working** if one wire is shorted or broken, but a wrong transceiver type pulls it into
  a fault state. Never test with a high-speed transceiver on this pair.

---

## 4. Frames (identical on both buses)

* **Format:** standard (11-bit) data frame, **DLC 6**. The ID is per bus (section 1).
* **Byte 0** = `$A` high nibble + type. **Byte 5 = B0 ^ B1 ^ B2 ^ B3 ^ B4 ^ $5A.**

| Type | Bytes | Meaning |
|---|---|---|
| Time | `A1 hh mm ss ff cks` | hh 0-23 (always 24 h; the cluster applies its own 12 h coding), mm 0-59, ss 0-59; ff bit 0 = 1 "time is valid". Send 0 until the airlift knows the real time |
| Show / stop | `A2 dd 00 00 00 cks` | dd = time in 100 ms steps, 1-63 (max 6.3 s); `00` = default 3.0 s; `FF` = stop now |
| Load text | `A3 pp g1 g2 g3 cks` | write 3 glyphs to positions pp, pp+1, pp+2. **0-5 = odometer row, 6-9 = clock display, left to right.** Positions past 9 are ignored |
| Mode | `A4 mm 00 00 00 cks` | mm bit 0 = use the odometer row, bit 1 = use the clock display (default 3 = both) |

How the cluster handles them:
* **Time:** set only when hours or minutes differ, or the seconds are 2 or more off. Sending once a second does not make
  the clock jitter.
* **Clock buttons:** while one is held, time frames are ignored.
* **Bad frames** are ignored: out-of-range values, flag 0, or a bad checksum.

| Frame | Bytes |
|---|---|
| time 12:34:56 | `A1 0C 22 38 01 EC` |
| time 07:05:00, not valid (ignored) | `A1 07 05 00 00 F9` |
| show 3 s (default) | `A2 00 00 00 00 F8` |
| show 5 s | `A2 32 00 00 00 CA` |
| stop now | `A2 FF 00 00 00 07` |
| mode both / odometer only | `A4 03 00 00 00 FD` / `A4 01 00 00 00 FF` |
| text " HE" at 0 | `A3 00 00 76 79 F6` |
| text "LLO" at 3 | `A3 03 38 38 3F C5` |
| text "AdA" at 6 | `A3 06 77 5E 77 A1` |
| text "M" at 9 | `A3 09 37 00 00 C7` |

---

## 5. Glyphs

Each character is one byte: bit 0 = a (top), 1 = b (top right), 2 = c (bottom right), 3 = d (bottom), 4 = e (bottom
left), 5 = f (top left), 6 = g (middle).

```
  aaa
 f   b
  ggg
 e   c
  ddd
```

| Char | Hex | Char | Hex | Char | Hex | Char | Hex |
|---|---|---|---|---|---|---|---|
| space | 00 | 0 / O | 3F | 1 | 06 | 2 | 5B |
| 3 | 4F | 4 | 66 | 5 / S | 6D | 6 | 7D |
| 7 | 07 | 8 | 7F | 9 | 6F | A | 77 |
| b | 7C | C | 39 | c | 58 | d | 5E |
| E | 79 | F | 71 | G | 3D | H | 76 |
| h | 74 | I | 30 | J | 1E | L | 38 |
| n | 54 | o | 5C | P | 73 | q | 67 |
| r | 50 | t | 78 | U | 3E | u | 1C |
| y | 6E | - | 40 | _ | 08 | **M** | **37** |

**M** has no 7-segment form. `$37` lights a, b, c, e and f: an upside-down U. It reads as M inside "AdAM".

Alternatives for the last letter:
* `AdAn` ("n" = `$54`);
* `AdA` plus a blank;
* $37 for N as well.

An M drawn over two digits would need 5 places; the clock has 4.

Letters that look poor or must be approximated:

| Letter | Shown as | Quality |
|---|---|---|
| K, X | H `$76` | poor |
| M, N | `$37` (∩) | fair in context |
| V, W | U `$3E` / u `$1C` | poor |
| Z | 2 `$5B` | fair |
| Q | q `$67` | fair |
| B, D, R, T | b, d, r, t (lower case) | good |
| I, O, S | the same as 1, 0, 5 | fine in words |

```c
static uint8_t seg7(char ch)
{
    switch (ch) {
    case '0': case 'O': return 0x3F;   case 'o': return 0x5C;
    case '1': return 0x06;             case 'I': case 'i': case 'l': return 0x30;
    case '2': case 'Z': case 'z': return 0x5B;
    case '3': return 0x4F;             case '4': return 0x66;
    case '5': case 'S': case 's': return 0x6D;
    case '6': return 0x7D;             case '7': return 0x07;
    case '8': return 0x7F;             case '9': return 0x6F;
    case 'A': case 'a': return 0x77;   case 'B': case 'b': return 0x7C;
    case 'C': return 0x39;             case 'c': return 0x58;
    case 'D': case 'd': return 0x5E;   case 'E': case 'e': return 0x79;
    case 'F': case 'f': return 0x71;   case 'G': case 'g': return 0x3D;
    case 'H': case 'K': case 'k': case 'X': case 'x': return 0x76;
    case 'h': return 0x74;             case 'J': case 'j': return 0x1E;
    case 'L': return 0x38;
    case 'M': case 'm': case 'N': return 0x37;   /* upside-down U */
    case 'n': return 0x54;
    case 'P': case 'p': return 0x73;   case 'Q': case 'q': return 0x67;
    case 'R': case 'r': return 0x50;   case 'T': case 't': return 0x78;
    case 'U': case 'V': case 'W': return 0x3E;
    case 'u': case 'v': case 'w': return 0x1C;
    case 'Y': case 'y': return 0x6E;   case '-': return 0x40;
    case '_': return 0x08;             case '=': return 0x48;
    default:  return 0x00;             /* space and anything else: blank */
    }
}
```

---

## 6. ESP32 code (ESP-IDF TWAI driver; the Arduino core uses the same driver)

```c
#include <string.h>
#include "driver/twai.h"
#include "driver/gpio.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"

typedef enum { CL_BUS_POWERTRAIN, CL_BUS_COMFORT } cl_bus_t;

typedef struct {
    cl_bus_t bus;
    bool     dual_image;     /* cluster has canclock_dual_*: powertrain ID is $010 */
    bool     test_id;        /* cluster has an _id010 / _id7ff test image */
    uint32_t comfort_bps;    /* 100000 (from the comfort module's code); 62500 only as a fallback */
} cl_cfg_t;

static uint32_t cl_id;

#define CAN_TX_GPIO GPIO_NUM_5     /* change to your board */
#define CAN_RX_GPIO GPIO_NUM_4
#define FT_EN_GPIO  GPIO_NUM_18    /* TJA1055 EN  (comfort only) */
#define FT_STB_GPIO GPIO_NUM_19    /* TJA1055 STB (comfort only) */

static esp_err_t cl_can_start(const cl_cfg_t *c)
{
    twai_general_config_t g = TWAI_GENERAL_CONFIG_DEFAULT(CAN_TX_GPIO, CAN_RX_GPIO, TWAI_MODE_NORMAL);
    twai_filter_config_t  f = TWAI_FILTER_CONFIG_ACCEPT_ALL();
    twai_timing_config_t  t;

    if (c->bus == CL_BUS_POWERTRAIN) {
        twai_timing_config_t t500 = TWAI_TIMING_CONFIG_500KBITS();
        t = t500;
        cl_id = (c->dual_image || c->test_id) ? 0x010 : 0x6C0;   /* $6C0 since 2026-12-12: $6E0 fails the receive mask */
    } else {
        if (c->comfort_bps == 100000) {
            twai_timing_config_t t100 = TWAI_TIMING_CONFIG_100KBITS();
            t = t100;
        } else {
            /* 62.5 kbit/s: 80 MHz / 64 = 1.25 MHz -> 20 tq per bit, sample point 80 % */
            twai_timing_config_t t62 = { .brp = 64, .tseg_1 = 15, .tseg_2 = 4, .sjw = 3, .triple_sampling = false };
            t = t62;
        }
        cl_id = c->test_id ? 0x7FF : 0x6E7;
        gpio_set_direction(FT_EN_GPIO, GPIO_MODE_OUTPUT);
        gpio_set_direction(FT_STB_GPIO, GPIO_MODE_OUTPUT);
        gpio_set_level(FT_STB_GPIO, 1);                       /* TJA1055 normal mode: STB=1, EN=1 */
        gpio_set_level(FT_EN_GPIO, 1);
    }
    esp_err_t e = twai_driver_install(&g, &t, &f);
    return e == ESP_OK ? twai_start() : e;
}

static void cl_send(uint8_t type, uint8_t b1, uint8_t b2, uint8_t b3, uint8_t b4)
{
    twai_message_t m = {0};
    m.identifier = cl_id;                 /* standard 11-bit frame */
    m.data_length_code = 6;
    m.data[0] = 0xA0 | type;
    m.data[1] = b1; m.data[2] = b2; m.data[3] = b3; m.data[4] = b4;
    m.data[5] = 0x5A ^ m.data[0] ^ b1 ^ b2 ^ b3 ^ b4;
    twai_transmit(&m, pdMS_TO_TICKS(20));
    vTaskDelay(pdMS_TO_TICKS(50));        /* the cluster takes one frame per 25 ms: keep >= 30 ms apart */
}

/* odo: up to 6 characters (odometer row), clk: up to 4 characters (clock display) */
static void cl_load_text(const char *odo, const char *clk)
{
    uint8_t g[10] = {0};
    for (int i = 0; i < 6 && odo[i]; i++) g[i] = seg7(odo[i]);
    for (int i = 0; i < 4 && clk[i]; i++) g[6 + i] = seg7(clk[i]);
    for (int p = 0; p < 10; p += 3)       /* positions 0, 3, 6, 9 */
        cl_send(0x3, p, g[p], p + 1 < 10 ? g[p + 1] : 0, p + 2 < 10 ? g[p + 2] : 0);
}

static void cl_show(uint8_t tenths) { cl_send(0x2, tenths, 0, 0, 0); }   /* 0 = 3 s default, 0xFF = stop */
static void cl_mode(uint8_t m)      { cl_send(0x4, m & 3, 0, 0, 0); }    /* bit0 odometer, bit1 clock */
static void cl_time(uint8_t h, uint8_t m, uint8_t s, bool valid) { cl_send(0x1, h, m, s, valid ? 1 : 0); }

void cluster_task(void *arg)
{
    cl_cfg_t cfg = { .bus = CL_BUS_COMFORT, .dual_image = false, .test_id = false, .comfort_bps = 100000 };
    /* fill cfg from the airlift settings ("cluster time on powertrain / on comfort") */
    cl_can_start(&cfg);

    /* The airlift powers up with the ignition. The cluster drops a frame that arrives before its first pass after
       ignition-on, so wait a little first. */
    vTaskDelay(pdMS_TO_TICKS(700));

    /* Worked example: "HELLO" + "AdAM" for 3 s. The cluster already shows its built-in text at ignition-on;
       these frames replace the text and restart the 3 s. */
    cl_mode(3);
    cl_load_text(" HELLO", "AdAM");
    cl_show(0);

    for (;;) {                             /* then the time once a second */
        int h, m, s;
        bool ok = get_local_time(&h, &m, &s);     /* your RTC / NTP / GPS source */
        cl_time(h, m, s, ok);
        vTaskDelay(pdMS_TO_TICKS(1000));
    }
}
```

Notes:
* **Bus-off:** if `twai_get_status_info()` reports `TWAI_STATE_BUS_OFF`, call `twai_initiate_recovery()` and then
  `twai_start()` again. On a wrong bitrate the controller goes error-passive or bus-off quickly: stop sending and check
  the rate.
* **Changing the bus at run time:** `twai_stop()` and `twai_driver_uninstall()`, then `cl_can_start()` with the new cfg.
  With a single-bus image in the cluster, only that bus works. With `canclock_dual_*` both work.
* **Comfort bus:** put the TJA1055 to sleep (EN=0, STB=0) after the ignition goes off, so the airlift does not keep the
  bus awake.

---

## 7. Timing rules

* **At least 30 ms between frames** (50 ms recommended): the cluster has a one-frame mailbox and empties it every 25 ms.
* The cluster acts on frames **only with the ignition on**. A frame still waiting at the next ignition-on is dropped.
  Wait 0.5-1 s after power-up before the first frame.
* **Loaded text stays in cluster RAM until the next CPU reset** (battery or fuse removal, or a deep brown-out). Then the
  built-in EEPROM text comes back. After a plain ignition cycle, the auto welcome shows the last loaded text.
* **Text and redraw:** loading text while the welcome shows updates it at once. `A2` restarts the timer; `A2 FF` ends
  it, and the normal display returns within about 50 ms.
* **Time:** once a second is fine; every 10 s is enough, because the cluster clock runs by itself. Send flag 0 (or
  nothing) until the time is known.
* **Clock buttons:** while one is held, time frames are ignored. If the cluster is coded for DCF77 radio time
  ($160E bit 4), the two will fight.

---

## 8. Bench test

1. **Sniff first, sending nothing.** Listen-only mode, on the bus you will use.
   * **Powertrain:** 500 kbit/s. $6C0 (and $010) must be absent.
   * **Comfort:** 100 kbit/s (from the comfort module's code); fall back to 62.5 kbit/s only if 100 gives errors. The right rate gives clean frames and no errors. With the
     ignition on, work the doors, locks, windows and mirrors.
     * $6E7 (and $7FF) must be absent.
     * IDs such as $591, $371 and $361 should appear: the cluster's comfort receive list.
   * If $6C0 or $6E7 is taken, choose another free ID (powertrain: multiple of 8 with ID bit 5 = 0; comfort: ending in 7), set it in
     `canclock_build.py` and rebuild.
2. **Bench cluster, powertrain:** `canclock_pt_id010` -> `canclock_pt` -> `canclock_pt_welcome2` ->
   `canclock_pt_fs1_welcome2`.
3. **Bench cluster, comfort:** `canclock_cc_id7ff` -> `canclock_cc` -> `canclock_cc_welcome2` ->
   `canclock_cc_fs1_welcome2`. The bench needs a TJA1055 and the comfort pins of the cluster.
4. **Dual:** `canclock_dual_welcome2`. Send $010 on powertrain, then $6E7 on comfort.
5. **For every image:**
   * " HELLO" and "AdAM" show for 3 s at ignition-on;
   * time, text, show, stop and mode frames work;
   * a bad checksum, hours 24, flag 0 and the wrong first byte are all ignored;
   * a held clock button wins;
   * immobiliser measuring groups 022/025 are unchanged;
   * **comfort:** after a diagnostic session through the cluster's gateway (e.g. to the comfort module), time frames
     still work.
6. If the `_id010` / `_id7ff` image works but the normal one does not, the cluster read its ID table before the patch
   loaded. Stay on the test ID.
7. **Undo:** write $04F6 := $04F7, power-cycle: stock cluster.
8. **Car**, only after the bench has passed.

---

## 9. What is not proven yet

* **The main open point (both buses).** The CAN driver sits in the cluster's internal ROM, which cannot be read. The
  patch changes the handler pointer of one receive slot in a table in the readable ROM:
  * powertrain: slot 4, the immobiliser answer, unused on this car;
  * comfort: slot 3, an unused placeholder with ID $7FF.

  It is not known whether the driver reads that table when a frame arrives, or only once at start-up before the patch
  loads. In the second case the frames do nothing, the cluster stays stock, and the built-in welcome still shows at
  ignition-on. If the driver uses the handler entry differently from how it reads in the ROM, the cluster could reset
  when a frame arrives. Hence the `_id010` / `_id7ff` step first.
* **The new IDs** ($6C0, $6E7) only work if the driver reads the ID table after the patch loads.
* **Comfort side:**
  * The receive table was identified from its IDs. The comfort module's code dump, which will confirm it, had not
    arrived when this was written.
  * The comfort bitrate is not in the readable code.
  * The cluster's diagnostic gateway may reassign the comfort placeholder slot during a diagnostic session.
* **Frames with DLC other than 6** are untested: send exactly 6 bytes.
* **The welcome display** uses only the cluster's own display routines, so it works even if CAN does not. The
  clock-display layout is picked from coding byte $1612 (values 1, 3 and 4 are handled).
