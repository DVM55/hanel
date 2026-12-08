namespace IdCard.Hanel
{
    partial class FingerForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            pnlAccent = new Panel();
            lblTitle = new Label();
            btnClose = new Button();
            pnlHeaderLine = new Panel();
            cardHands = new CardPanel();
            fingerPicker = new FingerPicker();
            lblPriority = new Label();
            cardCapture = new CardPanel();
            lblCaptureTitle = new Label();
            pictureBoxFinger = new PictureBox();
            lbMessage = new Label();
            pnlFooterLine = new Panel();
            btnLeft = new Button();
            btnRight = new Button();
            cardHands.SuspendLayout();
            cardCapture.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pictureBoxFinger).BeginInit();
            SuspendLayout();
            //
            // pnlAccent
            //
            pnlAccent.BackColor = Color.FromArgb(21, 101, 192);
            pnlAccent.Location = new Point(20, 18);
            pnlAccent.Name = "pnlAccent";
            pnlAccent.Size = new Size(4, 24);
            pnlAccent.TabIndex = 0;
            //
            // lblTitle
            //
            lblTitle.AutoSize = true;
            lblTitle.Font = new Font("Segoe UI", 15F, FontStyle.Bold, GraphicsUnit.Point);
            lblTitle.ForeColor = Color.FromArgb(11, 59, 102);
            lblTitle.Location = new Point(30, 16);
            lblTitle.Name = "lblTitle";
            lblTitle.TabIndex = 1;
            lblTitle.Text = "Lấy mẫu vân tay";
            //
            // btnClose
            //
            btnClose.BackColor = Color.White;
            btnClose.Cursor = Cursors.Hand;
            btnClose.DialogResult = DialogResult.Cancel;
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.FlatAppearance.MouseOverBackColor = Color.FromArgb(238, 244, 251);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.Font = new Font("Segoe UI", 12F, FontStyle.Regular, GraphicsUnit.Point);
            btnClose.ForeColor = Color.FromArgb(107, 114, 128);
            btnClose.Location = new Point(584, 12);
            btnClose.Name = "btnClose";
            btnClose.Size = new Size(36, 36);
            btnClose.TabIndex = 2;
            btnClose.TabStop = false;
            btnClose.Text = "✕";
            btnClose.UseVisualStyleBackColor = false;
            //
            // pnlHeaderLine
            //
            pnlHeaderLine.BackColor = Color.FromArgb(225, 231, 239);
            pnlHeaderLine.Location = new Point(0, 60);
            pnlHeaderLine.Name = "pnlHeaderLine";
            pnlHeaderLine.Size = new Size(640, 1);
            pnlHeaderLine.TabIndex = 3;
            //
            // cardHands
            //
            cardHands.Controls.Add(fingerPicker);
            cardHands.Controls.Add(lblPriority);
            cardHands.Location = new Point(20, 76);
            cardHands.Name = "cardHands";
            cardHands.Padding = new Padding(12, 14, 12, 8);
            cardHands.Size = new Size(600, 240);
            cardHands.TabIndex = 4;
            //
            // fingerPicker
            //
            fingerPicker.Dock = DockStyle.Fill;
            fingerPicker.Name = "fingerPicker";
            fingerPicker.TabIndex = 0;
            fingerPicker.SelectedFingerChanged += fingerPicker_SelectedFingerChanged;
            //
            // lblPriority
            //
            lblPriority.Dock = DockStyle.Bottom;
            lblPriority.Font = new Font("Segoe UI", 11F, FontStyle.Bold, GraphicsUnit.Point);
            lblPriority.ForeColor = Color.FromArgb(21, 101, 192);
            lblPriority.Name = "lblPriority";
            lblPriority.Size = new Size(576, 34);
            lblPriority.TabIndex = 1;
            lblPriority.Text = "Ưu tiên: Ngón cái - tay phải";
            lblPriority.TextAlign = ContentAlignment.MiddleCenter;
            //
            // cardCapture
            //
            cardCapture.Controls.Add(lblCaptureTitle);
            cardCapture.Controls.Add(pictureBoxFinger);
            cardCapture.Controls.Add(lbMessage);
            cardCapture.Location = new Point(20, 332);
            cardCapture.Name = "cardCapture";
            cardCapture.Size = new Size(600, 292);
            cardCapture.TabIndex = 5;
            //
            // lblCaptureTitle
            //
            lblCaptureTitle.Font = new Font("Segoe UI", 12F, FontStyle.Bold, GraphicsUnit.Point);
            lblCaptureTitle.ForeColor = Color.FromArgb(21, 101, 192);
            lblCaptureTitle.Location = new Point(1, 10);
            lblCaptureTitle.Name = "lblCaptureTitle";
            lblCaptureTitle.Size = new Size(598, 30);
            lblCaptureTitle.TabIndex = 0;
            lblCaptureTitle.Text = "LẤY MẪU VÂN TAY";
            lblCaptureTitle.TextAlign = ContentAlignment.MiddleCenter;
            //
            // pictureBoxFinger
            //
            pictureBoxFinger.BackColor = Color.White;
            pictureBoxFinger.Location = new Point(224, 46);
            pictureBoxFinger.Name = "pictureBoxFinger";
            pictureBoxFinger.Size = new Size(151, 180);
            pictureBoxFinger.SizeMode = PictureBoxSizeMode.Zoom;
            pictureBoxFinger.TabIndex = 1;
            pictureBoxFinger.TabStop = false;
            pictureBoxFinger.Paint += pictureBoxFinger_Paint;
            //
            // lbMessage
            //
            lbMessage.Font = new Font("Segoe UI", 11F, FontStyle.Regular, GraphicsUnit.Point);
            lbMessage.ForeColor = Color.FromArgb(31, 41, 55);
            lbMessage.Location = new Point(12, 234);
            lbMessage.Name = "lbMessage";
            lbMessage.Size = new Size(576, 48);
            lbMessage.TabIndex = 2;
            lbMessage.TextAlign = ContentAlignment.MiddleCenter;
            //
            // pnlFooterLine
            //
            pnlFooterLine.BackColor = Color.FromArgb(225, 231, 239);
            pnlFooterLine.Location = new Point(0, 640);
            pnlFooterLine.Name = "pnlFooterLine";
            pnlFooterLine.Size = new Size(640, 1);
            pnlFooterLine.TabIndex = 6;
            //
            // btnLeft
            //
            btnLeft.BackColor = Color.White;
            btnLeft.Cursor = Cursors.Hand;
            btnLeft.FlatAppearance.BorderColor = Color.FromArgb(21, 101, 192);
            btnLeft.FlatAppearance.MouseOverBackColor = Color.FromArgb(232, 241, 251);
            btnLeft.FlatStyle = FlatStyle.Flat;
            btnLeft.Font = new Font("Segoe UI", 12F, FontStyle.Bold, GraphicsUnit.Point);
            btnLeft.ForeColor = Color.FromArgb(21, 101, 192);
            btnLeft.Location = new Point(20, 656);
            btnLeft.Name = "btnLeft";
            btnLeft.Size = new Size(290, 48);
            btnLeft.TabIndex = 7;
            btnLeft.Text = "Hủy";
            btnLeft.UseVisualStyleBackColor = false;
            btnLeft.Click += btnLeft_Click;
            //
            // btnRight
            //
            btnRight.BackColor = Color.FromArgb(46, 125, 50);
            btnRight.Cursor = Cursors.Hand;
            btnRight.FlatAppearance.BorderSize = 0;
            btnRight.FlatAppearance.MouseOverBackColor = Color.FromArgb(27, 94, 32);
            btnRight.FlatStyle = FlatStyle.Flat;
            btnRight.Font = new Font("Segoe UI", 12F, FontStyle.Bold, GraphicsUnit.Point);
            btnRight.ForeColor = Color.White;
            btnRight.Location = new Point(330, 656);
            btnRight.Name = "btnRight";
            btnRight.Size = new Size(290, 48);
            btnRight.TabIndex = 8;
            btnRight.Text = "Bắt đầu thu thập";
            btnRight.UseVisualStyleBackColor = false;
            btnRight.Click += btnRight_Click;
            //
            // FingerForm
            //
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.White;
            CancelButton = btnClose;
            ClientSize = new Size(640, 720);
            Controls.Add(pnlAccent);
            Controls.Add(lblTitle);
            Controls.Add(btnClose);
            Controls.Add(pnlHeaderLine);
            Controls.Add(cardHands);
            Controls.Add(cardCapture);
            Controls.Add(pnlFooterLine);
            Controls.Add(btnLeft);
            Controls.Add(btnRight);
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            ForeColor = Color.FromArgb(31, 41, 55);
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "FingerForm";
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Text = "Lấy mẫu vân tay";
            FormClosing += FingerForm_FormClosing;
            Load += FingerForm_Load;
            cardHands.ResumeLayout(false);
            cardCapture.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)pictureBoxFinger).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private Panel pnlAccent;
        private Label lblTitle;
        private Button btnClose;
        private Panel pnlHeaderLine;
        private CardPanel cardHands;
        private FingerPicker fingerPicker;
        private Label lblPriority;
        private CardPanel cardCapture;
        private Label lblCaptureTitle;
        private PictureBox pictureBoxFinger;
        private Label lbMessage;
        private Panel pnlFooterLine;
        private Button btnLeft;
        private Button btnRight;
    }
}
