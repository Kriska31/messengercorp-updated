using System;
using System.Drawing;
using System.Windows.Forms;

namespace SimpleMessenger
{
    public class LoginForm : Form
    {
        private readonly TextBox txtUsername;
        private readonly TextBox txtPassword;
        public User AuthenticatedUser { get; private set; }

        public LoginForm()
        {
            Text = "🔐 Авторизация";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Size = new Size(380, 230);

            var lblUser = new Label { Text = "👤 Логин:", Left = 20, Top = 24, Width = 100 };
            txtUsername = new TextBox { Left = 120, Top = 20, Width = 220 };

            var lblPassword = new Label { Text = "🔑 Пароль:", Left = 20, Top = 64, Width = 100 };
            txtPassword = new TextBox { Left = 120, Top = 60, Width = 220, UseSystemPasswordChar = true };

            var btnLogin = new Button { Text = "✅ Войти", Left = 120, Top = 120, Width = 90 };
            var btnRegister = new Button { Text = "📝 Регистрация", Left = 220, Top = 120, Width = 120 };
            var btnCancel = new Button { Text = "✖ Отмена", Left = 120, Top = 155, Width = 220 };

            btnLogin.Click += BtnLogin_Click;
            btnRegister.Click += BtnRegister_Click;
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            Controls.Add(lblUser);
            Controls.Add(txtUsername);
            Controls.Add(lblPassword);
            Controls.Add(txtPassword);
            Controls.Add(btnLogin);
            Controls.Add(btnRegister);
            Controls.Add(btnCancel);

            AcceptButton = btnLogin;
            CancelButton = btnCancel;
        }

        private void BtnLogin_Click(object sender, EventArgs e)
        {
            User user;
            string error;
            if (!DatabaseHelper.ValidateUser(txtUsername.Text, txtPassword.Text, out user, out error))
            {
                MessageBox.Show($"Вход не выполнен: {error}");
                return;
            }

            AuthenticatedUser = user;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void BtnRegister_Click(object sender, EventArgs e)
        {
            using (var register = new RegisterForm())
            {
                if (register.ShowDialog(this) != DialogResult.OK) return;

                string error;
                bool created = DatabaseHelper.CreateUser(
                    register.UsernameValue,
                    register.FullNameValue,
                    register.DepartmentValue,
                    register.PasswordValue,
                    out error);

                if (!created)
                {
                    MessageBox.Show($"Не удалось зарегистрировать пользователя: {error}");
                    return;
                }

                txtUsername.Text = register.UsernameValue;
                txtPassword.Text = register.PasswordValue;
                MessageBox.Show("Аккаунт создан. Теперь войдите.");
            }
        }
    }
}
