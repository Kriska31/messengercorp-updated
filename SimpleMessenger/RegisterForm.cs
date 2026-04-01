using System;
using System.Drawing;
using System.Windows.Forms;

namespace SimpleMessenger
{
    public class RegisterForm : Form
    {
        private readonly TextBox txtUsername;
        private readonly TextBox txtFullName;
        private readonly TextBox txtDepartment;
        private readonly TextBox txtPassword;
        private readonly TextBox txtPasswordConfirm;

        public string UsernameValue => txtUsername.Text.Trim();
        public string FullNameValue => txtFullName.Text.Trim();
        public string DepartmentValue => txtDepartment.Text.Trim();
        public string PasswordValue => txtPassword.Text;

        public RegisterForm()
        {
            Text = "📝 Создание учётной записи";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Size = new Size(420, 320);
            BackColor = Color.FromArgb(241, 235, 252);

            var lblUsername = new Label { Text = "Логин:", Left = 20, Top = 20, Width = 100 };
            txtUsername = new TextBox { Left = 130, Top = 18, Width = 210 };

            var lblFullName = new Label { Text = "Полное имя:", Left = 20, Top = 60, Width = 100 };
            txtFullName = new TextBox { Left = 130, Top = 58, Width = 210 };

            var lblDepartment = new Label { Text = "Отдел:", Left = 20, Top = 100, Width = 100 };
            txtDepartment = new TextBox { Left = 130, Top = 98, Width = 210 };

            var lblPassword = new Label { Text = "Пароль:", Left = 20, Top = 140, Width = 110 };
            txtPassword = new TextBox { Left = 130, Top = 138, Width = 250, UseSystemPasswordChar = true };

            var lblPasswordConfirm = new Label { Text = "Подтверждение:", Left = 20, Top = 180, Width = 110 };
            txtPasswordConfirm = new TextBox { Left = 130, Top = 178, Width = 250, UseSystemPasswordChar = true };

            var btnCreate = new Button
            {
                Text = "Создать",
                Left = 130,
                Top = 230,
                Width = 100,
                DialogResult = DialogResult.OK,
                BackColor = Color.FromArgb(152, 122, 220),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            btnCreate.FlatAppearance.BorderSize = 0;
            btnCreate.Click += BtnCreate_Click;

            var btnCancel = new Button
            {
                Text = "Отмена",
                Left = 240,
                Top = 230,
                Width = 100,
                DialogResult = DialogResult.Cancel
            };

            Controls.Add(lblUsername);
            Controls.Add(txtUsername);
            Controls.Add(lblFullName);
            Controls.Add(txtFullName);
            Controls.Add(lblDepartment);
            Controls.Add(txtDepartment);
            Controls.Add(lblPassword);
            Controls.Add(txtPassword);
            Controls.Add(lblPasswordConfirm);
            Controls.Add(txtPasswordConfirm);
            Controls.Add(btnCreate);
            Controls.Add(btnCancel);

            AcceptButton = btnCreate;
            CancelButton = btnCancel;
        }

        private void BtnCreate_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(UsernameValue) || string.IsNullOrWhiteSpace(FullNameValue) || string.IsNullOrWhiteSpace(PasswordValue))
            {
                MessageBox.Show("Заполните логин, имя и пароль.");
                this.DialogResult = DialogResult.None;
                return;
            }

            if (PasswordValue.Length < DatabaseHelper.MinPasswordLength)
            {
                MessageBox.Show($"Пароль должен содержать минимум {DatabaseHelper.MinPasswordLength} символа.");
                this.DialogResult = DialogResult.None;
                return;
            }

            if (txtPassword.Text != txtPasswordConfirm.Text)
            {
                MessageBox.Show("Пароли не совпадают.");
                this.DialogResult = DialogResult.None;
            }
        }
    }
}
