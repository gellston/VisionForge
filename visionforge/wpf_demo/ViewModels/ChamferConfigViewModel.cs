using Prism.Commands;
using Prism.Mvvm;
using VisionForge;
using VisionForgeDemo.Services;

namespace VisionForgeDemo.ViewModels
{
    // 챔퍼(거리변환) 설정 뷰 모델. ChamferMatchOptions 와 1:1인 속성을 노출하고
    // 적용 시점에 한 묶음으로 넘긴다 — 옵션은 네이티브에서 생성 후 변경 불가라서다.
    // 템플릿 파일 저장/로드는 네이티브에 아직 없다(크롭본 메모리 재등록으로 대체).
    public sealed class ChamferConfigViewModel : BindableBase
    {
        private readonly IChamferMatcherService _matcher;
        private readonly IFileDialogService _files;

        private uint _pyramidLevels;
        private double _rotationMinDegrees;
        private double _rotationMaxDegrees;
        private double _rotationStepDegrees;
        private double _minimumScore;
        private double _maximumDistance;
        private double _edgeThreshold;
        private uint _maximumPoints;
        private uint _scanPoints;
        private uint _searchStep;
        private uint _angleScanStep;
        private uint _candidateCount;
        private uint _refinePositionRadius;
        private uint _refineAngleSteps;
        private uint _maxMatches;
        private uint _nmsRadius;
        private double _nmsAngleDegrees;
        private bool _positionNms;
        private uint _positionNmsRadius;

        private string _templateInfo = "등록된 템플릿 없음";
        private string _statusText = "옵션을 수정하고 [적용]을 누르세요";

        public ChamferConfigViewModel(IChamferMatcherService matcher, IFileDialogService files)
        {
            _matcher = matcher;
            _files = files;
            _matcher.StateChanged += PullFromService;
            PullFromService();
        }

        private DelegateCommand _applyOptionsCommand;
        public DelegateCommand ApplyOptionsCommand =>
            _applyOptionsCommand ??= new DelegateCommand(() =>
            {
                // chamfer_match_options 전 필드를 명시해 나머지가 기본값으로
                // 되살아나지 않게 한다(그라디언트 쪽과 같은 이월 규칙).
                var next = new ChamferMatchOptions
                {
                    PyramidLevels = PyramidLevels,
                    RotationMinDegrees = RotationMinDegrees,
                    RotationMaxDegrees = RotationMaxDegrees,
                    RotationStepDegrees = RotationStepDegrees,
                    MinimumScore = MinimumScore,
                    MaximumDistance = MaximumDistance,
                    EdgeThreshold = EdgeThreshold,
                    MaximumPoints = MaximumPoints,
                    ScanPoints = ScanPoints,
                    SearchStep = SearchStep,
                    AngleScanStep = AngleScanStep,
                    CandidateCount = CandidateCount,
                    RefinePositionRadius = RefinePositionRadius,
                    RefineAngleSteps = RefineAngleSteps,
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

        // ---- 19개 옵션 (chamfer_match_options 과 1:1) ----
        public uint PyramidLevels { get => _pyramidLevels; set => SetProperty(ref _pyramidLevels, value); }
        public double RotationMinDegrees { get => _rotationMinDegrees; set => SetProperty(ref _rotationMinDegrees, value); }
        public double RotationMaxDegrees { get => _rotationMaxDegrees; set => SetProperty(ref _rotationMaxDegrees, value); }
        public double RotationStepDegrees { get => _rotationStepDegrees; set => SetProperty(ref _rotationStepDegrees, value); }
        public double MinimumScore { get => _minimumScore; set => SetProperty(ref _minimumScore, value); }
        public double MaximumDistance { get => _maximumDistance; set => SetProperty(ref _maximumDistance, value); }
        public double EdgeThreshold { get => _edgeThreshold; set => SetProperty(ref _edgeThreshold, value); }
        public uint MaximumPoints { get => _maximumPoints; set => SetProperty(ref _maximumPoints, value); }
        public uint ScanPoints { get => _scanPoints; set => SetProperty(ref _scanPoints, value); }
        public uint SearchStep { get => _searchStep; set => SetProperty(ref _searchStep, value); }
        public uint AngleScanStep { get => _angleScanStep; set => SetProperty(ref _angleScanStep, value); }
        public uint CandidateCount { get => _candidateCount; set => SetProperty(ref _candidateCount, value); }
        public uint RefinePositionRadius { get => _refinePositionRadius; set => SetProperty(ref _refinePositionRadius, value); }
        public uint RefineAngleSteps { get => _refineAngleSteps; set => SetProperty(ref _refineAngleSteps, value); }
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

        // 서비스의 현재 상태를 입력창에 반영한다. 옵션 적용 직후에 부른다.
        private void PullFromService()
        {
            var options = _matcher.CurrentOptions;
            PyramidLevels = options.PyramidLevels;
            RotationMinDegrees = options.RotationMinDegrees;
            RotationMaxDegrees = options.RotationMaxDegrees;
            RotationStepDegrees = options.RotationStepDegrees;
            MinimumScore = options.MinimumScore;
            MaximumDistance = options.MaximumDistance;
            EdgeThreshold = options.EdgeThreshold;
            MaximumPoints = options.MaximumPoints;
            ScanPoints = options.ScanPoints;
            SearchStep = options.SearchStep;
            AngleScanStep = options.AngleScanStep;
            CandidateCount = options.CandidateCount;
            RefinePositionRadius = options.RefinePositionRadius;
            RefineAngleSteps = options.RefineAngleSteps;
            MaxMatches = options.MaxMatches;
            NmsRadius = options.NmsRadius;
            NmsAngleDegrees = options.NmsAngleDegrees;
            PositionNms = options.PositionNms;
            PositionNmsRadius = options.PositionNmsRadius;

            TemplateInfo = _matcher.HasTemplate
                ? "등록됨 — 점 최대 " + options.MaximumPoints + ", 후보 " + options.CandidateCount +
                  ", 최대 " + options.MaxMatches + "개"
                : "등록된 템플릿 없음";
        }
    }
}
