using System;
using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Prism.Commands;
using Prism.Mvvm;
using VisionForge;
using VisionForgeDemo.Models;
using VisionForgeDemo.Services;

namespace VisionForgeDemo.ViewModels
{
    // 검출 뷰 모델. 그림을 그리지 않는다: 결과는 MatchResultRow 가 PathGeometry 를
    // 들고 있고, View 는 그걸 XAML 로만 바인딩한다. 마우스 좌표는 View 가 전달만 한다.
    public sealed class DetectionViewModel : BindableBase
    {
        private readonly IMatcherService _matcher;
        private readonly IFileDialogService _files;

        private bool _isSelecting;
        private double _selectionLeft;
        private double _selectionTop;
        private double _selectionWidth;
        private double _selectionHeight;
        private bool _hasSelection;
        private string _hintText = "이미지를 열어 시작하세요";
        private MatchResultRow _selectedResult;

        public DetectionViewModel(IMatcherService matcher, IFileDialogService files)
        {
            _matcher = matcher;
            _files = files;
            _matcher.StateChanged += RefreshFromService;

            // 커맨드는 아래 프로퍼티의 게으른 초기화로 만든다 — 생성자 순서 문제가 없다.
        }

        private bool _selectArmed;

        // 커맨드의 유일한 생성 지점 — 접근 순간 만들어지므로 null 이 될 수 없다.
        private DelegateCommand _openImageCommand;
        public DelegateCommand OpenImageCommand =>
            _openImageCommand ??= new DelegateCommand(() =>
            {
                var path = _files.OpenImageFile();
                if (path == null)
                    return;
                if (_matcher.LoadImage(path))
                {
                    Results.Clear();
                    HasSelection = false;
                    _selectArmed = false;
                    HintText = "템플릿 영역을 지정하거나 검출을 실행하세요";
                    // 뷰포트를 이미지에 맞춰 꽉 채운다(맞춤). 뷰포트를 아직 모르면 1:1.
                    if (ViewportWidth > 0 && ViewportHeight > 0 &&
                        SourceWidth > 0 && SourceHeight > 0)
                        Zoom = Math.Min(ViewportWidth / SourceWidth,
                                        ViewportHeight / SourceHeight);
                    RaiseAll();
                }
                else
                {
                    HintText = "이미지를 열 수 없습니다";
                }
            });

        private DelegateCommand _selectTemplateCommand;
        public DelegateCommand SelectTemplateCommand =>
            _selectTemplateCommand ??= new DelegateCommand(() =>
            {
                if (!_matcher.HasSource)
                {
                    HintText = "먼저 이미지를 열어 주세요";
                    return;
                }
                _selectArmed = true;
                HintText = "이미지 위에서 템플릿 영역을 드래그하세요";
            });

        private DelegateCommand _applyTemplateCommand;
        public DelegateCommand ApplyTemplateCommand =>
            _applyTemplateCommand ??= new DelegateCommand(() =>
            {
                var error = _matcher.ApplyTemplate();
                HintText = error ?? "템플릿 등록됨 — [검출 실행]을 누르세요";
                ApplyTemplateCommand.RaiseCanExecuteChanged();
                RunMatchCommand.RaiseCanExecuteChanged();
            }, () => _matcher.HasPendingTemplate);

        private DelegateCommand _runMatchCommand;
        public DelegateCommand RunMatchCommand =>
            _runMatchCommand ??= new DelegateCommand(() =>
            {
                var results = _matcher.Match(out var error);
                if (error != null)
                {
                    HintText = error;
                    return;
                }
                Results.Clear();
                foreach (var match in results)
                    Results.Add(new MatchResultRow(match));
                HintText = "검출 " + results.Length + "개 / 최대 " +
                           _matcher.CurrentOptions.MaxMatches + "개";
            }, () => _matcher.HasSource && _matcher.HasTemplate);

