// Address words and function menu (VDS-PRO / VAG 1551 numbering).
namespace VdsUsb
{
    static class Tables
    {
        public static readonly string[] Addresses = new string[]
        {
            "00 - Automatic test (all systems)",
            "01 - Motor electronics",
            "02 - Gearbox electronics",
            "03 - Brake electronics",
            "08 - Air-conditioning/heater electronics",
            "09 - Electronic switchboard",
            "12 - Clutch electronics",
            "14 - Suspension electronics",
            "15 - Airbag",
            "16 - Steering wheel electronics",
            "17 - Dashboard",
            "18 - Auxiliary heating",
            "22 - All-wheel-drive electronics",
            "24 - Wheel-spin control",
            "25 - Immobilizer",
            "26 - Electric sunroof",
            "34 - Level control",
            "35 - Central locking",
            "36 - Seat adjustment - driver's side",
            "37 - Navigation",
            "41 - Diesel-pump electronics",
            "45 - Interior monitoring",
            "46 - Central comfort-system module",
            "47 - Sound system",
            "55 - Headlight range control",
            "56 - Radio control unit",
            "65 - Tire pressure monitoring",
            "66 - Seat/mirror adjustment",
            "75 - Emergency call unit",
            "76 - Parking aid",
        };

        // Function numbers are VDS-PRO's (and VAG 1551/1552's). 30/31 and 40-42 are new in VDS-USB.
        public static readonly string[] Functions = new string[]
        {
            "01 - Check control unit number",
            "02 - Check stored error messages",
            "03 - Actuator diagnosis",
            "04 - Basic settings",
            "05 - Delete stored error messages",
            "06 - Close connection",
            "07 - Encode control unit",
            "08 - Read measured values",
            "09 - Read individual values",
            "10 - Adaption",
            "11 - Login procedure",
            "20 - RAM read",
            "21 - ROM read",
            "22 - EEPROM read",
            "23 - EEPROM write",
            "24 - User-defined application",
            "25 - RAM cyclic read",
            "26 - EEPROM (serial) read",
            "27 - EEPROM (serial) write",
            "30 - Dump memory to .bin (ROM/EEPROM/RAM)",
            "31 - Full module dump (everything to a folder)",
            "40 - Cluster patches (sweep, clock, welcome, keys)",
            "41 - Cluster key learning (no engine ECU)",
            "42 - Comfort and door settings (46)",
            "99 - Raw block (any title + data)",
        };
    }
}
