using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("VDS-USB")]
[assembly: AssemblyDescription("KW1281 diagnostics for USB K-line cables (VDS-PRO rewrite)")]
[assembly: AssemblyProduct("VDS-USB")]
[assembly: AssemblyCompany("Forbes Automotive")]
[assembly: AssemblyVersion("1.0.2.0")]
[assembly: AssemblyFileVersion("1.0.2.0")]

namespace VdsUsb
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Timing.Start();
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            finally { Timing.Stop(); }
        }
    }
}
