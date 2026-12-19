using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OtimizadorWin11
{
    public class DetailDialog : Form
    {
        public bool IsSelectedResult { get; private set; }
        public bool WasReverted { get; private set; }

        public DetailDialog(OptimizationItem item, Action<string, string> log)
        {
            IsSelectedResult = item.IsSelected;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(560, 400);
            BackColor = Color.FromArgb(17, 23, 35);
            ForeColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Segoe UI", 9.5f);

            Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Color.FromArgb(46, 60, 86), 2))
                {
                    e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
                }
            };

            bool isApplied = item.IsApplied != null && item.IsApplied();

            string badgeText = item.IsExtreme ? "EXTREMO" : (item.IsRecommended ? "RECOMENDADO" : "OPCIONAL");
            Color badgeColor = item.IsExtreme ? Color.FromArgb(245, 158, 11) : (item.IsRecommended ? Color.FromArgb(34, 197, 94) : Color.FromArgb(148, 163, 184));

            var lblBadge = new Label
            {
                Text = badgeText,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = badgeColor,
                Location = new Point(24, 20),
                AutoSize = true
            };

            var lblStatus = new Label
            {
                Text = isApplied ? "✓ JA APLICADO NO PC" : "AINDA NAO APLICADO",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = isApplied ? Color.FromArgb(34, 197, 94) : Color.FromArgb(148, 163, 184),
                Location = new Point(365, 20),
                AutoSize = true
            };

            var lblTitle = new Label
            {
                Text = item.Title,
                Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(24, 44),
                Size = new Size(510, 46)
            };

            string what = item.Description;
            string stops = "Nenhuma funcionalidade essencial para jogos, audio, rede ou IA e afetada.";
            int idx = item.Description.IndexOf("O QUE PARA:", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                what = item.Description.Substring(0, idx).Replace("O QUE FAZ:", "").Trim();
                stops = item.Description.Substring(idx + "O QUE PARA:".Length).Trim();
            }
            else
            {
                what = what.Replace("O QUE FAZ:", "").Trim();
            }

            var cardWhat = CreateInfoBox(24, 98, 512, 82, Color.FromArgb(24, 33, 50), Color.FromArgb(59, 130, 246),
                "O QUE DESATIVA / APAGA (IMPACTO POSITIVO)", what);

            bool hasWarning = item.IsExtreme || stops.IndexOf("param de funcionar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              stops.IndexOf("para de", StringComparison.OrdinalIgnoreCase) >= 0;
            Color warnAccent = hasWarning ? Color.FromArgb(245, 158, 11) : Color.FromArgb(16, 185, 129);
            string warnHeader = hasWarning ? "ATENCAO — O QUE PARA DE FUNCIONAR" : "SEGURANCA — O QUE PARA DE FUNCIONAR";

            var cardStops = CreateInfoBox(24, 190, 512, 116, Color.FromArgb(24, 33, 50), warnAccent, warnHeader, stops);

            var btnToggle = new Button
            {
                Text = IsSelectedResult ? "Desmarcar Opcao" : "Marcar Opcao",
                BackColor = IsSelectedResult ? Color.FromArgb(51, 65, 85) : Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Size = new Size(155, 38),
                Location = new Point(24, 330),
                Cursor = Cursors.Hand
            };
            btnToggle.FlatAppearance.BorderSize = 0;
            btnToggle.Click += (s, e) =>
            {
                IsSelectedResult = !IsSelectedResult;
                DialogResult = DialogResult.OK;
                Close();
            };

            if (isApplied && item.Revert != null)
            {
                var btnRevert = new Button
                {
                    Text = "Reverter para Padrao",
                    BackColor = Color.FromArgb(239, 68, 68),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    Size = new Size(175, 38),
                    Location = new Point(190, 330),
                    Cursor = Cursors.Hand
                };
                btnRevert.FlatAppearance.BorderSize = 0;
                btnRevert.Click += (s, e) =>
                {
                    item.Revert(log);
                    WasReverted = true;
                    DialogResult = DialogResult.OK;
                    Close();
                };
                Controls.Add(btnRevert);
            }

            var btnClose = new Button
            {
                Text = "Fechar",
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.FromArgb(203, 213, 225),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f),
                Size = new Size(110, 38),
                Location = new Point(426, 330),
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            Controls.AddRange(new Control[] { lblBadge, lblStatus, lblTitle, cardWhat, cardStops, btnToggle, btnClose });
        }

        private Panel CreateInfoBox(int x, int y, int w, int h, Color bg, Color accent, string header, string body)
        {
            var p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = bg };
            var bar = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = accent };
            var lblH = new Label { Text = header, Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = accent, Location = new Point(14, 10), AutoSize = true };
            var lblB = new Label { Text = body, Font = new Font("Segoe UI", 9f), ForeColor = Color.FromArgb(226, 232, 240), Location = new Point(14, 30), Size = new Size(w - 26, h - 38) };
            p.Controls.AddRange(new Control[] { lblB, lblH, bar });
            return p;
        }
    }
}
