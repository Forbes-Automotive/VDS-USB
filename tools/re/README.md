# Reverse-Engineering Scripts

These are the scripts used to take VDS-PRO's `VDC_E.EXE` (16-bit DOS, Borland C++) apart and to check the C# port
against it. **The EXE itself is not in this repo.** Point the scripts at your own copy:

```powershell
$env:VDC_EXE = "D:\path\to\VDC_E.EXE"
```

| Script | What It Does | Needs |
|---|---|---|
| `disasm_all.py` | Parses the MZ header and relocations, finds every code segment, disassembles them all into `ins.pkl` and lists every `in`/`out` instruction (that's how the direct UART/PIC/timer access was found) | `capstone` |
| `dis.py` | Prints one range: `python dis.py 12c1 0 200` (segment, from, to; hex) | `ins.pkl` |
| `formula_table.txt` | The 256-entry measured-value dispatch table at `DS:100C`: type → routine in segment `134a` | |
| `emu.py` | Loads and relocates the EXE into a 16-bit x86 emulator, so a single formula routine can be called with any (a, b) | `unicorn` |
| `gen2.py` | Runs every formula routine for all 65,536 (a, b) pairs and saves the real output text as `gt.pkl` (about 90 MB, a few minutes on 6 cores) | `emu.py` |
| `verify.py` | Turns `src/MeasuredValueFormulas.cs` into Python and compares it with `gt.pkl`: `python verify.py ..\..\src\MeasuredValueFormulas.cs` | `gt.pkl` |
| `test8d.py` | The same check for the type 0x8D text routine, on random blocks | `emu.py` |

```powershell
python -m pip install capstone unicorn
```
