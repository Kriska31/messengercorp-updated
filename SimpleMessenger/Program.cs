using System;
using System.Windows.Forms;

namespace SimpleMessenger
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                DatabaseHelper.InitializeDatabase();

                for (;;)
                {
                    using (var login = new LoginForm())
                    {
                        if (login.ShowDialog() != DialogResult.OK || login.AuthenticatedUser == null)
                            return;
                        var main = new Form1(login.AuthenticatedUser);
                        Application.Run(main);
                        if (!main.LogoutRequested)
                            return;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка: {ex.Message}\n\n{ex.StackTrace}");
            }
        }
    }
}