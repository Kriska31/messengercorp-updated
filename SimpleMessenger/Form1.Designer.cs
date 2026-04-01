namespace SimpleMessenger
{
    partial class Form1
    {
        private System.ComponentModel.IContainer components = null;
        private ChatMessageListBox lstMessages;
        private System.Windows.Forms.TextBox txtMessage;
        private System.Windows.Forms.Button btnSend;
        private System.Windows.Forms.ComboBox cmbUserSelector;
        private System.Windows.Forms.StatusStrip statusBar;
        private System.Windows.Forms.ToolStripStatusLabel lblStatus;
        private System.Windows.Forms.Timer refreshTimer;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();

            // Настройка формы
            this.Text = "💬 SimpleMessenger";
            this.Size = new System.Drawing.Size(1100, 700);
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.MinimumSize = new System.Drawing.Size(700, 450);
            this.MaximizeBox = true;
            this.WindowState = System.Windows.Forms.FormWindowState.Maximized;

            // Создание компонентов
            this.lstMessages = new ChatMessageListBox();
            this.txtMessage = new System.Windows.Forms.TextBox();
            this.btnSend = new System.Windows.Forms.Button();
            this.cmbUserSelector = new System.Windows.Forms.ComboBox();
            this.statusBar = new System.Windows.Forms.StatusStrip();
            this.lblStatus = new System.Windows.Forms.ToolStripStatusLabel();
            this.refreshTimer = new System.Windows.Forms.Timer(this.components);

            // StatusStrip
            this.statusBar.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
                this.lblStatus});
            this.lblStatus.Text = "✅ Готов к работе";

            // Важно: НЕ добавляем обработчик Form1_Load здесь
            // this.Load += new System.EventHandler(this.Form1_Load); // ЭТУ СТРОКУ УДАЛИТЕ!
        }
    }
}
