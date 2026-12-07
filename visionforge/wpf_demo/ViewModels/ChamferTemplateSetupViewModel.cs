using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media;
using Prism.Commands;
using Prism.Mvvm;
using VisionForgeDemo.Models;
using VisionForgeDemo.Services;

namespace VisionForgeDemo.ViewModels
{
    // 설정 탭의 템플릿 설정 뷰 모델.
    // 흐름: 이미지 → [영역 지정] → 회전 사각형 ROI 지정/이동/회전 →
    //       자동 크롭(회전 보정) 미리보기 → 미리보기 위에 무시 영역 박스 → [템플릿 등록].
    // ROI 는 소스 픽셀 좌표, 무시 영역 박스는 크롭된 템플릿 좌표계다.
    public sealed class ChamferTemplateSetupViewModel : BindableBase
    {
        private readonly IChamferMatcherService _matcher;
        private readonly IFileDialogService _files;

        public ChamferTemplateSetupViewModel(IChamferMatcherService matcher, IFileDialogService files)
        {
            _matcher = matcher;
            _files = files;
            _matcher.StateChanged += RefreshFromService;
        }

        // ------------------------------------------------------------------
        // 소스 뷰어 (설정 탭 전용 — 검출 탭과 같은 소스 이미지를 본다)
        // ------------------------------------------------------------------
        private double _zoom = 1.0;
        private double _viewportWidth;
        private double _viewportHeight;
        public ScaleTransform ZoomTransform { get; } = new ScaleTransform(1, 1);

        public double Zoom
        {
            get => _zoom;
            set
            {
                var clamped = Math.Clamp(value, 0.1, 8.0);
                if (!SetProperty(ref _zoom, clamped))
                    return;
                ZoomTransform.ScaleX = ZoomTransform.ScaleY = clamped;
                RaisePropertyChanged(nameof(HandleScreenRadius));
            }
        }

        // 손잡이 판정 반경(소스 px) — 화면엔 언제나 10px 로 보이게 줌에 반대로 나눈다.
        public double HandleScreenRadius => 10.0 / Zoom;

        public double ViewportWidth
        {
            get => _viewportWidth;
            set { if (SetProperty(ref _viewportWidth, value)) FitIfPossible(); }
        }

        public double ViewportHeight
        {
            get => _viewportHeight;
            set { if (SetProperty(ref _viewportHeight, value)) FitIfPossible(); }
        }

        // 서비스 상태가 바뀌면(이미지 로드/템플릿 등록) 반영한다.
        private void RefreshFromService()
        {
            RaisePropertyChanged(nameof(SourceBitmap));
            RaisePropertyChanged(nameof(SourceWidth));
            RaisePropertyChanged(nameof(SourceHeight));
            RaisePropertyChanged(nameof(HasSource));
            RaisePropertyChanged(nameof(NoSource));
            RaisePropertyChanged(nameof(TemplatePreview));
            RaisePropertyChanged(nameof(HasPreview));
            RaisePropertyChanged(nameof(NoPreview));
            RaisePropertyChanged(nameof(TemplatePreviewWidth));
            RaisePropertyChanged(nameof(TemplatePreviewHeight));
            RaisePropertyChanged(nameof(TemplateInfo));
            ArmRoiCommand.RaiseCanExecuteChanged();
            ClearRoiCommand.RaiseCanExecuteChanged();
            ApplyTemplateCommand.RaiseCanExecuteChanged();
            FitIfPossible();
        }

        public System.Windows.Media.Imaging.BitmapSource SourceBitmap => _matcher.SourceBitmap;
        public int SourceWidth => _matcher.SourceWidth;
        public int SourceHeight => _matcher.SourceHeight;
        public bool HasSource => _matcher.HasSource;
        public System.Windows.Media.Imaging.BitmapSource TemplatePreview => _matcher.TemplatePreview;
        public bool HasTemplate => _matcher.HasTemplate;
        public bool HasPreview => TemplatePreview != null;
        public bool NoPreview => TemplatePreview == null;
        public bool NoSource => !HasSource;
        public double TemplatePreviewWidth => TemplatePreview?.PixelWidth ?? 0;
        public double TemplatePreviewHeight => TemplatePreview?.PixelHeight ?? 0;

