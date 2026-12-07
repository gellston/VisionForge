using System;
using System.Collections.ObjectModel;
using System.Linq;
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
    public sealed class ChamferDetectionViewModel : BindableBase
    {
        private readonly IChamferMatcherService _matcher;
        private readonly IFileDialogService _files;

        private string _hintText = "이미지 목록에서 파일을 선택하거나 [이미지 열기]로 추가하세요";
        private MatchResultRow _selectedResult;

        public ChamferDetectionViewModel(IChamferMatcherService matcher, IFileDialogService files)
        {
            _matcher = matcher;
            _files = files;
            _matcher.StateChanged += RefreshFromService;

            // 커맨드는 아래 프로퍼티의 게으른 초기화로 만든다 — 생성자 순서 문제가 없다.
        }

        // 파일 리스트: 여러 장을 넣고 선택한 파일만 검출한다.
        public System.Collections.ObjectModel.ObservableCollection<Models.FileRow> Files { get; } =
            new System.Collections.ObjectModel.ObservableCollection<Models.FileRow>();

        private Models.FileRow _selectedFile;
        public Models.FileRow SelectedFile
        {
            get => _selectedFile;
            set
            {
                if (!SetProperty(ref _selectedFile, value) || value == null)
                    return;
                LoadFile(value);
            }
        }

        private void LoadFile(Models.FileRow file)
        {
            if (_matcher.LoadImage(file.Path))
            {
                Results.Clear();
                HintText = "이미지: " + file.Name + " — [검출 실행]을 누르세요";
                // 뷰포트를 이미지에 맞춰 꽉 채운다(맞춤). 뷰포트를 아직 모르면 1:1.
                if (ViewportWidth > 0 && ViewportHeight > 0 &&
                    SourceWidth > 0 && SourceHeight > 0)
                    Zoom = Math.Min(ViewportWidth / SourceWidth,
                                    ViewportHeight / SourceHeight);
                RaiseAll();
            }
            else
            {
                HintText = "이미지를 열 수 없습니다: " + file.Name;
            }
        }

        // 커맨드의 유일한 생성 지점 — 접근 순간 만들어지므로 null 이 될 수 없다.
        private DelegateCommand _openImageCommand;
        public DelegateCommand OpenImageCommand =>
            _openImageCommand ??= new DelegateCommand(() =>
            {
                var paths = _files.OpenImageFiles();
                if (paths == null || paths.Length == 0)
                    return;
                // 중복은 건너뛴다(같은 파일 재선택 방지).
                var added = false;
                foreach (var path in paths)
                {
                    if (Files.Any(f => f.Path == path))
                        continue;
                    Files.Add(new Models.FileRow(path));
                    added = true;
                }
                if (!added)
                    return;
                // 방금 넣은(또는 첫) 파일을 골라 뷰포트에 올린다.
                SelectedFile = Files.FirstOrDefault(f => f.Path == paths[0]) ?? Files[0];
                RaiseAll();
            });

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

        // 커맨드 본문은 위 프로퍼티의 람다 안에 있다 — 별도 핸들러 메서드는 없다.

        // ------------------------------------------------------------------
        private void RefreshFromService()
        {
            RaiseAll();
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