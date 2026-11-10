using RAR.IdCard.Sdk.Reader;
using RAR.IdCard.Sdk.Reader.HN212;

namespace IdCard.Hanel
{
    public partial class CaptureFace : Form
    {
        public FACE_CAPTURE_STATAUS Status { get; set; } = FACE_CAPTURE_STATAUS.UNKNOWN;
        public FACE_DETECT_TYPES FaceType { get; set; } = FACE_DETECT_TYPES.UNKNOWN;
        public String Message { get; set; } = "";
        public byte[]? FaceImage { get; set; } = null;
        private VnHn212Reader _reader;
        // Khung hình gần nhất từ camera, dùng cho chụp thủ công (SDK không có API chụp tay)
        private byte[]? _lastFrame;
        private byte[]? _lastFace;
        private bool _manualCaptured;
        public CaptureFace(VnHn212Reader reader)
        {
            _reader = reader;
            InitializeComponent();
        }

        private void CaptureFace_Shown(object sender, EventArgs e)
        {
            if (_reader == null)
                return;

            //Add event handle
            _reader.OnVideoFrame += reader_OnVideoFrame;
            string selectedCamId = _reader.ReaderConfig.CaptureFaceCameraPath;

            if (string.IsNullOrEmpty(selectedCamId))
            {
                MessageBox.Show("Không tìm thấy Camera để chụp ảnh khuôn mặt!", "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                this.Close();
                return;
            }
            
            _reader.FaceCaptureCamId = selectedCamId;

            if (_reader != null)
                _reader.StartFaceCapture();
        }

        private void reader_OnVideoFrame(object sender, StatusEventArgs e)
        {
            //Call from other thread
            if (this.InvokeRequired)
            {
                this.Invoke((MethodInvoker)(() =>
                {
                    OnEvent(sender, e);
                }));
            }
            else
            {
                OnEvent(sender, e);
            }
        }
        private void OnEvent(object sender, StatusEventArgs e) 
        { 
            CaptureEventArgs? vd = e as CaptureEventArgs;
            if (vd == null || _manualCaptured)
                return;
            this.FaceType = vd.FaceType;
            this.FaceImage = vd.FaceData;
            switch (vd.Status)
            {
                case FACE_CAPTURE_STATAUS.CAPTURING:
                    {
                        if (vd.FrameData != null)
                            _lastFrame = vd.FrameData;
                        if (vd.FaceData != null)
                            _lastFace = vd.FaceData;
                        try
                        {
                            //Display video on form
                            using (var ms = new MemoryStream(vd.FrameData))
                            {
                                picFromCamera.Image = Image.FromStream(ms);
                            }
                        } catch (Exception) { }
                    }
                    break;
                case FACE_CAPTURE_STATAUS.FAILURE:
                    {
                        Status = FACE_CAPTURE_STATAUS.FAILURE;
                        Message = vd.Message ?? "";
                        //Close this form
                        this.Close();
                    }
                    break;
                case FACE_CAPTURE_STATAUS.SUCCESS:
                    {
                        Status = FACE_CAPTURE_STATAUS.SUCCESS;
                        Message = $"FaceCapture success";
                        //Close this form
                        this.Close();
                    }
                    break;
                case FACE_CAPTURE_STATAUS.IGNORE:
                    {
                        Status = FACE_CAPTURE_STATAUS.IGNORE;
                        Message = vd.Message;
                        //Close this form
                        this.Close();
                    }
                    break;
                default:
                    break;
            }
        }

        private void CaptureFace_FormClosing(object sender, FormClosingEventArgs e)
        {
        }

        private void CaptureFace_Load(object sender, EventArgs e)
        {
            btnCapture.Enabled = !_reader.ReaderConfig.AutoCaptureFaceEnabled;
            ApplyLargeLayout();
        }

        /// <summary>
        /// Phóng to popup theo màn hình đang dùng: khung camera 16:9 chiếm tối đa ~95% vùng làm việc.
        /// Chạy trong Load (sau khi WinForms co giãn theo DPI) nên tính bằng pixel thực.
        /// </summary>
        private void ApplyLargeLayout()
        {
            float k = DeviceDpi / 96f;
            int S(int v) => (int)Math.Round(v * k);
            var work = (Owner != null ? Screen.FromControl(Owner) : Screen.FromPoint(Cursor.Position)).WorkingArea;

            lblTitle.Font = new Font(lblTitle.Font.FontFamily, 20F, FontStyle.Bold);
            lblHint.Font = new Font(lblHint.Font.FontFamily, 13F);
            int margin = S(24);
            lblTitle.Location = new Point(margin + S(12), S(14));
            lblHint.Location = new Point(lblTitle.Left + S(2), lblTitle.Bottom + S(2));
            pnlAccent.SetBounds(margin, lblTitle.Top + S(4), S(5), lblHint.Bottom - lblTitle.Top - S(4));
            int top = lblHint.Bottom + S(16);

            int btnW = S(190), btnH = S(56);
            int bottom = margin + btnH + margin;
            var chrome = Size - ClientSize;
            int maxW = work.Width * 95 / 100 - chrome.Width - 2 * margin;
            int maxH = work.Height * 95 / 100 - chrome.Height - top - bottom;
            int picW = Math.Max(S(640), Math.Min(maxW, maxH * 16 / 9));
            int picH = picW * 9 / 16;
            picFromCamera.SetBounds(margin, top, picW, picH);

            btnCapture.Font = btnCancel.Font = new Font(btnCapture.Font.FontFamily, 14F, FontStyle.Bold);
            int btnTop = picFromCamera.Bottom + margin;
            btnCancel.SetBounds(picFromCamera.Right - btnW, btnTop, btnW, btnH);
            btnCapture.SetBounds(btnCancel.Left - S(14) - btnW, btnTop, btnW, btnH);

            ClientSize = new Size(picFromCamera.Right + margin, btnTop + btnH + margin);
            CenterToParent();
        }

        private void btnCapture_Click(object sender, EventArgs e)
        {
            var image = _lastFace ?? _lastFrame;
            if (image == null)
            {
                MessageBox.Show("Chưa nhận được hình ảnh từ camera, vui lòng thử lại!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _manualCaptured = true;
            FaceImage = image;
            Status = FACE_CAPTURE_STATAUS.SUCCESS;
            Message = "FaceCapture manual";
            _reader.StopFaceCapture();
            this.Close();
        }

        private void CaptureFace_FormClosed(object sender, FormClosedEventArgs e)
        {
            // remove event handle
            _reader.OnVideoFrame -= reader_OnVideoFrame;
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            _reader.StopFaceCapture();
        }
    }
}
