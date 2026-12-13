# 02 - Reverse engineering: Golf Mk4 cluster, comfort module and door units

Date of the work: 11 Dec 2026. Car: 2002 Golf Mk4 5-door (right-hand drive), aftermarket standalone engine ECU.

This document covers **what the memory images show**: memory maps, code, data layouts, the immobiliser logic and
the write proposals. **How** each image was read (KW1281 sessions, VDO unlock, title-19 gateway reads, dump file
names, the read flows, the door hardware photos) is in [01_reads_and_firmware.md](01_reads_and_firmware.md) and is
not repeated here.

All of it is offline analysis of read-only dumps. Nothing in this document has been written to any module. The
write proposals in section 2.9 are proposals for the owner to decide on, each with its risks; none of them is a
step to carry out as it stands.

Sensitive values are given **by address only**: the cluster SKC (EEPROM $010A, three copies), the secret blocks
($0070, $0090, $00B0), their RAM copy at $0100, the immobiliser ID, the VINs and the remote-transmitter IDs. The
HC08 monitor-mode security bytes of the CCM and FS door are given in full: they are the interrupt vectors of those
builds, not secrets, and they are needed for a bench read.

Confidence: **H** = high (shown by code or several independent checks), **M** = medium (fits all evidence, not
proven), **L** = low (a reading or a guess to test). Addresses are hex with `$`.

---

## Contents

