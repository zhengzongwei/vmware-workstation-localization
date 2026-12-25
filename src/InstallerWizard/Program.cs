using System;
using System.Windows.Forms;

namespace VmwareLocalization.Installer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string autoAction = null;
            bool exitAfter = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--auto" && i + 1 < args.Length)
                    {
                        string requested = args[i + 1];
                        if (requested == "install" || requested == "dry-run") autoAction = requested;
                        i++;
                    }
                    else if (args[i] == "--exit-after")
                    {
                        exitAfter = true;
                    }
                }
            }

            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show(
                    "安装向导遇到未处理的错误：\r\n" + e.Exception.Message,
                    "VMware Workstation 26H2 简体中文补丁",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            };

            Application.Run(new WizardForm(autoAction, exitAfter));
        }
    }
}