        public string TemplateInfo
        {
            get
            {
                if (!_hasRoi)
                    return "ROI 미지정";
                var size = (int)Math.Round(_roiWidth) + "x" + (int)Math.Round(_roiHeight) +
                           " @ " + _roiAngle.ToString("0.0") + "°";
                if (_matcher.HasTemplate)
                    return "등록됨 — 템플릿 " + size + ", 무시 영역 " + DontCare.Count + "개";
                return "미등록 — 템플릿 " + size + ", 무시 영역 " + DontCare.Count + "개";
            }
        }

        // ------------------------------------------------------------------
        // 커맨드
        // ------------------------------------------------------------------
        private DelegateCommand _openImageCommand;
        public DelegateCommand OpenImageCommand =>
            _openImageCommand ??= new DelegateCommand(() =>
            {
                var path = _files.OpenImageFile();
                if (path == null)
                    return;
                HintText = _matcher.LoadImage(path)
                    ? "이미지 로드됨 — [영역 지정] 후 이미지에서 드래그하세요"
                    : "이미지를 열 수 없습니다";
            });

        private DelegateCommand _armRoiCommand;
        public DelegateCommand ArmRoiCommand =>
            _armRoiCommand ??= new DelegateCommand(() =>
            {
                _roiArmed = !_roiArmed;
                RaisePropertyChanged(nameof(RoiArmed));
                RaisePropertyChanged(nameof(RoiArmLabel));
                HintText = _roiArmed
                    ? "이미지에서 드래그해 ROI 를 만드세요 (안쪽 드래그=이동, 위쪽 손잡이=회전)"
                    : "영역 지정 해제 — 끌어서 뷰 이동";
            }, () => _matcher.HasSource);

        private bool _roiArmed;
        public bool RoiArmed => _roiArmed;
        public string RoiArmLabel => _roiArmed ? "영역 지정 중 (클릭하면 해제)" : "영역 지정";

        private DelegateCommand _clearRoiCommand;
        public DelegateCommand ClearRoiCommand =>
            _clearRoiCommand ??= new DelegateCommand(() =>
            {
                HasRoi = false;
                DontCare.Clear();
                HintText = "ROI 초기화됨";
                RaisePropertyChanged(nameof(TemplateInfo));
            }, () => _hasRoi);

        private DelegateCommand _applyTemplateCommand;
        public DelegateCommand ApplyTemplateCommand =>
            _applyTemplateCommand ??= new DelegateCommand(() =>
            {
                var error = _matcher.ApplyTemplate();
                HintText = error ?? "템플릿 등록됨 — 검출 탭에서 [검출 실행]";
                RaisePropertyChanged(nameof(TemplateInfo));
                RaisePropertyChanged(nameof(HasTemplate));
            }, () => _matcher.HasPendingTemplate);

        private DelegateCommand _clearDontCareCommand;
        public DelegateCommand ClearDontCareCommand =>
            _clearDontCareCommand ??= new DelegateCommand(() =>
            {
                DontCare.Clear();
                RefreshPreview("무시 영역 박스 전체 삭제");
            }, () => DontCare.Count > 0);

        private DelegateCommand _removeDontCareCommand;
        public DelegateCommand RemoveDontCareCommand =>
            _removeDontCareCommand ??= new DelegateCommand(() =>
            {
                if (SelectedDontCare == null)
                    return;
                DontCare.Remove(SelectedDontCare);
                SelectedDontCare = DontCare.LastOrDefault();
                RefreshPreview("무시 영역 박스 삭제");
            }, () => SelectedDontCare != null);

