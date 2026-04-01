using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace SimpleMessenger
{
    public partial class Form1 : Form
    {
        private readonly User sessionUser;
        private User currentUser;
        private ChatListItem selectedChat;
        private User selectedPeerUser;
        private ListBox lstUsers;
        private ListBox lstGroupChats;
        private SplitContainer splitSidebar;
        private FlowLayoutPanel panelTopFlow;
        private Label lblHeaderUser;
        private ComboBox cmbAdminSwitch;
        private Button btnTheme;
        private ToolTip toolTipTheme;
        private bool _adminComboProgrammatic;
        private bool isDarkTheme = true;
        private Panel panelTop;
        private Panel panelContacts;
        private Panel panelMessages;
        private Panel panelInput;
        private Label lblPeople;
        private Label lblGroups;
        private Button btnProfile;
        private Button btnAttach;
        private Button btnEmoji;
        private Button btnCreateChat;
        private Button btnReports;
        private Button btnLogout;
        private NotifyIcon notifyIcon;
        private int lastUnreadCount;
        private readonly Dictionary<string, Image> imagePreviewCache = new Dictionary<string, Image>();
        private const int MessageReadFooterHeight = 22;
        private const int MessageBubbleMaxWidth = 520;
        private ContextMenuStrip messageMenu;
        private ContextMenuStrip groupMenu;
        private ContextMenuStrip userListMenu;
        private ToolStripMenuItem mnuGroupAvatar;
        private ToolStripMenuItem mnuDeleteGroup;
        private ToolStripMenuItem mnuDeleteUser;
        private ToolStripMenuItem mnuViewUserProfile;
        private Label lblAdminHint;
        private int _refreshTick;
        private ToolStripDropDown _emojiDropDown;

        private static readonly string[] EmojiPalette =
        {
            "😀", "😃", "😄", "😁", "😆", "😂", "🤣", "😊", "😍", "🥰", "😘", "😋", "😎", "🤩", "🥳",
            "😉", "😏", "😐", "😒", "😔", "😢", "😭", "😤", "😡", "🤬", "🤯", "🤔", "🙄", "😬", "🤢",
            "👍", "👎", "👌", "✌️", "🤞", "🤟", "🤝", "🙏", "💪", "👏", "👋", "🤚", "✋", "🖐️", "👀",
            "❤️", "🧡", "💛", "💚", "💙", "💜", "🖤", "💔", "❣️", "💕", "💞", "💯", "✨", "🔥", "💬",
            "🎉", "🎁", "🎂", "🎈", "🎵", "🎮", "📱", "💻", "⌨️", "🖥️", "💡", "📌", "📎", "📧", "📷",
            "☕", "🍕", "🍰", "🍫", "🍷", "🥂", "🏠", "🏆", "✈️", "🚗", "🚀", "⚽", "🏀", "🌈", "☀️",
            "❄️", "⭐", "🌙", "☁️", "🐱", "🐶", "🦊", "🐻", "🐼", "🐸", "🐷", "🦄", "✅", "❌", "⚠️",
            "🇷🇺", "🇺🇦", "🇺🇸", "🇪🇺", "🇰🇿", "🇧🇾"
        };

        private bool IsAdminSession => string.Equals(sessionUser?.Username, "admin", StringComparison.OrdinalIgnoreCase);

        private static void SetControlDoubleBuffered(Control c)
        {
            if (c == null) return;
            typeof(Control).InvokeMember("DoubleBuffered", BindingFlags.SetProperty | BindingFlags.Instance | BindingFlags.NonPublic, null, c, new object[] { true });
        }

        private static void EnableDoubleBufferingRecursive(Control root)
        {
            if (root == null) return;
            SetControlDoubleBuffered(root);
            foreach (Control child in root.Controls)
                EnableDoubleBufferingRecursive(child);
        }

        private static GraphicsPath CreateRoundedRectanglePath(Rectangle bounds, int radius)
        {
            int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            if (d <= 0)
            {
                var p = new GraphicsPath();
                p.AddRectangle(bounds);
                return p;
            }
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public bool LogoutRequested { get; private set; }

        public Form1(User user)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            UpdateStyles();

            sessionUser = user;
            currentUser = user;
            InitializeComponent();
            SetupCustomControls();
            EnableDoubleBufferingRecursive(this);

            try
            {
                LoadSidebarUsers(true);
                LoadSidebarGroups();
                SetupTimer();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка: {ex.Message}");
            }
        }

        private void RefreshHeaderAndStatus()
        {
            if (lblHeaderUser != null)
            {
                lblHeaderUser.Text = IsAdminSession
                    ? $"🛡 Администратор: {sessionUser.FullName}   ·   активный аккаунт: {currentUser.FullName}"
                    : $"👋 Вы вошли как: {currentUser.FullName}";
            }
            lblStatus.Text = $"✅ Готов · {currentUser.FullName}";
        }

        private void BindAdminCombo()
        {
            if (!IsAdminSession || cmbAdminSwitch == null) return;
            _adminComboProgrammatic = true;
            var list = DatabaseHelper.GetUsersWithLogin().OrderBy(u => u.FullName).ToList();
            cmbAdminSwitch.DataSource = list;
            cmbAdminSwitch.DisplayMember = "FullName";
            cmbAdminSwitch.ValueMember = "Id";
            try
            {
                cmbAdminSwitch.SelectedValue = currentUser.Id;
            }
            catch { }
            _adminComboProgrammatic = false;
        }

        private void CmbAdminSwitch_SelectionChangeCommitted(object sender, EventArgs e)
        {
            if (!IsAdminSession || _adminComboProgrammatic || cmbAdminSwitch?.SelectedValue == null) return;
            int id = Convert.ToInt32(cmbAdminSwitch.SelectedValue);
            if (id == currentUser.Id) return;
            var fresh = DatabaseHelper.GetUserById(id);
            if (fresh == null) return;
            currentUser = fresh;
            selectedPeerUser = null;
            selectedChat = null;
            lstMessages.Items.Clear();
            LoadSidebarUsers(true);
            LoadSidebarGroups();
            RefreshHeaderAndStatus();
        }

        private void Form1_Shown(object sender, EventArgs e)
        {
            BeginInvoke(new Action(InitSidebarSplitter));
        }

        private void InitSidebarSplitter()
        {
            if (splitSidebar == null || splitSidebar.Height < 80 || lstUsers == null) return;
            try
            {
                int h = splitSidebar.ClientSize.Height;
                int sw = splitSidebar.SplitterWidth;
                int maxP1 = h - splitSidebar.Panel2MinSize - sw;
                int half = (h - sw) / 2;
                int header = lblPeople?.Height ?? 36;
                int listArea = lstUsers.Items.Count * lstUsers.ItemHeight + 12;
                int desired = header + listArea;
                desired = Math.Max(desired, splitSidebar.Panel1MinSize);
                int dist = Math.Min(desired, maxP1);
                if (desired <= half)
                    splitSidebar.SplitterDistance = dist;
                else
                    splitSidebar.SplitterDistance = Math.Min(Math.Max(desired, half), maxP1);
            }
            catch { }
        }

        private void SetupCustomControls()
        {
            this.SuspendLayout();
            this.BackColor = Color.FromArgb(13, 17, 23);
            this.Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point);
            panelTop = new Panel
            {
                Dock = DockStyle.Top,
                Height = 58,
                Padding = new Padding(14, 11, 14, 9),
                BackColor = Color.FromArgb(22, 27, 34)
            };

            lblHeaderUser = new Label
            {
                Text = "",
                AutoSize = true,
                Margin = new Padding(0, 4, 12, 0),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold, GraphicsUnit.Point)
            };

            btnCreateChat = new Button
            {
                Text = "➕ Новая группа",
                Width = 132,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(137, 87, 229),
                ForeColor = Color.White,
                Margin = new Padding(0, 3, 0, 0),
                Cursor = Cursors.Hand
            };
            btnCreateChat.FlatAppearance.BorderSize = 0;
            btnCreateChat.Click += BtnCreateChat_Click;

            btnProfile = new Button
            {
                Text = "👤 Профиль",
                Width = 118,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(48, 54, 61),
                ForeColor = Color.FromArgb(230, 237, 243),
                Margin = new Padding(8, 3, 0, 0),
                Cursor = Cursors.Hand
            };
            btnProfile.FlatAppearance.BorderSize = 0;
            btnProfile.Click += BtnProfile_Click;

            btnReports = new Button
            {
                Text = "📊 Отчёты",
                Width = 98,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(48, 54, 61),
                ForeColor = Color.FromArgb(230, 237, 243),
                Margin = new Padding(8, 3, 0, 0),
                Cursor = Cursors.Hand
            };
            btnReports.FlatAppearance.BorderSize = 0;
            btnReports.Click += (s, ev) => { using (var r = new ReportForm()) r.ShowDialog(this); };

            panelTopFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.FromArgb(22, 27, 34),
                AutoScroll = true,
                Padding = new Padding(0, 2, 0, 0)
            };
            panelTopFlow.Controls.Add(lblHeaderUser);
            panelTopFlow.Controls.Add(btnCreateChat);
            panelTopFlow.Controls.Add(btnProfile);
            panelTopFlow.Controls.Add(btnReports);

            if (IsAdminSession)
            {
                lblAdminHint = new Label
                {
                    Text = "⚡ Быстрый вход:",
                    AutoSize = true,
                    Margin = new Padding(20, 4, 6, 0),
                    ForeColor = Color.FromArgb(139, 148, 158),
                    Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point)
                };
                cmbAdminSwitch = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Width = 240,
                    Margin = new Padding(0, 3, 0, 0),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(13, 17, 23),
                    ForeColor = Color.FromArgb(230, 237, 243),
                    Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point)
                };
                cmbAdminSwitch.SelectionChangeCommitted += CmbAdminSwitch_SelectionChangeCommitted;
                panelTopFlow.Controls.Add(lblAdminHint);
                panelTopFlow.Controls.Add(cmbAdminSwitch);
                BindAdminCombo();
            }

            toolTipTheme = new ToolTip();
            btnTheme = new Button
            {
                Width = 40,
                Height = 32,
                Margin = new Padding(16, 3, 0, 0),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Symbol", 14F, FontStyle.Regular, GraphicsUnit.Point),
                TabStop = false
            };
            btnTheme.FlatAppearance.BorderSize = 0;
            btnTheme.Click += BtnTheme_Click;
            panelTopFlow.Controls.Add(btnTheme);
            UpdateThemeButtonGlyph();

            btnLogout = new Button
            {
                Text = "🚪 Выход",
                Width = 90,
                Height = 32,
                Margin = new Padding(8, 3, 0, 0),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point)
            };
            btnLogout.FlatAppearance.BorderSize = 0;
            btnLogout.Click += BtnLogout_Click;
            panelTopFlow.Controls.Add(btnLogout);

            panelTop.Controls.Add(panelTopFlow);
            panelTop.Paint += PanelTop_Paint;
            Shown += Form1_Shown;

            panelContacts = new Panel
            {
                Dock = DockStyle.Left,
                Width = 312,
                BackColor = Color.FromArgb(13, 17, 23),
                Padding = new Padding(10, 12, 10, 12)
            };
            panelContacts.Paint += PanelContacts_Paint;

            splitSidebar = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                FixedPanel = FixedPanel.None,
                SplitterWidth = 5,
                BackColor = Color.FromArgb(22, 27, 34)
            };
            splitSidebar.Panel1MinSize = 120;
            splitSidebar.Panel2MinSize = 100;

            lblPeople = new Label
            {
                Text = "👥 Пользователи",
                Dock = DockStyle.Top,
                Height = 38,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 10.25F, FontStyle.Bold, GraphicsUnit.Point),
                Padding = new Padding(12, 10, 0, 6),
                BackColor = Color.FromArgb(22, 27, 34),
                ForeColor = Color.FromArgb(139, 148, 158)
            };
            lstUsers = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                BackColor = Color.FromArgb(13, 17, 23),
                ForeColor = Color.FromArgb(230, 237, 243),
                Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point),
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 44
            };
            lstUsers.SelectedIndexChanged += LstUsers_SelectedIndexChanged;
            lstUsers.DrawItem += LstUsers_DrawItem;
            lstUsers.MouseDown += LstUsers_MouseDown;
            SetupUserListContextMenu();

            lblGroups = new Label
            {
                Text = "💬 Групповые чаты",
                Dock = DockStyle.Top,
                Height = 38,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 10.25F, FontStyle.Bold, GraphicsUnit.Point),
                Padding = new Padding(12, 10, 0, 6),
                BackColor = Color.FromArgb(22, 27, 34),
                ForeColor = Color.FromArgb(139, 148, 158)
            };
            lstGroupChats = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                BackColor = Color.FromArgb(13, 17, 23),
                ForeColor = Color.FromArgb(230, 237, 243),
                Font = new Font("Segoe UI Semibold", 10.75F, FontStyle.Bold, GraphicsUnit.Point),
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 44
            };
            lstGroupChats.SelectedIndexChanged += LstGroupChats_SelectedIndexChanged;
            lstGroupChats.DrawItem += LstGroupChats_DrawItem;
            lstGroupChats.MouseDown += LstGroupChats_MouseDown;
            SetupGroupContextMenu();

            splitSidebar.Panel1.Controls.Add(lstUsers);
            splitSidebar.Panel1.Controls.Add(lblPeople);
            splitSidebar.Panel2.Controls.Add(lstGroupChats);
            splitSidebar.Panel2.Controls.Add(lblGroups);

            panelContacts.Controls.Add(splitSidebar);

            panelMessages = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 18, 20, 18),
                BackColor = Color.FromArgb(13, 17, 23)
            };

            var chatFont = new Font("Segoe UI", 14F, FontStyle.Regular, GraphicsUnit.Point);
            lstMessages.Dock = DockStyle.Fill;
            lstMessages.DrawMode = DrawMode.OwnerDrawVariable;
            lstMessages.Font = chatFont;
            lstMessages.BackColor = Color.FromArgb(13, 17, 23);
            lstMessages.BorderStyle = BorderStyle.None;
            lstMessages.DrawItem += LstMessages_DrawItem;
            lstMessages.MeasureItem += LstMessages_MeasureItem;
            lstMessages.ClientSizeChanged += (_, __) => lstMessages.RefreshItemHeights();
            lstMessages.DoubleClick += LstMessages_DoubleClick;
            lstMessages.MouseDown += LstMessages_MouseDown;

            panelInput = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 96,
                Padding = new Padding(12, 12, 12, 12),
                BackColor = Color.FromArgb(22, 27, 34)
            };
            panelInput.Paint += PanelInput_Paint;

            txtMessage.Dock = DockStyle.Fill;
            txtMessage.Multiline = true;
            txtMessage.BorderStyle = BorderStyle.FixedSingle;
            txtMessage.Margin = new Padding(0);
            txtMessage.Font = new Font("Segoe UI", 14F, FontStyle.Regular, GraphicsUnit.Point);
            txtMessage.BackColor = Color.FromArgb(13, 17, 23);
            txtMessage.ForeColor = Color.FromArgb(230, 237, 243);
            txtMessage.KeyPress += TxtMessage_KeyPress;

            btnSend.Text = "📤 Отправить";
            btnSend.Width = 118;
            btnSend.Height = 38;
            btnSend.Anchor = AnchorStyles.None;
            btnSend.Margin = new Padding(8, 0, 0, 0);
            btnSend.BackColor = Color.FromArgb(147, 51, 234);
            btnSend.ForeColor = Color.White;
            btnSend.FlatStyle = FlatStyle.Flat;
            btnSend.FlatAppearance.BorderSize = 0;
            btnSend.Cursor = Cursors.Hand;
            btnSend.Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
            btnSend.Click += BtnSend_Click;

            btnAttach = new Button
            {
                Text = "📎 Вложение",
                Width = 118,
                Height = 38,
                Anchor = AnchorStyles.None,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(109, 40, 217),
                ForeColor = Color.White,
                Margin = new Padding(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point)
            };
            btnAttach.FlatAppearance.BorderSize = 0;
            btnAttach.Click += BtnSendAttachment_Click;

            btnEmoji = new Button
            {
                Text = "😊",
                Width = 44,
                Height = 38,
                Anchor = AnchorStyles.None,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(48, 54, 61),
                ForeColor = Color.White,
                Margin = new Padding(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Emoji", 15F, FontStyle.Regular, GraphicsUnit.Point),
                TabStop = true
            };
            btnEmoji.FlatAppearance.BorderSize = 0;
            btnEmoji.Click += BtnEmoji_Click;
            toolTipTheme.SetToolTip(btnEmoji, "Добавить эмодзи в сообщение");
            toolTipTheme.SetToolTip(btnProfile, "Профиль: имя, отдел и аватар");

            SetupMessageContextMenu();

            var inputLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1
            };
            inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126F));
            inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126F));
            inputLayout.Controls.Add(txtMessage, 0, 0);
            inputLayout.Controls.Add(btnEmoji, 1, 0);
            inputLayout.Controls.Add(btnAttach, 2, 0);
            inputLayout.Controls.Add(btnSend, 3, 0);
            panelInput.Controls.Add(inputLayout);
            panelMessages.Controls.Add(lstMessages);
            panelMessages.Controls.Add(panelInput);

            // Сборка формы
            this.Controls.Add(panelMessages);
            this.Controls.Add(panelContacts);
            this.Controls.Add(panelTop);
            this.Controls.Add(statusBar);

            this.ResumeLayout(false);
            this.PerformLayout();

            statusBar.BackColor = Color.FromArgb(13, 17, 23);
            lblStatus.ForeColor = Color.FromArgb(139, 148, 158);

            RefreshHeaderAndStatus();
            ApplyTheme();

            notifyIcon = new NotifyIcon
            {
                Visible = true,
                Icon = SystemIcons.Information,
                Text = "💬 SimpleMessenger"
            };
        }

        private void SetupTimer()
        {
            refreshTimer.Interval = 2500;
            refreshTimer.Tick += RefreshTimer_Tick;
            refreshTimer.Start();
        }

        private static bool UsersListInSync(ListBox box, List<User> fresh)
        {
            if (box.Items.Count != fresh.Count) return false;
            for (int i = 0; i < fresh.Count; i++)
            {
                if (!(box.Items[i] is User u)) return false;
                var n = fresh[i];
                if (u.Id != n.Id || u.IsOnline != n.IsOnline || (u.AvatarPath ?? "") != (n.AvatarPath ?? ""))
                    return false;
            }
            return true;
        }

        private static bool GroupsListInSync(ListBox box, List<ChatListItem> fresh)
        {
            if (box.Items.Count != fresh.Count) return false;
            for (int i = 0; i < fresh.Count; i++)
            {
                if (!(box.Items[i] is ChatListItem g)) return false;
                var n = fresh[i];
                if (g.ChatId != n.ChatId || g.UnreadCount != n.UnreadCount || g.ChatName != n.ChatName ||
                    (g.AvatarPath ?? "") != (n.AvatarPath ?? ""))
                    return false;
            }
            return true;
        }

        private void LoadSidebarUsers(bool ensureDirectChats = false)
        {
            if (ensureDirectChats)
                DatabaseHelper.EnsureDirectChatsForUser(currentUser.Id);

            var users = DatabaseHelper.GetUsersWithLogin().Where(u => u.Id != currentUser.Id).OrderBy(u => u.FullName).ToList();
            if (UsersListInSync(lstUsers, users))
                return;

            int? keepId = selectedPeerUser?.Id;
            lstUsers.Items.Clear();
            foreach (var u in users)
                lstUsers.Items.Add(u);

            if (keepId.HasValue)
            {
                for (int i = 0; i < lstUsers.Items.Count; i++)
                {
                    if (lstUsers.Items[i] is User usr && usr.Id == keepId.Value)
                    {
                        lstUsers.SelectedIndex = i;
                        break;
                    }
                }
            }

            if (lstUsers.SelectedIndex >= 0 && lstUsers.SelectedItem is User sel)
            {
                selectedPeerUser = sel;
                if (selectedChat != null && !selectedChat.IsGroup)
                    selectedChat.ChatName = sel.FullName;
            }
        }

        private void LoadSidebarGroups()
        {
            var groups = DatabaseHelper.GetUserGroupChats(currentUser.Id);
            if (GroupsListInSync(lstGroupChats, groups))
                return;

            int? keepChatId = selectedChat != null && selectedChat.IsGroup ? (int?)selectedChat.ChatId : null;
            lstGroupChats.Items.Clear();
            foreach (var c in groups)
                lstGroupChats.Items.Add(c);

            if (keepChatId.HasValue)
            {
                for (int i = 0; i < lstGroupChats.Items.Count; i++)
                {
                    if (lstGroupChats.Items[i] is ChatListItem g && g.ChatId == keepChatId.Value)
                    {
                        lstGroupChats.SelectedIndex = i;
                        break;
                    }
                }
            }
        }

        private void RefreshTimer_Tick(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            _refreshTick++;
            if (_refreshTick % 24 == 0)
                DatabaseHelper.EnsureDirectChatsForUser(currentUser.Id);

            LoadSidebarUsers(false);
            LoadSidebarGroups();
            var refreshedCurrent = DatabaseHelper.GetUserById(currentUser.Id);
            if (refreshedCurrent != null) currentUser = refreshedCurrent;
            int unread = DatabaseHelper.GetUnreadNotificationCount(currentUser.Id);
            if (unread > lastUnreadCount)
            {
                notifyIcon.ShowBalloonTip(1500, "Новые уведомления 📬", $"Непрочитанных: {unread}", ToolTipIcon.Info);
            }
            lastUnreadCount = unread;

            if (selectedChat != null)
                LoadMessages(false);
        }

        private void LstUsers_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lstUsers.Items.Count) return;
            var user = lstUsers.Items[e.Index] as User;
            if (user == null) return;

            bool selected = (e.State & DrawItemState.Selected) != 0;
            var bg = selected
                ? (isDarkTheme ? Color.FromArgb(33, 38, 45) : Color.FromArgb(230, 220, 255))
                : lstUsers.BackColor;
            using (var brush = new SolidBrush(bg))
                e.Graphics.FillRectangle(brush, e.Bounds);

            var avatar = GetUserAvatarImage(user, 30);
            e.Graphics.DrawImage(avatar, new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 7, 30, 30));

            string name = user.IsOnline ? $"🟢 {user.FullName}" : user.FullName;
            using (var nameFont = new Font("Segoe UI Semibold", 10.75F, FontStyle.Bold, GraphicsUnit.Point))
            using (var textBrush = new SolidBrush(isDarkTheme ? Color.FromArgb(230, 237, 243) : Color.FromArgb(70, 52, 110)))
            {
                e.Graphics.DrawString(name, nameFont, textBrush, e.Bounds.X + 46, e.Bounds.Y + 11);
            }

            e.DrawFocusRectangle();
        }

        private Image GetUserAvatarImage(User user, int size)
        {
            string key = $"avatar::{user?.Id}::{size}::{user?.AvatarPath}";
            if (imagePreviewCache.TryGetValue(key, out var cached))
                return cached;

            Bitmap bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                string avatarAbs = "";
                if (user != null && !string.IsNullOrWhiteSpace(user.AvatarPath))
                    avatarAbs = Path.IsPathRooted(user.AvatarPath)
                        ? user.AvatarPath
                        : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, user.AvatarPath);

                if (!string.IsNullOrWhiteSpace(avatarAbs) && File.Exists(avatarAbs))
                {
                    using (var src = Image.FromFile(avatarAbs))
                    using (var gp = new System.Drawing.Drawing2D.GraphicsPath())
                    {
                        gp.AddEllipse(0, 0, size - 1, size - 1);
                        g.SetClip(gp);
                        g.DrawImage(src, 0, 0, size, size);
                        g.ResetClip();
                        g.DrawEllipse(Pens.Gainsboro, 0, 0, size - 1, size - 1);
                    }
                }
                else
                {
                    Color placeholder = isDarkTheme ? Color.FromArgb(55, 62, 72) : Color.FromArgb(190, 175, 225);
                    using (var b = new SolidBrush(placeholder))
                        g.FillEllipse(b, 0, 0, size - 1, size - 1);

                    string initials = " ";
                    if (user != null && !string.IsNullOrWhiteSpace(user.FullName))
                    {
                        var parts = user.FullName.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2)
                            initials = $"{parts[0][0]}{parts[1][0]}".ToUpperInvariant();
                        else
                            initials = parts[0].Substring(0, 1).ToUpperInvariant();
                    }
                    using (var f = new Font("Segoe UI Semibold", 9F, FontStyle.Bold, GraphicsUnit.Point))
                    using (var tb = new SolidBrush(Color.White))
                    {
                        var sz = g.MeasureString(initials, f);
                        g.DrawString(initials, f, tb, (size - sz.Width) / 2f, (size - sz.Height) / 2f - 1);
                    }
                }
            }

            imagePreviewCache[key] = bmp;
            return bmp;
        }

        private Image GetGroupAvatarImage(ChatListItem group, int size)
        {
            string key = $"gavatar::{group?.ChatId}::{size}::{group?.AvatarPath}";
            if (imagePreviewCache.TryGetValue(key, out var cached))
                return cached;

            Bitmap bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                string avatarAbs = "";
                if (group != null && !string.IsNullOrWhiteSpace(group.AvatarPath))
                    avatarAbs = Path.IsPathRooted(group.AvatarPath)
                        ? group.AvatarPath
                        : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, group.AvatarPath);

                if (!string.IsNullOrWhiteSpace(avatarAbs) && File.Exists(avatarAbs))
                {
                    using (var src = Image.FromFile(avatarAbs))
                    using (var gp = new System.Drawing.Drawing2D.GraphicsPath())
                    {
                        gp.AddEllipse(0, 0, size - 1, size - 1);
                        g.SetClip(gp);
                        g.DrawImage(src, 0, 0, size, size);
                        g.ResetClip();
                        g.DrawEllipse(Pens.Gainsboro, 0, 0, size - 1, size - 1);
                    }
                }
                else
                {
                    Color placeholder = isDarkTheme ? Color.FromArgb(55, 62, 72) : Color.FromArgb(190, 175, 225);
                    using (var b = new SolidBrush(placeholder))
                        g.FillEllipse(b, 0, 0, size - 1, size - 1);

                    string initials = "Г";
                    if (group != null && !string.IsNullOrWhiteSpace(group.ChatName))
                    {
                        var parts = group.ChatName.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2)
                            initials = $"{parts[0][0]}{parts[1][0]}".ToUpperInvariant();
                        else if (parts.Length == 1 && parts[0].Length >= 2)
                            initials = parts[0].Substring(0, 2).ToUpperInvariant();
                        else if (parts.Length == 1)
                            initials = parts[0].Substring(0, 1).ToUpperInvariant();
                    }
                    using (var f = new Font("Segoe UI Semibold", 9F, FontStyle.Bold, GraphicsUnit.Point))
                    using (var tb = new SolidBrush(Color.White))
                    {
                        var sz = g.MeasureString(initials, f);
                        g.DrawString(initials, f, tb, (size - sz.Width) / 2f, (size - sz.Height) / 2f - 1);
                    }
                }
            }

            imagePreviewCache[key] = bmp;
            return bmp;
        }

        private void BtnTheme_Click(object sender, EventArgs e)
        {
            isDarkTheme = !isDarkTheme;
            UpdateThemeButtonGlyph();
            ApplyTheme();
        }

        private void UpdateThemeButtonGlyph()
        {
            if (btnTheme == null) return;
            btnTheme.Text = isDarkTheme ? "\u2600" : "\u263E";
            toolTipTheme?.SetToolTip(btnTheme, isDarkTheme ? "Переключить на светлую тему" : "Переключить на тёмную тему");
        }

        private void PanelTop_Paint(object sender, PaintEventArgs e)
        {
            Color border = isDarkTheme ? Color.FromArgb(48, 54, 61) : Color.FromArgb(220, 210, 235);
            int y = panelTop.ClientSize.Height - 1;
            using (var p = new Pen(border))
                e.Graphics.DrawLine(p, 0, y, panelTop.ClientSize.Width, y);
        }

        private void PanelContacts_Paint(object sender, PaintEventArgs e)
        {
            Color border = isDarkTheme ? Color.FromArgb(48, 54, 61) : Color.FromArgb(210, 200, 230);
            using (var p = new Pen(border))
                e.Graphics.DrawLine(p, panelContacts.Width - 1, 0, panelContacts.Width - 1, panelContacts.Height);
        }

        private void PanelInput_Paint(object sender, PaintEventArgs e)
        {
            Color border = isDarkTheme ? Color.FromArgb(48, 54, 61) : Color.FromArgb(220, 210, 235);
            using (var p = new Pen(border))
                e.Graphics.DrawLine(p, 0, 0, Math.Max(0, panelInput.Width - 1), 0);
        }

        private void ApplyTheme()
        {
            if (isDarkTheme)
            {
                Color topBar = Color.FromArgb(22, 27, 34);
                Color surface = Color.FromArgb(13, 17, 23);
                Color elevated = Color.FromArgb(22, 27, 34);
                Color section = Color.FromArgb(22, 27, 34);
                Color textPrimary = Color.FromArgb(230, 237, 243);
                Color textMuted = Color.FromArgb(139, 148, 158);

                BackColor = surface;
                panelTop.BackColor = topBar;
                if (panelTopFlow != null)
                    panelTopFlow.BackColor = topBar;
                lblHeaderUser.ForeColor = textPrimary;
                if (lblAdminHint != null)
                    lblAdminHint.ForeColor = textMuted;
                if (cmbAdminSwitch != null)
                {
                    cmbAdminSwitch.BackColor = surface;
                    cmbAdminSwitch.ForeColor = textPrimary;
                }

                panelContacts.BackColor = surface;
                if (splitSidebar != null)
                    splitSidebar.BackColor = elevated;
                lblPeople.BackColor = section;
                lblGroups.BackColor = section;
                lblPeople.ForeColor = textMuted;
                lblGroups.ForeColor = textMuted;
                lstUsers.BackColor = surface;
                lstUsers.ForeColor = textPrimary;
                lstGroupChats.BackColor = surface;
                lstGroupChats.ForeColor = textPrimary;

                panelMessages.BackColor = surface;
                lstMessages.BackColor = surface;
                panelInput.BackColor = elevated;
                txtMessage.BackColor = surface;
                txtMessage.ForeColor = textPrimary;

                statusBar.BackColor = surface;
                lblStatus.ForeColor = textMuted;

                if (btnCreateChat != null)
                {
                    btnCreateChat.BackColor = Color.FromArgb(137, 87, 229);
                    btnCreateChat.ForeColor = Color.White;
                }
                if (btnProfile != null)
                {
                    btnProfile.BackColor = Color.FromArgb(48, 54, 61);
                    btnProfile.ForeColor = textPrimary;
                }
                if (btnReports != null)
                {
                    btnReports.BackColor = Color.FromArgb(48, 54, 61);
                    btnReports.ForeColor = textPrimary;
                }
                if (btnTheme != null)
                {
                    btnTheme.BackColor = Color.FromArgb(48, 54, 61);
                    btnTheme.ForeColor = Color.FromArgb(255, 210, 120);
                }
                if (btnLogout != null)
                {
                    btnLogout.BackColor = Color.FromArgb(63, 26, 40);
                    btnLogout.ForeColor = Color.FromArgb(255, 200, 200);
                }
                if (btnSend != null)
                {
                    btnSend.BackColor = Color.FromArgb(137, 87, 229);
                    btnSend.ForeColor = Color.White;
                }
                if (btnAttach != null)
                {
                    btnAttach.BackColor = Color.FromArgb(48, 54, 61);
                    btnAttach.ForeColor = textPrimary;
                }
                if (btnEmoji != null)
                {
                    btnEmoji.BackColor = Color.FromArgb(48, 54, 61);
                    btnEmoji.ForeColor = Color.White;
                }

                panelTop.Invalidate();
            }
            else
            {
                Color topBar = Color.FromArgb(245, 242, 255);
                Color surface = Color.FromArgb(255, 253, 250);
                Color elevated = Color.FromArgb(248, 245, 255);
                Color section = Color.FromArgb(238, 232, 255);
                Color textPrimary = Color.FromArgb(45, 36, 65);
                Color textMuted = Color.FromArgb(90, 75, 115);

                BackColor = surface;
                panelTop.BackColor = topBar;
                if (panelTopFlow != null)
                    panelTopFlow.BackColor = topBar;
                lblHeaderUser.ForeColor = textPrimary;
                if (lblAdminHint != null)
                    lblAdminHint.ForeColor = textMuted;
                if (cmbAdminSwitch != null)
                {
                    cmbAdminSwitch.BackColor = Color.White;
                    cmbAdminSwitch.ForeColor = textPrimary;
                }

                panelContacts.BackColor = elevated;
                if (splitSidebar != null)
                    splitSidebar.BackColor = elevated;
                lblPeople.BackColor = section;
                lblGroups.BackColor = section;
                lblPeople.ForeColor = textMuted;
                lblGroups.ForeColor = textMuted;
                lstUsers.BackColor = surface;
                lstUsers.ForeColor = textPrimary;
                lstGroupChats.BackColor = surface;
                lstGroupChats.ForeColor = textPrimary;

                panelMessages.BackColor = surface;
                lstMessages.BackColor = Color.FromArgb(252, 250, 255);
                panelInput.BackColor = elevated;
                txtMessage.BackColor = Color.White;
                txtMessage.ForeColor = textPrimary;

                statusBar.BackColor = elevated;
                lblStatus.ForeColor = textMuted;

                if (btnCreateChat != null)
                {
                    btnCreateChat.BackColor = Color.FromArgb(147, 51, 234);
                    btnCreateChat.ForeColor = Color.White;
                }
                if (btnProfile != null)
                {
                    btnProfile.BackColor = Color.FromArgb(124, 58, 237);
                    btnProfile.ForeColor = Color.White;
                }
                if (btnReports != null)
                {
                    btnReports.BackColor = Color.FromArgb(124, 58, 237);
                    btnReports.ForeColor = Color.White;
                }
                if (btnTheme != null)
                {
                    btnTheme.BackColor = Color.FromArgb(220, 210, 245);
                    btnTheme.ForeColor = Color.FromArgb(80, 60, 120);
                }
                if (btnLogout != null)
                {
                    btnLogout.BackColor = Color.FromArgb(230, 190, 200);
                    btnLogout.ForeColor = Color.FromArgb(90, 30, 40);
                }
                if (btnSend != null)
                {
                    btnSend.BackColor = Color.FromArgb(147, 51, 234);
                    btnSend.ForeColor = Color.White;
                }
                if (btnAttach != null)
                {
                    btnAttach.BackColor = Color.FromArgb(109, 40, 217);
                    btnAttach.ForeColor = Color.White;
                }
                if (btnEmoji != null)
                {
                    btnEmoji.BackColor = Color.FromArgb(124, 58, 237);
                    btnEmoji.ForeColor = Color.White;
                }

                panelTop.Invalidate();
            }

            panelContacts?.Invalidate();
            panelInput?.Invalidate();
            panelTop?.Invalidate();
            foreach (var key in imagePreviewCache.Keys.ToList())
            {
                if (key.StartsWith("gavatar::", StringComparison.Ordinal) || key.StartsWith("avatar::", StringComparison.Ordinal))
                {
                    imagePreviewCache[key]?.Dispose();
                    imagePreviewCache.Remove(key);
                }
            }

            lstUsers.Invalidate();
            lstGroupChats.Invalidate();
            lstMessages.Invalidate();

            _emojiDropDown?.Dispose();
            _emojiDropDown = null;
        }

        private void BtnLogout_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("Выйти из аккаунта?", "Выход", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            LogoutRequested = true;
            refreshTimer?.Stop();
            DatabaseHelper.SetUserOffline(currentUser.Id);
            Close();
        }

        private void BtnProfile_Click(object sender, EventArgs e)
        {
            var u = DatabaseHelper.GetUserById(currentUser.Id);
            if (u == null) return;
            using (var f = new ProfileForm(u, false, isDarkTheme, currentUser.Id))
            {
                f.ShowDialog(this);
                if (f.ProfileWasSaved)
                    ReloadCurrentUserFromDb();
            }
        }

        private void ReloadCurrentUserFromDb()
        {
            var u = DatabaseHelper.GetUserById(currentUser.Id);
            if (u == null) return;
            currentUser.FullName = u.FullName;
            currentUser.Department = u.Department;
            currentUser.AvatarPath = u.AvatarPath;
            if (sessionUser.Id == currentUser.Id)
            {
                sessionUser.FullName = u.FullName;
                sessionUser.Department = u.Department;
                sessionUser.AvatarPath = u.AvatarPath;
            }
            RefreshHeaderAndStatus();
            InvalidateUserAvatarCache(currentUser.Id);
            LoadSidebarUsers(true);
            lstUsers.Invalidate();
            if (IsAdminSession)
                BindAdminCombo();
        }

        private void PickAndSaveGroupAvatar(ChatListItem group)
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Выберите изображение аватара группы";
                dialog.Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif";
                if (dialog.ShowDialog() != DialogResult.OK) return;

                Directory.CreateDirectory(DatabaseHelper.AvatarsRoot);
                string ext = Path.GetExtension(dialog.FileName);
                string fileName = $"group_{group.ChatId}{ext}";
                string targetAbs = Path.Combine(DatabaseHelper.AvatarsRoot, fileName);
                File.Copy(dialog.FileName, targetAbs, true);
                string relative = Path.Combine("avatars", fileName);

                string err;
                if (!DatabaseHelper.UpdateChatAvatar(group.ChatId, currentUser.Id, relative, out err))
                {
                    MessageBox.Show($"Не удалось сохранить аватар: {err}");
                    return;
                }

                InvalidateGroupAvatarCache(group.ChatId);
                if (selectedChat != null && selectedChat.ChatId == group.ChatId)
                    selectedChat.AvatarPath = relative;
                LoadSidebarGroups();
                lstGroupChats.Invalidate();
            }
        }

        private void InvalidateGroupAvatarCache(int chatId)
        {
            foreach (var key in imagePreviewCache.Keys.ToList())
            {
                if (!key.StartsWith($"gavatar::{chatId}::", StringComparison.Ordinal))
                    continue;
                if (imagePreviewCache.TryGetValue(key, out var img))
                {
                    img?.Dispose();
                    imagePreviewCache.Remove(key);
                }
            }
        }

        private void SetupUserListContextMenu()
        {
            userListMenu = new ContextMenuStrip();
            mnuViewUserProfile = new ToolStripMenuItem("👤 Профиль");
            mnuViewUserProfile.Click += MnuViewUserProfile_Click;
            mnuDeleteUser = new ToolStripMenuItem("🗑 Удалить пользователя");
            mnuDeleteUser.Click += MnuDeleteUser_Click;
            userListMenu.Items.Add(mnuViewUserProfile);
            userListMenu.Items.Add(mnuDeleteUser);
            userListMenu.Opening += UserListMenu_Opening;
            lstUsers.ContextMenuStrip = userListMenu;
        }

        private void UserListMenu_Opening(object sender, CancelEventArgs e)
        {
            if (lstUsers.SelectedIndex < 0 || !(lstUsers.SelectedItem is User u))
            {
                e.Cancel = true;
                return;
            }

            bool canDelete = IsAdminSession && !string.Equals(u.Username, "admin", StringComparison.OrdinalIgnoreCase);
            mnuDeleteUser.Visible = canDelete;
        }

        private void MnuViewUserProfile_Click(object sender, EventArgs e)
        {
            if (!(lstUsers.SelectedItem is User peer)) return;
            var u = DatabaseHelper.GetUserById(peer.Id) ?? peer;
            using (var f = new ProfileForm(u, true, isDarkTheme, 0))
                f.ShowDialog(this);
        }

        private void LstUsers_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            int i = lstUsers.IndexFromPoint(e.Location);
            if (i >= 0) lstUsers.SelectedIndex = i;
        }

        private void MnuDeleteUser_Click(object sender, EventArgs e)
        {
            if (!IsAdminSession || !(lstUsers.SelectedItem is User target)) return;
            if (string.Equals(target.Username, "admin", StringComparison.OrdinalIgnoreCase)) return;

            var confirm = MessageBox.Show(
                $"Удалить учётную запись «{target.FullName}» ({target.Username})?\n\nБудут удалены личные переписки с этим пользователем, созданные им группы и его сообщения.",
                "Удаление пользователя",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes) return;

            string err;
            if (!DatabaseHelper.DeleteUserAccountByAdmin(target.Id, sessionUser.Id, out err))
            {
                MessageBox.Show(string.IsNullOrEmpty(err) ? "Не удалось удалить пользователя." : err);
                return;
            }

            InvalidateUserAvatarCache(target.Id);
            if (selectedPeerUser != null && selectedPeerUser.Id == target.Id)
            {
                selectedPeerUser = null;
                selectedChat = null;
                lstMessages.Items.Clear();
            }

            if (IsAdminSession)
                BindAdminCombo();
            LoadSidebarUsers(true);
            LoadSidebarGroups();
            lblStatus.Text = $"🗑 Пользователь «{target.FullName}» удалён";
        }

        private void InvalidateUserAvatarCache(int userId)
        {
            foreach (var key in imagePreviewCache.Keys.ToList())
            {
                if (!key.StartsWith($"avatar::{userId}::", StringComparison.Ordinal))
                    continue;
                if (imagePreviewCache.TryGetValue(key, out var img))
                {
                    img?.Dispose();
                    imagePreviewCache.Remove(key);
                }
            }
        }

        private void LstUsers_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (lstUsers.SelectedIndex < 0) return;
            if (!(lstUsers.SelectedItem is User peer)) return;
            lstGroupChats.SelectedIndex = -1;
            selectedPeerUser = peer;
            int chatId = DatabaseHelper.GetOrCreateDirectChatId(currentUser.Id, peer.Id);
            selectedChat = new ChatListItem
            {
                ChatId = chatId,
                ChatName = peer.FullName,
                IsGroup = false,
                UnreadCount = 0
            };
            DatabaseHelper.MarkChatAsRead(chatId, currentUser.Id);
            LoadMessages(true);
        }

        private void LstGroupChats_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (lstGroupChats.SelectedIndex < 0) return;
            if (!(lstGroupChats.SelectedItem is ChatListItem group)) return;
            lstUsers.SelectedIndex = -1;
            selectedPeerUser = null;
            selectedChat = group;
            DatabaseHelper.MarkChatAsRead(group.ChatId, currentUser.Id);
            LoadMessages(true);
        }

        private void LoadMessages(bool forceReload = true)
        {
            if (selectedChat == null)
            {
                lstMessages.Items.Clear();
                return;
            }

            var messages = DatabaseHelper.GetMessagesByChat(selectedChat.ChatId, currentUser.Id);
            if (!forceReload && MessagesListInSync(messages))
                return;

            lstMessages.Items.Clear();
            foreach (var msg in messages)
                lstMessages.Items.Add(msg);
            lblStatus.Text = $"💬 Чат: {selectedChat.ChatName}";
        }

        private bool MessagesListInSync(List<Message> fresh)
        {
            if (lstMessages.Items.Count != fresh.Count) return false;
            for (int i = 0; i < fresh.Count; i++)
            {
                if (!(lstMessages.Items[i] is Message om)) return false;
                if (om.Id != fresh[i].Id || om.IsRead != fresh[i].IsRead) return false;
            }
            return true;
        }

        private void BtnSend_Click(object sender, EventArgs e) => SendMessage();
        private void TxtMessage_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == (char)Keys.Enter)
            {
                SendMessage();
                e.Handled = true;
            }
        }

        private void SendMessage()
        {
            if (string.IsNullOrWhiteSpace(txtMessage.Text)) return;
            if (selectedChat == null) return;

            DatabaseHelper.SendMessage(selectedChat.ChatId, currentUser.Id, txtMessage.Text, null, null, null, 0);
            txtMessage.Clear();
            ScrollToLatestMessage();
        }

        private void BtnEmoji_Click(object sender, EventArgs e)
        {
            EnsureEmojiPicker();
            if (_emojiDropDown == null) return;
            _emojiDropDown.Show(btnEmoji, new Point(0, btnEmoji.Height));
        }

        private void EnsureEmojiPicker()
        {
            if (_emojiDropDown != null) return;

            Color panelBg = isDarkTheme ? Color.FromArgb(22, 27, 34) : Color.FromArgb(248, 245, 255);
            Color btnBg = isDarkTheme ? Color.FromArgb(33, 38, 45) : Color.White;
            Color border = isDarkTheme ? Color.FromArgb(72, 79, 88) : Color.FromArgb(200, 190, 220);

            const int windowSize = 280;
            const int innerPad = 8;
            const int emojiCols = 6;
            const int rowHeight = 40;

            var scrollHost = new Panel
            {
                Size = new Size(windowSize, windowSize),
                AutoScroll = true,
                BackColor = panelBg,
                BorderStyle = BorderStyle.FixedSingle
            };

            int emojiCount = EmojiPalette.Length;
            int emojiRows = (emojiCount + emojiCols - 1) / emojiCols;

            var grid = new TableLayoutPanel
            {
                AutoSize = false,
                ColumnCount = emojiCols,
                RowCount = emojiRows,
                BackColor = panelBg,
                Padding = new Padding(0),
                Margin = new Padding(0),
                Location = new Point(innerPad, innerPad),
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
                CellBorderStyle = TableLayoutPanelCellBorderStyle.None,
                Height = emojiRows * rowHeight
            };

            for (int c = 0; c < emojiCols; c++)
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / emojiCols));
            for (int r = 0; r < emojiRows; r++)
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));

            void SyncGridWidth()
            {
                int w = scrollHost.ClientSize.Width - innerPad * 2;
                if (w < 120) w = 120;
                grid.Width = w;
                grid.Height = emojiRows * rowHeight;
            }

            scrollHost.SizeChanged += (_, __) => SyncGridWidth();
            SyncGridWidth();
            grid.PerformLayout();

            int cellIndex = 0;
            foreach (var em in EmojiPalette)
            {
                string emCopy = em;
                int col = cellIndex % emojiCols;
                int row = cellIndex / emojiCols;
                var b = new Button
                {
                    Text = emCopy,
                    Dock = DockStyle.Fill,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI Emoji", 12F, FontStyle.Regular, GraphicsUnit.Point),
                    Margin = new Padding(2),
                    BackColor = btnBg,
                    ForeColor = Color.FromArgb(230, 237, 243),
                    Cursor = Cursors.Hand,
                    TabStop = false
                };
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = border;
                if (!isDarkTheme)
                    b.ForeColor = Color.FromArgb(45, 36, 65);
                b.Click += (_, __) =>
                {
                    InsertEmojiAtCaret(emCopy);
                    _emojiDropDown?.Close();
                };
                grid.Controls.Add(b, col, row);
                cellIndex++;
            }

            scrollHost.Controls.Add(grid);

            var host = new ToolStripControlHost(scrollHost)
            {
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                AutoSize = false,
                Size = new Size(windowSize, windowSize)
            };
            _emojiDropDown = new ToolStripDropDown
            {
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _emojiDropDown.Items.Add(host);
        }

        private void InsertEmojiAtCaret(string emoji)
        {
            if (txtMessage == null || string.IsNullOrEmpty(emoji)) return;
            int start = txtMessage.SelectionStart;
            int len = txtMessage.SelectionLength;
            string t = txtMessage.Text ?? "";
            if (start < 0) start = 0;
            if (start > t.Length) start = t.Length;
            if (len < 0) len = 0;
            if (start + len > t.Length) len = t.Length - start;
            string next = t.Substring(0, start) + emoji + t.Substring(start + len);
            txtMessage.Text = next;
            txtMessage.SelectionStart = start + emoji.Length;
            txtMessage.SelectionLength = 0;
            txtMessage.Focus();
        }

        private void BtnSendAttachment_Click(object sender, EventArgs e)
        {
            if (selectedChat == null)
            {
                MessageBox.Show("Сначала выберите чат.");
                return;
            }

            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Выберите файл";
                dialog.Filter = "Все файлы|*.*";

                if (dialog.ShowDialog() != DialogResult.OK) return;

                var fileInfo = new FileInfo(dialog.FileName);
                if (fileInfo.Length > 50 * 1024 * 1024)
                {
                    MessageBox.Show("Максимальный размер файла: 50 МБ.");
                    return;
                }

                string ext = Path.GetExtension(fileInfo.FullName).ToLowerInvariant();
                string attachmentType = IsImageExtension(ext) ? "image" :
                    (ext == ".mp4" || ext == ".avi" || ext == ".mov" || ext == ".mkv" ? "video" : "file");
                string chatFolder = Path.Combine(DatabaseHelper.AttachmentsRoot, selectedChat.ChatId.ToString());
                Directory.CreateDirectory(chatFolder);
                string copiedName = $"{DateTime.Now:yyyyMMddHHmmssfff}_{Path.GetFileName(fileInfo.FullName)}";
                string targetPath = Path.Combine(chatFolder, copiedName);
                File.Copy(fileInfo.FullName, targetPath, true);

                string relativePath = Path.Combine("attachments", selectedChat.ChatId.ToString(), copiedName);
                string caption = attachmentType == "image" ? "" : $"📎 {fileInfo.Name}";
                DatabaseHelper.SendMessage(selectedChat.ChatId, currentUser.Id, caption, fileInfo.Name, relativePath, attachmentType, fileInfo.Length);
                ScrollToLatestMessage();
            }
        }

        private void BtnCreateChat_Click(object sender, EventArgs e)
        {
            var users = DatabaseHelper.GetUsersWithLogin().Where(u => u.Id != currentUser.Id).ToList();
            using (var form = new CreateChatForm(users))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;

                string error;
                bool created = DatabaseHelper.CreateChat(
                    form.ChatName,
                    true,
                    currentUser.Id,
                    form.SelectedUserIds,
                    out error);

                if (!created)
                {
                    MessageBox.Show($"Не удалось создать чат: {error}");
                    return;
                }

                LoadSidebarGroups();
                lblStatus.Text = "✅ Группа создана";
                if (IsAdminSession) BindAdminCombo();
            }
        }

        private void ScrollToLatestMessage()
        {
            LoadMessages(true);
            if (lstMessages.Items.Count > 0)
                lstMessages.TopIndex = lstMessages.Items.Count - 1;
        }

        private void GetMessageBubbleLayout(Message msg, int rowClientWidth, out int bubbleWidth, out int itemHeight)
        {
            const int margin = 8;
            const int innerPad = 16;
            int footerH = msg.SenderId == currentUser.Id ? MessageReadFooterHeight : 0;
            int rowW = Math.Max(80, rowClientWidth);
            int maxBubble = Math.Min(MessageBubbleMaxWidth, Math.Max(120, rowW - margin * 2));
            int maxContent = maxBubble - innerPad;
            Font font = lstMessages.Font;

            if (IsImageAttachment(msg))
            {
                int imgW = Math.Min(220, maxBubble - 24);
                bubbleWidth = Math.Min(maxBubble, Math.Max(180, imgW + 24));
                itemHeight = msg.SenderId == currentUser.Id ? 190 : 168;
                return;
            }

            string text = FormatMessageText(msg);
            Size oneLine = TextRenderer.MeasureText(text, font, new Size(0, 0), TextFormatFlags.SingleLine);
            if (oneLine.Width <= maxContent)
            {
                bubbleWidth = Math.Min(maxBubble, Math.Max(72, oneLine.Width + innerPad));
                itemHeight = Math.Max(48, oneLine.Height + 24 + footerH);
            }
            else
            {
                bubbleWidth = maxBubble;
                Size wrapped = TextRenderer.MeasureText(text, font, new Size(maxContent, 0), TextFormatFlags.WordBreak);
                itemHeight = Math.Max(48, wrapped.Height + 24 + footerH);
            }
        }

        private void LstMessages_MeasureItem(object sender, MeasureItemEventArgs e)
        {
            if (e.Index >= 0 && lstMessages.Items[e.Index] is Message msg)
            {
                GetMessageBubbleLayout(msg, lstMessages.ClientSize.Width, out _, out int itemHeight);
                e.ItemHeight = itemHeight;
            }
            else e.ItemHeight = 20;
        }

        private void LstMessages_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;

            using (var rowBg = new SolidBrush(lstMessages.BackColor))
                e.Graphics.FillRectangle(rowBg, e.Bounds);

            if (lstMessages.Items[e.Index] is Message msg)
            {
                bool isMyMessage = msg.SenderId == currentUser.Id;
                string text = FormatMessageText(msg);
                int footerH = isMyMessage ? MessageReadFooterHeight : 0;

                Color textColor;
                Color bubbleFill;
                Color bubbleBorder;
                if (isDarkTheme)
                {
                    textColor = Color.FromArgb(230, 237, 243);
                    if (isMyMessage)
                    {
                        bubbleFill = Color.FromArgb(62, 44, 98);
                        bubbleBorder = Color.FromArgb(110, 78, 158);
                    }
                    else
                    {
                        bubbleFill = Color.FromArgb(38, 42, 52);
                        bubbleBorder = Color.FromArgb(55, 62, 72);
                    }
                }
                else
                {
                    textColor = Color.FromArgb(45, 36, 65);
                    bubbleFill = isMyMessage ? Color.FromArgb(210, 185, 255) : Color.FromArgb(255, 255, 255);
                    bubbleBorder = Color.FromArgb(224, 214, 245);
                }
                if ((e.State & DrawItemState.Selected) != 0)
                {
                    if (isDarkTheme)
                    {
                        bubbleFill = Color.FromArgb(
                            Math.Min(255, bubbleFill.R + 12),
                            Math.Min(255, bubbleFill.G + 8),
                            Math.Min(255, bubbleFill.B + 15));
                    }
                    else
                        bubbleFill = Color.FromArgb(190, 165, 235);
                }

                int margin = 8;
                GetMessageBubbleLayout(msg, e.Bounds.Width, out int bubbleW, out _);
                int bubbleX = isMyMessage
                    ? e.Bounds.Right - margin - bubbleW
                    : e.Bounds.X + margin;
                var bubbleRect = new Rectangle(
                    bubbleX,
                    e.Bounds.Y + 4,
                    bubbleW,
                    e.Bounds.Height - 8);
                const int radius = 14;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = CreateRoundedRectanglePath(bubbleRect, radius))
                using (var bubbleBrush = new SolidBrush(bubbleFill))
                using (var borderPen = new Pen(bubbleBorder))
                {
                    e.Graphics.FillPath(bubbleBrush, path);
                    e.Graphics.DrawPath(borderPen, path);
                }

                if (IsImageAttachment(msg))
                {
                    var headerRect = new Rectangle(bubbleRect.X + 8, bubbleRect.Y + 6, bubbleRect.Width - 16, 22);
                    TextRenderer.DrawText(e.Graphics, text, lstMessages.Font, headerRect, textColor, TextFormatFlags.EndEllipsis);

                    Image preview = GetImagePreview(GetAttachmentAbsolutePath(msg));
                    if (preview != null)
                    {
                        int imgW = Math.Min(220, bubbleRect.Width - 24);
                        int imgH = 116;
                        var imgRect = new Rectangle(bubbleRect.X + 8, headerRect.Bottom + 6, imgW, imgH);
                        e.Graphics.DrawImage(preview, imgRect);
                        using (var ip = new Pen(isDarkTheme ? Color.FromArgb(60, 66, 74) : Color.FromArgb(220, 210, 230)))
                            e.Graphics.DrawRectangle(ip, imgRect);
                    }
                    if (isMyMessage)
                        DrawMessageReadFooter(e.Graphics, bubbleRect, msg, footerH);
                }
                else
                {
                    var textRect = new Rectangle(bubbleRect.X + 8, bubbleRect.Y + 6, bubbleRect.Width - 16, bubbleRect.Height - 12 - footerH);
                    TextRenderer.DrawText(e.Graphics, text, lstMessages.Font, textRect, textColor, TextFormatFlags.WordBreak);
                    if (isMyMessage)
                        DrawMessageReadFooter(e.Graphics, bubbleRect, msg, footerH);
                }
            }

            if ((e.State & DrawItemState.Focus) != 0)
            {
                if (lstMessages.Items[e.Index] is Message msgFocus)
                {
                    GetMessageBubbleLayout(msgFocus, e.Bounds.Width, out int bw, out _);
                    int mx = 8;
                    int fx = msgFocus.SenderId == currentUser.Id
                        ? e.Bounds.Right - mx - bw
                        : e.Bounds.X + mx;
                    var bubbleFocus = new Rectangle(fx, e.Bounds.Y + 4, bw, e.Bounds.Height - 8);
                    ControlPaint.DrawFocusRectangle(e.Graphics, bubbleFocus);
                }
                else
                    e.DrawFocusRectangle();
            }
        }

        private string FormatMessageText(Message msg)
        {
            string sender = msg.SenderId == currentUser.Id ? "Я" : msg.SenderName;
            if (IsImageAttachment(msg))
                return $"[{msg.Timestamp:HH:mm:ss}] {sender}:";

            string body = msg.Content ?? "";
            if (msg.HasAttachment && !IsImageAttachment(msg))
                body = string.IsNullOrWhiteSpace(body) ? "📎 Документ" : body;

            return $"[{msg.Timestamp:HH:mm:ss}] {sender}: {body}";
        }

        private void DrawMessageReadFooter(Graphics g, Rectangle bubbleRect, Message msg, int footerH)
        {
            if (msg.SenderId != currentUser.Id) return;
            string status = msg.IsRead ? "✅ Прочитано" : "📨 Доставлено";
            using (var f = new Font("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point))
            {
                Color c;
                if (isDarkTheme)
                    c = msg.IsRead ? Color.FromArgb(120, 190, 255) : Color.FromArgb(139, 148, 158);
                else
                    c = msg.IsRead ? Color.FromArgb(45, 95, 175) : Color.FromArgb(115, 95, 135);
                var footRect = new Rectangle(bubbleRect.X + 10, bubbleRect.Bottom - footerH - 2, bubbleRect.Width - 20, footerH);
                TextRenderer.DrawText(g, status, f, footRect, c, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }

        private void LstMessages_DoubleClick(object sender, EventArgs e)
        {
            if (!(lstMessages.SelectedItem is Message message) || !message.HasAttachment) return;
            string absolutePath = GetAttachmentAbsolutePath(message);
            if (!File.Exists(absolutePath))
            {
                MessageBox.Show("Файл не найден на диске.");
                return;
            }

            Process.Start(new ProcessStartInfo(absolutePath) { UseShellExecute = true });
        }

        private bool IsImageAttachment(Message msg)
        {
            if (!msg.HasAttachment) return false;
            string ext = Path.GetExtension(msg.AttachmentRelativePath)?.ToLowerInvariant();
            return IsImageExtension(ext);
        }

        private bool IsImagePath(string path)
        {
            string ext = Path.GetExtension(path)?.ToLowerInvariant();
            return IsImageExtension(ext);
        }

        private bool IsImageExtension(string ext)
        {
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif";
        }

        private Image GetImagePreview(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            if (imagePreviewCache.TryGetValue(path, out var cached))
                return cached;

            try
            {
                using (var source = Image.FromFile(path))
                {
                    var preview = new Bitmap(source, new Size(120, 72));
                    imagePreviewCache[path] = preview;
                    return preview;
                }
            }
            catch
            {
                return null;
            }
        }

        private string GetAttachmentAbsolutePath(Message msg)
        {
            if (Path.IsPathRooted(msg.AttachmentRelativePath))
                return msg.AttachmentRelativePath;
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, msg.AttachmentRelativePath ?? "");
        }

        private void SetupMessageContextMenu()
        {
            messageMenu = new ContextMenuStrip();
            var deleteItem = new ToolStripMenuItem("🗑 Удалить сообщение");
            deleteItem.Click += (s, e) => DeleteSelectedMessage();
            messageMenu.Items.Add(deleteItem);
            lstMessages.ContextMenuStrip = messageMenu;
        }

        private void SetupGroupContextMenu()
        {
            groupMenu = new ContextMenuStrip();
            mnuGroupAvatar = new ToolStripMenuItem("🖼 Аватар группы");
            mnuGroupAvatar.Click += MnuGroupAvatar_Click;
            mnuDeleteGroup = new ToolStripMenuItem("🗑 Удалить группу");
            mnuDeleteGroup.Click += MnuDeleteGroup_Click;
            groupMenu.Items.Add(mnuGroupAvatar);
            groupMenu.Items.Add(mnuDeleteGroup);
            groupMenu.Opening += GroupMenu_Opening;
            lstGroupChats.ContextMenuStrip = groupMenu;
        }

        private void GroupMenu_Opening(object sender, CancelEventArgs e)
        {
            if (!(lstGroupChats.SelectedItem is ChatListItem g) || !g.IsGroup || g.CreatedBy != currentUser.Id)
                e.Cancel = true;
        }

        private void MnuGroupAvatar_Click(object sender, EventArgs e)
        {
            if (!(lstGroupChats.SelectedItem is ChatListItem g) || !g.IsGroup) return;
            PickAndSaveGroupAvatar(g);
        }

        private void MnuDeleteGroup_Click(object sender, EventArgs e)
        {
            if (!(lstGroupChats.SelectedItem is ChatListItem g) || !g.IsGroup) return;
            if (g.CreatedBy != currentUser.Id) return;
            if (MessageBox.Show(
                    $"Удалить группу «{g.ChatName}»? Сообщения будут удалены безвозвратно.",
                    "Удаление группы",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            string err;
            if (!DatabaseHelper.DeleteGroupChat(g.ChatId, currentUser.Id, out err))
            {
                MessageBox.Show(err);
                return;
            }

            InvalidateGroupAvatarCache(g.ChatId);
            if (selectedChat != null && selectedChat.ChatId == g.ChatId)
            {
                selectedChat = null;
                selectedPeerUser = null;
                lstMessages.Items.Clear();
            }
            LoadSidebarGroups();
            lblStatus.Text = "🗑 Группа удалена";
        }

        private void LstGroupChats_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lstGroupChats.Items.Count) return;
            if (!(lstGroupChats.Items[e.Index] is ChatListItem group)) return;

            bool selected = (e.State & DrawItemState.Selected) != 0;
            var bg = selected
                ? (isDarkTheme ? Color.FromArgb(33, 38, 45) : Color.FromArgb(230, 220, 255))
                : lstGroupChats.BackColor;
            using (var brush = new SolidBrush(bg))
                e.Graphics.FillRectangle(brush, e.Bounds);

            var avatar = GetGroupAvatarImage(group, 30);
            e.Graphics.DrawImage(avatar, new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 7, 30, 30));

            string name = $"💬 {group.ChatName}";
            if (group.UnreadCount > 0)
                name += $" · 📩 {group.UnreadCount}";

            using (var nameFont = new Font("Segoe UI Semibold", 10.75F, FontStyle.Bold, GraphicsUnit.Point))
            using (var textBrush = new SolidBrush(isDarkTheme ? Color.FromArgb(230, 237, 243) : Color.FromArgb(70, 52, 110)))
            {
                e.Graphics.DrawString(name, nameFont, textBrush, e.Bounds.X + 46, e.Bounds.Y + 11);
            }

            e.DrawFocusRectangle();
        }

        private void LstGroupChats_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            int i = lstGroupChats.IndexFromPoint(e.Location);
            if (i >= 0) lstGroupChats.SelectedIndex = i;
        }

        private void LstMessages_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            int index = lstMessages.IndexFromPoint(e.Location);
            if (index >= 0) lstMessages.SelectedIndex = index;
        }

        private void DeleteSelectedMessage()
        {
            if (!(lstMessages.SelectedItem is Message message)) return;
            if (message.SenderId != currentUser.Id)
            {
                MessageBox.Show("Можно удалять только свои сообщения.");
                return;
            }

            var result = MessageBox.Show("Удалить это сообщение?", "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result != DialogResult.Yes) return;

            string error;
            if (!DatabaseHelper.DeleteMessage(message.Id, currentUser.Id, out error))
            {
                MessageBox.Show($"Не удалось удалить: {error}");
                return;
            }

            LoadMessages(true);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            DatabaseHelper.SetUserOffline(currentUser.Id);
            refreshTimer?.Stop();
            refreshTimer?.Dispose();
            notifyIcon?.Dispose();
            toolTipTheme?.Dispose();
            _emojiDropDown?.Dispose();
            foreach (var image in imagePreviewCache.Values)
                image.Dispose();
            imagePreviewCache.Clear();
            messageMenu?.Dispose();
            groupMenu?.Dispose();
            userListMenu?.Dispose();
            base.OnFormClosing(e);
        }
    }
}