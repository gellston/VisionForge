using Prism.Commands;
using Prism.Mvvm;
using VisionForge;
using VisionForgeDemo.Services;

namespace VisionForgeDemo.ViewModels
{
    // 설정 뷰 모델. GradientMatchOptions 는 평범한 클래스라 그대로 바인딩할 수 없으므로
    // 속성 하나하나를 노출한다. 적용 시점에 한 묶음으로 만들어 서비스에 넘긴다 —
    // 옵션은 네이티브에서 생성 후 변경할 수 없기 때문이다.
    public sealed class ConfigViewModel : BindableBase
    {
        private readonly IMatcherService _matcher;
        private readonly IFileDialogService _files;

        private uint _pyramidLevels;
        private double _rotationMinDegrees;
        private double _rotationMaxDegrees;
        private double _rotationStepDegrees;
        private double _minimumScore;
        private double _gradientThreshold;
        private uint _maximumFeatures;
        private uint _candidateCount;
        private uint _edgeCountThreshold;
        private uint _refinePositionRadius;
        private uint _refineAngleSteps;
        private bool _directRefine;
        private uint _maxMatches;
        private uint _nmsRadius;
        private double _nmsAngleDegrees;
        private bool _positionNms;
        private uint _positionNmsRadius;

        private string _templateInfo = "등록된 템플릿 없음";
        private string _statusText = "옵션을 수정하고 [적용]을 누르세요";

        public ConfigViewModel(IMatcherService matcher, IFileDialogService files)
        {
            _matcher = matcher;
            _files = files;
            _matcher.StateChanged += PullFromService;

            // 커맨드는 아래 프로퍼티에서 선언된 게으른 초기화로 만든다 — 생성자에
            // 대입문이 없으므로 순서를 잊어도 null 이 될 수 없다.
            PullFromService();
        }

        // 프로퍼티 자체가 커맨드의 유일한 생성 지점이다. C# 필드 초기자는 this 를
        // 참조할 수 없어(CS0236) '= new DelegateCommand(ApplyOptions)' 가 안 되므로,
        // 게으른 게터로 접근하는 순간 만든다. 덕분에 null 커맨드는 구조상 불가능하다.
        private DelegateCommand _applyOptionsCommand;
        public DelegateCommand ApplyOptionsCommand =>
            _applyOptionsCommand ??= new DelegateCommand(() =>
            {
                // 폼에 없는 필드는 new GradientMatchOptions() 기본값(1,1,0)으로 되살아나
                // 검증된 설정(search_step 2 / angle_scan_step 4)이 적용 때마다 무효화된다.
                // 현재 서비스 값을 그대로 이월한다.
                var cur = _matcher.CurrentOptions;
                var next = new GradientMatchOptions
                {
                    SearchStep = cur.SearchStep,
                    AngleScanStep = cur.AngleScanStep,
                    ParallelThreads = cur.ParallelThreads,
                    PyramidLevels = PyramidLevels,
                    RotationMinDegrees = RotationMinDegrees,
                    RotationMaxDegrees = RotationMaxDegrees,
                    RotationStepDegrees = RotationStepDegrees,
                    MinimumScore = MinimumScore,
                    GradientThreshold = GradientThreshold,
                    MaximumFeatures = MaximumFeatures,
                    CandidateCount = CandidateCount,
                    EdgeCountThreshold = EdgeCountThreshold,
                    RefinePositionRadius = RefinePositionRadius,
                    RefineAngleSteps = RefineAngleSteps,
                    DirectRefine = DirectRefine,
                    MaxMatches = MaxMatches,
                    NmsRadius = NmsRadius,
                    NmsAngleDegrees = NmsAngleDegrees,
                    PositionNms = PositionNms,
                    PositionNmsRadius = PositionNmsRadius,
                };
                // 네이티브 validate_options 가 막는다. 성공하면 서비스가 상태를 바꾼다.
                StatusText = _matcher.ApplyOptions(next) ?? "옵션 적용됨 — 다음 검출부터 사용";
                PullFromService();
            });

        private DelegateCommand _saveTemplateCommand;
        public DelegateCommand SaveTemplateCommand =>
            _saveTemplateCommand ??= new DelegateCommand(() =>
            {
                var path = _files.SaveTemplateFile("template.vfm");
                if (path == null)
                    return;
                StatusText = _matcher.SaveTemplate(path) == null
                    ? "템플릿 저장: " + path
                    : "저장 실패";
            }, () => _matcher.HasTemplate);