1. [Summary](#1-summary)
2. [Instrument cluster 3B0920929A (VDO, VWK503MH 09.00)](#2-instrument-cluster-3b0920929a)
3. [Comfort module 1C0959799B (MC68HC908AZ60)](#3-comfort-module-1c0959799b)
4. [Door units](#4-door-units)
5. [Tools and method](#5-tools-and-method)
6. [Open questions and next steps](#6-open-questions-and-next-steps)
7. [Where the sources disagree](#7-where-the-sources-disagree)
8. [Sources](#8-sources)

---

## 1. Summary

**Cluster ($17).** A VDO Passat-type cluster (3B0920929A, software `VWK503MH 09.00`, ident "KOMBI+WEGFAHRSP VDO
V04") on a CDC16xx with a 65C02 core. The CPU sees 64 KB: fixed RAM/I/O/ROM below $8000 and a 32 KB window at
$8000-$FFFF switched by the bank register $1F0F. The VDO custom read `1B 86` takes a 24-bit address whose bits 16-19
pick the bank. Fixed ROM $4000-$7E44 and bank 1 have been dumped and disassembled; bank 2 was being read while this
was written (section 2.2). The internal ROM at $2000-$3FFF (KW1281 protocol engine, far-call trampoline) reads as
zeros and cannot be dumped this way.

The main finding: **the "immobiliser fitted" switch is not stored in the EEPROM.** It is RAM bit $0C25.0, set once
at power-up from a hardware strap on port pin $1FC4.1 and read everywhere through one accessor, `$77A0`. The
cluster keeps sending the 5-baud $01 wake-up because the gate is on and its "ECU protocol found" state $0CAD never
reaches 2 (CAN) or 4 (K/W-line): the standalone ECU never answers. The 5-baud sender itself is not in the dumped
code. The EEPROM holds a third-party ROM-patch block (author tag "hayperek"): a start-up needle sweep that uses the
chip's ROM-patch hardware. The table format is now known, and one extra table entry (proposal P4) could force
`$77A0` to "no immobiliser". That proposal is not proven to stop the wake-ups and has not been carried out.

**Comfort module ($46).** 1C0959799B "6G Komfortgerät HLO 0003", an **MC68HC908AZ60** (HC08 core, 60 KB flash, msCAN08).
Its KW1281 title 19 is a gateway: the address is `[P][module 3 bits][12-bit offset]`. P=0 reads the EEPROM of the
CCM (module 1) or of a door (modules 2-5, over the comfort CAN). P=1 reads a 4 KB page of that module's CPU map.
The page was page 0 (I/O, RAM, EEPROM) in the early probes and page F (top of flash, monitor ROM, vectors) in every
dump; what selects it is unknown. The CCM application code ($4000-$EFFF) is not in any window. The EEPROM
layout is mapped (option triples at $1100-$1117, the remote-window bit, remote IDs and rolling-code rings), and the
CCM's MON08 security bytes were read, which allows a full bench read of a spare without erasing it.

**Door units.** All four are HC08 AZ-family parts (most likely MC68HC908AZ32A). The front passenger and both rear doors run one
byte-identical build (KLO 0002); the driver door runs a newer one (KLO 0202). The top of their flash shows a
Hiware/Metrowerks HC08 C runtime, the startup code and a window/lock state machine. Each door's role comes from
its 512-byte on-chip EEPROM: a 45-byte parameter block stored three times (position byte = module number),
per-type tables that look like anti-pinch curves, and small HC08 code patches that run from EEPROM. The FS door's
security bytes are known; those of the KLO 0002 doors are not.

| | Cluster 3B0920929A | Comfort module 1C0959799B | Door units (4) |
|---|---|---|---|
| CPU | CDC16xx, 65C02 core (H) | MC68HC908AZ60, non-"A" mask (H / M) | MC68HC908AZ32A likely (M) |
| Code read | fixed ROM $4000-$7E44, bank 1 (32 KB); bank 2 in progress | 4 KB page F: vectors, SIM regs, monitor ROM; no application code | FS $F000-$FFFF; BF/HL/HR $F000-$F5FF |
| Code not readable over diag | internal ROM $2000-$3FFF | $4000-$EFFF (whole application) | $8000-$EFFF |
| EEPROM | external 2 KB, fully read (level 7) | 512 B EEPROM-1, fully read | 512 B each, all four fully read |
| Key result | immo gate = RAM $0C25.0 from strap $1FC4.1; patch table format | address decoder `[P][module][offset]`; option triples; MON08 security bytes | front/rear set by EEPROM; FS security bytes |
| Write proposals | P0-P5 (section 2.9), none carried out | none (option bit known: $1109-$110B) | none |

---

## 2. Instrument cluster 3B0920929A

### 2.1 Hardware and CPU

| Item | Finding | Conf. |
|---|---|---|
| Part / software | 3B0920929A, `1B 84` returns `VWK503MH` + $00 $09 = "VWK503MH 09.00". kw1281test lists the same version for 1J0920927 V02 (a Golf Mk4 cluster) | H |
| Ident | "KOMBI+WEGFAHRSP VDO V04" (immobiliser variant). The non-immobiliser text "KOMBIINSTRUMENT VDO" is in the same ROM and is chosen by `$77A0` | H |
| CPU core | 65C02 (Rockwell/WDC): the code uses STZ, BRA, PHX/PHY/PLX/PLY, TSB/TRB, `BIT #imm`, `JMP (abs,X)` | H |
| Chip | CDC16xx family (VDO cluster SoC with ROM-patch hardware) | M (from the family, not a marking) |
| Diag addresses | $17 (cluster), $25 (immobiliser, answers only when the gate is on), $19 (CAN gateway ident `6N0909901`) | H |

### 2.2 Memory architecture

**CPU view (64 KB)**

| CPU range | Contents | Conf. |
|---|---|---|
| $0000-$00FF | Zero page. $8A = main state ($0E = ignition on), $4E bit 0 = "normal/protected mode" (set in bank 2) | H |
| $0100-$01FF | Stack; $0100-$014B also hold immobiliser key material copied from EEPROM $0070.. (values not shown). Reset fills $0100-$01E5 with $AA | H |
| $0200-$16FF, $1A00-$1BFF | RAM. $0E83-$0FE2 = the EEPROM patch code (RAM = EEPROM + $0987) | H |
| $1F00-$1FFF | I/O. $1F0F = bank register (ABR) for $8000-$FFFF. UART $1FA0-$1FA4, port $1FC4/$1FC6 (bit 1 = K/W switch and immo strap), port $1FD0/$1FD2 (K-line level, transponder reader), timers $1F6E/$1F76/$1F7C, IRQ control $1F20-$1F29, transponder coil $1F2B | M-H |
| $2000-$3FFF | **Internal ROM. `1B 86` returns $00.** Holds live code: far-call trampoline $2124 (A = bank, $21/$22 = target; 110 calls in the linear listings), the KW1281 protocol engine ($3582 session start, $35FD/$32AD/$30CA tick routines, $382A byte RX) and ISRs $2059/$2089/$2239/$23A7/$3F33. `ext_calls.txt` lists 72 call targets in this range (cluster_map.md counts 46 distinct routines; the difference is mostly a run of entry points $3412-$3493 called from bank 1 $DA2F-$DB79) | H that it is code, contents unknown |
| $4000-$7E44 | Fixed ROM (always mapped). $7E45-$7FFF read $00 | H |
| $8000-$FFFF | Banked window, bank = $1F0F | H |

**Banks and the `1B 86` address**

`1B 86` takes a 24-bit address `$NXXXXX`; the result wraps at $100000. For CPU addresses $0000-$7FFF the bank nibble is
ignored (fixed area); for $8000-$FFFF it is written to $1F0F for the read. So `$0b8000-$0bFFFF` = bank b.

| `1B 86` address | Bank | Contents | Read |
|---|---|---|---|
| $008000-$00FFFF | 0 | mirror of $0000-$7FFF | probe only (no new code expected) |
| $018000-$01FFFF | 1 | diagnostics, immobiliser, EEPROM handlers | **complete** (`..._180326`), 0 refused |
| $028000-$02FFFF | 2 | main application (EEPROM driver, `1B 86` access check, protected immo/odometer ranges) | **in progress**: at 19:41 the read had reached $02BB2E (about 47 %), with a link reset at every wake-up (`20261211\182142_vdo_17_mem_28000_2FFFF.*`). Not analysed in this document |
| $038000-$03FFFF | 3 | gateway / pass-through, earliest init ($EFA7) | not yet |
| $048000-$04BFFF | 4 | tick routine $9C0B; $C000-$FFFF reads $00 | not yet |
| $058000 and up | 5-15 | no code. cluster_map: open-bus values ($00/$80/$C0); RESULTS: banks 5-6 zeros, 7+ empty. Bank numbers wrap at 16 | H that there is no code |

The main operating bank is **2**: every bank switch in the fixed ROM restores ABR = 2. Typical far call from the fixed
ROM (reset, calling the earliest init in bank 3):

```
68E1  AD 0F 1F  LDA $1F0F      ; save current bank
68E4  48        PHA
68E5  A9 03     LDA #$03
68E7  8D 0F 1F  STA $1F0F      ; ABR = 3
68EC  20 A7 EF  JSR $EFA7      ; bank 3 $EFA7 (patch-loader candidate)
68F1  68        PLA
68F2  8D 0F 1F  STA $1F0F      ; restore bank
```

Banked code calls other banks through the internal-ROM trampoline instead, e.g. the EEPROM read handler:
`LDA #$57 / STA $21 / LDA #$DF / STA $22 / LDA #$02 / JSR $2124` = call bank 2 $DF57 (session/lock check).

**Physical ROM addresses (used by the patch table, section 2.7)**: physical = CPU for $0000-$7FFF; bank b at CPU
$8000-$FFFF = `$8000*b + (CPU - $8000)`. Bank 1 = $08000-$0FFFF, bank 2 = $10000-$17FFF, bank 3 = $18000-$1FFFF,
bank 4 = $20000-$23FFF. Do not confuse this with the `1B 86` address: bank 2 CPU $C659 is `1B 86` $02C659 but
physical $14659.

**Bank-1 vectors** ($FFC0-$FFFF, as read with ABR = 1; each bank very likely carries its own copy, M):
reset $FFFC/$FFFE -> $6869; $FFC6 -> $54B4 (stepper timer ISR); $FFCA -> $4245; $FFCC -> $4F40 (UART ISR);
$FFD6 -> $7037 (1.024 ms tick); $FFCE/$FFD0/$FFD4/$FFF0/$FFF6 -> hidden-ROM ISRs $23A7/$2239/$3F33/$2059/$2089.
$FFC0/$FFC2 hold $04EC/$07A0, which do not look like code addresses (L, unexplained).

### 2.3 Region map

**Fixed ROM $4000-$7E44**

| Range | Contents | Conf. |
|---|---|---|
| $4000-$46D7 | display/LCD, general I/O, ISR $4245 | L (not studied) |
| $46F0-$4708 | odometer getter (RAM $022C-$022E, 24 bit); in VDO's protected list | H |
| $4A2D-$4AD9 | K-line driver helpers: UART on/off, baud ($4AAD), **K/W-line switch** $4A45 (clear $1FC4.1) / $4A50 (set), both only when the immobiliser is on | H |
| $4ADA-$4DF3 | KW1281 slave line state machine ($0AD5, 5.12 ms tick): 5-baud address receive, dispatch of $17, $19, $25 (only if immo on, $4D05), $3F, $01/$33 (passed through) | H |
| $4DF4-$4F3F | line monitor ($0AE0): low pulses 8-12 ms / 18-25 ms -> $0AD3 bits 0/1 | M |
| $4F40-$5236 | UART ISR: slave receive, pass-through monitoring, **immobiliser block exchange as master** ($5106-$5236) | H |
| $5286-$532A | pulse-width capture on $1FC4.0 | M |
| $532B-$5437 | custom service `1B 86` (bank-aware memory read); access check in bank 2 $CF1B | H |
| $543A-$54E6 | 1 ms pulse sampler ($1FC4.6), stepper timer ISR | M-H |
| $54E7-$5A40 | **gauge stepper homing/sweep state machine** ($0B36/$0B37). Dispatcher at $55F9 = the patch hook | H |
| $5A41-$5F40 | stepper maths, tables, port configuration tables ($5ED5 = $06) | L-M |
| $5F41-$5F86 | **immobiliser strap read** and accessor $5F7D | H |
| $5F87-$6275 | I/O and IRQ-enable helpers | H |
| $6839-$6A3E | main-state jump table, **reset** ($6869): RAM clear, bank inits, $FB77 immo init, main loop | H |
| $6A40-$7036 | main state machine; $6A5B = table of 48 periodic tasks (bank, address); ignition-on path $6EBB | H |
| $7037-$70BF | 1.024 ms tick ISR: hidden $26F3/$35FD/$32AD, $4E0B, $543A, bank 4 $9C0B; every 5th tick the slave machine $4B12 and hidden $30CA | H |
| $7478-$7812 | **immobiliser helper module**: transponder timeouts/ISRs, K-line immo block logic $7502-$7749, ECU-answer check $75B1-$771C, accessors $7729-$7812 incl. **$77A0** | H |
| $7813-$7E44 | tables (curves, segment maps, far-call descriptors at $7E1x) | M |

**Bank 1 ($018000-$01FFFF)**

| Range | Contents | Conf. |
|---|---|---|
| $8000-$8C09 | transponder reader driver (coil $1F2B, reader on $1FD0, timer $1F6E) | H |
| $8C0A-$8C6F | logical -> physical map used by title $19 **before** the `1B 9D` unlock (explains the "different view" of the early 12:18 reads, read path $8EAC, requests below $67 only) | H |
| $8C70-$8CA6 | **EEPROM protected-range table** (11 entries, section 2.5) | H (table), M (how it is applied) |
| $8CA7-$8DE1 | **memory protected-range table for `1B 86`**, 63 entries `[bank][start LE][end LE]` (section 2.5) | H |
| $8DE2-$9030 | title $03/$19 (EEPROM read) and $0C/$1A (EEPROM write) handlers; the EEPROM driver is bank 2 $DED1 (word-addressed) | H |
| $9030-$966B | other diag handlers, range checks $95A6-$9650 | M |
| $966C-$96FA | ident strings ("Gateway K<->CAN", "Bitte Adresse 17 eingeben", "KOMBIINSTRUMENT VDO", "KOMBI+WEGFAHRSP VDO") | H |
| $96FB-$9993 | ident handler: picks the WEGFAHRSP text when `$77A0` = on; reads EEPROM $015A, $0168, $016C, $0170, VIN $0110 or VIN#2 $0122 (VIN#2 when $158F bit 6) | H |
| $9994-$A7FF | KW1281 handlers: group read $9B3B, adaptation $9BB1/$9BC9/$9BE1, coding $9B85, login $9CAC, DTC table $9FCF, fault set $A59B / clear $A5EC | H |
| $A800-$B922 | other diagnostics/display | L |
| $B923-$C11C | immo key/transponder management ($B94D key status) | M-H |
| $C11D-$C2FF | measuring-group tables: groups 1, 2, 3, **22-25**, 50; 22-25 refused when the gate is off ($C411) | H |
| $C300-$C828 | group dispatcher $C3AF and handlers | H |
| $C829-$D344 | immo (protected) | M |
| $D7E3-$D867 | groups 22-25 handlers | H |
| $DBD2-$E651 | immo (protected): status helpers $E28A ($1589 low nibble), lamp/text job queue $E3B1 | M-H |
| $E652-$EC1F | KW1281 slave application layer: title dispatcher $EB93 (tables $EABD/$EB6D), block send $EC16 | H |
| $EC20-$FA90 | immo (protected): PIN entry with the cluster buttons $F352-$F572, CAN immo receive $F180, ECU-comm supervisor $F7DA, **ECU protocol state $0CAD** $F952-$FA1A, group-22 builder $FA30 | H |
| $FA91-$FB76 | periodic challenge/random generator (writes $0E25-$0E29, $07C1-$07C4) | M |
| $FB77-$FCB9 | **immo init and task dispatchers**, all behind `$77A0` | H |
| $FCBA-$FD47 | K/W-line link handling at power-up and ignition-on | H |
| $FD96-$FF9F | unused ($00) | H |
| $FFC0-$FFFF | vectors | H |

**Bank 2 (known so far only from calls into it)**: main application; EEPROM driver $DED1; `1B 86` and EEPROM access
check $CF1B; session/lock check $DF57; strap-read delay $F8B3; protected ranges **$B720-$BE85**, **$CD43-$D02F**,
**$EDCD-$EEEB** (from the $8CA7 table); $B720 called once at reset, $B830 and $CE54 periodic tasks; $C659 patched by the
EEPROM table. **Bank 3**: $EFA7 (first call after the RAM clear), $B693, gateway/pass-through $CEB5/$CF50/$D309/$D38A.
**Bank 4**: tick routine $9C0B.

### 2.4 RAM variables (immobiliser and diagnostics)

| RAM | Meaning | Conf. |
|---|---|---|
| $0B38 bit 0 | immo strap as read at power-up | H |
| **$0C25 bit 0** | **immobiliser function enabled**. Written only at bank 1 $FB7F; RAM is cleared at reset | H |
| **$0CAD** | **ECU immo protocol found**: 0 none, 1 CAN seen once, 3 K-line seen once, 5 both seen once, **2 = CAN ECU**, **4 = K/W-line ECU** | H |
| $0CAE bit 0 | "protocol search timed out" event, checked by $F919 | M |
| $0CAC | CAN immo exchange flags (bit 1 ECU answered on CAN, bit 4 new message, bit 7 enabled at ignition-on) | M-H |
| $0BED | K-line immo request state (bit 0 7-byte request sent, 1 4-byte block, 2 3-byte block, 3 retry, 4 answer mismatch) | M |
| $0BF3 | K-line answer flags (bit 1 ECU answered, 3 new answer event, 4 answer matches, 5/6 a copy of the ECU ID was (re)learned, 0 another request sent) | M |
| $0BF4-$0BF7 | challenge/answer buffer | M |
| $159A-$159B, $159C-$159D | **learned ECU identity, two copies of a 16-bit word** (section 2.6). EEPROM source not visible (candidates $0122-$0139) | M |
| $158F bit 7 | blocks re-learning of the ECU identity when set (see 2.6 and section 7) | M |
| $1589 low nibble | immobiliser status shown in group 023 field 4 (6 = adapted); most likely loaded from EEPROM $00CB-$00CD | H (RAM) / M (source) |
| $15AE-$15AF | login code compared by the title $2B handler (the SKC; value not shown) | H |
| $0AD3/$0AD5/$0AE0-$0AE6 | K-line driver state (slave states, master send/receive bits 2/3, counters) | H |

VDO's own `1B 86` protection list (section 2.5) names exactly these: $0BED-$0BF7, $0C25, $0CAD-$0CAE, $1586-$15AD,
$15AE-$15AF, $0100-$014B. That is independent confirmation that they belong to the immobiliser.

### 2.5 EEPROM (external, 2 KB)

Master image: `tests\dumps\3B0920929A_addr17_20261211_133210\VDO_EEPROM_000000-0007FF.bin` (level 7, 2048/2048 bytes).
Mirroring is plain triple storage (no complemented copies); the firmware very likely votes 2-of-3, so any change to a
triple field must change all three copies.

| Address | Contents (values only where not sensitive) | Conf. |
|---|---|---|
| $0000 | $09, format/version byte | L |
| $0020-$0055 | 3 x 18-byte ASCII records ("10034213FIL000A_" + 2 bytes): production/programming log | L |
| $0056-$005B | protected 16-bit value x3, most likely the **odometer** (encoding not decoded) | L-M |
| $005C-$005D | live word, changed between the 13:12 and 13:32 dumps | L |
| $0064-$0065 | `0C 81`, unknown | L |
| **$0070-$007B** | **96-bit secret** (values not shown); copied to RAM $0100. The size fits the Megamos Crypto key of Immo III | M |
| **$0090-$009B** | **second 96-bit secret**, purpose unknown | L |
| **$00B0-$00C7** | **7-byte secret x3** | L-M |
| $00C8-$00CA | `11` x3, status/config (key count?) | L |
| **$00CB-$00CD** | **immobiliser status x3 = 06 (adapted)**, source of RAM $1589 | M |
| $00CE-$00CF | `1E 14` (30/20: limits?) | L |
| $00D4-$00D6 | `10` x3, unknown | L |
| **$00E0-$0109** | immobiliser ID (14 ASCII) x3 at $00E0/$00EE/$00FC (value not shown) | H |
| **$010A-$010F** | **SKC (PIN) x3** at $010A/$010C/$010E (value not shown) | H |
| $0110-$0120 | VIN #1, reported in the ident | H |
| $0122-$0132 | VIN #2, a different Golf IV VIN, reported when $158F bit 6 is set (learning context) | M |
| $0133-$0139 | 7 bytes, last protected byte; with VIN #2 the best candidate for the stored ECU record | L |
| $013A-$0149 | 8 x 16-bit entries (key slots?) | L |
| $015A-$016A | `3B0920929A  B5V04` | H |
| $016C-$016F | coding/WSC field read by the ident | M |
| $0170-$0179 | `6N0909901 ` = ident of the CAN gateway (address $19) | H |
| **$017A-$017B** | **probable checksum** (immo/identity block). Algorithm not found (sums, XOR, 13 CRC-16 polynomials x 8 variants tried) | M (is a check word) |
| $0180-$03CB | configuration and gauge calibration | - |
| **$03CC-$03CD** | **probable second checksum**, algorithm unknown | L-M |
| $03F6-$040D | 6-byte config record x3 | L |
| $04F6-$04FB | patch header `F4 16 60 01 00 AE` (section 2.7) | H (length, XOR) |
| $04FC-$065B | patch code, runs from RAM $0E83-$0FE2 | H |
| $065C-$0671 | ROM byte-patch table (section 2.7) | H |
| $05E3-$05FE | `[patch by]` `[hayperek]` author tag (inside the code block) | certain |
| $0672-$07EF | $FF (erased) | H |
| $07F0-$07FF | `4D 4C` ("ML") + `0F 04 0F 04 15 04`, trailer | L |

**Protected-range tables in bank 1**

* **$8C70-$8CA6, EEPROM (11 entries of 5 bytes).** The scan loop at $95DF walks from $8C70 while the pointer is below
  $8CA7, and $95FD compares the request range against each entry as `[high byte][start lo][start hi][end lo][end hi]`
  (an overlap means "refuse"). Decoded: $013A-$0149, $017C-$0183, $018E, $0192-$0195, $01FA-$01FB, $017A-$017B,
  $03CC-$03CD, $0056-$005B, $0070-$00AF, $00B0-$0139, $04F6-$07FF; the high byte is $00 in all eleven.
  The level-4 dump refused only five of these ($0056-$005B, $0070-$0139, $017A-$017B, $03CC-$03CD) and read the
  other six, including the patch area. So the table is not applied in the same way at every access level. Which
  bank-2 check ($CF1B or $DF57) or flag ($07B4 bit 7, $07F3 bit 3, $4E bit 0, all tested at $8E14-$8E2D) makes the
  difference is open. See section 7 for how this differs from cluster_map.md.

  ```
  8E12  A9 01     LDA #$01
  8E14  24 4E     BIT $4E          ; protected mode?
  8E16  F0 1A     BEQ $8E32        ;   no -> no range check
  8E18  AD B4 07  LDA $07B4
  8E1B  89 80     BIT #$80         ; unlocked (after 1B 9D)?
  8E1D  D0 0E     BNE $8E2D        ;   yes -> table check $95DF
  ...                              ;   no  -> logical map $8C0A (requests < $67 only)
  8E2D  20 DF 95  JSR $95DF        ; scan $8C70-$8CA6
  8E30  90 3F     BCC $8E71        ; overlap -> refuse
  8E32  ...                        ; far call bank 2 $CF1B, then read
  ```

* **$8CA7-$8DE1, `1B 86` memory (63 entries `[bank][start LE][end LE]`).** It begins with the tables themselves
  (bank 1 $8C70-$8DE2) and the odometer getter (bank 0 $46F0-$4708), then the bank-2 ranges $B720-$BE85,
  $CD43-$D02F, $EDCD-$EEEB, the immobiliser routines in fixed ROM ($7478-$7812, split per function, including
  `$77A0-$77AB` on its own) and bank 1 ($8000-$8C09, $B923-$C11C, $C829-$D344, $DBD2-$E651, $EC20-$FA90, $FB77-$FCB9,
  $FD90-$FD95), and the RAM listed in 2.4. At level 7 these ranges were readable: the bank-1 dump, which includes
  several of them, has 0 refused bytes (H).

### 2.6 The immobiliser

**Gate: strap -> $0B38.0 -> $0C25.0 -> `$77A0`** (proven in visible code, H)

The strap read at reset ($6994 -> $5F37 -> $5F41) turns the K/W-switch pin into an input with pull-up for a moment:

```
5F41  AD D5 5E  LDA $5ED5        ; port config ($06)
5F44  29 06     AND #$06
5F46  09 20     ORA #$20         ; + bit 5 -> $26: pin 1 input with pull-up
5F48  8D C6 1F  STA $1FC6
 ...            (switch to bank 2, JSR $F8B3 = settle delay, restore bank)
5F63  AD C4 1F  LDA $1FC4
5F66  29 02     AND #$02         ; strap on pin 1
5F68  D0 07     BNE $5F71        ; high -> no immobiliser hardware
5F6A  A9 01     LDA #$01
5F6C  0C 38 0B  TSB $0B38        ; low  -> $0B38.0 = 1 (immo fitted)
 ...
5F76  AD D5 5E  LDA $5ED5
5F79  8D C6 1F  STA $1FC6        ; pin back to output
```

Pin $1FC4.1 is also the K/W-line switch output ($4A45 clears it, $4A50 sets it, both only when the gate is on). So the
strap is most likely the K/W-switch circuit itself, fitted only on immobiliser variants (M).

Bank 1 $FB77, called from reset at $69D1, turns the strap into the gate and starts the immobiliser modules:

```
FB77  20 7D 5F  JSR $5F7D        ; A = $FF if $0B38.0 else $00
FB7A  AA        TAX
FB7B  F0 05     BEQ $FB82
FB7D  A9 01     LDA #$01
FB7F  0C 25 0C  TSB $0C25        ; the only write to $0C25 in visible code
FB82  20 A0 77  JSR $77A0
FB85  90 0F     BCC $FB96        ; gate off -> nothing
FB87  20 6D DF  JSR $DF6D        ; init immo modules
FB8A  20 3B BA  JSR $BA3B
FB8D  20 7A 81  JSR $817A        ; transponder reader
FB90  20 52 F3  JSR $F352        ; PIN entry
FB93  20 AA EE  JSR $EEAA
FB96  60        RTS
```

The accessor every user goes through:

```
77A0  A9 01     LDA #$01
77A2  2C 25 0C  BIT $0C25
77A5  D0 03     BNE $77AA
77A7  18        CLC              ; C=0: immobiliser off
77A8  80 01     BRA $77AB
77AA  38        SEC              ; C=1: immobiliser on
77AB  60        RTS
```

Users of `$77A0` (about 45 call sites): the periodic immo task $FBD3 and the ignition dispatchers
$FB97/$FBBB/$FBFD/$FC0F/$FC1E; the K/W switch $4A45/$4A50/$4A5B/$4A78; the slave dispatcher ($25 only when on,
$4D05); groups 22-25 ($C411); the ident text ($9783/$9796/$97B0); EEPROM-read helpers $8F11/$8F43/$8F57/$8F9B.
**No EEPROM byte feeds the gate.** This is why no "immo off" byte turns up in the EEPROM.

**Handshake with the engine ECU**

1. Ignition on ($6EBB): bank 1 $FCE0 opens the K/W switch ($4A45) in normal mode with the gate on, resets the line
   monitor and starts the slave machine. $FB97 initialises the immo tasks and clears $0CAC/$0BF3.
2. **Wake-up of address $01** (200 ms/bit 5-baud byte, sync/keyword receive, ~10.4 s retry): **not in the dumped
   code.** The fixed-ROM UART ISR has a master mode ($0AD3 bits 2/3) that exchanges the immo blocks once a link
   exists, so the wake-up and retry logic must be in the internal ROM protocol engine (called every 1 ms and every
   5.12 ms) or in bank 2/3 (H that it is not in fixed ROM or bank 1).
3. Request/answer (fixed ROM): $7547 sends a 7-byte block (title $3D from $5225); the ECU's 7-byte answer goes
   $518E -> $75B1:

   ```
   75B1  A9 0A     LDA #$0A
   75B3  0C F3 0B  TSB $0BF3     ; bits 1+3: "ECU answered", "new answer event"
   75B6  A9 11     LDA #$11
   75B8  1C F3 0B  TRB $0BF3
   75BB  20 E1 75  JSR $75E1     ; decode $0BF4-$0BF7, compare with $159A-$159D, new challenge
   ...
   75CC  20 47 75  JSR $7547     ; next 7-byte request
   ...
   75DD  20 63 75  JSR $7563     ; or the 4-byte block that ends the exchange
   ```

   $7601 compares the decoded 16-bit answer (X = $0BF6, Y = $0BF7) with the stored identity. $159A/$159B and
   $159C/$159D are two copies of the same word: if both copies agree, a match sets $0BF3 bit 4. If they differ, an
   answer that equals one copy is written into the other ($7629 / $7647, flags $0BF3 bit 6 / 5), but only while
   $158F bit 7 is **clear**. $7658 then builds the next challenge from timer-seeded values (M for the reading of the
   two copies).
4. Protocol detection (bank 1): the periodic task $FC3C sees $0BF3 bit 3 and calls $F952; a CAN immo answer ($77D9
   stores 6 bytes at $0CA6, $F180 checks them against the key material at $0140) calls $F994:

   ```
   F952  AD AD 0C  LDA $0CAD     ; K/W-line answer seen
   F955  D0 07     BNE $F95E
   F957  A9 03     LDA #$03      ; 0 -> 3
   ...
   F962  A9 05     LDA #$05      ; 1 -> 5
   ...
   F971  20 80 F9  JSR $F980     ; 3 or 5 -> $F980:
   F980  A9 04     LDA #$04
   F982  8D AD 0C  STA $0CAD     ; 4 = K/W-line ECU found
   F985  A2 16     LDX #$16
   F987  20 EC A5  JSR $A5EC     ; clear fault slot $16
   ```

   $F994 is the mirror for CAN (0->1, 3->5, 1/5 -> 2 = CAN ECU). $F919 (periodic, on the $0CAE bit-0 event) sets
   fault slot $16 if $0CAD is neither 2 nor 4.
5. Measuring groups: **022** ($FA30) field 2 "ECU responding" = $0CAC bit 1 (CAN) or $0BF3 bit 1 (K-line); field 1
   "start permitted" from the same path or, with $0CAD = 0, from the key check $F290. **023** field 4 = $1589 & $0F.
   **025** field 1 = protocol found, from $FA1A: $0CAD 2 -> 1, 4 -> 2, anything else -> 0.

**Why it never stops on this car.** The car shows group 022 = 1/0/1/1 (ECU not responding) and 023 = 1/1/1/6. The
standalone ECU never answers the 5-baud $01, so $0BF3 bit 3 is never set, $0CAD stays 0 and fault slot $16 is set.
The gate stays on for the whole ignition cycle, and nothing in visible code gives up the search, so the sender
retries every ~10.4 s for ever (H for the visible part; the retry loop itself is in undumped code). "ECU learned"
(identity $159A-$159D and status $1589 = 6) is not the cause: the cluster polls because the gate is on and no
protocol has been found.

### 2.7 The third-party patch block (EEPROM $04F6-$0671)

**Mechanism (H).** The CDC16xx substitutes single bytes at physical ROM addresses. The table at $065C has 4-byte
entries `[physical address, 3 bytes big-endian][new byte]`:

| EEPROM | Entry | Effect |
|---|---|---|
| $065C | `00 55 F9 4C` | fixed ROM $55F9 = $4C |
| $0660 | `00 55 FA 83` | $55FA = $83 |
| $0664 | `00 55 FB 0E` | $55FB = $0E -> `JMP $0E83` (hook 1) |
| $0668 | `01 46 59 26` | physical $14659 = bank 2 CPU $C659 = $26 |
| $066C | `01 46 5A 0F` | bank 2 $C65A = $0F -> operand $0F26 (hook 2; original very likely `JMP $C811`) |
| $0670 | `00 3F` + `FF FF` | terminator, or a dummy sixth slot "physical $003FFF := $FF" (unknown) |

The patched bytes also appear in a data read: the `1B 86` dump of the fixed ROM already shows them.

```
55F3  A9 55     LDA #$55
55F5  48        PHA
55F6  A9 FE     LDA #$FE
55F8  48        PHA              ; return address $55FF
55F9  4C 83 0E  JMP $0E83        ; patched; original JMP ($550F,X) = stepper dispatcher
```

**Header $04F6 `F4 16 60 01 00 AE`.** `60 01` = $0160 little-endian = length of the code block $04FC-$065B (H). `16` =
XOR of all code bytes $04FC-$065B (checked: H). `F4` and `00 AE` are unexplained. The code block is copied to RAM
$0E83-$0FE2 (RAM = EEPROM + $0987). The loader is in undumped code (bank 2/3 or internal ROM); candidates are the
early reset calls (bank 3 $EFA7, bank 2 $D8C7/$F90C/$DEA4/$E493/$F6FB) and any code that reads EEPROM words $027B
($04F6/2) or $032E ($065C/2) through $DED1.

**What it does (H).** Hook 1 replaces the dispatcher of the gauge-stepper homing machine:

```
0E83  5A        PHY
0E84  AC C1 0C  LDY $0CC1        ; 1/10 s counter since ignition on
0E87  A5 8A     LDA $8A
0E89  C9 0E     CMP #$0E         ; main state = ignition on?
0E8B  F0 06     BEQ $0E93
0E8D  9C 25 0F  STZ $0F25
0E90  4C 20 0F  JMP $0F20        ; -> PLY / JMP ($550F,X) = original dispatcher
...
0EB8  A2 25     LDX #$25
0EBA  8E 37 0B  STX $0B37        ; homing state 6 -> sweep state $25 (a stepper state, not the immo address)
0EBD  A2 1E     LDX #$1E
```

While the counter is below 3 it turns homing state 6 into the sweep state; for counts 3-13 it drives the needle
targets $026E-$0275 to full scale, back to zero up to 26, and masks warning bits during the sweep. Hook 2 (bank 2
$C659 -> $0F26) loads LCD segment patterns for the first 26 counts. **It is a start-up needle sweep plus an LCD
animation and does nothing to the immobiliser.** Any EEPROM write or restore must keep $04F6-$065B byte-identical.

### 2.8 KW1281 and the VDO custom commands

The method for reading this cluster is taken from **kw1281test** (G. Menounos, MIT licence; `Cluster/VdoCluster.cs`,
`Cluster/VdoKeyFinder.cs`). The read sequence used on the car is in doc 01. Only the facts needed here:

| Block | Function | Effect on the cluster |
|---|---|---|
| `1B 80 01 02 03 04` | unlock the custom commands $81-$AF | RAM session flag |
| `1B 84 00..03` | software version (`VWK503MH 09.00`) | read |
| `1B 9D a b c d` | partial EEPROM unlock with the per-version code from kw1281test's table (the `VWK503MH 09.00` entry was accepted at the first try) | RAM: sets the unlocked path ($07B4 bit 7, M) |
| `1B 96 04` | access level (was 4) | read |
| `1B 96 01` / `1B 96 02 key` | seed/key to level 7. Seed = 10 bytes; kw1281test picks a per-level secret by seed bytes 8-9 (here `01 00`) and computes the key from seed bytes 1/3/5/7 | RAM: access level |
| `19 cnt hi lo` | EEPROM read (pre-unlock: logical view through $8C0A; unlocked: physical, range-checked) | read |
| `1B 86 cnt lo mid hi` | CPU memory read, bank-aware | read |
| `1A`/`0C`, `1B 87`, `1B A7`, `1B 82` | EEPROM write, RAM write, NEC RAM write, reset | **write**: never sent in this work |
| `1B A6` | NEC display-controller ROM read | refused by this cluster |

The kw1281test "B5-KOMBI" path (`AudiA4B5VdoClusterWithoutImmo`) is for another cluster family and writes EEPROM
$7A by itself; it does not apply to this cluster.

### 2.9 Write proposals P0-P5 (none carried out; the owner decides)

These are copied in substance from `tests\cluster_map.md` section 4, ranked by risk. Nothing has been written. Each
one is a proposal with its risks, not a procedure to run.

**P0 - wiring (no write).** Isolate the cluster's W-line pin from OBD pin 7 (see `immo_off_research.md` for the
pin candidates, green connector pin 5 = W and blue 25 = K from forum pinouts; check them against the current-flow
diagram first). Zero firmware risk. It still is the lowest-risk fix.

**P1 - read-only capture of the sender's state (no write).** At level 7, poll with `1B 86` once a second across two
wake-ups: $000AD3-$000AE6, $000BED-$000BF7, $000C1C-$000C25, $000CAC-$000CAE, $001589-$001590. Whatever changes on
the 10.4 s rhythm belongs to the sender. Also read group 025 (expected 0). Risk: none beyond a normal session.

**P2 - dump the missing code (no write).** `1B 86` reads of the bank-2 protected ranges $02B720-$02BE85,
$02CD43-$02D02F, $02EDCD-$02EEEB first, then the rest of bank 2 (with its vectors $02FFC0-$02FFFF), bank 3
($038000-$03FFFF) and bank 4 ($048000-$04BFFF). Look for the patch loader (reads of EEPROM words $027B / $032E through
$DED1). The internal ROM cannot be read this way. *Status: bank 2 in progress tonight.*

**P3 - RAM-only test of the gate (volatile write, undone by ignition off).** Proposed: read $000C25 (value vv), then
`1B 87 01 25 0C (vv AND FE)` and watch pin 7 for two wake-ups. Wake-ups stop -> the sender is gated by $0C25 and P4
would work. They continue -> the sender tests the flag only at start-up or uses another gate; do P1/P2 before any
EEPROM change. Risk: low; a wrong address can crash the cluster until the next ignition cycle; the K/W switch stays
as it was. It is a write to RAM and therefore the owner's decision.

**P4 - one extra patch-table entry, "immobiliser not fitted" (EEPROM, reversible).** Proposed change (6 bytes,
outside the code block and the checksummed areas):

| EEPROM | now | proposed |
|---|---|---|
| $0670 | 00 | 00 (unchanged) |
| $0671 | 3F | 77 |
| $0672 | FF | A1 |
| $0673 | FF | 00 |
| $0674 | FF | 00 |
| $0675 | FF | 3F |

The new entry `00 77 A1 00` makes ROM $77A1 read $00, so `$77A0` becomes `LDA #$00 / BIT $0C25` and always returns
"off". `00 3F` moves behind it in case it is a terminator. Fixed-region patching is proven by the existing entries.
Alternatives with the same intent, second choice because they depend on the loader running before $FB77/$5F41 (and
the first one on bank-1 patching): `00 FB 7E 00` (bank 1 $FB7E, the flag is never set) or `00 5F 6B 00` (the strap
flag is never set).

* Checksum: no known check covers $0670-$0675; the XOR at $04F7 covers only $04FC-$065B. If `F4` / `00 AE` check
  the table, the loader may reject the patch: the needle sweep would disappear and nothing else change (a safe
  failure, M).
* Expected effect if it works: non-immobiliser behaviour ("KOMBIINSTRUMENT VDO V04", no answer on $25, groups 22-25
  refused, no transponder reading, no immo lamp logic, the K/W switch left as set at reset). **That it stops the
  5-baud $01 is likely but not proven**; P3 tests that at no cost.
* If the owner chooses to try it, cluster_map.md suggests: battery on a charger, level-7 session, writing $0674,
  $0675 first (new terminator), then $0673, $0672, $0671, reading $0670-$0675 back before ignition off, then
  checking `1B 86 $0077A0` x4 = `A9 00 2C 25` after an ignition cycle, the ident text and pin 7.
  Undo = the old bytes ($0671 = 3F, $0672-$0675 = FF) or the master image, then an ignition cycle.
* What could brick or lock it: (1) a wrong address or value patches live code, the cluster may crash at every boot
  before KW1281 starts, and the only way back is reprogramming the external EEPROM on the bench from the backup;
  (2) the hardware may have only five slots or the loader may check the table, with an unknown result; (3) power
  loss during the writes followed by a boot with half an entry; (4) $04F6-$065B, $0070-$0139, $017A/B, $03CC/D and
  $0056-$005B must not be touched; (5) no immobiliser lockout is expected, because keys, status $1589 and the ECU
  identity stay as they are.

**P5 - hook through the existing patch code (EEPROM, not recommended yet).** Write
`A9 01 1C 25 0C 4C 83 0E` (= `LDA #$01 / TRB $0C25 / JMP $0E83`) into unused zeros at EEPROM $05D9-$05E0 (RAM $0F60),
change table bytes $0663 `83`->`60` and $0667 `0E`->`0F` (hook enters at $0F60), and the header XOR $04F7 `16`->`4A`.
It clears the gate each time the stepper dispatcher runs (probably only around start-up). Riskier than P4: if the
loader checks `F4`/`AE`, rejects the code block but still applies the table, ROM $55F9 jumps into empty RAM and the
cluster crashes at boot. Only to be considered after the loader has been read.

**Not proposed.** Status $00CB-$00CD 06 -> 04 ("new"): no code links the status to the polling; status 4 is a
learning state and $0CAD would still search. Blanking the stored ECU identity: same reason, plus the unknown
checksum at $017A.

### 2.10 Cluster open questions

* Where the 5-baud $01 bit-bang and the ~10.4 s retry live (internal ROM or bank 2/3) and what gates them. P1-P3.
* The patch loader: slot count, meaning of header `F4` / `00 AE` and trailer `00 3F`, and whether it checks the table.
* The checksum algorithms of $017A-$017B and $03CC-$03CD (the EEPROM driver is in bank 2).
* EEPROM sources of $1589, $158C-$1590 and $159A-$159D.
* Meaning of $4E bit 0 and $07B4 bit 7 / $07F3 bit 3, and why the level-4 read refused only 5 of the 11 ranges in the
  $8C70 table.

---

## 3. Comfort module 1C0959799B

"6G Komfortgerät HLO 0003", coding 00259, WSC 01266. Source analysis: `tests\ccm_map.md`.

### 3.1 CPU identification (H)

* Door and CCM code disassembles cleanly as CPU08 (HC08) and uses HC08-only opcodes (`9E xx` SP-relative, LDHX,
  CPHX, MOV, PSHH/PULH, AIS, AIX, CBEQA, DBNZA).
* $FE20 in both the CCM and FS windows is the standard HC08 **monitor ROM** (security-byte compare, PTA0 bit-bang):

  ```
  FE20: 45 FF F6     LDHX #$FFF6     ; security bytes = vectors $FFF6-$FFFD
  FE23: BF 50        STX $50
  FE25: 51 FE 0B     CBEQX #$FE,$FE33
  FE28: CD FE B2     JSR $FEB2       ; receive a byte on PTA0
  FE2B: 71 04        CBEQ ,X+,$FE31  ; compare with the next security byte
  FE2D: 3F 50        CLR $50         ; mismatch -> flash stays locked
  ```

* Page-0 samples match the AZ60 map exactly (msCAN at $0500 with CMCR0 = $10, EEPROM-2 $0600-$07FF blank,
  EEPROM-1 $0800-$09FF = diag $1000-$11FF, RAM-2 at $0A00, FLASH-2 from $0E00).
* CONFIG-2 $FE09 = $41 (AZxx = 1, msCAN enabled, AT60A = 0): **non-"A" MC68HC908AZ60** (M for non-A). EE1DIVL = $70
  (3.2 MHz x 35 us).

### 3.2 Memory map (AZ60) and what reaches it

| CPU | Contents | Reached through title 19 |
|---|---|---|
| $0000-$004F | I/O | $9000-$904F, page 0 |
| $0050-$044F | RAM-1 (1 KB) | $9050-$944F, page 0 (samples only) |
| $0500-$057F | msCAN08 | $9500, page 0 |
| $0600-$07FF | EEPROM-2 (512 B), blank in 2 samples | $9600-$97FF, page 0 |
| $0800-$09FF | EEPROM-1 (512 B) | **$1000-$11FF** (any time), $9800-$99FF page 0 |
| $0A00-$0DFF | RAM-2 (1 KB) | $9A00-$9DFF, page 0 |
| $0E00-$7FFF | FLASH-2, application from $4000 | $9E00-$9FFF page 0 only (0x83 fill) |
| $8000-$FDFF | FLASH-1 (application up to $EFFF) | page F shows $F000-$FDFF: 0x83 fill + trailer |
| $FE00-$FE1F | SIM, flash/EEPROM control, CONFIG | $9E00-$9E1F, page F |
| $FE20-$FF1F | monitor ROM | $9E20-$9F1F, page F |
| $FFCC-$FFFF | vectors and security bytes | $9FCC-$9FFF, page F |

### 3.3 Title-19 address decoding (H)

Request `19 count hi lo` after login 19283; count 1 or 8 works, $10 is refused; $0000 always returns one byte `00`.
The 16-bit address is `[P:1][module:3][offset:12]`:

| Module | Unit | P=0 (EEPROM) | P=1 (CPU page) | Who refuses out-of-range |
|---|---|---|---|---|
| 0 | - | $0000 = one byte `00`, rest refused | $8xxx refused | CCM, ~110 ms |
| 1 | CCM | $1000-$11FF | $9000-$9FFF (all 4 KB) | CCM |
| 2 | FS driver door | $2000-$21FF (beyond: unimplemented, reads $95, never refused) | $A000-$AFFF (all) | FS (KLO 0202) refuses nothing |
| 3 | BF passenger | $3000-$31FF | $B000-$B5FF | BF door, 150-190 ms |
| 4 | HL rear left | $4000-$41FF | $C000-$C5FF | HL door |
| 5 | HR rear right | $5000-$51FF | $D000-$D5FF, $D800-$D9FF | HR door |
| 6, 7 | - | refused | refused | CCM |

The module number equals the "position" byte in each door's own EEPROM (FS $82, BF $83, HL $04, HR $05; bit 7 =
front). Door-side refusals take 150-190 ms against 110 ms for the CCM, so the request goes over CAN and the door
answers. Why HR accepts $D800-$D9FF while BF/HL refuse $B800/$C800 (same KLO 0002 code) is open; their EEPROMs
differ, so a range or flag in the door EEPROM may decide it (M). Unimplemented locations return a per-module filler
($CE in the CCM, $95 in FS), probably an opcode byte of the read loop (M); $83 (SWI) is the linker fill of unused flash
in both firmwares (H).

### 3.4 EEPROM-1 (diag $1000-$11FF = CPU $0800-$09FF)

Two reads (13:57, 14:04); only $1019 and $101B changed (0D -> 28). No checksum; integrity is by triple storage, so
**any manual change must write all three copies** (H).

| Diag | Contents | Conf. |
|---|---|---|
| $100E-$103F | sparse bytes (values 0x28, 0x27, 0x25, 0x08...): fault-memory unlearn counters, or a triple at $1019-$101B | M / L |
| $1040-$1042 | `00 00 DE`: perhaps the WSC of the last login | L |
| $1043-$1044, $1048-$104B | "6G", "0003" (ID text parts) | H |
| $104C-$104F | coding word x2: $0206 >> 1 = 00259 | H |
| $1050 | $5A "initialised" marker | M |
| $1053-$107F | **three 24-bit counters, each in a 5-slot ring** (wear-levelled): most likely the rolling-code counters of the 3 remote transmitters (values not given here) | H (ring) / M (meaning) |
| $1090-$1093 | coding 00259 + WSC 01266 (ID tail) | H |
| $1094-$1096 | "B  " part-number suffix | H |
| $10A0-$10AF | **3 x 32-bit remote-transmitter IDs** + one blank slot (values not given here) | M |
| $10B0-$10BC | `5A`x3 valid marker, `FE FC FE`, `04`, `40`x3, `80` | M / L |
| $10C3-$10C8 | "060903" = date shown in group 80 "HLO-KSG 06.09.03" | H |
| $10F9-$10FF | 32-bit value + `A1`x3 option | L / M |
| **$1100-$1117** | **8 comfort option bytes, each x3**: 65, 8C, 10, 48, BC, 50, 04, 40 | H (structure) |
| $118D-$118F, $1196-$1198 | `33`x3, `81`x3 | M |

Known option bits (from a TDIClub post for HLO 0004, same layout; checked against this car's values):

| Triple | This car | Known bit | State |
|---|---|---|---|
| $1103-$1105 | 8C | bit 7 = disarm alarm with key in ignition | on (stock) |
| **$1109-$110B** | **48** | **bit 3 = 1 blocks comfort open/close from the remote** | remote window open/close **off**. The public change is 48 -> 40 in all three copies |
| $110C-$110E | BC | bits 2-3 = disarm alarm with the key in the door lock | on |

The 48 -> 40 change is documented here as a known option bit, not as a recommendation; it has not been written.
Where adaptation channels 5-10 are stored is not known; a reversible way to find out is to change one channel by
adaptation and diff a new $1000-$11FF read (owner's call).

### 3.5 Page 0 / page F and the CCM fragments

The CPU windows showed **page 0** ($x000-$xFFF = CPU $0000-$0FFF) at 13:57-14:00 and **page F** (CPU $F000-$FFFF) from
14:17 on; every dump of $9000-$D9FF is page F. Only titles 2B, 19, 09 and 06 were sent in between, so the switch is a
CCM state we do not control yet. What changed in that period: the fault bytes $1019/$101B were rewritten; SRSR
($FE01) = $C0 shows only power-on + pin reset.

What page F shows for the CCM (H):

* $F000-$FDF6: 0x83 fill. The application ends below $F000.
* $FDF7-$FDFF: trailer `02 09 13 01 01 73 58 81 01` (date 02-09-13? version 01 01? checksum $7358? L).
* $FE00-$FE1F: SBSR $10, SRSR $C0, CONFIG-2 $41, EE1DIVL $70, EE1NVR = EE1ACR = $10, filler $CE.
* $FE20-$FEFF: monitor ROM.
* Vectors (AZ60 table; unused ones point to the reset address $4000):

| Vector | Target | Vector | Target |
|---|---|---|---|
| $FFCC/$FFCE TIMA ch5/4 | $8383 (fill, unused) | $FFE4 SPI receive | $4325 |
| $FFD0 ADC | $4000 | $FFE8/$FFEA TIMB ch1/ch0 | $76A9 / $769F |
| $FFD2 keyboard | $7689 | $FFEE TIMA ch3 | $76B7 |
| $FFD4/$FFD6 SCI TX/RX (K-line) | $7341 / $7345 | $FFF2/$FFF4 TIMA ch1/ch0 | $7C99 / $7A77 |
| $FFD8 SCI error | $4000 | $FFF6 PIT | $764B |
| $FFDA/$FFDC/$FFDE/$FFE0 CAN TX/RX/error/wake | $AF0A / $AEF4 / $AF8B / $AF7F | $FFFA IRQ | $792E |
| $FFE2, $FFE6, $FFEC, $FFF0, $FFF8, $FFFC | $4000 | **$FFFE reset** | **$4000** |

**CCM MON08 security bytes $FFF6-$FFFD: `76 4B 40 00 79 2E 40 00`** (valid for this software build only).

What is **not** in any window: the KW1281 stack, the title-19 decoder, the login check, the EEPROM write routine, the CAN
gateway, alarm, locking and window logic, i.e. all of $4000-$EFFF. FL1BPR/FL2BPR ($FF80/$FF81) read $83; read
linearly that would block-protect $C180-$FFFF, but they are more likely just fill (L).

**Bench route (not tested).** MON08 on a spare CCM: IRQ at V_TST (~7.5-8 V), PTA0 one-wire serial, external clock on
OSC1 (e.g. 4.9152 MHz for 9600 Bd), mode pins as in the AZ60 datasheet, then the 8 bytes above. A wrong attempt does
not erase anything; the flash just stays locked until a power cycle. Never use a programmer's "unsecure"/mass-erase
function. A spare with other software has other vectors.

### 3.6 CCM open questions

1. What selects page 0 or page F? Is the byte at $0000 the page register? Read-only tests: 1 byte at $9E20 (page F
   -> $45, page 0 -> $83) and at $9900 (page 0 -> $65); repeat after an ignition cycle, after bus sleep and after a
   battery reconnect. If any other page (4-E) can be reached, the CCM application and the door flash could be read
   over the K-line 4 KB at a time.
2. Why HR allows CPU offsets $800-$9FF and BF/HL do not.
3. The meaning of the remaining bits of $1100-$1117 and where adaptation channels 5-10 live.
4. Confirm the counter rings (press a remote button, re-read $1053-$107F) and $1040-$1042 (log in with another WSC).

---

## 4. Door units

| Position | Part | ID string (also in its EEPROM $1B5) | Module | Build |
|---|---|---|---|---|
| FS driver (J386) | 1C2959802A | 6G Türsteuer.FS KLO 0202 | 2 | KLO 0202, startup $F552 |
| BF passenger (J387) | 1C2959801A | 1X Türsteuer.BF KLO 0002 | 3 | KLO 0002, startup $F525 |
| HL rear left (J388) | 1C0959811A | 1X Türsteuer.HL KLO 0002 | 4 | KLO 0002 |
| HR rear right (J389) | 1C0959812A | 1X Türsteuer.HR KLO 0002 | 5 | KLO 0002 |

Source analysis: `tests\door_modules_research.md`. Hardware photos and the spare units: see doc 01.

### 4.1 CPU and what the windows show

* MCU: HC08 AZ family with msCAN08; no EEPROM-2, RAM-2 or FLASH-2 (page-0 samples read the $95 filler there), all
  vectors and the startup at or above $8000, FS CONFIG-2 = $09 (AT60A = 1): **MC68HC908AZ32A** most likely (M; an
  AZ60A is not excluded). The spares carry a VW-marked Motorola QFP-64 with mask set 0J66D (doc 01).
* The doors' EEPROM divider NVR ($FE10/$FE11) was never programmed; the firmware sets EE1DIV = $8C (140 = 4 MHz x
  35 us) at run time (H), which matches the 4.0 MHz crystal seen on the rear spare.
* **BF, HL and HR are byte-identical** in $F000-$F5FF (one KLO 0002 build). **FS is a different build**: 1444 of the
  1536 comparable bytes differ (H).
* Window contents (FS, CPU $F000-$FFFF): window/door state machine (state in RAM $02D9-$02DC, flag bits in $E6-$E9),
  Hiware/Metrowerks HC08 C runtime, startup, const tables (timings 5/10/50/100/30000/250/500, bit masks, function
  pointer tables), 0x83 fill from $F81C, registers, monitor ROM, vectors. In KLO 0002 the same structure sits with the
  RAM variables moved by +3/+4.

**Startup and C-runtime markers (H).** Both builds use the same startup, differing only in the RAM addresses:

```
FS (KLO 0202)                         BF/HL/HR (KLO 0002)
F552: 45 02 E4  LDHX #$02E4           F525: 45 02 E7  LDHX #$02E7
F555: 20 03     BRA  $F55A            F528: 20 03     BRA  $F52D
F557: 7F        CLR  ,X               F52A: 7F        CLR  ,X
F558: AF 01     AIX  #1               F52B: AF 01     AIX  #1
F55A: 65 02 E4  CPHX #$02E4           F52D: 65 02 E7  CPHX #$02E7
F55D: 26 F8     BNE  $F557            F530: 26 F8     BNE  $F52A
F55F: 45 03 4F  LDHX #$034F           F532: 45 03 4F  LDHX #$034F
F562: 94        TXS                   F535: 94        TXS
F563: CD 80 00  JSR  $8000   ; main    F536: CD 80 00  JSR  $8000
F566: 20 FE     BRA  *                F539: 20 FE     BRA  *
```

The zero-init loop runs from $02E4 to $02E4 (resp. $02E7), so in these builds it clears nothing (the start and end
bounds are equal). TXS sets SP = HX - 1 = **$034E**, so the stack grows down from $034E, below the top of the 1 KB RAM
($0050-$044F); what uses $034F-$044F is not known. `main` is at $8000, the start of flash. The FS reset vector ($FFFE)
points to $F552 (H).

The Hiware switch helper at FS $F3F0 (called with the jump table inline after the JSR):

```
F3F0: 95        TSX              ; HX -> return address on the stack
F3F1: 48        LSLA             ; index * 2
F3F2: 24 01     BCC  $F3F5
F3F4: 7C        INC  ,X
F3F5: EB 01     ADD  $01,X       ; table = return address + 2*index
...
F3FD: F6        LDA  ,X          ; fetch target
F3FE: EE 01     LDX  $01,X
F400: 87        PSHA
F401: 8A        PULH
F402: FC        JMP  ,X
```

The 32-bit library routines work on a "long accumulator" in zero page $F6-$FA (FS) / $F3-$F7 (KLO 0002), as is
usual for Hiware's HC08 runtime (M for the exact compiler).

**FS vectors (H):** keyboard $8479, CAN TX/RX/error/wake $9DA3/$9D8D/$9E24/$9E18, SPI receive $83FF, TIMA overflow
$C2CB, TIMA ch3 $847E, TIMA ch2/1/0 $C2D6, PIT $83EF, SWI $8501, **reset $F552**; unused vectors = $0000. No SCI
vectors: the doors have no K-line and are diagnosed only through the CCM. The CAN RX handler ($9D8D) and the
diagnostic service behind the gateway are below the readable window.

### 4.2 EEPROM (512 B on chip, door CPU $0800-$09FF)

| Offset | Contents | Conf. |
|---|---|---|
| $000-$011 | production/traceability records (FS and HL have an extra one at $000-$008) | L |
| $01B-$01E | "id" + $0A (front) / $00 (rear) | L |
| **$01F-$0A5** | **45-byte parameter block x3** (copies at $01F, $04C, $079; all equal in every door) | H |
| $0A6-$113 | per-type tables and curves: rears identical, FS and BF differ in 17 bytes | M |
| $123-$13B | counters / event records | L |
| $13C-$13F | patch header (not a plain sum of the patch) | L |
| **$140-$171** | **HC08 code run from EEPROM (CPU $0940)** | H |
| $190-$1A3 | variable data (learned values or counters); blank on HL | L |
| **$1B5-$1DC** | ID string (the CCM's "further ID" pages come from here) + 4 bytes | H |
| $1DD-$1FC | sparse bytes, fault memory? | L |
| $1FD-$1FF | 3 bytes, $1FE = $16 front / $15 rear; not a plain 8/16-bit sum or XOR of any range (checked) | L |

**45-byte parameter block** (offset inside the block):

| +off | FS | BF | HL | HR | Reading | Conf. |
|---|---|---|---|---|---|---|
| +00 | 9B | 9B | 00 | 00 | front/rear flags | M / L |
| +01 | 1F | 9F | 19 | 19 | equipment bits (bit 7 only on BF) | L |
| +02 | FA | FA | 7A | 7A | bit 7 = front | M |
| **+04** | **82** | **83** | **04** | **05** | **position = title-19 module number, bit 7 = front** | H |
| +05 | 4E | 1B | 1B | 1B | driver-only value | L |
| +09..+0D | C8 50 50 96 64 | same | FF.. | FF.. | front-only parameters (mirror or lock timings?) | M / L |
| +0E..+15 | 4B 4C 40 49 E8 19 32 0F | same | same | same | common timings/thresholds | L |
| **+16** | 00 | 05 | 0A | 0F | (module - 2) x 5: a per-door stagger (CAN transmit slot?) | M |
| +17..+2C | common values | | | | | L |

**Type tables ($0A6-$113).** $0A7-$0AA front `09 09 AE 09`, rear `0A 0A 8A 0A` (travel lengths in Hall counts? L).
Curve A $0F0-$0FD (14 entries: FS 13 flat, BF 10 flat, rear 25 then 12) and curve B $0FE-$111 (20 entries: high
start, flat middle, end value) have the shape of an anti-pinch threshold profile along the window travel; the driver
door is set less sensitive than the passenger door (M for "threshold table", L for which curve is which).

**EEPROM code patches at CPU $0940 (H).** FS (KLO 0202), only an EEPROM-timebase fix:

```
0940: 81           RTS               ; hook stub
0941: C6 FE 1B     LDA $FE1B         ; EE1DIVL
0944: 4C           INCA
0945: 26 05        BNE $094C         ; not $FF -> leave it
0947: A6 8C        LDA #$8C
0949: C7 FE 1B     STA $FE1B         ; EE1DIV = 140
094C: C6 FE 1A     LDA $FE1A         ; EE1DIVH
094F: 27 04        BEQ $0955
0951: 4F           CLRA
0952: C7 FE 1A     STA $FE1A
0955: 81           RTS               ; then RTS stubs to $0971
```

BF (KLO 0002), two RAM patches guarded by the magic $A5 in RAM $02E8:

```
0940: A6 A5        LDA #$A5
0942: C7 02 E8     STA $02E8         ; arm
0945: 6E 13 20     MOV #$13,$20      ; $0020 = TIMA status/control on the AZ map (M):
0948: 6E 03 20     MOV #$03,$20      ;   counter reset, then prescaler 3
094B: 81           RTS
094C: C6 02 E8     LDA $02E8
094F: A1 A5        CMP #$A5
0951: 26 18        BNE $096B
0953: C6 01 8F     LDA $018F
0956: A4 10        AND #$10          ; bit 4 -> A = $FF+2 = 1, else 0+2 = 2
...
095F: CB 01 83     ADD $0183
0962: A1 03        CMP #$03
0964: 23 02        BLS $0968
0966: A6 03        LDA #$03          ; clamp to 3
0968: C7 01 0F     STA $010F         ; $010F = min(3, $0183 + 1 or 2)
```

HL/HR carry a variant (magic $A5/$F0, $010F = min(3, $0183 + 1)). FS has no such RAM patch; the fix is probably built into
its newer flash (M).

### 4.3 Security bytes and routes to the full door firmware

| Build | MON08 security bytes $FFF6-$FFFD | Status |
|---|---|---|
| KLO 0202 (FS) | `83 EF 00 00 00 00 85 01` | read through the CCM window (H) |
| KLO 0002 (BF/HL/HR) | unknown | their window ends at $F5FF; page-F offsets $F00-$FFF are refused |

Routes to the rest of the door flash ($8000-$EFFF), none tried yet:

1. **CCM page select**: if the CCM's page state can be moved off F (section 3.6), the same title-19 reads give the
   door flash 4 KB at a time over the K-line.
2. **Direct CAN**: capture the CCM -> door read request on the comfort CAN (100 kbit/s, fault-tolerant; the spares
   use a TLE6261 SBC) and replay it from an ESP32 + TJA1055 node to a spare on the bench. It reaches what the door's
   own handler allows, so it helps only if the door, rather than the CCM, sets the page. Never replay a write.
3. **MON08 on the bench**: for a KLO 0202 spare with the bytes above. For KLO 0002 the bytes must be found first.
   A wrong attempt costs a power cycle; never use "unsecure"/mass erase. The TLE6261 watchdog must be kept from
   resetting the MCU in monitor mode.

Door EEPROM writes through the gateway are not proposed: three copies, an unknown role of $1FD-$1FF, and unknown
door behaviour on a bad block.

---

## 5. Tools and method

All work files are kept in the project under `tools\re\` (`cluster_re`, `immo`, `ccm_re`, `door_re`).
`cluster_re\rdis.py` expects `fixed.bin` and `bank1.bin` beside it (copies of the dumps, included); the EEPROM
copy is not duplicated there - use `tests\dumps\..._133210\VDO_EEPROM_000000-0007FF.bin`. Datasheet text
extracts used during the work are not included (copyright); the AZ60 data sheet and AN1827 are public.

| Tool / file | What it does |
|---|---|
| `cluster_re\rdis.py` | Recursive-descent 65C02 disassembler for the cluster. Loads `fixed.bin` ($4000-$7FFF) and `bank1.bin` (ABR 1 at $8000-$FFFF), follows JSR/JMP/branches and `JMP (abs,X)` tables, tracks bank switches (`STA $1F0F` before a JSR marks the target's bank). Writes `rd.asm` (listing with `; from` cross-references), `xref.txt` (data references) and `ext_calls.txt` (calls into banks 2/3/4 and the internal ROM, e.g. `2 $B720 <- $69C0`, `lo $35FD <- $704D`). Run with no arguments in its folder |
| `cluster_re\dis65c02.py` | Linear 65C02 disassembler: `python dis65c02.py <file> <base> <start> <end>` (hex; base = CPU address of file offset 0). The EEPROM patch: base $0987, range $0E83-$0FE2. `fixed_lin.asm` and `bank1_lin.asm` are its full linear listings |
| `immo\cks.py`, `cks2.py`, `cks3.py`, `crc.py`, `crc2.py` | Checksum searches for $017A/$03CC (sums, XOR, CRC-16 variants over every range) |
| `ccm_re\hc08dis.py` | CPU08 (HC08) disassembler: `python hc08dis.py <file> <offset> <length> <load address>` |
| `ccm_re\fs_F000.asm`, `bf_F000.asm`, `mon_rom.asm` | Listings of the FS and KLO 0002 windows and the monitor ROM |
| `ccm_re\parse_logs.py`, `latency.py` | Every title-19 request/answer from the logs with times; answer-time statistics per module (the 110 vs 150-190 ms split) |
| `ccm_re\ccm_eeprom.py`, `doors.py`, `door_re\load.py`, `door_re\cks.py` | CCM EEPROM decode; door EEPROM comparison and checksum search |
| kw1281test (github.com/gmenounos/kw1281test, MIT) | Reference for the VDO custom commands, unlock codes and seed/key |

**Mapping a cluster address to a dump file.**

| You want | File | Offset in file |
|---|---|---|
| fixed ROM CPU $4000-$7FFF | `tests\dumps\cluster_flash_004000-007FFF.bin` | CPU - $4000 |
| bank b CPU $8000-$FFFF | `VDO_MEM_0b8000-0bFFFF.bin` (b = 1 now: `..._180326`) | CPU - $8000 |
| physical ROM P (patch table) | bank b = P div $8000 for P >= $8000 | CPU = $8000 + (P mod $8000) |
| EEPROM address A | `..._133210\VDO_EEPROM_000000-0007FF.bin` | A |
| EEPROM patch RAM R ($0E83-$0FE2) | same EEPROM file | R - $0987 |

**Mapping a CCM title-19 address.** Diag `D`: module = `(D >> 12) & 7`, offset = `D & $FFF`. P=0: EEPROM byte
`offset` (CPU $0800 + offset). P=1: CPU `page*$1000 + offset` of that module, where page was F for all dumps
(so $9E20 = CCM $FE20, $AFFE = FS $FFFE). In `SEEPROM_9000-B5FF.bin`, CCM = file $0000-$0FFF, FS = $1000-$1FFF,
BF = $2000-$25FF.

**How to reproduce the main results.** (1) `python rdis.py` in `cluster_re` rebuilds `rd.asm`; search for `L77A0`,
`L5F41`, `LFB77`, `LF952`, `L75B1`, `L95DF`. (2) Decode the $8C70 and $8CA7 tables from the bank-1 file at offsets
$0C70 and $0CA7 in 5-byte steps. (3) XOR EEPROM $04FC-$065B: result $16 = header byte $04F7. (4)
`python hc08dis.py <SEEPROM_9000-B5FF.bin> 0x1552 0x20 0xF552` gives the FS startup.

---

## 6. Open questions and next steps

**Pending tonight (in order of value, all read-only except where marked):**

1. **Banks 2-4 of the cluster** (P2). Bank 2 is being read now (`20261211\182142_vdo_17_mem_28000_2FFFF.*`). Once
   it is in, extend `rdis.py` with bank 2 and look for: the 5-baud sender (a bit-bang of $1FC4/$1FD0 or the UART pin
   routing $1FB8/$1FBE with ~200 ms timing and the value $01), the ~10.4 s retry timer, the patch loader (reads of EEPROM words
   $027B/$032E via $DED1, writes to the patch hardware), the EEPROM sources of $1589 and $159A-$159D, the
   checksum code for $017A/$03CC, and the $CF1B/$DF57 checks (which explain the level-4 refusals). Bank 3 $EFA7 is the
   first loader candidate.
2. **Immobiliser RAM capture** (P1): log the RAM bytes listed in 2.9 across two wake-ups.
3. **CCM page-select test** (section 3.6, reads only): find out what moves page 0/F, and whether $0000 is the page
   register.
4. Only after 1-2, and only if the owner decides: P3 (RAM gate test), then P4.

**Longer-term**

* CCM full image by MON08 on a spare (settles the page question, the option bits and the adaptation-channel table).
* KLO 0002 door security bytes; a full door image (KLO 0202 spare by MON08).
* Capture the CCM <-> door read frames on the comfort CAN.
* Re-read the cluster EEPROM ranges that were read only once ($0056-$005B, $0070-$0139, $017A/B, $03CC/D) and compare
  with the master image before any write is considered.

---

## 7. Where the sources disagree

| Topic | Source A | Source B / the code | Resolution here |
|---|---|---|---|
| Patch table address format | `immo_eeprom_analysis.md`: `[bank][hi][lo]`, hook 2 in "bank 1 $4659" | `cluster_map.md`: 17-bit physical address; `01 4659` = physical $14659 = bank 2 CPU $C659 | cluster_map is right: bank 1 is physical $08000-$0FFFF, and hook 2 returns to $C811/$C930, which are bank-window addresses |
| $8C70 table and the level-4 refusals | `cluster_map.md`: trailing flag byte, last entry ($04F6-$07FF) has flag 01 and is inert; table "matches the level-4 refusals" | The scan loop $95DF/$95FD reads `[high][start LE][end LE]` from $8C70 to $8CA6: all eleven leading bytes are 00, and the `01` is the first byte of the next table at $8CA7. The level-4 dump refused only 5 of the 11 ranges | Open: how the table is applied per level is not explained by the table alone (section 2.5) |
| $158F bit 7 | `cluster_map.md`: "ECU learning armed" when set | $761D/$763B store a new identity only when bit 7 is **clear** | The code is followed here: set = learning blocked (M) |
| $159A-$159D | `cluster_map.md`: "two 16-bit words compared with the answer" | $7601: two copies of one 16-bit identity | Two copies (M) |
| Software version in kw1281test | `immo_off_research.md`: "3B0920929A V04 is not in the table", EEPROM layout unknown, VIN at $0026 | kw1281test lists `VWK503MH 09.00` (1J0920927 V02) with an unlock code, accepted at the first try; $0026 was the pre-unlock logical view ($8C0A map); the physical VIN is at $0110 | The early note is superseded |
| Seed/key | `immo_off_research.md`: VDS-USB has no seed/key | The 13:16 and later sessions went from level 4 to 7 by seed/key (`RESULTS_20261211.md`) | Superseded |
| Banks above 4 | `cluster_map.md`: banks 5-15 open-bus ($00/$80/$C0) | `RESULTS_20261211.md`: banks 5-6 zeros, 7+ empty | Both say "no code"; the exact fill differs by description only |
| Patch sweep RAM | `immo_eeprom_analysis.md`: needle targets $0270-$0275 | `cluster_map.md`: $026E-$0275 | Minor; the later, code-based figure is used |
| Door startup | `ccm_map.md`: "clear .bss $02E4.."; door research: SP = $034E | The loop bounds are equal (clears nothing); `LDHX #$034F / TXS` gives SP = $034E | Both consistent once TXS (SP = HX - 1) is taken into account |

---

## 8. Sources

* This car's dumps under `tests\dumps\` and the logs in `tests\20261211\` (read methods: doc 01).
* Analysis notes: `tests\cluster_map.md`, `tests\immo_eeprom_analysis.md`, `tests\immo_off_research.md`,
  `tests\ccm_map.md`, `tests\door_modules_research.md`, `tests\RESULTS_20261211.md`.
* kw1281test, G. Menounos, MIT licence: <https://github.com/gmenounos/kw1281test> (`Cluster/VdoCluster.cs`,
  `Cluster/VdoKeyFinder.cs`, `Cluster/AudiA4B5VdoClusterWithoutImmo.cs`): VDO custom commands, unlock codes,
  seed/key.
* Freescale MC68HC908AZ60A data sheet (memory map, registers, vectors, monitor mode):
  <https://www.nxp.com/docs/en/data-sheet/MC68HC908AZ60A.pdf>; AN1827 (flash map):
  <https://www.nxp.jp/docs/en/application-note/AN1827.pdf>.
* Ross-Tech Immo III measuring blocks 022-024: <https://www.ross-tech.com/vag-com/cars/Immo3-measuring-blocks.html>.
* SSP 193 (comfort system) and SSP 269 (CAN bus II), as cited in `door_modules_research.md`.
* TDIClub HLO 0004 comfort option bits, as cited in `ccm_map.md`.

---

See also: [03_cluster_immo_hardware_fix.md](03_cluster_immo_hardware_fix.md) - the hardware route (strap pin) to switch the cluster immobiliser off, with a bench test plan.