        // ---- 줌 (검출 탭과 동일한 규칙) ----
        private DelegateCommand _zoomInCommand;
        public DelegateCommand ZoomInCommand =>
            _zoomInCommand ??= new DelegateCommand(() => Zoom = Zoom * 1.25);

        private DelegateCommand _zoomOutCommand;
        public DelegateCommand ZoomOutCommand =>
            _zoomOutCommand ??= new DelegateCommand(() => Zoom = Zoom / 1.25);

        private DelegateCommand _fitCommand;
        public DelegateCommand FitCommand =>
            _fitCommand ??= new DelegateCommand(() => Fit());

        private DelegateCommand _actualCommand;
        public DelegateCommand ActualCommand =>
            _actualCommand ??= new DelegateCommand(() => Zoom = 1.0);

        private void Fit()
        {
            if (ViewportWidth > 0 && ViewportHeight > 0 &&
                SourceWidth > 0 && SourceHeight > 0)
                Zoom = Math.Min(ViewportWidth / SourceWidth,
                                ViewportHeight / SourceHeight);
        }

        // 이미지가 바뀔 때만(크기가 달라졌을 때만) 다시 맞춘다.
        // 템플릿 등록 같은 상태 변화마다 뷰가 튀는 것을 막는다.
        private int _lastFitWidth;
        private int _lastFitHeight;
        private void FitIfPossible()
        {
            if (SourceWidth <= 0 || ViewportWidth <= 0)
                return;
            if (SourceWidth == _lastFitWidth && SourceHeight == _lastFitHeight)
                return;
            _lastFitWidth = SourceWidth;
            _lastFitHeight = SourceHeight;
            Fit();
        }

        // ------------------------------------------------------------------
        // ROI 상태
        // ------------------------------------------------------------------
        private double _roiLeft, _roiTop, _roiWidth, _roiHeight, _roiAngle;
        private bool _hasRoi;

        public bool HasRoi
        {
            get => _hasRoi;
            private set => SetProperty(ref _hasRoi, value);
        }

        public double RoiLeft
        {
            get => _roiLeft;
            private set { if (SetProperty(ref _roiLeft, value)) RaiseRoiGeometry(); }
        }

        public double RoiTop
        {
            get => _roiTop;
            private set { if (SetProperty(ref _roiTop, value)) RaiseRoiGeometry(); }
        }

        public double RoiWidth
        {
            get => _roiWidth;
            private set { if (SetProperty(ref _roiWidth, value)) RaiseRoiGeometry(); }
        }

        public double RoiHeight
        {
            get => _roiHeight;
            private set { if (SetProperty(ref _roiHeight, value)) RaiseRoiGeometry(); }
        }

        public double RoiAngle
        {
            get => _roiAngle;
            set
            {
                var wrapped = NormalizeAngle(value);
                if (!SetProperty(ref _roiAngle, wrapped))
                    return;
                RaiseRoiGeometry();
                if (_hasRoi)
                    RefreshPreview("각도 " + _roiAngle.ToString("0.0") + "° 반영");
            }
        }

        // 회전 중심(로컬 = ROI 좌상단 기준) — Rectangle.RenderTransform 에 바인딩.
        public double RoiHalfW => _roiWidth / 2.0;
        public double RoiHalfH => _roiHeight / 2.0;

        public string RoiReadout => _hasRoi
            ? "x=" + (int)Math.Round(_roiLeft) + " y=" + (int)Math.Round(_roiTop) +
              " · " + (int)Math.Round(_roiWidth) + "x" + (int)Math.Round(_roiHeight) +
              " · " + _roiAngle.ToString("0.0") + "°"
            : "ROI 없음";

        // 회전 손잡이 좌표(소스 px): ROI 위변 중앙에서 바깥 34px.
        public double HandleX { get; private set; }
        public double HandleY { get; private set; }

