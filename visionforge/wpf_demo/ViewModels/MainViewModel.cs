using Prism.Commands;
using Prism.Mvvm;
using Prism.Navigation.Regions;
using VisionForgeDemo.Services;

namespace VisionForgeDemo.ViewModels
{
    // 셸의 상태 표시줄. 두 뷰가 상태를 바꾸면 이쪽이 받아 화면에 보여준다.
    public sealed class MainViewModel : BindableBase
    {
        private readonly IMatcherService _matcher;
        private string _title = "VisionForge Detection Demo";
        private string _statusText = "이미지를 열어 시작하세요";
        private string _summaryText = "검출 결과 없음";

        public MainViewModel(IRegionManager regionManager, IMatcherService matcher)
        {
            _matcher = matcher;
            _matcher.StateChanged += RefreshFromService;

            // 두 뷰를 자기 Region 에 채운다. 뷰는 컨테이너가 만든다.
            regionManager.RegisterViewWithRegion("DetectionRegion", typeof(Views.DetectionView));
            regionManager.RegisterViewWithRegion("ConfigRegion", typeof(Views.ConfigView));

        }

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
            StatusText = _matcher.HasTemplate
                ? "템플릿 등록됨" + (_matcher.HasSource ? " / 이미지 로드됨" : "")
                : (_matcher.HasSource ? "이미지 로드됨 / 템플릿 미등록" : "이미지를 열어 시작하세요");
        }
    }
}
