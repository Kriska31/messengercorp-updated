using System;
using System.Data;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace SimpleMessenger
{
    public class ReportForm : Form
    {
        private readonly DateTimePicker dtFrom;
        private readonly DateTimePicker dtTo;
        private readonly DataGridView grid;

        public ReportForm()
        {
            Text = "📊 Отчётность";
            StartPosition = FormStartPosition.CenterParent;
            Width = 800;
            Height = 500;

            var panelTop = new Panel { Dock = DockStyle.Top, Height = 48 };
            var lblFrom = new Label { Left = 12, Top = 15, Width = 30, Text = "С:" };
            dtFrom = new DateTimePicker { Left = 44, Top = 10, Width = 140, Value = DateTime.Today.AddDays(-7) };
            var lblTo = new Label { Left = 200, Top = 15, Width = 30, Text = "По:" };
            dtTo = new DateTimePicker { Left = 232, Top = 10, Width = 140, Value = DateTime.Today };
            var btnLoad = new Button { Left = 390, Top = 10, Width = 100, Text = "🔍 Показать" };
            var btnExport = new Button { Left = 500, Top = 10, Width = 120, Text = "📥 Экспорт CSV" };
            btnLoad.Click += (s, e) => LoadData();
            btnExport.Click += (s, e) => ExportCsv();
            panelTop.Controls.Add(lblFrom);
            panelTop.Controls.Add(dtFrom);
            panelTop.Controls.Add(lblTo);
            panelTop.Controls.Add(dtTo);
            panelTop.Controls.Add(btnLoad);
            panelTop.Controls.Add(btnExport);

            grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };

            Controls.Add(grid);
            Controls.Add(panelTop);
            LoadData();
        }

        private void LoadData()
        {
            DataTable data = DatabaseHelper.GetChatStats(dtFrom.Value.Date, dtTo.Value.Date);
            grid.DataSource = data;
        }

        private void ExportCsv()
        {
            if (!(grid.DataSource is DataTable table) || table.Rows.Count == 0)
            {
                MessageBox.Show("Нет данных для экспорта.");
                return;
            }

            using (var dialog = new SaveFileDialog())
            {
                dialog.Filter = "CSV|*.csv";
                dialog.FileName = $"chat_stats_{DateTime.Now:yyyyMMdd_HHmm}.csv";
                if (dialog.ShowDialog() != DialogResult.OK) return;

                var sb = new StringBuilder();
                for (int i = 0; i < table.Columns.Count; i++)
                {
                    if (i > 0) sb.Append(";");
                    sb.Append(table.Columns[i].ColumnName);
                }
                sb.AppendLine();

                foreach (DataRow row in table.Rows)
                {
                    for (int i = 0; i < table.Columns.Count; i++)
                    {
                        if (i > 0) sb.Append(";");
                        var value = row[i]?.ToString()?.Replace(";", ",") ?? "";
                        sb.Append(value);
                    }
                    sb.AppendLine();
                }

                File.WriteAllText(dialog.FileName, sb.ToString(), Encoding.UTF8);
                MessageBox.Show("Отчет экспортирован.");
            }
        }
    }
}