        private void RaiseRoiGeometry()
        {
            RaisePropertyChanged(nameof(RoiHalfW));
            RaisePropertyChanged(nameof(RoiHalfH));
            RaisePropertyChanged(nameof(RoiReadout));
            RaisePropertyChanged(nameof(TemplateInfo));
            var rad = _roiAngle * Math.PI / 180.0;
            var cx = _roiLeft + _roiWidth / 2.0;
            var cy = _roiTop + _roiHeight / 2.0;
            // 위쪽 오프셋(0,-halfH-34)을 각도만큼 회전
            var oy = -(_roiHeight / 2.0 + 34.0);
            HandleX = cx - Math.Sin(rad) * oy;
            HandleY = cy + Math.Cos(rad) * oy;
            RaisePropertyChanged(nameof(HandleX));
            RaisePropertyChanged(nameof(HandleY));
        }

        private static double NormalizeAngle(double a)
        {
            a %= 360.0;
            if (a >= 180.0) a -= 360.0;
            if (a < -180.0) a += 360.0;
            return a;
        }

        // ------------------------------------------------------------------
        // 제스처 (View 가 모드와 좌표만 넘긴다)
        // ------------------------------------------------------------------
        public enum RoiGesture { None, Draw, Move, Rotate }

        private RoiGesture _gesture = RoiGesture.None;
        private double _gestureAnchorX, _gestureAnchorY;   // 시작점(또는 grab 오프셋)
        private double _gestureLeft, _gestureTop;

        public void BeginRoiGesture(RoiGesture mode, double x, double y)
        {
            if (!_matcher.HasSource)
                return;
            _gesture = mode;
            _gestureAnchorX = x;
            _gestureAnchorY = y;
            _gestureLeft = _roiLeft;
            _gestureTop = _roiTop;
            if (mode == RoiGesture.Draw)
            {
                HasRoi = false;
                RoiLeft = x;
                RoiTop = y;
                RoiWidth = 0;
                RoiHeight = 0;
                HasRoi = true;
            }
        }

        public void UpdateRoiGesture(double x, double y)
        {
            switch (_gesture)
            {
                case RoiGesture.Draw:
                {
                    var l = Math.Min(_gestureAnchorX, x);
                    var t = Math.Min(_gestureAnchorY, y);
                    var w = Math.Abs(x - _gestureAnchorX);
                    var h = Math.Abs(y - _gestureAnchorY);
                    // 이미지 밖으로 벗어나지 않게 클램프한다(크롭 좌표 안전).
                    l = Math.Clamp(l, 0, Math.Max(0, SourceWidth - 8));
                    t = Math.Clamp(t, 0, Math.Max(0, SourceHeight - 8));
                    w = Math.Clamp(w, 0, SourceWidth - l);
                    h = Math.Clamp(h, 0, SourceHeight - t);
                    RoiLeft = l;
                    RoiTop = t;
                    RoiWidth = w;
                    RoiHeight = h;
                    break;
                }
                case RoiGesture.Move:
                {
                    var dx = x - _gestureAnchorX;
                    var dy = y - _gestureAnchorY;
                    // ROI 전체가 이미지 안에 오도록 이동량을 제한한다.
                    RoiLeft = Math.Clamp(_gestureLeft + dx, 0,
                        Math.Max(0, SourceWidth - _roiWidth));
                    RoiTop = Math.Clamp(_gestureTop + dy, 0,
                        Math.Max(0, SourceHeight - _roiHeight));
                    break;
                }
                case RoiGesture.Rotate:
                {
                    var cx = _roiLeft + _roiWidth / 2.0;
                    var cy = _roiTop + _roiHeight / 2.0;
                    // 손잡이는 ROI 위쪽 → atan2(+90°) 가 0° 이 되게 보정
                    var angle = Math.Atan2(y - cy, x - cx) * 180.0 / Math.PI + 90.0;
                    var snapped = Math.Round(angle * 2.0) / 2.0;   // 0.5° 스냅
                    RoiAngle = snapped;
                    break;
                }
            }
        }

