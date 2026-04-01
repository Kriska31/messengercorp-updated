using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SimpleMessenger
{
    /// <summary> Простое создание группы: название + список участников. </summary>
    public class CreateChatForm : Form
    {
        private readonly TextBox txtChatName;
        private readonly CheckedListBox clbUsers;

        public string ChatName => txtChatName.Text.Trim();

        public List<int> SelectedUserIds { get; } = new List<int>();

        public CreateChatForm(List<User> users)
        {
            Text = "➕ Новая группа";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(460, 440);
            Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point);

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(16, 16, 16, 8)
            };
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var lblName = new Label
            {
                Text = "✏️ Название группы",
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold, GraphicsUnit.Point),
                Margin = new Padding(0, 0, 0, 4)
            };

            txtChatName = new TextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 11.5F, FontStyle.Regular, GraphicsUnit.Point)
            };

            var lblUsers = new Label
            {
                Text = "👥 Участники — отметьте, кого добавить",
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold, GraphicsUnit.Point),
                Margin = new Padding(0, 8, 0, 6)
            };

            clbUsers = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point),
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false
            };
            foreach (var user in users)
                clbUsers.Items.Add(user, false);

            table.Controls.Add(lblName, 0, 0);
            table.Controls.Add(txtChatName, 0, 1);
            table.Controls.Add(lblUsers, 0, 2);
            table.Controls.Add(clbUsers, 0, 3);

            var bottom = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(16, 8, 16, 16),
                AutoSize = true,
                WrapContents = false
            };

            var btnCancel = new Button
            {
                Text = "✖ Отмена",
                DialogResult = DialogResult.Cancel,
                Width = 110,
                Height = 38,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point)
            };
            var btnCreate = new Button
            {
                Text = "✅ Создать группу",
                Width = 160,
                Height = 38,
                Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold, GraphicsUnit.Point)
            };
            btnCreate.Click += BtnCreate_Click;

            bottom.Controls.Add(btnCancel);
            bottom.Controls.Add(btnCreate);

            Controls.Add(table);
            Controls.Add(bottom);

            CancelButton = btnCancel;
        }

        private void BtnCreate_Click(object sender, EventArgs e)
        {
            SelectedUserIds.Clear();
            foreach (var item in clbUsers.CheckedItems.Cast<User>())
                SelectedUserIds.Add(item.Id);

            if (SelectedUserIds.Count == 0)
            {
                MessageBox.Show(this, "Отметьте хотя бы одного участника.", "Новая группа", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (string.IsNullOrWhiteSpace(ChatName))
            {
                MessageBox.Show(this, "Введите название группы.", "Новая группа", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
