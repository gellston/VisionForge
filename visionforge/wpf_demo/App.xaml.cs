using System.Windows;
using Prism;
using Prism.Ioc;
using Prism.Unity;
using VisionForgeDemo.Services;
using VisionForgeDemo.ViewModels;
using VisionForgeDemo.Views;

namespace VisionForgeDemo
{
    // MVVM 진입점. 서비스(싱글턴)와 뷰를 여기서 등록한다.
    public partial class App : PrismApplication
    {
        protected override void RegisterTypes(IContainerRegistry containerRegistry)
        {
            // 앱 전체에서 하나만 살아있는 상태를 가진다.
            containerRegistry.RegisterSingleton<IMatcherService, MatcherService>();
            containerRegistry.RegisterSingleton<IChamferMatcherService, ChamferMatcherService>();
            containerRegistry.RegisterSingleton<IFileDialogService, FileDialogService>();

            containerRegistry.RegisterForNavigation<DetectionView, DetectionViewModel>();
            containerRegistry.RegisterForNavigation<ConfigView, ConfigViewModel>();
            containerRegistry.RegisterForNavigation<ChamferDetectionView, ChamferDetectionViewModel>();
            containerRegistry.RegisterForNavigation<ChamferConfigView, ChamferConfigViewModel>();
            // 설정 탭 안에 포함되는 자식 뷰 — AutoWire 가 컨테이너에서 해결한다.
            containerRegistry.Register<TemplateSetupViewModel>();
            containerRegistry.Register<ChamferTemplateSetupViewModel>();
            containerRegistry.RegisterForNavigation<MainWindow, MainViewModel>();
        }

        // Prism 9: CreateShell() 은 인자를 받지 않는다. 컨테이너는 Container 속성이다.
        protected override Window CreateShell()
        {
            return Container.Resolve<MainWindow>();
        }
    }
}