        public void EndRoiGesture()
        {
            if (_gesture == RoiGesture.None)
                return;
            var mode = _gesture;
            _gesture = RoiGesture.None;
            if (_roiWidth >= 8 && _roiHeight >= 8)
            {
                RefreshPreview(null);
                return;
            }
            if (mode == RoiGesture.Draw)
            {
                HasRoi = false;
                HintText = "영역이 너무 작습니다 (최소 8x8)";
            }
        }

        // 손잡이 근처 판정(View 가 호출) — HandleScreenRadius 만큼 소스 px 안이면 true.
        public bool NearRotateHandle(double x, double y)
        {
            if (!_hasRoi)
                return false;
            var dx = x - HandleX;
            var dy = y - HandleY;
            return dx * dx + dy * dy <= HandleScreenRadius * HandleScreenRadius;
        }

        // ROI 안쪽(회전 좌표로 변환해 판정) — 있으면 이동 모드로 간 주기.
        public bool InsideRoi(double x, double y)
        {
            if (!_hasRoi)
                return false;
            var cx = _roiLeft + _roiWidth / 2.0;
            var cy = _roiTop + _roiHeight / 2.0;
            var rad = -_roiAngle * Math.PI / 180.0;
            var dx = x - cx;
            var dy = y - cy;
            var lx = Math.Cos(rad) * dx - Math.Sin(rad) * dy;
            var ly = Math.Sin(rad) * dx + Math.Cos(rad) * dy;
            return Math.Abs(lx) <= _roiWidth / 2.0 && Math.Abs(ly) <= _roiHeight / 2.0;
        }

        // ------------------------------------------------------------------
        // 무시 영역 박스 (템플릿 좌표계)
        // ------------------------------------------------------------------
        public ObservableCollection<DontCareRow> DontCare { get; } =
            new ObservableCollection<DontCareRow>();

        private DontCareRow _selectedDontCare;
        public DontCareRow SelectedDontCare
        {
            get => _selectedDontCare;
            set
            {
                if (SetProperty(ref _selectedDontCare, value))
                    RemoveDontCareCommand.RaiseCanExecuteChanged();
            }
        }

        // 미리보기 이미지 위에 새 박스를 그린다(좌표는 템플릿 픽셀). 실패 시 메시지.
        public string AddDontCare(double x, double y, double w, double h)
        {
            var preview = _matcher.TemplatePreview;
            if (preview == null)
                return "먼저 ROI 를 지정해 템플릿을 만드세요";
            var px = (int)Math.Round(Math.Min(x, x + w));
            var py = (int)Math.Round(Math.Min(y, y + h));
            var pw = (int)Math.Round(Math.Abs(w));
            var ph = (int)Math.Round(Math.Abs(h));
            px = Math.Max(0, px);
            py = Math.Max(0, py);
            pw = Math.Min(pw, preview.PixelWidth - px);
            ph = Math.Min(ph, preview.PixelHeight - py);
            if (pw < 4 || ph < 4)
                return "무시 영역 박스가 너무 작습니다 (최소 4x4)";
            var row = new DontCareRow(px, py, pw, ph, DontCare.Count + 1);
            DontCare.Add(row);
            SelectedDontCare = row;
            RefreshPreview(null);
            return null;
        }

        // 미리보기 위에서 드래그 중인 박스 — 값에만 바인딩.
        private bool _hasDraftBox;
        private double _draftLeft, _draftTop, _draftWidth, _draftHeight;

        public bool HasDraftBox
        {
            get => _hasDraftBox;
            private set => SetProperty(ref _hasDraftBox, value);
        }

        public double DraftLeft { get => _draftLeft; private set => SetProperty(ref _draftLeft, value); }
        public double DraftTop { get => _draftTop; private set => SetProperty(ref _draftTop, value); }
        public double DraftWidth { get => _draftWidth; private set => SetProperty(ref _draftWidth, value); }
        public double DraftHeight { get => _draftHeight; private set => SetProperty(ref _draftHeight, value); }

