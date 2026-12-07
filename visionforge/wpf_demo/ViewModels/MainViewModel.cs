using System.Collections.ObjectModel;
using Prism.Commands;
using Prism.Mvvm;
using Prism.Navigation.Regions;
using VisionForgeDemo.Models;
using VisionForgeDemo.Services;

namespace VisionForgeDemo.ViewModels
{
    // 셸의 상태 표시줄. 두 뷰가 상태를 바꾸면 이쪽이 받아 화면에 보여준다.
    public sealed class MainViewModel : BindableBase
    {
        private readonly IMatcherService _matcher;
        private readonly IChamferMatcherService _chamfer;
        private string _title = "VisionForge Detection Demo";
        private string _statusText = "이미지를 열어 시작하세요";
        private string _summaryText = "검출 결과 없음";

        public MainViewModel(IRegionManager regionManager, IMatcherService matcher,
                             IChamferMatcherService chamfer)
        {
            _matcher = matcher;
            _chamfer = chamfer;
            _matcher.StateChanged += RefreshFromService;
            _chamfer.StateChanged += RefreshFromService;

            // 좌측 알고리즘 메뉴: 감지 알고리즘이 늘어나면 여기에 항목을 추가하고,
            // 해당 항목이 가리키는 전체 뷰를 셸에 연결한다 (지금은 Gradient Matching).
            Algorithms.Add(new AlgorithmEntry("gradient_matching", "Gradient Matching"));
            Algorithms.Add(new AlgorithmEntry("chamfer_matching", "Chamfer Matching"));
            SelectedAlgorithm = Algorithms[0];
            Algorithms[0].IsSelected = true;

            // 두 뷰를 자기 Region 에 채운다. 뷰는 컨테이너가 만든다.
            regionManager.RegisterViewWithRegion("DetectionRegion", typeof(Views.DetectionView));
            regionManager.RegisterViewWithRegion("ConfigRegion", typeof(Views.ConfigView));
            // 챔퍼 매칭: 같은 구조의 뷰를 별도 Region 에 채운다.
            regionManager.RegisterViewWithRegion("ChamferDetectionRegion", typeof(Views.ChamferDetectionView));
            regionManager.RegisterViewWithRegion("ChamferConfigRegion", typeof(Views.ChamferConfigView));

        }

        // 좌측 메뉴: 펼침/접힘. 접히면 항목이 세로 탭으로 남는다.
        private bool _isMenuExpanded = true;
        public bool IsMenuExpanded
        {
            get => _isMenuExpanded;
            set => SetProperty(ref _isMenuExpanded, value);
        }

        public ObservableCollection<AlgorithmEntry> Algorithms { get; } =
            new ObservableCollection<AlgorithmEntry>();

        private AlgorithmEntry _selectedAlgorithm;
        public AlgorithmEntry SelectedAlgorithm
        {
            get => _selectedAlgorithm;
            set
            {
                if (SetProperty(ref _selectedAlgorithm, value))
                    RaisePropertyChanged(nameof(IsGradientMatchingSelected));
                    RaisePropertyChanged(nameof(IsChamferMatchingSelected));
            }
        }

        // 셸이 보여줄 뷰의 기준. 새 알고리즘이 오면 여기 대신 일반적인 판정으로 바꾼다.
        public bool IsGradientMatchingSelected => SelectedAlgorithm?.Key == "gradient_matching";
        public bool IsChamferMatchingSelected => SelectedAlgorithm?.Key == "chamfer_matching";

        private DelegateCommand _toggleMenuCommand;
        public DelegateCommand ToggleMenuCommand => _toggleMenuCommand ??=
            new DelegateCommand(() => IsMenuExpanded = !IsMenuExpanded);

        private DelegateCommand<AlgorithmEntry> _selectAlgorithmCommand;
        public DelegateCommand<AlgorithmEntry> SelectAlgorithmCommand =>
            _selectAlgorithmCommand ??= new DelegateCommand<AlgorithmEntry>(entry =>
            {
                if (entry == null) return;
                foreach (var item in Algorithms)
                    item.IsSelected = ReferenceEquals(item, entry);
                SelectedAlgorithm = entry;
            });

        private DelegateCommand _resetCommand;
        public DelegateCommand ResetCommand => _resetCommand ??= new DelegateCommand(() =>
        {
            StatusText = "이미지를 열어 시작하세요";
            SummaryText = "검출 결과 없음";
        });

        public string Title
        {
            get => _title;
            set => SetProperty(ref _title, value);
        }

        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        public string SummaryText
        {
            get => _summaryText;
            set => SetProperty(ref _summaryText, value);
        }

        private void RefreshFromService()
        {
            // 선택된 알고리즘의 서비스 상태를 보여준다 — 두 서비스가 각자
            // StateChanged 를 보내므로 현재 탭 기준으로 고른다.
            var active = IsChamferMatchingSelected
                ? (_chamfer.HasTemplate, _chamfer.HasSource)
                : (_matcher.HasTemplate, _matcher.HasSource);
            StatusText = active.Item1
                ? "템플릿 등록됨" + (active.Item2 ? " / 이미지 로드됨" : "")
                : (active.Item2 ? "이미지 로드됨 / 템플릿 미등록" : "이미지를 열어 시작하세요");
        }
    }
}