        private DelegateCommand _loadTemplateCommand;
        public DelegateCommand LoadTemplateCommand =>
            _loadTemplateCommand ??= new DelegateCommand(() =>
            {
                var path = _files.OpenTemplateFile();
                if (path == null)
                    return;
                var error = _matcher.LoadTemplate(path);
                if (error == null)
                {
                    // 파일의 옵션으로 바뀌었으므로 입력창도 다시 채운다.
                    PullFromService();
                    StatusText = "템플릿 로드: " + path;
                }
                else
                {
                    StatusText = "로드 실패: " + error;
                }
            });

        // ---- 15개 옵션 (gradient_match_options 과 1:1) ----
        public uint PyramidLevels { get => _pyramidLevels; set => SetProperty(ref _pyramidLevels, value); }
        public double RotationMinDegrees { get => _rotationMinDegrees; set => SetProperty(ref _rotationMinDegrees, value); }
        public double RotationMaxDegrees { get => _rotationMaxDegrees; set => SetProperty(ref _rotationMaxDegrees, value); }
        public double RotationStepDegrees { get => _rotationStepDegrees; set => SetProperty(ref _rotationStepDegrees, value); }
        public double MinimumScore { get => _minimumScore; set => SetProperty(ref _minimumScore, value); }
        public double GradientThreshold { get => _gradientThreshold; set => SetProperty(ref _gradientThreshold, value); }
        public uint MaximumFeatures { get => _maximumFeatures; set => SetProperty(ref _maximumFeatures, value); }
        public uint CandidateCount { get => _candidateCount; set => SetProperty(ref _candidateCount, value); }
        public uint EdgeCountThreshold { get => _edgeCountThreshold; set => SetProperty(ref _edgeCountThreshold, value); }
        public uint RefinePositionRadius { get => _refinePositionRadius; set => SetProperty(ref _refinePositionRadius, value); }
        public uint RefineAngleSteps { get => _refineAngleSteps; set => SetProperty(ref _refineAngleSteps, value); }
        public bool DirectRefine { get => _directRefine; set => SetProperty(ref _directRefine, value); }
        public uint MaxMatches { get => _maxMatches; set => SetProperty(ref _maxMatches, value); }
        public uint NmsRadius { get => _nmsRadius; set => SetProperty(ref _nmsRadius, value); }
        public double NmsAngleDegrees { get => _nmsAngleDegrees; set => SetProperty(ref _nmsAngleDegrees, value); }
        public bool PositionNms { get => _positionNms; set => SetProperty(ref _positionNms, value); }
        public uint PositionNmsRadius { get => _positionNmsRadius; set => SetProperty(ref _positionNmsRadius, value); }

        public string TemplateInfo
        {
            get => _templateInfo;
            private set => SetProperty(ref _templateInfo, value);
        }

        public string StatusText
        {
            get => _statusText;
            private set => SetProperty(ref _statusText, value);
        }

        // 서비스의 현재 상태를 입력창에 반영한다. 옵션 적용/파일 로드 직후에 부른다.
        private void PullFromService()
        {
            var options = _matcher.CurrentOptions;
            PyramidLevels = options.PyramidLevels;
            RotationMinDegrees = options.RotationMinDegrees;
            RotationMaxDegrees = options.RotationMaxDegrees;
            RotationStepDegrees = options.RotationStepDegrees;
            MinimumScore = options.MinimumScore;
            GradientThreshold = options.GradientThreshold;
            MaximumFeatures = options.MaximumFeatures;
            CandidateCount = options.CandidateCount;
            EdgeCountThreshold = options.EdgeCountThreshold;
            RefinePositionRadius = options.RefinePositionRadius;
            RefineAngleSteps = options.RefineAngleSteps;
            DirectRefine = options.DirectRefine;
            MaxMatches = options.MaxMatches;
            NmsRadius = options.NmsRadius;
            NmsAngleDegrees = options.NmsAngleDegrees;
            PositionNms = options.PositionNms;
            PositionNmsRadius = options.PositionNmsRadius;

            TemplateInfo = _matcher.HasTemplate
                ? "등록됨 — 레벨 " + options.PyramidLevels + ", 후보 " + options.CandidateCount +
                  ", 최대 " + options.MaxMatches + "개"
                : "등록된 템플릿 없음";
            SaveTemplateCommand.RaiseCanExecuteChanged();
        }
    }
}
