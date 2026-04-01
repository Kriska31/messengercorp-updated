using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SimpleMessenger
{
    public class ProfileForm : Form
    {
        private readonly bool _readOnly;
        private readonly int _actorUserId;
        private readonly bool _dark;
        private User _user;
        private PictureBox picAvatar;
        private TextBox txtFullName;
        private TextBox txtDepartment;
        private Label lblUsernameVal;
        private Label lblStatusVal;
        private Label lblCreatedVal;
        private Button btnSave;
        private Button btnClose;

        public bool ProfileWasSaved { get; private set; }

        public ProfileForm(User user, bool readOnly, bool darkTheme, int actorUserId)
        {
            _readOnly = readOnly;
            _dark = darkTheme;
            _actorUserId = actorUserId;
            _user = user ?? throw new ArgumentNullException(nameof(user));

            Text = readOnly ? "👤 Профиль пользователя" : "👤 Мой профиль";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(432, 440);
            MinimumSize = new Size(400, 400);
            MaximumSize = new Size(520, 640);
            Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point);

            ApplyChrome();

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(20, 16, 22, 20),
                AutoScroll = true
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            picAvatar = new PictureBox
            {
                Size = new Size(96, 96),
                SizeMode = PictureBoxSizeMode.Zoom,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = _dark ? Color.FromArgb(33, 38, 45) : Color.White,
                Margin = new Padding(0, 0, 0, 8),
                Cursor = readOnly ? Cursors.Default : Cursors.Hand
            };
            if (!readOnly)
                picAvatar.Click += PicAvatar_Click;
            root.SetColumnSpan(picAvatar, 2);
            root.Controls.Add(picAvatar, 0, 0);

            AddLabel(root, 1, "Логин:");
            lblUsernameVal = AddValueLabel(root, 1);
            AddLabel(root, 2, "Полное имя:");
            txtFullName = AddTextBox(root, 2);
            AddLabel(root, 3, "Отдел:");
            txtDepartment = AddTextBox(root, 3);
            AddLabel(root, 4, "Статус:");
            lblStatusVal = AddValueLabel(root, 4);
            AddLabel(root, 5, "Регистрация:");
            lblCreatedVal = AddValueLabel(root, 5);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(0, 4, 0, 0),
                Margin = new Padding(0, 12, 0, 0)
            };

            btnSave = new Button
            {
                Text = "💾 Сохранить",
                Width = 128,
                Height = 34,
                AutoSize = false,
                Margin = new Padding(0, 0, 8, 8),
                Visible = !readOnly
            };
            btnSave.Click += BtnSave_Click;

            btnClose = new Button
            {
                Text = "Закрыть",
                Width = 108,
                Height = 34,
                AutoSize = false,
                Margin = new Padding(0, 0, 8, 8),
                DialogResult = DialogResult.Cancel
            };

            buttons.Controls.Add(btnSave);
            buttons.Controls.Add(btnClose);
            root.Controls.Add(buttons, 0, 6);
            root.SetColumnSpan(buttons, 2);

            Controls.Add(root);
            AcceptButton = readOnly ? btnClose : btnSave;
            CancelButton = btnClose;

            Shown += (_, __) => ReloadUserFromDb();
        }

        private void ApplyChrome()
        {
            if (_dark)
            {
                BackColor = Color.FromArgb(13, 17, 23);
                ForeColor = Color.FromArgb(230, 237, 243);
            }
            else
            {
                BackColor = Color.FromArgb(255, 253, 250);
                ForeColor = Color.FromArgb(45, 36, 65);
            }
        }

        private Label AddLabel(TableLayoutPanel t, int row, string text)
        {
            var lbl = new Label
            {
                Text = text,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 8, 8, 0),
                ForeColor = _dark ? Color.FromArgb(139, 148, 158) : Color.FromArgb(90, 75, 115)
            };
            t.Controls.Add(lbl, 0, row);
            return lbl;
        }

        private Label AddValueLabel(TableLayoutPanel t, int row)
        {
            var lbl = new Label
            {
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 8, 0, 0),
                ForeColor = _dark ? Color.FromArgb(230, 237, 243) : Color.FromArgb(45, 36, 65)
            };
            t.Controls.Add(lbl, 1, row);
            return lbl;
        }

        private TextBox AddTextBox(TableLayoutPanel t, int row)
        {
            var tb = new TextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
                Margin = new Padding(0, 4, 0, 0),
                BorderStyle = BorderStyle.FixedSingle
            };
            if (_dark)
            {
                tb.BackColor = Color.FromArgb(13, 17, 23);
                tb.ForeColor = Color.FromArgb(230, 237, 243);
            }
            tb.ReadOnly = _readOnly;
            if (_readOnly)
                tb.TabStop = false;
            t.Controls.Add(tb, 1, row);
            return tb;
        }

        private void ReloadUserFromDb()
        {
            var fresh = DatabaseHelper.GetUserById(_user.Id);
            if (fresh != null)
                _user = fresh;

            lblUsernameVal.Text = _user.Username ?? "";
            txtFullName.Text = _user.FullName ?? "";
            txtDepartment.Text = _user.Department ?? "";
            lblStatusVal.Text = _user.IsOnline ? "🟢 В сети" : "⚫ Не в сети";
            lblCreatedVal.Text = _user.CreatedAt.ToString("dd.MM.yyyy HH:mm");
            RefreshAvatarImage();
        }

        private void PicAvatar_Click(object sender, EventArgs e)
        {
            if (_readOnly) return;
            PickAndSaveAvatar();
        }

        private void PickAndSaveAvatar()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Выберите изображение аватара";
                dialog.Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                Directory.CreateDirectory(DatabaseHelper.AvatarsRoot);
                string ext = Path.GetExtension(dialog.FileName);
                string fileName = $"user_{_user.Id}{ext}";
                string targetAbs = Path.Combine(DatabaseHelper.AvatarsRoot, fileName);
                File.Copy(dialog.FileName, targetAbs, true);
                string relative = Path.Combine("avatars", fileName);

                string err;
                if (!DatabaseHelper.UpdateUserAvatar(_user.Id, relative, out err))
                {
                    MessageBox.Show(this, $"Не удалось сохранить аватар: {err}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                _user.AvatarPath = relative;
                ReloadUserFromDb();
                ProfileWasSaved = true;
            }
        }

        private void RefreshAvatarImage()
        {
            if (picAvatar.Image != null)
            {
                picAvatar.Image.Dispose();
                picAvatar.Image = null;
            }

            string rel = _user.AvatarPath;
            if (string.IsNullOrWhiteSpace(rel))
            {
                SetPlaceholderAvatar();
                return;
            }

            string abs = Path.IsPathRooted(rel)
                ? rel
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, rel);
            if (!File.Exists(abs))
            {
                SetPlaceholderAvatar();
                return;
            }

            try
            {
                using (var src = Image.FromFile(abs))
                    picAvatar.Image = new Bitmap(src);
            }
            catch
            {
                SetPlaceholderAvatar();
            }
        }

        private void SetPlaceholderAvatar()
        {
            picAvatar.Image = new Bitmap(96, 96);
            using (var g = Graphics.FromImage(picAvatar.Image))
            {
                g.Clear(_dark ? Color.FromArgb(55, 62, 72) : Color.FromArgb(220, 210, 235));
                using (var f = new Font("Segoe UI", 11F, FontStyle.Bold))
                using (var b = new SolidBrush(_dark ? Color.White : Color.FromArgb(70, 52, 110)))
                {
                    const string t = "👤";
                    var sz = g.MeasureString(t, f);
                    g.DrawString(t, f, b, (96 - sz.Width) / 2f, (96 - sz.Height) / 2f);
                }
            }
        }

        private void BtnSave_Click(object sender, EventArgs e)
        {
            if (_readOnly) return;

            string err;
            if (!DatabaseHelper.UpdateUserProfile(_user.Id, txtFullName.Text, txtDepartment.Text, _actorUserId, out err))
            {
                MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ProfileWasSaved = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (picAvatar.Image != null)
            {
                picAvatar.Image.Dispose();
                picAvatar.Image = null;
            }
            base.OnFormClosed(e);
        }
    }
}