        // ---- 확대/축소 ----
        // ZoomTransform 을 레이아웃에 그리므로 값만 바꾸면 이미지뿐 아니라
        // 결과 사각형·선택 상자도 같은 배율로 함께 커진다. Zoom 은 배율 자체,
        // ViewportWidth/Height 는 View 가 알려주는 뷰포트 실측치(맞춤 계산용).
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
            }
        }

        public double ViewportWidth
        {
            get => _viewportWidth;
            set => SetProperty(ref _viewportWidth, value);
        }

        public double ViewportHeight
        {
            get => _viewportHeight;
            set => SetProperty(ref _viewportHeight, value);
        }

        private DelegateCommand _zoomInCommand;
        public DelegateCommand ZoomInCommand =>
            _zoomInCommand ??= new DelegateCommand(() => Zoom = Zoom * 1.25);

        private DelegateCommand _zoomOutCommand;
        public DelegateCommand ZoomOutCommand =>
            _zoomOutCommand ??= new DelegateCommand(() => Zoom = Zoom / 1.25);

        private DelegateCommand _zoomActualCommand;
        public DelegateCommand ZoomActualCommand =>
            _zoomActualCommand ??= new DelegateCommand(() => Zoom = 1.0);

        private DelegateCommand _fitCommand;
        public DelegateCommand FitCommand =>
            _fitCommand ??= new DelegateCommand(() =>
            {
                if (ViewportWidth > 0 && ViewportHeight > 0 &&
                    SourceWidth > 0 && SourceHeight > 0)
                    Zoom = Math.Min(ViewportWidth / SourceWidth,
                                    ViewportHeight / SourceHeight);
            });

        public ObservableCollection<MatchResultRow> Results { get; } =
            new ObservableCollection<MatchResultRow>();

        public BitmapSource SourceBitmap => _matcher.SourceBitmap;
        public int SourceWidth => _matcher.SourceWidth;
        public int SourceHeight => _matcher.SourceHeight;
        public bool HasSource => _matcher.HasSource;

        public string HintText
        {
            get => _hintText;
            private set => SetProperty(ref _hintText, value);
        }

        public MatchResultRow SelectedResult
        {
            get => _selectedResult;
            set
            {
                if (SetProperty(ref _selectedResult, value) && value != null)
                    SelectedSummary = "선택: (" + value.Center + ") " + value.Angle +
                                      " score=" + value.Score;
            }
        }

        private string _selectedSummary = "결과를 선택하면 상세가 표시됩니다";
        public string SelectedSummary
        {
            get => _selectedSummary;
            private set => SetProperty(ref _selectedSummary, value);
        }

        // 선택 사각형 미리보기. View 는 이 값에만 바인딩한다.
        public bool HasSelection
        {
            get => _hasSelection;
            private set => SetProperty(ref _hasSelection, value);
        }

        public double SelectionLeft { get => _selectionLeft; private set => SetProperty(ref _selectionLeft, value); }
        public double SelectionTop { get => _selectionTop; private set => SetProperty(ref _selectionTop, value); }
        public double SelectionWidth { get => _selectionWidth; private set => SetProperty(ref _selectionWidth, value); }
        public double SelectionHeight { get => _selectionHeight; private set => SetProperty(ref _selectionHeight, value); }

        // 커맨드 본문은 위 프로퍼티의 람다 안에 있다 — 별도 핸들러 메서드는 없다.

        // ------------------------------------------------------------------
        // 마우스 (View 가 좌표만 전달한다)
        // ------------------------------------------------------------------
        // 뷰가 좌클릭 드래그를 '선택'로 할지 '패닝'로 할지 가르는 플래그.
        public bool SelectionArmed => _selectArmed;

        public void BeginSelection(double x, double y)
        {
            if (!_selectArmed || !_matcher.HasSource)
                return;
            _isSelecting = true;
            _startX = x;
            _startY = y;
            SelectionLeft = x;
            SelectionTop = y;
            SelectionWidth = 0;
            SelectionHeight = 0;
            HasSelection = true;
        }

        private double _startX;
        private double _startY;

        public void UpdateSelection(double x, double y)
        {
            if (!_isSelecting)
                return;
            SelectionLeft = System.Math.Min(_startX, x);
            SelectionTop = System.Math.Min(_startY, y);
            SelectionWidth = System.Math.Abs(x - _startX);
            SelectionHeight = System.Math.Abs(y - _startY);
        }

        public void EndSelection(double x, double y)
        {
            if (!_isSelecting)
                return;
            _isSelecting = false;
            UpdateSelection(x, y);

            // 음수/이미지 밖 좌표가 uint 캐스팅에서 래핑돼 "Crop outside" 가 뜨지 않도록
            // 이미지 경계 안으로 클램프한다. (드래그가 이미지 밖에서 끝나는 경우)
            SelectionLeft = System.Math.Clamp(SelectionLeft, 0, System.Math.Max(0, SourceWidth));
            SelectionTop = System.Math.Clamp(SelectionTop, 0, System.Math.Max(0, SourceHeight));
            SelectionWidth = System.Math.Clamp(
                SelectionWidth, 0, System.Math.Max(0, SourceWidth - (int)SelectionLeft));
            SelectionHeight = System.Math.Clamp(
                SelectionHeight, 0, System.Math.Max(0, SourceHeight - (int)SelectionTop));

            if (SelectionWidth < 8 || SelectionHeight < 8)
            {
                HasSelection = false;
                HintText = "영역이 너무 작습니다 (최소 8x8)";
                return;
            }

            try
            {
                _matcher.SetTemplateRegion(
                    (int)System.Math.Round(SelectionLeft),
                    (int)System.Math.Round(SelectionTop),
                    (int)System.Math.Round(SelectionWidth),
                    (int)System.Math.Round(SelectionHeight));
                _selectArmed = false;
                HintText = "템플릿 영역 " + (int)SelectionWidth + "x" + (int)SelectionHeight +
                           " — [템플릿 적용]을 누르세요";
                ApplyTemplateCommand.RaiseCanExecuteChanged();
            }
            catch (System.Exception error)
            {
                HasSelection = false;
                HintText = "영역 지정 실패: " + error.Message;
            }
        }

        // ------------------------------------------------------------------
        private void RefreshFromService()
        {
            RaiseAll();
            ApplyTemplateCommand.RaiseCanExecuteChanged();
            RunMatchCommand.RaiseCanExecuteChanged();
        }

        private void RaiseAll()
        {
            RaisePropertyChanged(nameof(SourceBitmap));
            RaisePropertyChanged(nameof(SourceWidth));
            RaisePropertyChanged(nameof(SourceHeight));
            RaisePropertyChanged(nameof(HasSource));
        }
    }
}
