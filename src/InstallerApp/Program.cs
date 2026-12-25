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
            if (args != null && args.Length >= 2 && args[0] == "--auto")
            {
                if (args[1] == "install" || args[1] == "uninstall" || args[1] == "dry-run")
                {
                    autoAction = args[1];
                }
            }
            bool exitAfter = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--exit-after") exitAfter = true;
                }
            }

            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show(
                    "程序遇到未处理的错误：\r\n" + e.Exception.Message,
                    "VMware Workstation 中文语言包",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            };

            Application.Run(new MainForm(autoAction, exitAfter));
        }
    }
}