        public void BeginDraft(double x, double y)
        {
            if (TemplatePreview == null)
                return;
            HasDraftBox = true;
            DraftLeft = x;
            DraftTop = y;
            DraftWidth = 0;
            DraftHeight = 0;
        }

        public void UpdateDraft(double x, double y)
        {
            if (!HasDraftBox || TemplatePreview == null)
                return;
            var l = Math.Min(_draftStartX, x);
            var t = Math.Min(_draftStartY, y);
            var w = Math.Abs(x - _draftStartX);
            var h = Math.Abs(y - _draftStartY);
            l = Math.Clamp(l, 0, TemplatePreview.PixelWidth);
            t = Math.Clamp(t, 0, TemplatePreview.PixelHeight);
            w = Math.Clamp(w, 0, TemplatePreview.PixelWidth - l);
            h = Math.Clamp(h, 0, TemplatePreview.PixelHeight - t);
            DraftLeft = l;
            DraftTop = t;
            DraftWidth = w;
            DraftHeight = h;
        }

        private double _draftStartX, _draftStartY;

        public void BeginDraftAt(double x, double y)
        {
            _draftStartX = x;
            _draftStartY = y;
            BeginDraft(x, y);
        }

        public void CommitDraft()
        {
            if (!HasDraftBox)
                return;
            HasDraftBox = false;
            if (_draftWidth >= 4 && _draftHeight >= 4)
            {
                var error = AddDontCare(_draftLeft, _draftTop, _draftWidth, _draftHeight);
                if (error != null)
                    HintText = error;
                else
                    HintText = "무시 영역 박스 추가 (" + DontCare.Count + "개) — [템플릿 등록]을 누르세요";
                RaisePropertyChanged(nameof(TemplateInfo));
                ClearDontCareCommand.RaiseCanExecuteChanged();
            }
        }

        // ------------------------------------------------------------------
        // 크롭 미리보기 갱신 — ROI/각도/무시 영역이 바뀔 때마다 서비스에 다시 요청한다.
        // ApplyTemplate 은 서비스에 마지막으로 넘긴 무시 영역을 쓰므로 항상 최신이다.
        // ------------------------------------------------------------------
        private void RefreshPreview(string message)
        {
            if (!_hasRoi || _roiWidth < 8 || _roiHeight < 8)
                return;
            var flat = DontCare
                .SelectMany(d => new[] { (uint)d.X, (uint)d.Y, (uint)d.Width, (uint)d.Height })
                .ToArray();
            var error = _matcher.SetTemplateRotated(
                _roiLeft, _roiTop, _roiWidth, _roiHeight, _roiAngle, flat);
            if (error != null)
            {
                HintText = error;
                return;
            }
            RaisePropertyChanged(nameof(TemplatePreview));
            RaisePropertyChanged(nameof(HasPreview));
            RaisePropertyChanged(nameof(NoPreview));
            RaisePropertyChanged(nameof(TemplatePreviewWidth));
            RaisePropertyChanged(nameof(TemplatePreviewHeight));
            RaisePropertyChanged(nameof(TemplateInfo));
            ApplyTemplateCommand.RaiseCanExecuteChanged();
            if (message != null)
                HintText = message;
            else
                HintText = "크롭 " + (int)Math.Round(_roiWidth) + "x" +
                           (int)Math.Round(_roiHeight) +
                           " — 무시 영역 " + DontCare.Count + "개, [템플릿 등록]을 누르세요";
        }

        // ------------------------------------------------------------------
        private string _hintText = "검출 탭에서 이미지를 연 뒤 [영역 지정]으로 시작하세요";
        public string HintText
        {
            get => _hintText;
            private set => SetProperty(ref _hintText, value);
        }
    }
}